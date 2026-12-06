using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// 4. Doanh thu – chi theo kỳ (tab "Doanh thu"). Quy ước nhóm chốt 06/12/2026 (L-02, phương án A):
    ///  - Doanh thu (Revenue)  = hóa đơn phòng + hóa đơn dịch vụ đã lập
    ///                           + phí hủy / cọc giữ (RetainedDeposit): phần cọc KHÔNG hoàn của booking Đã hủy / Không đến,
    ///                             ghi nhận vào kỳ booking bị hủy / chuyển Không đến.
    ///  - Chi (Expense)        = phiếu nhập hàng đã xác nhận. Tiền hoàn cho khách KHÔNG phải chi phí: đó là trả lại tiền của khách
    ///                           (phần khách sạn giữ lại đã nằm trong RetainedDeposit). RefundExpense chỉ để tham khảo.
    ///  - Tiền đã thu (Collected) = thanh toán hóa đơn thành công + cọc đã nhận − tiền đã hoàn cho khách (dòng tiền thật trong kỳ).
    ///  - Thu – chi (Profit)   = Doanh thu − Chi.
    /// Doanh thu và Tiền đã thu chỉ còn lệch nhau vì thời điểm (cọc của booking chưa đến, hóa đơn chưa thu đủ), không còn lệch vì cọc giữ.
    /// </summary>
    public async Task<RevenueStats> RevenueAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        // B1. Chuẩn hóa khoảng thống kê
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "month", "quarter", "year");

        // B2. Doanh thu 1: hóa đơn trong khoảng, nhóm theo kỳ
        var invoices = (await LoadInvoicesAsync(scope.Start, scope.End, ct))
            .Where(x => scope.Keep(x.Local))
            .ToList();
        var invoiceBy = invoices.ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy));

        // B3. Doanh thu 2: phí hủy / cọc giữ của booking Đã hủy / Không đến
        var retainedBy = (await LoadRetainedDepositsAsync(scope, ct))
            .ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy), x => x.Amount);

        // B4. Tiền đã thu = thanh toán hóa đơn + cọc nhận − tiền hoàn đã chi
        var paidBy = (await LoadCollectedAsync(scope, ct))
            .ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy), x => x.Amount);
        var depositBy = (await LoadDepositsReceivedAsync(scope, ct))
            .ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy), x => x.Amount);
        var refunds = await LoadRefundsAsync(scope, ct);
        var refundBy = refunds.ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy), x => x.Amount);

        // B5. Chi: phiếu nhập hàng (tiền trả nhà cung cấp)
        var purchases = await LoadPurchasesAsync(scope, ct);
        var purchaseBy = purchases.ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy), x => x.Amount);

        // B6. Tính từng kỳ
        var periods = new List<RevenuePeriodRow>();
        foreach (var p in scope.Periods)
        {
            var inPeriod = invoiceBy[p.Key].ToList();
            var room = inPeriod.Where(x => x.IsRoom).Sum(x => x.Total);
            var service = inPeriod.Where(x => !x.IsRoom).Sum(x => x.Total);
            var retained = retainedBy[p.Key].Sum();
            var revenue = room + service + retained;
            var deposits = depositBy[p.Key].Sum();
            var refund = refundBy[p.Key].Sum();
            var collected = paidBy[p.Key].Sum() + deposits - refund;
            var purchase = purchaseBy[p.Key].Sum();
            var expense = purchase;
            var profit = revenue - expense;
            periods.Add(new RevenuePeriodRow(p.Key, p.Label, p.Year, room, service, revenue, collected,
                purchase, refund, expense, profit, retained, deposits));
        }

        // B7. Cộng tổng cả khoảng và trả kết quả
        return new RevenueStats(scope.GroupBy, scope.FromYear, scope.ToYear, scope.Months,
            RoomRevenue: periods.Sum(x => x.RoomRevenue),
            ServiceRevenue: periods.Sum(x => x.ServiceRevenue),
            Revenue: periods.Sum(x => x.Revenue),
            Collected: periods.Sum(x => x.Collected),
            PurchaseExpense: periods.Sum(x => x.PurchaseExpense),
            PurchaseCount: purchases.Count,
            RefundExpense: periods.Sum(x => x.RefundExpense),
            RefundCount: refunds.Count,
            Expense: periods.Sum(x => x.Expense),
            Profit: periods.Sum(x => x.Profit),
            Periods: periods,
            RetainedDeposit: periods.Sum(x => x.RetainedDeposit),
            DepositsReceived: periods.Sum(x => x.DepositsReceived));
    }

    /// <summary>Thanh toán hóa đơn phòng + thanh toán dịch vụ thành công trong khoảng.</summary>
    private async Task<List<(DateTime Local, decimal Amount)>> LoadCollectedAsync(ReportScope scope, CancellationToken ct)
    {
        DateTime start = scope.Start, end = scope.End;

        var roomPaid = await db.ThanhToanHoaDonPhongs.AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PaymentSuccess)
            .Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end)
            .Select(x => new { x.ThoiGianThanhToan, x.SoTien })
            .ToListAsync(ct);

        var servicePaid = await db.Set<ThanhToanDichVu>().AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PaymentSuccess)
            .Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end)
            .Select(x => new { x.ThoiGianThanhToan, x.SoTien })
            .ToListAsync(ct);

        return roomPaid.Select(x => (Local: HotelTime.Local(x.ThoiGianThanhToan), Amount: x.SoTien))
            .Concat(servicePaid.Select(x => (Local: HotelTime.Local(x.ThoiGianThanhToan), Amount: x.SoTien)))
            .Where(x => scope.Keep(x.Local))
            .ToList();
    }

    /// <summary>Cọc khách đã trả (phiếu cọc Đã thanh toán) trong khoảng, theo thời điểm nhận cọc.</summary>
    private async Task<List<(DateTime Local, decimal Amount)>> LoadDepositsReceivedAsync(ReportScope scope, CancellationToken ct)
    {
        var rows = await db.PhieuCocs.AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.DepositPaid)
            .Where(x => x.ThoiGianCoc >= scope.Start && x.ThoiGianCoc < scope.End)
            .Select(x => new { x.ThoiGianCoc, x.SoTien })
            .ToListAsync(ct);
        return rows
            .Select(x => (Local: HotelTime.Local(x.ThoiGianCoc), Amount: x.SoTien))
            .Where(x => scope.Keep(x.Local))
            .ToList();
    }

    /// <summary>
    /// Phí hủy / cọc giữ: với mỗi booking Đã hủy / Không đến có cọc đã trả, phần giữ lại = tổng cọc − tiền hoàn
    /// (phiếu hoàn Thành công hoặc Chờ xử lý; bỏ phiếu đã hủy). Ghi nhận vào lúc booking chuyển sang Đã hủy / Không đến
    /// (theo lịch sử trạng thái; thiếu lịch sử thì lấy giờ nhận phòng dự kiến).
    /// </summary>
    private async Task<List<(DateTime Local, decimal Amount)>> LoadRetainedDepositsAsync(ReportScope scope, CancellationToken ct)
    {
        string[] closed = [ReportStatus.BookingCancelled, ReportStatus.BookingNoShow];
        // Lấy rộng: booking dự kiến nhận phòng trong khoảng ± 1 năm (hủy luôn trước giờ nhận, không đến thì ngay sau),
        // sau đó lọc chính xác theo thời điểm hủy.
        DateTime from = scope.Start.AddYears(-1), to = scope.End.AddYears(1);
        var bookings = await db.DatPhongs.AsNoTracking()
            .Where(x => closed.Contains(x.TrangThai) && x.DuKienNhan >= from && x.DuKienNhan < to)
            .Select(x => new { x.Id, x.TrangThai, x.DuKienNhan })
            .ToListAsync(ct);
        if (bookings.Count == 0) return [];
        var ids = bookings.Select(x => x.Id).ToList();

        var deposits = await db.PhieuCocs.AsNoTracking()
            .Where(x => ids.Contains(x.DatPhongId) && x.TrangThai == ReportStatus.DepositPaid)
            .Select(x => new { x.Id, x.DatPhongId, x.SoTien })
            .ToListAsync(ct);
        if (deposits.Count == 0) return [];
        var depositIds = deposits.Select(x => x.Id).ToList();
        var refunded = await db.Set<PhieuHoanTien>().AsNoTracking()
            .Where(x => x.PhieuCocId != null && depositIds.Contains(x.PhieuCocId.Value) && x.TrangThai != ReportStatus.RefundCancelled)
            .GroupBy(x => x.PhieuCocId!.Value)
            .Select(x => new { DepositId = x.Key, Amount = x.Sum(v => v.SoTien) })
            .ToDictionaryAsync(x => x.DepositId, x => x.Amount, ct);
        var closedAt = await db.Set<LichSuTrangThaiDatPhong>().AsNoTracking()
            .Where(x => ids.Contains(x.DatPhongId) && closed.Contains(x.TrangThaiMoi))
            .GroupBy(x => x.DatPhongId)
            .Select(x => new { BookingId = x.Key, At = x.Max(v => v.CreatedAt) })
            .ToDictionaryAsync(x => x.BookingId, x => x.At, ct);

        var kept = deposits
            .GroupBy(x => x.DatPhongId)
            .Select(g => (BookingId: g.Key, Amount: g.Sum(d => Math.Max(0, d.SoTien - refunded.GetValueOrDefault(d.Id)))))
            .Where(x => x.Amount > 0);
        var when = bookings.ToDictionary(x => x.Id, x => closedAt.TryGetValue(x.Id, out var at) ? at : x.DuKienNhan);
        return kept
            .Select(x => (Local: HotelTime.Local(when[x.BookingId]), x.Amount))
            .Where(x => x.Local >= HotelTime.Local(scope.Start) && x.Local < HotelTime.Local(scope.End) && scope.Keep(x.Local))
            .ToList();
    }
}
