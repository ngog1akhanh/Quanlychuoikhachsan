using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// [DT] Doanh thu – chi theo kỳ (tab "Doanh thu"). Cách tính nhóm chốt 06/12/2026 (L-02, phương án A):
    ///  - Doanh thu   = hóa đơn phòng + hóa đơn dịch vụ đã lập + phí hủy / cọc giữ
    ///                  (phần cọc KHÔNG hoàn của booking Đã hủy / Không đến, ghi vào kỳ booking bị hủy / chuyển Không đến).
    ///  - Chi         = phiếu nhập hàng đã xác nhận. Tiền hoàn cho khách KHÔNG phải chi phí (trả lại tiền của khách).
    ///  - Tiền đã thu = thanh toán hóa đơn thành công + cọc đã nhận − tiền đã hoàn cho khách.
    ///  - Thu – chi   = Doanh thu − Chi.
    /// </summary>
    public async Task<RevenueStats> RevenueAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        // [DT-B1] Kỳ thống kê
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "month", "quarter", "year");

        // [DT-B2] Đọc dữ liệu (DAL), đổi sang giờ Việt Nam, giữ ngày thuộc kỳ
        var invoices = await LoadInvoicesAsync(scope, ct);                                                   // hóa đơn
        var retained = await LoadRetainedDepositsAsync(scope, ct);                                           // phí hủy / cọc giữ
        var payments = InScope((await data.LoadRoomPaymentsAsync(scope.Start, scope.End, ct))
            .Concat(await data.LoadServicePaymentsAsync(scope.Start, scope.End, ct)), scope);                // thanh toán
        var deposits = InScope(await data.LoadDepositsReceivedAsync(scope.Start, scope.End, ct), scope);   // cọc nhận
        var refunds = InScope(await data.LoadRefundsAsync(scope.Start, scope.End, ct), scope);             // tiền hoàn
        var purchases = InScope(await data.LoadPurchasesAsync(scope.Start, scope.End, ct), scope);         // nhập hàng (chi)

        // [DT-B3] Nhóm theo kỳ (khóa kỳ: "2026-03", "2026-Q1", "2026")
        string Key(DateTime local) => ReportPeriods.Key(local, scope.GroupBy);
        var invoiceBy = invoices.ToLookup(x => Key(x.Local));
        var retainedBy = retained.ToLookup(x => Key(x.Local), x => x.Amount);
        var paidBy = payments.ToLookup(x => Key(x.Local), x => x.Amount);
        var depositBy = deposits.ToLookup(x => Key(x.Local), x => x.Amount);
        var refundBy = refunds.ToLookup(x => Key(x.Local), x => x.Amount);
        var purchaseBy = purchases.ToLookup(x => Key(x.Local), x => x.Amount);

        // [DT-B4] Tính từng kỳ
        var periods = new List<RevenuePeriodRow>();
        foreach (var p in scope.Periods)
        {
            var room = invoiceBy[p.Key].Where(x => x.IsRoom).Sum(x => x.Total);      // doanh thu phòng
            var service = invoiceBy[p.Key].Where(x => !x.IsRoom).Sum(x => x.Total);  // doanh thu dịch vụ
            var kept = retainedBy[p.Key].Sum();                                       // phí hủy / cọc giữ
            var revenue = room + service + kept;                                      // TỔNG DOANH THU
            var deposit = depositBy[p.Key].Sum();
            var refund = refundBy[p.Key].Sum();
            var collected = paidBy[p.Key].Sum() + deposit - refund;                   // TIỀN ĐÃ THU
            var expense = purchaseBy[p.Key].Sum();                                    // TỔNG CHI = nhập hàng
            var profit = revenue - expense;                                           // THU – CHI
            periods.Add(new RevenuePeriodRow(p.Key, p.Label, p.Year, room, service, revenue, collected,
                expense, refund, expense, profit, kept, deposit));
        }

        // [DT-B5] Cộng tổng cả khoảng, trả kết quả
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

    /// <summary>
    /// [DT-B2] Phí hủy / cọc giữ: mỗi booking Đã hủy / Không đến có cọc đã trả, phần giữ lại = tổng cọc − tiền hoàn
    /// (phiếu hoàn Thành công hoặc Chờ xử lý; bỏ phiếu đã hủy). Ghi vào lúc booking chuyển sang Đã hủy / Không đến
    /// (theo lịch sử trạng thái; thiếu lịch sử thì lấy giờ nhận phòng dự kiến).
    /// </summary>
    private async Task<List<(DateTime Local, decimal Amount)>> LoadRetainedDepositsAsync(ReportScope scope, CancellationToken ct)
    {
        // Lấy rộng: booking nhận phòng dự kiến trong khoảng ± 1 năm (hủy trước giờ nhận, không đến thì ngay sau),
        // sau đó lọc chính xác theo thời điểm hủy.
        var bookings = await data.LoadClosedBookingsAsync(scope.Start.AddYears(-1), scope.End.AddYears(1), ct);
        if (bookings.Count == 0) return [];
        var ids = bookings.Select(x => x.Id).ToList();
        var deposits = await data.LoadPaidDepositsAsync(ids, ct);
        if (deposits.Count == 0) return [];
        var refunded = await data.LoadRefundedByDepositAsync(deposits.Select(x => x.Id).ToList(), ct);
        var closedAt = await data.LoadClosedAtAsync(ids, ct);

        var when = bookings.ToDictionary(x => x.Id, x => closedAt.TryGetValue(x.Id, out var at) ? at : x.DuKienNhan);
        return deposits
            .GroupBy(x => x.DatPhongId)
            .Select(g => (BookingId: g.Key, Amount: g.Sum(d => Math.Max(0, d.SoTien - refunded.GetValueOrDefault(d.Id)))))
            .Where(x => x.Amount > 0)
            .Select(x => (Local: HotelTime.Local(when[x.BookingId]), x.Amount))
            .Where(x => x.Local >= HotelTime.Local(scope.Start) && x.Local < HotelTime.Local(scope.End) && scope.Keep(x.Local))
            .ToList();
    }
}
