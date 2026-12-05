using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// Công suất phòng theo kỳ (ngày / tháng / quý / năm) cho biểu đồ tab "Đặt phòng &amp; công suất".
    /// Mỗi kỳ: Available = số phòng × số ngày của kỳ nằm trong khoảng chọn; Occupied = số đêm đã bán;
    /// Occupancy (%) = Occupied × 100 ÷ Available; Revenue = tổng giá các đêm đã bán.
    /// </summary>
    public async Task<OccupancyPeriodReport> OccupancyPeriodsAsync(DateOnly from, DateOnly to, string groupBy, CancellationToken ct)
    {
        Input.ReportRange(from, to);
        Input.OneOf(groupBy, "day", "month", "quarter", "year");

        // B1. Số phòng đang hoạt động
        var rooms = await db.Phongs.CountAsync(x => x.TrangThai != ReportStatus.RoomOutOfService, ct);

        // B2. Các đêm đã bán trong khoảng (khách đang ở hoặc đã trả)
        var nights = await (
            from night in db.GiaDemDatPhongs
            join detail in db.ChiTietDatPhongs on night.ChiTietDatPhongId equals detail.Id
            where night.NgayLuuTru >= @from && night.NgayLuuTru <= @to
                && (detail.TrangThai == ReportStatus.StayInHouse || detail.TrangThai == ReportStatus.StayCheckedOut)
            select new { night.NgayLuuTru, night.GiaSauDieuChinh })
            .ToListAsync(ct);
        var nightsByPeriod = nights.ToLookup(x => DayPeriodStart(x.NgayLuuTru, groupBy));

        // B3. Duyệt từng kỳ từ kỳ chứa "from" đến kỳ chứa "to"
        var today = HotelTime.Today;
        var list = new List<OccupancyPeriodRow>();
        for (var p = DayPeriodStart(from, groupBy); p <= to; p = DayPeriodNext(p, groupBy))
        {
            // Phần của kỳ nằm trong khoảng chọn: [first, last]
            var periodEnd = DayPeriodNext(p, groupBy).AddDays(-1);
            var first = p < from ? from : p;
            var last = periodEnd > to ? to : periodEnd;
            var days = last.DayNumber - first.DayNumber + 1;

            var available = rooms * days;
            var sold = nightsByPeriod[p].ToList();
            var occupancy = available == 0 ? 0 : decimal.Round(sold.Count * 100m / available, 2);
            var revenue = sold.Sum(x => x.GiaSauDieuChinh);

            // Kỳ chưa trọn: bị khoảng chọn cắt ngang, hoặc kỳ chưa kết thúc
            var partial = first != p || last != periodEnd || periodEnd >= today;
            var current = p <= today && today <= periodEnd;

            list.Add(new OccupancyPeriodRow(p, DayPeriodLabel(p, groupBy), p.Year, p.Month, days,
                available, sold.Count, occupancy, revenue, partial, current));
        }

        return new OccupancyPeriodReport(from, to, groupBy, rooms, list);
    }

    /// <summary>Ngày đầu kỳ chứa ngày d.</summary>
    private static DateOnly DayPeriodStart(DateOnly d, string groupBy) => groupBy switch
    {
        "day" => d,
        "month" => new DateOnly(d.Year, d.Month, 1),
        "quarter" => new DateOnly(d.Year, (d.Month - 1) / 3 * 3 + 1, 1),
        _ => new DateOnly(d.Year, 1, 1)
    };

    /// <summary>Ngày đầu kỳ kế tiếp.</summary>
    private static DateOnly DayPeriodNext(DateOnly d, string groupBy) => groupBy switch
    {
        "day" => d.AddDays(1),
        "month" => d.AddMonths(1),
        "quarter" => d.AddMonths(3),
        _ => d.AddYears(1)
    };

    /// <summary>Nhãn kỳ: "05/12/2026", "12/2026", "Q4/2026", "2026".</summary>
    private static string DayPeriodLabel(DateOnly d, string groupBy) => groupBy switch
    {
        "day" => d.ToString("dd/MM/yyyy"),
        "month" => $"{d.Month:00}/{d.Year}",
        "quarter" => $"Q{(d.Month - 1) / 3 + 1}/{d.Year}",
        _ => d.Year.ToString()
    };
}
