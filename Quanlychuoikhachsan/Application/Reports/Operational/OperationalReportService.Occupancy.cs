using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// [CSK] Công suất phòng theo kỳ (ngày / tháng / quý / năm) cho biểu đồ tab "Đặt phòng &amp; công suất".
    /// Mỗi kỳ: Available = số phòng × số ngày của kỳ nằm trong khoảng chọn; Occupied = số đêm đã bán;
    /// Occupancy (%) = Occupied × 100 ÷ Available; Revenue = tổng giá các đêm đã bán.
    /// </summary>
    public async Task<OccupancyPeriodReport> OccupancyPeriodsAsync(DateOnly from, DateOnly to, string groupBy, CancellationToken ct)
    {
        // [CSK-B1] Kiểm tra khoảng ngày + cách gộp kỳ
        Input.ReportRange(from, to);
        Input.OneOf(groupBy, "day", "month", "quarter", "year");

        // [CSK-B2] Đọc dữ liệu (DAL): số phòng hoạt động, các đêm đã bán
        var rooms = await data.CountActiveRoomsAsync(ct);
        var nights = await data.LoadSoldNightsAsync(from, to, ct);

        // [CSK-B3] Nhóm các đêm theo kỳ (khóa = ngày đầu kỳ)
        var nightsByPeriod = nights.ToLookup(x => DayPeriodStart(x.Night, groupBy));

        // [CSK-B4] Duyệt từng kỳ từ kỳ chứa "from" đến kỳ chứa "to", tính công suất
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
            var revenue = sold.Sum(x => x.Price);

            // Kỳ chưa trọn: bị khoảng chọn cắt ngang, hoặc kỳ chưa kết thúc
            var partial = first != p || last != periodEnd || periodEnd >= today;
            var current = p <= today && today <= periodEnd;

            list.Add(new OccupancyPeriodRow(p, DayPeriodLabel(p, groupBy), p.Year, p.Month, days,
                available, sold.Count, occupancy, revenue, partial, current));
        }

        // [CSK-B5] Trả kết quả
        return new OccupancyPeriodReport(from, to, groupBy, rooms, list);
    }

    /// <summary>[CSK] Ngày đầu kỳ chứa ngày d.</summary>
    private static DateOnly DayPeriodStart(DateOnly d, string groupBy) => groupBy switch
    {
        "day" => d,
        "month" => new DateOnly(d.Year, d.Month, 1),
        "quarter" => new DateOnly(d.Year, (d.Month - 1) / 3 * 3 + 1, 1),
        _ => new DateOnly(d.Year, 1, 1)
    };

    /// <summary>[CSK] Ngày đầu kỳ kế tiếp.</summary>
    private static DateOnly DayPeriodNext(DateOnly d, string groupBy) => groupBy switch
    {
        "day" => d.AddDays(1),
        "month" => d.AddMonths(1),
        "quarter" => d.AddMonths(3),
        _ => d.AddYears(1)
    };

    /// <summary>[CSK] Nhãn kỳ: "05/12/2026", "12/2026", "Q4/2026", "2026".</summary>
    private static string DayPeriodLabel(DateOnly d, string groupBy) => groupBy switch
    {
        "day" => d.ToString("dd/MM/yyyy"),
        "month" => $"{d.Month:00}/{d.Year}",
        "quarter" => $"Q{(d.Month - 1) / 3 + 1}/{d.Year}",
        _ => d.Year.ToString()
    };
}
