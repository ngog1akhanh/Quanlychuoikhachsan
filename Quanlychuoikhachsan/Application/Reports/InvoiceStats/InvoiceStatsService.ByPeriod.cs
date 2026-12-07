using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// [HD] Tổng tiền hóa đơn theo tháng / quý / năm (tab "HĐ theo thời gian"),
    /// kèm tổng tiền chi (nhập hàng) và loại phòng có doanh thu cao nhất trong cùng khoảng.
    /// </summary>
    public async Task<InvoicePeriodStats> ByPeriodAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        // [HD-B1] Kỳ thống kê
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "month", "quarter", "year");

        // [HD-B2] Đọc dữ liệu (DAL): hóa đơn, phiếu nhập, tiền phòng theo loại phòng
        var invoices = await LoadInvoicesAsync(scope, ct);
        var purchases = InScope(await data.LoadPurchasesAsync(scope.Start, scope.End, ct), scope);
        var roomTypes = await data.LoadRoomChargeByTypeAsync(scope.Start, scope.End, ct);

        // [HD-B3] Nhóm hóa đơn theo kỳ
        var invoicesByPeriod = invoices.ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy));

        // [HD-B4] Tính từng kỳ: tiền phòng, tiền dịch vụ, tổng; tổng chi; loại phòng dẫn đầu
        var periods = new List<InvoicePeriodRow>();
        foreach (var p in scope.Periods)
        {
            var inPeriod = invoicesByPeriod[p.Key].ToList();
            var room = inPeriod.Where(x => x.IsRoom).Sum(x => x.Total);
            var service = inPeriod.Where(x => !x.IsRoom).Sum(x => x.Total);
            periods.Add(new InvoicePeriodRow(p.Key, p.Label, p.Year, inPeriod.Count, room, service, room + service));
        }
        // Tổng tiền chi = tiền nhập hàng (hoàn cọc / hoàn tiền là trả lại tiền của khách, không phải chi)
        var expense = purchases.Sum(x => x.Amount);
        // Loại phòng có tiền phòng cao nhất (cũng áp dụng "so sánh cùng kỳ")
        var best = roomTypes
            .Where(x => scope.Keep(HotelTime.Local(x.NgayLap)))
            .GroupBy(x => x.RoomTypeName)
            .Select(g => new { Name = g.Key, Amount = g.Sum(x => x.Amount) })
            .OrderByDescending(x => x.Amount)
            .FirstOrDefault();

        // [HD-B5] Trả kết quả
        return new InvoicePeriodStats(
            scope.GroupBy, scope.FromYear, scope.ToYear, invoices.Count,
            periods.Sum(x => x.RoomTotal), periods.Sum(x => x.ServiceTotal), periods.Sum(x => x.Total), periods,
            expense, best?.Name, best?.Amount ?? 0, scope.Months);
    }
}
