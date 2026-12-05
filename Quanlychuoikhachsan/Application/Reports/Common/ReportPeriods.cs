using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>
/// Khoảng thống kê đã chuẩn hóa – dùng chung cho mọi báo cáo theo kỳ (tháng / quý / năm).
/// </summary>
/// <param name="GroupBy">Cách gộp kỳ: "month", "quarter" hoặc "year".</param>
/// <param name="FromYear">Năm bắt đầu.</param>
/// <param name="ToYear">Năm kết thúc.</param>
/// <param name="Months">Số tháng gần nhất (0 = xem theo năm hoặc theo khoảng ngày).</param>
/// <param name="Start">Thời điểm bắt đầu (UTC, tính cả).</param>
/// <param name="End">Thời điểm kết thúc (UTC, không tính).</param>
/// <param name="Periods">Danh sách mọi kỳ trong khoảng, kể cả kỳ không có dữ liệu (để biểu đồ liền mạch).</param>
public sealed record ReportScope(
    string GroupBy, int FromYear, int ToYear, int Months,
    DateTime Start, DateTime End,
    IReadOnlyList<(string Key, string Label, int Year)> Periods)
{
    /// <summary>So sánh cùng kỳ: chỉ giữ ngày có ngày/tháng trước hôm nay. null = giữ tất cả.</summary>
    public (int Month, int Day)? SpanLimit { get; init; }

    /// <summary>true nếu thời điểm (giờ Việt Nam) được tính vào thống kê.</summary>
    public bool Keep(DateTime local)
    {
        if (SpanLimit is not { } limit) return true;
        if (local.Month < limit.Month) return true;
        return local.Month == limit.Month && local.Day < limit.Day;
    }
}

/// <summary>
/// Tùy chọn kỳ thống kê:
///  - FromDate/ToDate: khoảng ngày tự chọn (bỏ qua fromYear/toYear/months), tối đa 10 năm.
///  - IncludeCurrent = false: bỏ kỳ đang chạy (tháng/quý/năm hiện tại chưa kết thúc) để không bị "cột thấp" cuối biểu đồ.
///  - SameSpan (chỉ khi gộp theo năm): so sánh cùng kỳ – mỗi năm chỉ tính từ 1/1 đến cùng ngày/tháng của hôm qua.
/// </summary>
public sealed record PeriodOptions(DateOnly? FromDate = null, DateOnly? ToDate = null, bool IncludeCurrent = true, bool SameSpan = false);

/// <summary>
/// Các hàm chia thời gian thành kỳ tháng / quý / năm cho báo cáo thống kê.
/// Quy ước khóa kỳ: tháng "2026-03", quý "2026-Q1", năm "2026". Nhãn hiển thị: "03/2026", "Q1/2026", "2026".
/// </summary>
public static class ReportPeriods
{
    /// <summary>Thống kê tối đa 10 năm.</summary>
    public const int MaxYears = 10;

    /// <summary>
    /// Chuẩn hóa yêu cầu thống kê thành <see cref="ReportScope"/>. Có 3 cách chọn kỳ:
    ///  1) Khoảng ngày tự chọn (options.FromDate + options.ToDate).
    ///  2) N tháng gần nhất (months &gt; 0) – luôn gộp theo tháng.
    ///  3) Từ năm … đến năm … (months = 0) – gộp theo groupBy.
    /// </summary>
    /// <param name="allowed">Các cách gộp được phép; phần tử đầu là mặc định.</param>
    public static ReportScope Resolve(int fromYear, int toYear, string groupBy, int months, PeriodOptions? options, params string[] allowed)
    {
        groupBy = NormalizeGroupBy(groupBy, allowed);
        options ??= new PeriodOptions();
        var today = HotelTime.Local(DateTime.UtcNow).Date;

        // Cách 1: khoảng ngày tự chọn – giữ nguyên khoảng người dùng chọn (không cắt kỳ hiện tại).
        if (options.FromDate is { } fromDate && options.ToDate is { } toDate)
        {
            if (toDate < fromDate) throw new InvalidArgumentException("Ngày kết thúc phải sau ngày bắt đầu.");
            if (toDate.DayNumber - fromDate.DayNumber > MaxYears * 366) throw new InvalidArgumentException($"Chỉ thống kê tối đa {MaxYears} năm.");

            var startLocal = fromDate.ToDateTime(TimeOnly.MinValue);
            var endLocal = toDate.AddDays(1).ToDateTime(TimeOnly.MinValue);
            var list = new List<(string Key, string Label, int Year)>();
            for (var p = PeriodStart(startLocal, groupBy); p < endLocal; p = NextPeriod(p, groupBy))
                list.Add(Describe(p, groupBy));
            return new ReportScope(groupBy, fromDate.Year, toDate.Year, 0, HotelTime.ToUtc(startLocal), HotelTime.ToUtc(endLocal), list);
        }

        if (months < 0 || months > 120) throw new InvalidArgumentException("Số tháng phải từ 1 đến 120.");

        // Cách 2: N tháng gần nhất. Bỏ kỳ hiện tại thì lùi 1 tháng (= N tháng đã kết thúc).
        if (months > 0)
        {
            var last = new DateTime(today.Year, today.Month, 1);
            if (!options.IncludeCurrent) last = last.AddMonths(-1);
            var first = last.AddMonths(1 - months);
            var periods = Enumerable.Range(0, months)
                .Select(i => first.AddMonths(i))
                .Select(m => Describe(m, "month"))
                .ToList();
            return new ReportScope("month", first.Year, last.Year, months, HotelTime.ToUtc(first), HotelTime.ToUtc(last.AddMonths(1)), periods);
        }

        // Cách 3: từ năm … đến năm …
        var (start, end) = YearRange(fromYear, toYear);
        var all = AllPeriods(fromYear, toYear, groupBy).ToList();

        // So sánh cùng kỳ: mọi năm cắt ở cùng ngày/tháng (hôm qua) nên năm hiện tại vẫn được giữ.
        if (options.SameSpan && groupBy == "year")
            return new ReportScope(groupBy, fromYear, toYear, 0, start, end, all) { SpanLimit = (today.Month, today.Day) };

        // Bỏ kỳ đang chạy: cắt danh sách kỳ và thời điểm kết thúc tại đầu kỳ hiện tại.
        if (!options.IncludeCurrent)
        {
            var currentIndex = all.FindIndex(x => x.Key == Key(today, groupBy));
            // 06/12/2026: trước đây chỉ xử lý currentIndex > 0, nên khi kỳ hiện tại là kỳ ĐẦU TIÊN (vd chọn 2026–2026 gộp theo năm,
            // hoặc tháng 1) thì tùy chọn bị bỏ qua và kỳ đang chạy vẫn được tính. Giờ index 0 → không còn kỳ nào.
            if (currentIndex >= 0)
            {
                all = all.Take(currentIndex).ToList();
                end = HotelTime.ToUtc(PeriodStart(today, groupBy));
                if (end < start) end = start;
            }
        }
        return new ReportScope(groupBy, fromYear, toYear, 0, start, end, all);
    }

