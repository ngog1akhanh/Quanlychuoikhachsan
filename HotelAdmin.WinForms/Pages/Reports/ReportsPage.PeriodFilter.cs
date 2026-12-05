using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

/// <summary>
/// Các tab thống kê theo kỳ, dùng CHUNG một bố cục (giống "HĐ theo thời gian"):
///  hàng bộ lọc "Xem · Từ năm · đến năm · Gộp theo" → 6 thẻ KPI → biểu đồ bên trái, bảng "Chi tiết theo kỳ" bên phải.
///  - "Doanh thu": doanh thu phòng / dịch vụ và TỔNG TIỀN CHI (phiếu nhập hàng đã xác nhận + phiếu hoàn tiền đã chi cho khách).
///  - "HĐ theo thời gian": tổng tiền hóa đơn theo tháng / quý / năm; chọn "Năm" với nhiều năm để so sánh các năm.
///  - "HĐ theo nhân viên": tổng tiền hóa đơn theo nhân viên lập.
///  - "Sản phẩm theo năm": doanh thu từng dịch vụ và từng loại phòng.
/// Bộ lọc kỳ (26/11): Theo năm / N tháng gần nhất / Khoảng ngày tự chọn; mặc định chỉ hiện KỲ ĐÃ KẾT THÚC
/// (tick "Gồm kỳ hiện tại" để xem cả tháng/quý/năm đang chạy – được làm mờ và gắn *); gộp theo năm có "So sánh cùng kỳ".
/// API: GET /v1/reports/invoice-stats/{revenue|periods|staff|products}
/// </summary>
public sealed partial class ReportsPage
{
    private static readonly Color[] SeriesPalette =
    [
        AppTheme.LimeDark, AppTheme.MintDark, ColorTranslator.FromHtml("#9DB8F2"), ColorTranslator.FromHtml("#F5D86B"),
        ColorTranslator.FromHtml("#F2A3A3"), AppTheme.Sage, ColorTranslator.FromHtml("#C3A6E8"), ColorTranslator.FromHtml("#D9DDD6")
    ];

    private static readonly Color ExpenseColor = ColorTranslator.FromHtml("#F2A3A3");

    /// <summary>
    /// Bộ lọc kỳ dùng chung cho MỌI tab báo cáo (cách A – 26/11):
    ///  "Xem" (theo năm / 3·6·12·24 tháng gần nhất / khoảng ngày tự chọn) → "Từ năm … đến năm …" hoặc "Từ ngày … đến ngày …".
    ///  Các tab thống kê hóa đơn có thêm "Gộp theo", "Gồm kỳ hiện tại" và "So sánh cùng kỳ" (khi gộp theo năm).
    /// </summary>
    private sealed class PeriodFilter
    {
        public const int CustomRange = -1;
        private static readonly Choice<string> MonthChoice = new("Tháng", "month");
        public required ComboBox Range { get; init; }
        public required NumericUpDown FromYear { get; init; }
        public required NumericUpDown ToYear { get; init; }
        public required DateTimePicker FromDate { get; init; }
        public required DateTimePicker ToDate { get; init; }
        public required Control[] YearControls { get; init; }
        public required Control[] DateControls { get; init; }
        public ComboBox? GroupBy { get; init; }
        public CheckBox? IncludeCurrentBox { get; init; }
        public CheckBox? SameSpanBox { get; init; }

        public int Months => ((Choice<int>)Range.SelectedItem!).Value;
        public bool Custom => Months == CustomRange;
        public int From => (int)FromYear.Value;
        public int To => (int)ToYear.Value;
        public bool IncludeCurrent => IncludeCurrentBox?.Checked ?? true;
        public bool SameSpan => SameSpanBox is { Visible: true, Checked: true } && Months == 0 && Group.Value == "year";

        /// <summary>Kiểu gộp thực tế: xem N tháng gần nhất thì luôn gộp theo tháng.</summary>
        public Choice<string> Group => Months > 0 || GroupBy is null ? MonthChoice : (Choice<string>)GroupBy.SelectedItem!;

        /// <summary>Tham số cho /v1/reports/invoice-stats/*.</summary>
        public (string, object?)[] Query(params (string, object?)[] extra)
            => [("fromYear", Custom ? FromDate.Value.Year : From), ("toYear", Custom ? ToDate.Value.Year : To), ("groupBy", Group.Value), ("months", Math.Max(0, Months)),
                ("fromDate", Custom ? DateOnly.FromDateTime(FromDate.Value) : null), ("toDate", Custom ? DateOnly.FromDateTime(ToDate.Value) : null),
                ("includeCurrent", IncludeCurrent), ("sameSpan", SameSpan), .. extra];

