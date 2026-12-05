using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// 4. Doanh thu – chi theo kỳ (tab "Doanh thu").
    ///  - Doanh thu (Revenue)  = tổng tiền hóa đơn phòng + hóa đơn dịch vụ đã lập.
    ///  - Thực thu (Collected) = các lần thanh toán thành công (để đối chiếu).
    ///  - Chi (Expense)        = phiếu nhập hàng đã xác nhận + phiếu hoàn tiền đã chi.
    ///  - Lợi nhuận (Profit)   = Doanh thu − Chi.
    /// </summary>
    public async Task<RevenueStats> RevenueAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        // B1. Chuẩn hóa khoảng thống kê
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "month", "quarter", "year");

        // B2. Doanh thu: hóa đơn trong khoảng, nhóm theo kỳ
        var invoices = (await LoadInvoicesAsync(scope.Start, scope.End, ct))
            .Where(x => scope.Keep(x.Local))
            .ToList();
        var invoiceBy = invoices.ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy));

        // B3. Thực thu: thanh toán hóa đơn phòng + dịch vụ thành công, nhóm theo kỳ
        var collectedBy = (await LoadCollectedAsync(scope, ct))
            .ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy), x => x.Amount);

        // B4. Chi 1: phiếu nhập hàng (tiền trả nhà cung cấp)
        var purchases = await LoadPurchasesAsync(scope, ct);
        var purchaseBy = purchases.ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy), x => x.Amount);

        // B5. Chi 2: phiếu hoàn tiền thanh toán đã chi cho khách (không tính hoàn cọc – cọc chưa từng là doanh thu)
        var refunds = await LoadRefundsAsync(scope, ct);
        var refundBy = refunds.ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy), x => x.Amount);

        // B6. Tính từng kỳ
        var periods = new List<RevenuePeriodRow>();
        foreach (var p in scope.Periods)
        {
            var inPeriod = invoiceBy[p.Key].ToList();
            var room = inPeriod.Where(x => x.IsRoom).Sum(x => x.Total);
            var service = inPeriod.Where(x => !x.IsRoom).Sum(x => x.Total);
            var revenue = room + service;
            var collected = collectedBy[p.Key].Sum();
            var purchase = purchaseBy[p.Key].Sum();
            var refund = refundBy[p.Key].Sum();
            var expense = purchase + refund;
            var profit = revenue - expense;
            periods.Add(new RevenuePeriodRow(p.Key, p.Label, p.Year, room, service, revenue, collected,
                purchase, refund, expense, profit));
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
            Periods: periods);
    }

    /// <summary>
    /// Tiền thực thu (dòng tiền vào – ra trong kỳ, để đối chiếu với quỹ):
    ///   thanh toán hóa đơn phòng + thanh toán dịch vụ thành công
    ///   + tiền cọc khách đã đóng (phiếu cọc đã thanh toán, theo thời gian cọc)
    ///   − mọi phiếu hoàn tiền đã chi cho khách (kể cả hoàn cọc).
    /// 06/12/2026: trước đây không cộng tiền cọc nên "Tiền đã thu" luôn thấp hơn doanh thu đúng bằng phần cọc đã trừ vào hóa đơn.
    /// </summary>
    private async Task<List<(DateTime Local, decimal Amount)>> LoadCollectedAsync(ReportScope scope, CancellationToken ct)
    {
        DateTime start = scope.Start, end = scope.End;

        var deposits = await db.PhieuCocs.AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.DepositPaid)
            .Where(x => x.ThoiGianCoc >= start && x.ThoiGianCoc < end)
            .Select(x => new { x.ThoiGianCoc, x.SoTien })
            .ToListAsync(ct);

        var refunds = await db.Set<PhieuHoanTien>().AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PaymentSuccess)
            .Where(x => x.ThoiGianHoan >= start && x.ThoiGianHoan < end)
            .Select(x => new { x.ThoiGianHoan, x.SoTien })
            .ToListAsync(ct);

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
            .Concat(deposits.Select(x => (Local: HotelTime.Local(x.ThoiGianCoc), Amount: x.SoTien)))
            .Concat(refunds.Select(x => (Local: HotelTime.Local(x.ThoiGianHoan), Amount: -x.SoTien)))
            .Where(x => scope.Keep(x.Local))
            .ToList();
    }
}