    /// <summary>Ngày đầu kỳ chứa ngày d.</summary>
    public static DateTime PeriodStart(DateTime d, string groupBy) => groupBy switch
    {
        "month" => new DateTime(d.Year, d.Month, 1),
        "quarter" => new DateTime(d.Year, (d.Month - 1) / 3 * 3 + 1, 1),
        _ => new DateTime(d.Year, 1, 1)
    };

    /// <summary>Ngày đầu kỳ kế tiếp.</summary>
    public static DateTime NextPeriod(DateTime periodStart, string groupBy) => groupBy switch
    {
        "month" => periodStart.AddMonths(1),
        "quarter" => periodStart.AddMonths(3),
        _ => periodStart.AddYears(1)
    };

    /// <summary>Khóa, nhãn và năm của kỳ bắt đầu tại periodStart.</summary>
    public static (string Key, string Label, int Year) Describe(DateTime periodStart, string groupBy)
    {
        var p = periodStart;
        var quarter = (p.Month - 1) / 3 + 1;
        return groupBy switch
        {
            "month" => ($"{p.Year}-{p.Month:00}", $"{p.Month:00}/{p.Year}", p.Year),
            "quarter" => ($"{p.Year}-Q{quarter}", $"Q{quarter}/{p.Year}", p.Year),
            _ => (p.Year.ToString(), p.Year.ToString(), p.Year)
        };
    }

    /// <summary>Khóa kỳ chứa thời điểm local (giờ Việt Nam), ví dụ "2026-03".</summary>
    public static string Key(DateTime local, string groupBy) => groupBy switch
    {
        "month" => $"{local.Year}-{local.Month:00}",
        "quarter" => $"{local.Year}-Q{(local.Month - 1) / 3 + 1}",
        _ => local.Year.ToString()
    };

    /// <summary>Khoảng UTC tương ứng 00:00 ngày 1/1/fromYear đến 00:00 ngày 1/1/(toYear+1) giờ Việt Nam.</summary>
    public static (DateTime Start, DateTime End) YearRange(int fromYear, int toYear)
    {
        if (fromYear < 2000 || toYear > 2100) throw new InvalidArgumentException("Năm thống kê phải trong khoảng 2000–2100.");
        if (toYear < fromYear) throw new InvalidArgumentException("Năm kết thúc phải lớn hơn hoặc bằng năm bắt đầu.");
        if (toYear - fromYear + 1 > MaxYears) throw new InvalidArgumentException($"Chỉ thống kê tối đa {MaxYears} năm.");
        return (HotelTime.ToUtc(new DateTime(fromYear, 1, 1)), HotelTime.ToUtc(new DateTime(toYear + 1, 1, 1)));
    }

    /// <summary>Kiểm tra groupBy hợp lệ; để trống thì lấy phần tử đầu của allowed.</summary>
    public static string NormalizeGroupBy(string? value, params string[] allowed)
    {
        var v = (value ?? allowed[0]).Trim().ToLowerInvariant();
        if (allowed.Contains(v)) return v;
        throw new InvalidArgumentException($"group_by phải là một trong: {string.Join(", ", allowed)}.");
    }

    /// <summary>Mọi kỳ trong khoảng năm (kể cả kỳ không có hóa đơn) để biểu đồ liền mạch.</summary>
    public static IEnumerable<(string Key, string Label, int Year)> AllPeriods(int fromYear, int toYear, string groupBy)
    {
        for (var y = fromYear; y <= toYear; y++)
        {
            if (groupBy == "month")
            {
                for (var m = 1; m <= 12; m++) yield return ($"{y}-{m:00}", $"{m:00}/{y}", y);
            }
            else if (groupBy == "quarter")
            {
                for (var q = 1; q <= 4; q++) yield return ($"{y}-Q{q}", $"Q{q}/{y}", y);
            }
            else
            {
                yield return (y.ToString(), y.ToString(), y);
            }
        }
    }
}