        /// <summary>Khoảng ngày cho các báo cáo theo ngày (đặt phòng, dịch vụ, khách hàng, kho). Không vượt quá hôm nay.</summary>
        public (DateOnly From, DateOnly To) Dates
        {
            get
            {
                var today = DateOnly.FromDateTime(DateTime.Today);
                if (Custom) return (DateOnly.FromDateTime(FromDate.Value), DateOnly.FromDateTime(ToDate.Value));
                if (Months > 0) return (today.AddMonths(-Months).AddDays(1), today);
                var end = new DateOnly(To, 12, 31);
                return (new DateOnly(From, 1, 1), end > today && From <= today.Year ? today : end);
            }
        }

        /// <summary>Mô tả phạm vi cho ghi chú thẻ KPI / tiêu đề CSV.</summary>
        public string Scope(IReadOnlyList<string> labels)
            => Custom ? $"{FromDate.Value:dd/MM/yyyy} – {ToDate.Value:dd/MM/yyyy}"
                : Months > 0 ? $"{Months} tháng gần nhất ({labels.FirstOrDefault()} – {labels.LastOrDefault()})"
                : YearScope(labels) + (SameSpan ? $" (cùng kỳ 1/1 – {DateTime.Today.AddDays(-1):dd/MM})" : "");

        /// <summary>
        /// Phạm vi năm theo CÁC KỲ THỰC SỰ trả về (06/12/2026): khi bỏ tick "gồm kỳ hiện tại", năm/tháng hiện tại bị loại
        /// nên ghi chú phải theo nhãn kỳ, không theo ô "Từ năm – Đến năm" (trước đây ghi "2024 – 2026" dù chỉ có 2024–2025).
        /// </summary>
        private string YearScope(IReadOnlyList<string> labels)
        {
            static int? YearOf(string? label) => label is { Length: >= 4 } && int.TryParse(label[^4..], out var y) ? y : null;
            if (labels.Count == 0) return From == To ? $"năm {From} (không có kỳ nào đã kết thúc)" : $"{From} – {To} (không có kỳ nào đã kết thúc)";
            var first = YearOf(labels[0]) ?? From;
            var last = YearOf(labels[^1]) ?? To;
            var years = first == last ? $"năm {first}" : $"{first} – {last}";
            return Group.Value == "year" || labels.Count == 1 ? years : $"{years} ({labels[0]} – {labels[^1]})";
        }

        /// <summary>Mô tả khoảng ngày (tab theo ngày).</summary>
        public string DateScope { get { var (f, t) = Dates; return $"{f:dd/MM/yyyy} – {t:dd/MM/yyyy}"; } }

        /// <summary>Ẩn/hiện ô năm – ô ngày – tuỳ chọn theo lựa chọn "Xem".</summary>
        public void Sync()
        {
            foreach (var c in YearControls) c.Visible = Months == 0;
            foreach (var c in DateControls) c.Visible = Custom;
            if (GroupBy is not null) GroupBy.Enabled = Months <= 0;
            if (SameSpanBox is not null) SameSpanBox.Visible = Months == 0 && Group.Value == "year";
            if (IncludeCurrentBox is not null) IncludeCurrentBox.Enabled = !Custom && !SameSpan;
        }
    }

