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
/// Các tab này chọn theo NĂM / N THÁNG GẦN NHẤT (bộ lọc riêng trong tab), không dùng ô Từ/đến ngày trên thanh công cụ.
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

    /// <summary>Bộ lọc kỳ dùng chung: "Xem" (theo năm / N tháng gần nhất), "Từ năm … đến năm …", "Gộp theo".</summary>
    private sealed class PeriodFilter
    {
        private static readonly Choice<string> MonthChoice = new("Tháng", "month");
        public required ComboBox Range { get; init; }
        public required NumericUpDown FromYear { get; init; }
        public required NumericUpDown ToYear { get; init; }
        public required ComboBox GroupBy { get; init; }

        public int Months => ((Choice<int>)Range.SelectedItem!).Value;
        public int From => (int)FromYear.Value;
        public int To => (int)ToYear.Value;
        /// <summary>Kiểu gộp thực tế: xem N tháng gần nhất thì luôn gộp theo tháng.</summary>
        public Choice<string> Group => Months > 0 ? MonthChoice : (Choice<string>)GroupBy.SelectedItem!;

        public (string, object?)[] Query(params (string, object?)[] extra)
            => [("fromYear", From), ("toYear", To), ("groupBy", Group.Value), ("months", Months), .. extra];

        /// <summary>Mô tả phạm vi cho ghi chú thẻ KPI / tiêu đề CSV.</summary>
        public string Scope(IReadOnlyList<string> labels)
            => Months > 0 ? $"{Months} tháng gần nhất ({labels.FirstOrDefault()} – {labels.LastOrDefault()})"
                : From == To ? $"năm {From}" : $"{From} – {To}";
    }

    /// <summary>Thêm bộ lọc kỳ vào tab; đổi giá trị là tải lại. groups: các lựa chọn "Gộp theo" (mục đầu là mặc định).</summary>
    private static PeriodFilter AddPeriodFilter(ReportView r, int yearsBack, params Choice<string>[] groups)
    {
        var range = Inputs.Combo([
            new Choice<int>("Theo năm đã chọn", 0), new Choice<int>("3 tháng gần nhất", 3), new Choice<int>("6 tháng gần nhất", 6),
            new Choice<int>("12 tháng gần nhất", 12), new Choice<int>("24 tháng gần nhất", 24)]);
        range.Width = 170;
        r.AddFilter(Inputs.Caption("Xem", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(range);
        var (fromYear, toYear) = YearFilter(r, yearsBack);
        var groupBy = GroupFilter(r, groups);
        var filter = new PeriodFilter { Range = range, FromYear = fromYear, ToYear = toYear, GroupBy = groupBy };
        range.SelectionChangeCommitted += async (_, _) =>
        {
            fromYear.Enabled = toYear.Enabled = groupBy.Enabled = filter.Months == 0;
            await r.ReloadAsync();
        };
        return filter;
    }

    /// <summary>Thêm bộ lọc "Từ năm … đến năm …" vào tab; đổi giá trị là tải lại.</summary>
    private static (NumericUpDown From, NumericUpDown To) YearFilter(ReportView r, int yearsBack)
    {
        var now = DateTime.Today.Year;
        var from = Inputs.Number(now - yearsBack, 2000, 2100);
        var to = Inputs.Number(now, 2000, 2100);
        from.ThousandsSeparator = to.ThousandsSeparator = false;
        from.Width = to.Width = 80;
        r.AddFilter(Inputs.Caption("Từ năm", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(from);
        r.AddFilter(Inputs.Caption("đến năm", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(to);
        from.ValueChanged += async (_, _) => await r.ReloadAsync();
        to.ValueChanged += async (_, _) => await r.ReloadAsync();
        return (from, to);
    }

    private static ComboBox GroupFilter(ReportView r, params Choice<string>[] choices)
    {
        var combo = Inputs.Combo(choices);
        combo.Width = 190;
        r.AddFilter(Inputs.Caption("Gộp theo", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(combo);
        combo.SelectionChangeCommitted += async (_, _) => await r.ReloadAsync();
        return combo;
    }

    private bool ValidYears(int from, int to)
    {
        if (to < from) { Ui.Error(FindForm(), "Năm kết thúc phải lớn hơn hoặc bằng năm bắt đầu."); return false; }
        if (to - from + 1 > 10) { Ui.Error(FindForm(), "Chỉ thống kê tối đa 10 năm."); return false; }
        return true;
    }

    private bool Valid(PeriodFilter f) => f.Months > 0 || ValidYears(f.From, f.To);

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
            var periods = J.Items(data, "periods");
            var labels = periods.Select(e => J.Str(e, "label")).ToList();
            var scope = f.Scope(labels);
            total.Value = AppTheme.Money(J.Dec(data, "total"));
            total.Note = scope;
            rooms.Value = AppTheme.Money(J.Dec(data, "room_total"));
            services.Value = AppTheme.Money(J.Dec(data, "service_total"));
            expense.Value = AppTheme.Money(J.Dec(data, "expense_total"));
            expense.Note = "phiếu nhập hàng đã xác nhận";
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
        kind.SelectionChangeCommitted += async (_, _) => await r.ReloadAsync();
        var totalKpi = r.Kpi("Tổng doanh thu sản phẩm", Glyph.Money, true);
        var roomKpi = r.Kpi("Tiền phòng (chưa VAT)", Glyph.Bed);
        var serviceKpi = r.Kpi("Doanh thu dịch vụ", Glyph.Shop);
        var topKpi = r.Kpi("Sản phẩm dẫn đầu", Glyph.Chart);
        var topTypeKpi = r.Kpi("Loại phòng doanh thu cao nhất", Glyph.Rooms);
        var countKpi = r.Kpi("Số sản phẩm có doanh thu", Glyph.Package);
        var chart = MoneyChart();
        r.Card("Top 6 sản phẩm: doanh thu theo kỳ", chart, 0, 0);
        var grid = r.Grid("Chi tiết theo kỳ", 1, 0, ("Kỳ", 70, false), ("Loại", 80, false), ("Sản phẩm", 150, false), ("Số lượng", 70, true), ("ĐVT", 50, false), ("Doanh thu", 110, true));
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            var filter = ((Choice<string>)kind.SelectedItem!).Value;
            var data = await Stats("products", f.Query());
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
                products.Take(6).Select((p, i) => new BarSeries(p.Name, SeriesPalette[i % SeriesPalette.Length], labels.Select(l => p.ByPeriod.GetValueOrDefault(l)).ToArray())).ToArray());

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
