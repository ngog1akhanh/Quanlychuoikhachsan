using Microsoft.EntityFrameworkCore;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// 2. Tổng tiền hóa đơn theo nhân viên LẬP hóa đơn, theo tháng / quý / năm.
    /// Chỉ hiện nhân viên có lập hóa đơn trong kỳ. Hóa đơn không có người lập = "Không xác định (hệ thống/website)".
    /// </summary>
    public async Task<StaffStats> ByStaffAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        // B1. Chuẩn hóa khoảng thống kê (mặc định gộp theo quý)
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "quarter", "month", "year");

        // B2. Lấy hóa đơn trong khoảng
        var invoices = (await LoadInvoicesAsync(scope.Start, scope.End, ct))
            .Where(x => scope.Keep(x.Local))
            .ToList();

        // B3. Danh sách nhân viên để tra mã + họ tên
        var staff = await db.NhanViens.AsNoTracking()
            .Select(x => new { x.Id, x.MaNhanVien, x.HoTen })
            .ToDictionaryAsync(x => x.Id, ct);

        (string Code, string Name) Who(long? id)
        {
            if (id is { } v && staff.TryGetValue(v, out var s)) return (s.MaNhanVien, s.HoTen);
            return ("—", "Không xác định (hệ thống/website)");
        }

        // B4. Nhãn và thứ tự của từng kỳ
        var labels = scope.Periods.ToDictionary(x => x.Key, x => x.Label);
        var order = scope.Periods.Select((p, i) => (p.Key, i)).ToDictionary(x => x.Key, x => x.i);

        // B5. Nhóm theo (nhân viên, kỳ) -> mỗi nhóm một dòng
        var rows = invoices
            .GroupBy(x => (x.EmployeeId, Period: ReportPeriods.Key(x.Local, scope.GroupBy)))
            .Where(g => labels.ContainsKey(g.Key.Period))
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

        // B6. Cộng dồn cả khoảng cho từng nhân viên
        var totals = rows
            .GroupBy(x => x.EmployeeId)
            .Select(g => new StaffTotalRow(
                g.Key, g.First().EmployeeCode, g.First().EmployeeName,
                g.Sum(x => x.InvoiceCount), g.Sum(x => x.Total),
                g.Sum(x => x.RoomTotal), g.Sum(x => x.ServiceTotal)))
            .OrderByDescending(x => x.Total)
            .ToList();

        // B7. Trả kết quả
        var periodLabels = scope.Periods.Select(x => x.Label).ToList();
        return new StaffStats(scope.GroupBy, scope.FromYear, scope.ToYear, periodLabels, totals, rows, scope.Months);
    }
}