    /// <summary>
    /// Thêm bộ lọc kỳ vào tab; đổi lựa chọn là tải lại. groups: các lựa chọn "Gộp theo" (mục đầu là mặc định);
    /// không truyền groups = tab theo ngày (không có "Gộp theo" / "Gồm kỳ hiện tại").
    /// </summary>
    private PeriodFilter AddPeriodFilter(ReportView r, int yearsBack, params Choice<string>[] groups)
    {
        var range = Inputs.Combo([
            new Choice<int>("Theo năm đã chọn", 0), new Choice<int>("3 tháng gần nhất", 3), new Choice<int>("6 tháng gần nhất", 6),
            new Choice<int>("12 tháng gần nhất", 12), new Choice<int>("24 tháng gần nhất", 24), new Choice<int>("Khoảng ngày tự chọn", PeriodFilter.CustomRange)]);
        range.Width = 180;
        r.AddFilter(Inputs.Caption("Xem", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(range);

        var now = DateTime.Today.Year;
        var fromYear = Inputs.Number(now - yearsBack, 2000, 2100);
        var toYear = Inputs.Number(now, 2000, 2100);
        fromYear.ThousandsSeparator = toYear.ThousandsSeparator = false;
        fromYear.Width = toYear.Width = 80;
        var fromYearCaption = Inputs.Caption("Từ năm", AppTheme.SmallBold, AppTheme.TextSoft);
        var toYearCaption = Inputs.Caption("đến năm", AppTheme.SmallBold, AppTheme.TextSoft);
        foreach (var c in new Control[] { fromYearCaption, fromYear, toYearCaption, toYear }) r.AddFilter(c);

        var fromDate = Inputs.Date(new DateTime(DateTime.Today.Year, 1, 1));
        var toDate = Inputs.Date(DateTime.Today);
        fromDate.Width = toDate.Width = 150;
        var fromDateCaption = Inputs.Caption("Từ ngày", AppTheme.SmallBold, AppTheme.TextSoft);
        var toDateCaption = Inputs.Caption("đến ngày", AppTheme.SmallBold, AppTheme.TextSoft);
        foreach (var c in new Control[] { fromDateCaption, fromDate, toDateCaption, toDate }) r.AddFilter(c);

        ComboBox? groupBy = null; CheckBox? current = null, sameSpan = null;
        if (groups.Length > 0)
        {
            groupBy = Inputs.Combo(groups);
            groupBy.Width = 190;
            r.AddFilter(Inputs.Caption("Gộp theo", AppTheme.SmallBold, AppTheme.TextSoft));
            r.AddFilter(groupBy);
            current = new CheckBox { Text = "Gồm kỳ hiện tại", AutoSize = true, Font = AppTheme.Small, ForeColor = AppTheme.TextSoft, Checked = false };
            sameSpan = new CheckBox { Text = "So sánh cùng kỳ", AutoSize = true, Font = AppTheme.Small, ForeColor = AppTheme.TextSoft, Checked = false };
            r.AddFilter(current);
            r.AddFilter(sameSpan);
        }

        var filter = new PeriodFilter
        {
            Range = range, FromYear = fromYear, ToYear = toYear, FromDate = fromDate, ToDate = toDate, GroupBy = groupBy,
            IncludeCurrentBox = current, SameSpanBox = sameSpan,
            YearControls = [fromYearCaption, fromYear, toYearCaption, toYear], DateControls = [fromDateCaption, fromDate, toDateCaption, toDate]
        };
        filter.Sync();

        async Task Changed() { filter.Sync(); await r.ReloadAsync(); }
        range.SelectionChangeCommitted += async (_, _) => await Changed();
        async Task YearsChanged()
        {
            // Chọn từ 2 năm trở lên mà đang gộp theo tháng → chuyển sang gộp theo năm (so sánh các năm).
            if (groupBy is not null && filter.To > filter.From && filter.Group.Value == "month")
            {
                var year = groupBy.Items.OfType<Choice<string>>().FirstOrDefault(x => x.Value == "year");
                if (year is not null) groupBy.SelectedItem = year;
            }
            await Changed();
        }
        // Gõ tay "2024" vào ô năm phát sinh 4 lần ValueChanged → trước đây gọi API 4 lần (năm 2, 20, 202, 2024).
        // Chờ người dùng ngừng gõ 450 ms rồi mới tải lại.
        var yearDebounce = new System.Windows.Forms.Timer { Interval = 450 };
        yearDebounce.Tick += async (_, _) => { yearDebounce.Stop(); await YearsChanged(); };
        r.Disposed += (_, _) => yearDebounce.Dispose();
        void YearTyped() { yearDebounce.Stop(); yearDebounce.Start(); }
        fromYear.ValueChanged += (_, _) => YearTyped();
        toYear.ValueChanged += (_, _) => YearTyped();
        if (groupBy is not null) groupBy.SelectionChangeCommitted += async (_, _) => await Changed();
        if (current is not null) current.CheckedChanged += async (_, _) => await Changed();
        if (sameSpan is not null) sameSpan.CheckedChanged += async (_, _) => await Changed();
        AddActions(r);
        return filter;
    }

    /// <summary>Nút "Xem" và "Xuất Excel" (file .xlsx có định dạng, hoặc CSV) ở cuối hàng bộ lọc (thay cho ô ngày trên thanh công cụ trước đây).</summary>
    private void AddActions(ReportView r)
    {
        var view = new FlatButton { Text = "Xem", Size = new Size(70, 34), Tag = ReportView.ActionTag };
        view.Click += async (_, _) => await r.ReloadAsync();
        var export = new FlatButton { Text = "Xuất Excel", Size = new Size(110, 34), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border, Tag = ReportView.ActionTag };
        export.Click += (_, _) => ExportCsv();
        r.AddFilter(view);
        r.AddFilter(export);
    }

    private bool Valid(PeriodFilter f)
    {
        if (f.Custom)
        {
            if (f.ToDate.Value.Date < f.FromDate.Value.Date) { Ui.Error(FindForm(), "Ngày kết thúc phải sau ngày bắt đầu."); return false; }
            if ((f.ToDate.Value.Date - f.FromDate.Value.Date).TotalDays > 3660) { Ui.Error(FindForm(), "Chỉ thống kê tối đa 10 năm."); return false; }
            return true;
        }
        if (f.Months > 0) return true;
        if (f.To < f.From) { Ui.Error(FindForm(), "Năm kết thúc phải lớn hơn hoặc bằng năm bắt đầu."); return false; }
        if (f.To - f.From + 1 > 10) { Ui.Error(FindForm(), "Chỉ thống kê tối đa 10 năm."); return false; }
        return true;
    }

    private Task<JsonElement> Stats(string name, params (string, object?)[] query)
        => Api.GetJsonAsync(ApiClient.Url($"v1/reports/invoice-stats/{name}", query));

    private static BarChart MoneyChart() => new() { Dock = DockStyle.Fill, Format = v => AppTheme.Money((decimal)v) };
}
