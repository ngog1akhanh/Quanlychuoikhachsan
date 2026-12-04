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
                : (From == To ? $"năm {From}" : $"{From} – {To}") + (SameSpan ? $" (cùng kỳ 1/1 – {DateTime.Today.AddDays(-1):dd/MM})" : "");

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
        fromYear.ValueChanged += async (_, _) => await YearsChanged();
        toYear.ValueChanged += async (_, _) => await YearsChanged();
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

    // =====================================================================
    // 0. Doanh thu – chi theo kỳ
    // Thu = hóa đơn phòng + hóa đơn dịch vụ đã lập; Chi = phiếu nhập hàng đã xác nhận + phiếu hoàn tiền đã chi cho khách.
    private ReportView Revenue()
    {
        var r = new ReportView(2);
        var f = AddPeriodFilter(r, 0,
            new Choice<string>("Tháng", "month"),
            new Choice<string>("Quý", "quarter"),
            new Choice<string>("Năm (so sánh các năm)", "year"));
        var total = r.Kpi("Tổng doanh thu", Glyph.Money, true);
        var rooms = r.Kpi("Doanh thu phòng", Glyph.Bed);
        var services = r.Kpi("Doanh thu dịch vụ", Glyph.Shop);
        var expense = r.Kpi("Tổng tiền chi", Glyph.ArrowOut);
        var profit = r.Kpi("Chênh lệch thu – chi", Glyph.Calculator);
        var collected = r.Kpi("Tiền đã thu", Glyph.Card);
        var chart = MoneyChart();
        r.Card("Doanh thu và tiền chi theo kỳ (hóa đơn đã lập; chi = nhập hàng + hoàn tiền)", chart, 0, 0);
        var grid = r.Grid("Chi tiết theo kỳ", 1, 0, ("Kỳ", 70, false), ("DT phòng", 95, true), ("DT dịch vụ", 90, true),
            ("Chi nhập hàng", 95, true), ("Chi hoàn tiền", 90, true), ("Tổng chi", 95, true), ("Thu – chi", 100, true));
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            var data = await Stats("revenue", f.Query());
            if (IsDisposed) return;
            chart.FadeCurrent = !f.SameSpan;
            var periods = J.Items(data, "periods");
            var labels = periods.Select(e => J.Str(e, "label")).ToList();
            var scope = f.Scope(labels);

            total.Value = AppTheme.Money(J.Dec(data, "revenue"));
            total.Note = scope;
            rooms.Value = AppTheme.Money(J.Dec(data, "room_revenue"));
            services.Value = AppTheme.Money(J.Dec(data, "service_revenue"));
            expense.Value = AppTheme.Money(J.Dec(data, "expense"));
            expense.Note = $"nhập hàng {AppTheme.Money(J.Dec(data, "purchase_expense"))} · hoàn tiền {AppTheme.Money(J.Dec(data, "refund_expense"))}";
            profit.Value = AppTheme.Money(J.Dec(data, "profit"));
            profit.Note = J.Dec(data, "revenue") == 0 ? "" : $"{J.Dec(data, "profit") * 100 / J.Dec(data, "revenue"):0.#}% doanh thu";
            collected.Value = AppTheme.Money(J.Dec(data, "collected"));
            collected.Note = "thanh toán thành công trong kỳ";

            chart.SetData(labels.ToArray(),
                new BarSeries("Phòng", AppTheme.LimeDark, periods.Select(e => (double)J.Dec(e, "room_revenue")).ToArray()),
                new BarSeries("Dịch vụ", AppTheme.MintDark, periods.Select(e => (double)J.Dec(e, "service_revenue")).ToArray()),
                new BarSeries("Tiền chi", ExpenseColor, periods.Select(e => (double)J.Dec(e, "expense")).ToArray()));
            ReportView.Fill(grid, periods.Select(e => new object?[]
            {
                J.Str(e, "label"), J.Money(J.Dec(e, "room_revenue")), J.Money(J.Dec(e, "service_revenue")),
                J.Money(J.Dec(e, "purchase_expense")), J.Money(J.Dec(e, "refund_expense")), J.Money(J.Dec(e, "expense")), J.Money(J.Dec(e, "profit"))
            }).Append(new object?[]
            {
                "Tổng cộng", J.Money(J.Dec(data, "room_revenue")), J.Money(J.Dec(data, "service_revenue")),
                J.Money(J.Dec(data, "purchase_expense")), J.Money(J.Dec(data, "refund_expense")), J.Money(J.Dec(data, "expense")), J.Money(J.Dec(data, "profit"))
            }));
            r.ExportTitle = $"Doanh thu và tiền chi theo {choice.Text.ToLowerInvariant()}, {scope}";
        };
        return r;
    }

    // =====================================================================
    // 1. Tổng tiền hóa đơn theo tháng / quý / năm / các năm
    // 17/11: biểu đồ bên trái – bảng bên phải; thêm "Tổng tiền chi" (phiếu nhập đã xác nhận), "Loại phòng doanh thu cao nhất"
    // và chọn xem N tháng gần nhất (trước đây cố định 12 tháng của năm đã chọn).
    private ReportView InvoicesByPeriod()
    {
        var r = new ReportView(2);
        var f = AddPeriodFilter(r, 0,
            new Choice<string>("Tháng", "month"),
            new Choice<string>("Quý", "quarter"),
            new Choice<string>("Năm (so sánh các năm)", "year"));
        var total = r.Kpi("Tổng tiền hóa đơn", Glyph.Money, true);
        var rooms = r.Kpi("Hóa đơn phòng", Glyph.Bed);
        var services = r.Kpi("Hóa đơn dịch vụ", Glyph.Shop);
        var expense = r.Kpi("Tổng tiền chi", Glyph.ArrowOut);
        var topType = r.Kpi("Loại phòng doanh thu cao nhất", Glyph.Rooms);
        var count = r.Kpi("Số hóa đơn", Glyph.Card);
        var chart = MoneyChart();
        r.Card("Tổng tiền hóa đơn theo kỳ (đã lập, không tính nháp/đã hủy)", chart, 0, 0);
        var grid = r.Grid("Chi tiết theo kỳ", 1, 0, ("Kỳ", 70, false), ("Số HĐ", 50, true), ("HĐ phòng", 100, true), ("HĐ dịch vụ", 100, true), ("Tổng tiền", 110, true));
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            var data = await Stats("periods", f.Query());
            if (IsDisposed) return;
            chart.FadeCurrent = !f.SameSpan;
            var periods = J.Items(data, "periods");
            var labels = periods.Select(e => J.Str(e, "label")).ToList();
            var scope = f.Scope(labels);
            total.Value = AppTheme.Money(J.Dec(data, "total"));
            total.Note = scope;
            rooms.Value = AppTheme.Money(J.Dec(data, "room_total"));
            services.Value = AppTheme.Money(J.Dec(data, "service_total"));
            expense.Value = AppTheme.Money(J.Dec(data, "expense_total"));
            expense.Note = "nhập hàng + hoàn tiền cho khách (khớp tab Doanh thu)";
            topType.Value = J.StrOrNull(data, "top_room_type") ?? "—";
            topType.Note = J.StrOrNull(data, "top_room_type") is null ? "" : AppTheme.Money(J.Dec(data, "top_room_type_revenue"));
            count.Value = J.Int(data, "invoice_count").ToString("#,0");
            count.Note = "gộp theo " + choice.Text.ToLowerInvariant();
            chart.SetData(labels.ToArray(),
                new BarSeries("Phòng", AppTheme.LimeDark, periods.Select(e => (double)J.Dec(e, "room_total")).ToArray()),
                new BarSeries("Dịch vụ", AppTheme.MintDark, periods.Select(e => (double)J.Dec(e, "service_total")).ToArray()));
            ReportView.Fill(grid, periods.Select(e => new object?[]
            {
                J.Str(e, "label"), J.Int(e, "invoice_count"), J.Money(J.Dec(e, "room_total")), J.Money(J.Dec(e, "service_total")), J.Money(J.Dec(e, "total"))
            }).Append(new object?[] { "Tổng cộng", J.Int(data, "invoice_count"), J.Money(J.Dec(data, "room_total")), J.Money(J.Dec(data, "service_total")), J.Money(J.Dec(data, "total")) }));
            r.ExportTitle = $"Tổng tiền hóa đơn theo {choice.Text.ToLowerInvariant()}, {scope}";
        };
        return r;
    }

    // =====================================================================
    // 2. Tổng tiền hóa đơn theo nhân viên theo tháng / quý / năm
    private ReportView InvoicesByStaff()
    {
        var r = new ReportView(2);
        var f = AddPeriodFilter(r, 0,
            new Choice<string>("Tháng", "month"),
            new Choice<string>("Quý", "quarter"),
            new Choice<string>("Năm (so sánh các năm)", "year"));
        r.AddFilter(Inputs.Caption("Tính theo nhân viên LẬP hóa đơn (thường là lễ tân / thu ngân); chỉ hiện người có lập hóa đơn trong kỳ.",
            AppTheme.Small, AppTheme.TextMuted));
        var total = r.Kpi("Tổng tiền hóa đơn", Glyph.Money, true);
        var rooms = r.Kpi("Hóa đơn phòng", Glyph.Bed);
        var services = r.Kpi("Hóa đơn dịch vụ", Glyph.Shop);
        var people = r.Kpi("Nhân viên lập HĐ", Glyph.People);
        var top = r.Kpi("Nhân viên dẫn đầu", Glyph.User);
        var count = r.Kpi("Số hóa đơn", Glyph.Card);
        var chart = MoneyChart();
        r.Card("Tổng tiền hóa đơn của từng nhân viên theo kỳ", chart, 0, 0);
        var grid = r.Grid("Chi tiết theo kỳ", 1, 0, ("Kỳ", 70, false), ("Nhân viên", 130, false), ("Số HĐ", 50, true),
            ("HĐ phòng", 95, true), ("HĐ dịch vụ", 90, true), ("Tổng tiền", 100, true));
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            var data = await Stats("staff", f.Query());
            if (IsDisposed) return;
            chart.FadeCurrent = !f.SameSpan;
            var labels = J.Items(data, "periods").Select(e => e.GetString() ?? "").ToArray();
            var staff = J.Items(data, "staff");
            var rows = J.Items(data, "rows");
            var scope = f.Scope(labels);

            total.Value = AppTheme.Money(staff.Sum(e => J.Dec(e, "total")));
            total.Note = scope;
            rooms.Value = AppTheme.Money(rows.Sum(e => J.Dec(e, "room_total")));
            services.Value = AppTheme.Money(rows.Sum(e => J.Dec(e, "service_total")));
            people.Value = staff.Count.ToString();
            people.Note = "có lập hóa đơn trong kỳ";
            top.Value = staff.Count == 0 ? "—" : J.Str(staff[0], "employee_name");
            top.Note = staff.Count == 0 ? "" : AppTheme.Money(J.Dec(staff[0], "total"));
            count.Value = staff.Sum(e => J.Int(e, "invoice_count")).ToString("#,0");
            count.Note = "gộp theo " + choice.Text.ToLowerInvariant();

            // Mỗi nhân viên một cột màu trong từng kỳ
            var series = staff.Select((s, i) =>
            {
                var id = J.Str(s, "employee_id");
                var byLabel = rows.Where(e => J.Str(e, "employee_id") == id).ToDictionary(e => J.Str(e, "label"), e => (double)J.Dec(e, "total"));
                return new BarSeries(J.Str(s, "employee_name"), SeriesPalette[i % SeriesPalette.Length], labels.Select(l => byLabel.GetValueOrDefault(l)).ToArray());
            }).ToArray();
            chart.SetData(labels, series);

            // Từng kỳ × nhân viên, sau đó tổng của từng nhân viên và tổng cộng (như dòng "Tổng cộng" của HĐ theo thời gian).
            ReportView.Fill(grid, rows.Select(e => new object?[]
            {
                J.Str(e, "label"), J.Str(e, "employee_name"), J.Int(e, "invoice_count"), J.Money(J.Dec(e, "room_total")), J.Money(J.Dec(e, "service_total")), J.Money(J.Dec(e, "total"))
            }).Concat(staff.Select(e => new object?[]
            {
                "Tổng", J.Str(e, "employee_name"), J.Int(e, "invoice_count"), J.Money(J.Dec(e, "room_total")), J.Money(J.Dec(e, "service_total")), J.Money(J.Dec(e, "total"))
            })).Append(new object?[]
            {
                "Tổng cộng", $"{staff.Count} nhân viên", staff.Sum(e => J.Int(e, "invoice_count")),
                J.Money(rows.Sum(e => J.Dec(e, "room_total"))), J.Money(rows.Sum(e => J.Dec(e, "service_total"))), J.Money(staff.Sum(e => J.Dec(e, "total")))
            }));
            r.ExportTitle = $"Tổng tiền hóa đơn theo nhân viên, theo {choice.Text.ToLowerInvariant()}, {scope}";
        };
        return r;
    }

    // =====================================================================
    // 3. Tổng tiền về sản phẩm (dịch vụ + loại phòng) theo năm (hoặc quý / tháng)
    private ReportView ProductsByYear()
    {
        var r = new ReportView(2);
        var f = AddPeriodFilter(r, 2,
            new Choice<string>("Năm (so sánh các năm)", "year"),
            new Choice<string>("Quý", "quarter"),
            new Choice<string>("Tháng", "month"));
        var kind = Inputs.Combo([
            new Choice<string>("Dịch vụ + loại phòng", ""),
            new Choice<string>("Chỉ dịch vụ", "DICH_VU"),
            new Choice<string>("Chỉ loại phòng", "LOAI_PHONG")]);
        kind.Width = 190;
        r.AddFilter(Inputs.Caption("Sản phẩm", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(kind);
        r.MoveActionsToEnd();
        kind.SelectionChangeCommitted += async (_, _) => await r.ReloadAsync();
        var totalKpi = r.Kpi("Tổng doanh thu sản phẩm", Glyph.Money, true);
        var roomKpi = r.Kpi("Tiền phòng (chưa VAT)", Glyph.Bed);
        var serviceKpi = r.Kpi("Doanh thu dịch vụ", Glyph.Shop);
        var topKpi = r.Kpi("Sản phẩm dẫn đầu", Glyph.Chart);
        var topTypeKpi = r.Kpi("Loại phòng doanh thu cao nhất", Glyph.Rooms);
        var countKpi = r.Kpi("Số sản phẩm có doanh thu", Glyph.Package);
        var chart = MoneyChart();
        r.Card("Top 5 sản phẩm: doanh thu theo kỳ", chart, 0, 0);
        var grid = r.Grid("Chi tiết theo kỳ", 1, 0, ("Kỳ", 70, false), ("Loại", 80, false), ("Sản phẩm", 150, false), ("Số lượng", 70, true), ("ĐVT", 50, false), ("Doanh thu", 110, true));
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            var filter = ((Choice<string>)kind.SelectedItem!).Value;
            var data = await Stats("products", f.Query());
            if (IsDisposed) return;
            chart.FadeCurrent = !f.SameSpan;
            var labels = J.Items(data, "periods").Select(e => e.GetString() ?? "").ToArray();
            var rows = J.Items(data, "rows").Where(e => filter == "" || J.Str(e, "kind") == filter).ToList();
            var scope = f.Scope(labels);

            totalKpi.Value = AppTheme.Money(rows.Sum(e => J.Dec(e, "amount")));
            totalKpi.Note = scope;
            roomKpi.Value = AppTheme.Money(J.Dec(data, "room_total"));
            roomKpi.Note = "dòng tiền phòng theo loại phòng";
            serviceKpi.Value = AppTheme.Money(J.Dec(data, "service_total"));

            var products = rows.GroupBy(e => (Kind: J.Str(e, "kind"), Id: J.Long(e, "product_id")))
                .Select(g => (g.Key, Name: J.Str(g.First(), "name"), Total: g.Sum(e => J.Dec(e, "amount")),
                    ByPeriod: g.GroupBy(e => J.Str(e, "label")).ToDictionary(x => x.Key, x => (double)x.Sum(e => J.Dec(e, "amount")))))
                .OrderByDescending(x => x.Total).ToList();
            topKpi.Value = products.Count == 0 ? "—" : products[0].Name;
            topKpi.Note = products.Count == 0 ? "" : AppTheme.Money(products[0].Total);
            var bestType = products.FirstOrDefault(p => p.Key.Kind == "LOAI_PHONG");
            topTypeKpi.Value = bestType.Name ?? "—";
            topTypeKpi.Note = bestType.Name is null ? "" : AppTheme.Money(bestType.Total);
            countKpi.Value = products.Count.ToString();
            countKpi.Note = "gộp theo " + choice.Text.ToLowerInvariant();

            chart.SetData(labels,
                products.Take(5).Select((p, i) => new BarSeries(p.Name, SeriesPalette[i % SeriesPalette.Length], labels.Select(l => p.ByPeriod.GetValueOrDefault(l)).ToArray())).ToArray());

            ReportView.Fill(grid, rows.Select(e => new object?[]
            {
                J.Str(e, "label"), J.Str(e, "kind") == "DICH_VU" ? "Dịch vụ" : "Loại phòng", J.Str(e, "name"),
                J.Qty(J.Dec(e, "quantity")), J.Str(e, "unit"), J.Money(J.Dec(e, "amount"))
            }).Append(new object?[] { "Tổng cộng", "", $"{products.Count} sản phẩm", "", "", J.Money(rows.Sum(e => J.Dec(e, "amount"))) }));
            r.ExportTitle = $"Doanh thu theo sản phẩm theo {choice.Text.ToLowerInvariant()}, {scope}";
        };
        return r;
    }
}
