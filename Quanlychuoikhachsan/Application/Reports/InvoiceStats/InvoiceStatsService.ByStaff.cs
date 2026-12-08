namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// [NV] Tổng tiền hóa đơn theo nhân viên LẬP hóa đơn, theo tháng / quý / năm.
    /// Chỉ hiện nhân viên có lập hóa đơn trong kỳ. Hóa đơn không có người lập = "Không xác định (hệ thống/website)".
    /// </summary>
    public async Task<StaffStats> ByStaffAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        // [NV-B1] Kỳ thống kê (mặc định gộp theo quý)
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "quarter", "month", "year");

        // [NV-B2] Đọc dữ liệu (DAL): hóa đơn trong kỳ + mã, họ tên nhân viên
        var invoices = await LoadInvoicesAsync(scope, ct);
        var staff = await data.LoadStaffNamesAsync(ct);
        (string Code, string Name) Who(long? id)
            => id is { } v && staff.TryGetValue(v, out var s) ? (s.Code, s.Name) : ("—", "Không xác định (hệ thống/website)");

        // [NV-B3] Nhóm theo (nhân viên, kỳ) – mỗi nhóm một dòng; nhãn và thứ tự kỳ để sắp xếp
        var labels = scope.Periods.ToDictionary(x => x.Key, x => x.Label);
        var order = scope.Periods.Select((p, i) => (p.Key, i)).ToDictionary(x => x.Key, x => x.i);
        var groups = invoices
            .GroupBy(x => (x.EmployeeId, Period: ReportPeriods.Key(x.Local, scope.GroupBy)))
            .Where(g => labels.ContainsKey(g.Key.Period));

        // [NV-B4] Tính: mỗi dòng (tiền phòng, dịch vụ, tổng); cộng dồn cả khoảng cho từng nhân viên
        var rows = groups
            .Select(g =>
            {
                var (code, name) = Who(g.Key.EmployeeId);
                var room = g.Where(x => x.IsRoom).Sum(x => x.Total);
                var service = g.Where(x => !x.IsRoom).Sum(x => x.Total);
                return new StaffPeriodRow(g.Key.EmployeeId, code, name, g.Key.Period, labels[g.Key.Period],
                    g.Count(), room, service, room + service);
            })
            .OrderBy(x => order[x.Period])
            .ThenByDescending(x => x.Total)
            .ToList();
        var totals = rows
            .GroupBy(x => x.EmployeeId)
            .Select(g => new StaffTotalRow(
                g.Key, g.First().EmployeeCode, g.First().EmployeeName,
                g.Sum(x => x.InvoiceCount), g.Sum(x => x.Total),
                g.Sum(x => x.RoomTotal), g.Sum(x => x.ServiceTotal)))
            .OrderByDescending(x => x.Total)
            .ToList();

        // [NV-B5] Trả kết quả
        var periodLabels = scope.Periods.Select(x => x.Label).ToList();
        return new StaffStats(scope.GroupBy, scope.FromYear, scope.ToYear, periodLabels, totals, rows, scope.Months);
    }
}
