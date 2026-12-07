using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// [KH] Tổng tiền hóa đơn theo khách hàng (khách của booking), theo tháng / quý / năm.
    /// Cùng khuôn 5 bước với [NV] ByStaffAsync; chỉ hiện khách có hóa đơn đã lập trong kỳ.
    /// </summary>
    public async Task<CustomerStats> ByCustomerAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        // [KH-B1] Kỳ thống kê (mặc định gộp theo quý)
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "quarter", "month", "year");

        // [KH-B2] Đọc dữ liệu (DAL): hóa đơn phòng + dịch vụ kèm khách hàng, đổi sang giờ Việt Nam, chỉ giữ ngày thuộc kỳ
        var invoices = (await data.LoadInvoicesWithCustomerAsync(scope.Start, scope.End, ct))
            .Select(x => (Local: HotelTime.Local(x.NgayLap), x.TongTien, x.KhachHangId, x.IsRoom))
            .Where(x => scope.Keep(x.Local))
            .ToList();
        var names = await data.LoadCustomerNamesAsync(invoices.Select(x => x.KhachHangId).Distinct().ToList(), ct);
        (string Code, string Name) Who(long id)
            => names.TryGetValue(id, out var c) ? (c.Code, c.Name) : ("—", "Khách #" + id);

        // [KH-B3] Nhóm theo (khách hàng, kỳ)
        var labels = scope.Periods.ToDictionary(x => x.Key, x => x.Label);
        var order = scope.Periods.Select((p, i) => (p.Key, i)).ToDictionary(x => x.Key, x => x.i);
        var groups = invoices
            .GroupBy(x => (x.KhachHangId, Period: ReportPeriods.Key(x.Local, scope.GroupBy)))
            .Where(g => labels.ContainsKey(g.Key.Period));

        // [KH-B4] Tính: mỗi dòng (tiền phòng, dịch vụ, tổng); cộng dồn cả khoảng cho từng khách
        var rows = groups
            .Select(g =>
            {
                var (code, name) = Who(g.Key.KhachHangId);
                var room = g.Where(x => x.IsRoom).Sum(x => x.TongTien);
                var service = g.Where(x => !x.IsRoom).Sum(x => x.TongTien);
                return new CustomerPeriodRow(g.Key.KhachHangId, code, name, g.Key.Period, labels[g.Key.Period],
                    g.Count(), room, service, room + service);
            })
            .OrderBy(x => order[x.Period])
            .ThenByDescending(x => x.Total)
            .ToList();
        var totals = rows
            .GroupBy(x => x.CustomerId)
            .Select(g => new CustomerTotalRow(
                g.Key, g.First().CustomerCode, g.First().CustomerName,
                g.Sum(x => x.InvoiceCount), g.Sum(x => x.Total),
                g.Sum(x => x.RoomTotal), g.Sum(x => x.ServiceTotal)))
            .OrderByDescending(x => x.Total)
            .ToList();

        // [KH-B5] Trả kết quả
        var periodLabels = scope.Periods.Select(x => x.Label).ToList();
        return new CustomerStats(scope.GroupBy, scope.FromYear, scope.ToYear, periodLabels, totals, rows, scope.Months);
    }
}
