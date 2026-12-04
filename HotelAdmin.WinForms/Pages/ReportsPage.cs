using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

/// <summary>
/// Module Báo cáo (mục 18): doanh thu, đặt phòng & công suất, dịch vụ, khách hàng, nhập–xuất–tồn, vận hành trong ngày.
/// 26/11 (cách A): MỌI tab có hàng bộ lọc riêng "Xem · Từ năm/đến năm (hoặc Từ ngày/đến ngày) · Xem · Xuất Excel";
/// bỏ ô Từ/đến ngày trên thanh công cụ. Báo cáo theo ngày cho phép xem nhiều năm (API không còn giới hạn 366 ngày).
/// "Xuất Excel" lưu các bảng của tab đang mở ra file .xlsx có định dạng (hoặc CSV).
/// </summary>
public sealed partial class ReportsPage : ModulePage
{
    private readonly Lookups lookups;

    public ReportsPage(ApiClient api, UserSession session) : base(api, session)
    {
        lookups = new Lookups(api);
        AddTab("Doanh thu", Revenue());                    // Doanh thu – chi theo kỳ: ReportsPage.InvoiceStats.cs
        AddTab("HĐ theo thời gian", InvoicesByPeriod());   // Thống kê hóa đơn: ReportsPage.InvoiceStats.cs
        AddTab("HĐ theo nhân viên", InvoicesByStaff());
        AddTab("Sản phẩm theo năm", ProductsByYear());
        AddTab("Đặt phòng & công suất", Bookings());
        AddTab("Dịch vụ", Services());
        AddTab("Khách hàng", Customers());
        AddTab("Nhập – xuất – tồn", Inventory());
        AddTab("Vận hành hôm nay", Operations());
        BuildTabs();
        Toolbar.Height = 56;
    }

    public override string Title => "Báo cáo";

    private Task<JsonElement> Report(PeriodFilter f, string name, params (string, object?)[] extra)
    {
        var (from, to) = f.Dates;
        return Api.GetJsonAsync(ApiClient.Url($"v1/reports/{name}", [("from", from), ("to", to), .. extra]));
    }

    private bool ValidRange(PeriodFilter f)
    {
        if (!Valid(f)) return false;
        var (from, to) = f.Dates;
        if (to < from) { Ui.Error(FindForm(), "Ngày kết thúc phải sau ngày bắt đầu."); return false; }
        return true;
    }

    /// <summary>Gộp biểu đồ công suất: ≤ 62 ngày theo ngày, ≤ 3 năm theo tháng, dài hơn theo quý.</summary>
    private static string OccupancyGroup(DateOnly from, DateOnly to)
        => to.DayNumber - from.DayNumber <= 62 ? "day" : to.DayNumber - from.DayNumber <= 1100 ? "month" : "quarter";

    // =====================================================================
    // Đặt phòng & công suất: trái = donut trạng thái + cột công suất theo kỳ; phải = bảng trạng thái, công suất, yêu cầu hủy.
    private ReportView Bookings()
    {
        var r = new ReportView(2);
        var f = AddPeriodFilter(r, 0);
        var occupancy = r.Kpi("Công suất phòng", Glyph.Rooms, true);
        var adr = r.Kpi("ADR (giá TB/đêm)", Glyph.Money);
        var revpar = r.Kpi("RevPAR", Glyph.Chart);
        var deposits = r.Kpi("Cọc thu / hoàn", Glyph.Card);
        var donut = new DonutChart { Dock = DockStyle.Fill, CenterTitle = "Booking" };
        r.Card("Booking tạo trong kỳ theo trạng thái", donut, 0, 0);
        var occChart = new BarChart { Dock = DockStyle.Fill, FixedMax = 100, Format = v => $"{v:0.#}%" };
        var occCard = r.Card("Công suất phòng theo kỳ", occChart, 0, 1, rowSpan: 2);
        var statuses = r.Grid("Chi tiết theo trạng thái", 1, 0, ("Trạng thái", 110, false), ("Số booking", 60, true), ("Giá trị", 90, true));
        var occ = r.Grid("Công suất", 1, 1, ("Chỉ tiêu", 120, false), ("Giá trị", 90, true));
        var cancels = r.Grid("Yêu cầu hủy trong kỳ", 1, 2, ("Trạng thái", 110, false), ("Số yêu cầu", 60, true), ("Hoàn đã duyệt", 90, true));
        r.Loader = async () =>
        {
            if (!ValidRange(f)) return;
            var (from, to) = f.Dates;
            var data = await Report(f, "bookings");
            var o = await Api.GetOccupancyAsync(from, to);
            var group = OccupancyGroup(from, to);
            var periods = await Api.GetJsonAsync(ApiClient.Url("v1/reports/occupancy-periods", ("from", from), ("to", to), ("groupBy", group)));
            if (r.IsDisposed) return;

            var rows = J.Items(data, "bookings");
            var palette = new[] { AppTheme.LimeDark, AppTheme.MintDark, ColorTranslator.FromHtml("#9DB8F2"), ColorTranslator.FromHtml("#F5D86B"),
                ColorTranslator.FromHtml("#F2A3A3"), AppTheme.Sage, ColorTranslator.FromHtml("#D9DDD6") };
            donut.SetData(rows.Select((e, i) => new ChartSegment(Labels.Of(J.Str(e, "status")), J.Int(e, "count"), palette[i % palette.Length])));
            donut.CenterValue = rows.Sum(e => J.Int(e, "count")).ToString();
            ReportView.Fill(statuses, rows.Select(e => new object?[] { Labels.Of(J.Str(e, "status")), J.Int(e, "count"), J.Money(J.Dec(e, "total")) })
                .Append(new object?[] { "Tổng cộng", rows.Sum(e => J.Int(e, "count")), J.Money(rows.Sum(e => J.Dec(e, "total"))) }));
            ReportView.Fill(cancels, J.Items(data, "cancellations").Select(e => new object?[] { Labels.Of(J.Str(e, "status")), J.Int(e, "count"), J.Money(J.Dec(e, "approved_refund")) }));
            deposits.Value = AppTheme.Money(J.Dec(data, "deposits"));
            deposits.Note = "hoàn: " + AppTheme.Money(J.Dec(data, "refunds"));

            occupancy.Value = $"{o.Occupancy:0.#}%";
            occupancy.Note = $"{o.OccupiedRoomNights}/{o.AvailableRoomNights} đêm phòng";
            adr.Value = AppTheme.Money(o.Adr);
            revpar.Value = AppTheme.Money(o.RevPar);
            ReportView.Fill(occ, [
                ["Đêm phòng có khách", J.Qty(o.OccupiedRoomNights)],
                ["Đêm phòng khả dụng", J.Qty(o.AvailableRoomNights)],
                ["Công suất", o.Occupancy.ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")) + "%"],
                ["ADR", J.MoneyVnd(o.Adr)],
                ["RevPAR", J.MoneyVnd(o.RevPar)]]);

            var ps = J.Items(periods, "periods");
            occChart.SetData(ps.Select(e => J.Str(e, "label")).ToArray(),
                new BarSeries("Công suất", AppTheme.LimeDark, ps.Select(e => (double)J.Dec(e, "occupancy")).ToArray()));
            ReportView.SetTitle(occCard, "Công suất phòng theo " + (group == "day" ? "ngày" : group == "month" ? "tháng" : "quý") + " · " + f.DateScope);
            r.ExportTitle = "Đặt phòng & công suất, " + f.DateScope;
        };
        return r;
    }

    // =====================================================================
    // Dịch vụ: trái = cột ngang top dịch vụ; phải = bảng chi tiết có dòng "Tổng cộng".
    private ReportView Services()
    {
        var r = new ReportView(2);
        var f = AddPeriodFilter(r, 0);
        var amount = r.Kpi("Doanh thu dịch vụ", Glyph.Shop, true);
        var requests = r.Kpi("Lượt phục vụ", Glyph.Check);
        var top = r.Kpi("Dịch vụ dẫn đầu", Glyph.Chart);
        var chart = new HBarChart { Dock = DockStyle.Fill, Format = v => AppTheme.Money((decimal)v) };
        r.Card("Top 10 dịch vụ theo doanh thu", chart, 0, 0);
        var grid = r.Grid("Chi tiết dịch vụ đã phục vụ", 1, 0, ("Dịch vụ", 140, false), ("Lượt", 50, true), ("Số lượng", 60, true), ("Doanh thu", 90, true));
        r.Loader = async () =>
        {
            if (!ValidRange(f)) return;
            var rows = J.Items(await Report(f, "services"));
            if (r.IsDisposed) return;
            amount.Value = AppTheme.Money(rows.Sum(e => J.Dec(e, "amount")));
            amount.Note = f.DateScope;
            requests.Value = rows.Sum(e => J.Int(e, "requests")).ToString("#,0");
            top.Value = rows.Count == 0 ? "—" : J.Str(rows[0], "name");
            top.Note = rows.Count == 0 ? "" : AppTheme.Money(J.Dec(rows[0], "amount"));
            chart.SetData(rows.Take(10).Select(e => (J.Str(e, "name"), (double)J.Dec(e, "amount"))));
            ReportView.Fill(grid, rows.Select(e => new object?[] { J.Str(e, "name"), J.Int(e, "requests"), J.Qty(J.Dec(e, "quantity")), J.Money(J.Dec(e, "amount")) })
                .Append(new object?[] { "Tổng cộng", rows.Sum(e => J.Int(e, "requests")), "", J.Money(rows.Sum(e => J.Dec(e, "amount"))) }));
            r.ExportTitle = "Dịch vụ đã phục vụ, " + f.DateScope;
        };
        return r;
    }

    // =====================================================================
    // Khách hàng: trái = donut khách mới / quay lại + cột ngang top 5 khách chi tiêu; phải = bảng chỉ tiêu.
    private ReportView Customers()
    {
        var r = new ReportView(2);
        var f = AddPeriodFilter(r, 0);
        var guests = r.Kpi("Khách lưu trú", Glyph.People, true);
        var returning = r.Kpi("Khách quay lại", Glyph.Refresh);
        var profiles = r.Kpi("Hồ sơ mới", Glyph.User);
        var rating = r.Kpi("Điểm đánh giá TB", Glyph.Check);
        var donut = new DonutChart { Dock = DockStyle.Fill, CenterTitle = "Khách" };
        r.Card("Khách mới và khách quay lại", donut, 0, 0);
        var spenders = new HBarChart { Dock = DockStyle.Fill, BarColor = AppTheme.MintDark, Format = v => AppTheme.Money((decimal)v) };
        r.Card("Top 5 khách chi tiêu (hóa đơn đã lập trong kỳ)", spenders, 0, 1);
        var grid = r.Grid("Chỉ tiêu khách hàng", 1, 0, ("Chỉ tiêu", 140, false), ("Giá trị", 80, true));
        r.SpanLastRows(2);
        r.Loader = async () =>
        {
            if (!ValidRange(f)) return;
            var d = await Report(f, "customers");
            if (r.IsDisposed) return;
            guests.Value = J.Int(d, "guests").ToString("#,0");
            guests.Note = f.DateScope;
            returning.Value = J.Int(d, "returning").ToString("#,0");
            returning.Note = J.Int(d, "guests") == 0 ? "" : $"{J.Int(d, "returning") * 100.0 / J.Int(d, "guests"):0.#}% số khách";
            profiles.Value = J.Int(d, "new_profiles").ToString("#,0");
            rating.Value = J.Int(d, "reviews") == 0 ? "—" : $"{J.Dec(d, "average_rating"):0.0}/5";
            rating.Note = $"{J.Int(d, "reviews")} đánh giá";
            donut.SetData([new ChartSegment("Lần đầu", J.Int(d, "first_time"), AppTheme.LimeDark), new ChartSegment("Quay lại", J.Int(d, "returning"), AppTheme.MintDark)]);
            donut.CenterValue = J.Int(d, "guests").ToString();
            spenders.SetData(J.Items(d, "top_spenders").Select(e => (J.Str(e, "name"), (double)J.Dec(e, "amount"))));
            ReportView.Fill(grid, [
                ["Khách có lưu trú trong kỳ", J.Int(d, "guests")],
                ["Khách lần đầu", J.Int(d, "first_time")],
                ["Khách quay lại", J.Int(d, "returning")],
                ["Khách nước ngoài", J.Int(d, "foreign")],
                ["Hồ sơ khách tạo mới", J.Int(d, "new_profiles")],
                ["Số đánh giá", J.Int(d, "reviews")],
                ["Điểm trung bình", $"{J.Dec(d, "average_rating"):0.00}"],
                ["Đánh giá ≤ 3 sao", J.Int(d, "low_ratings")],
                ["Voucher bồi thường đã tặng", J.Int(d, "compensation_vouchers")]]);
            r.ExportTitle = "Khách hàng, " + f.DateScope;
        };
        return r;
    }

    // =====================================================================
    // Nhập – xuất – tồn: trái = bảng mặt hàng + chi phí nhập theo NCC; phải = chi tiết mặt hàng đang chọn.
    private ReportView Inventory()
    {
        var r = new ReportView(2);
        var f = AddPeriodFilter(r, 0);
        var warehouse = Inputs.Combo([]);
        warehouse.Width = 220;
        r.AddFilter(Inputs.Caption("Kho", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(warehouse);
        r.MoveActionsToEnd();
        warehouse.SelectionChangeCommitted += async (_, _) => await r.ReloadAsync();
        var items = r.Kpi("Mặt hàng", Glyph.Package, true);
        var below = r.Kpi("Dưới mức tối thiểu", Glyph.Warning);
        var received = r.Kpi("Tổng nhập trong kỳ", Glyph.ArrowIn);
        var issued = r.Kpi("Tổng xuất trong kỳ", Glyph.ArrowOut);
        // Tiền khách sạn chi ra để nhập hàng – tách khỏi doanh thu, không đi qua ca thu ngân.
        var cost = r.Kpi("Chi phí nhập hàng", Glyph.Card);
        var grid = r.Grid("Nhập – xuất – tồn theo mặt hàng (chọn một dòng để xem chi tiết)", 0, 0,
            ("Mặt hàng", 150, false), ("Nhập", 55, true), ("Xuất", 55, true), ("Tồn", 55, true), ("Cảnh báo", 70, false));
        r.SpanLastRows(2);
        var suppliers = r.Grid("Chi phí nhập theo nhà cung cấp (phiếu đã xác nhận trong kỳ)", 0, 2,
            ("Nhà cung cấp", 150, false), ("Số phiếu", 50, true), ("Tiền hàng", 80, true), ("Chiết khấu", 65, true), ("Thuế", 65, true), ("Tổng TT", 85, true));
        var info = r.Grid("Chi tiết mặt hàng", 1, 0, ("Chỉ tiêu", 110, false), ("Giá trị", 150, true));
        var moves = r.Grid("Giao dịch trong kỳ (50 gần nhất)", 1, 1, ("Thời gian", 95, false), ("Loại", 80, false), ("SL", 55, true), ("Tham chiếu", 100, false));
        var lots = r.Grid("Lô còn tồn", 1, 2, ("Mã lô", 90, false), ("Hạn dùng", 80, false), ("Còn lại", 60, true), ("Đơn giá nhập", 80, true));
        var ids = new List<long>();
        var version = 0;

        async Task ShowItemAsync()
        {
            if (r.IsDisposed || grid.CurrentRow is not { Index: var index } || index < 0 || index >= ids.Count) return;
            if (warehouse.SelectedItem is not Choice<long> w) return;
            var v = ++version;
            var (from, to) = f.Dates;
            try
            {
                var d = await Api.GetJsonAsync(ApiClient.Url("v1/reports/inventory/item", ("from", from), ("to", to), ("warehouseId", w.Value), ("itemId", ids[index])));
                if (r.IsDisposed || v != version) return;
                var unit = J.Str(d, "unit");
                string Q(string key) => $"{J.Qty(J.Dec(d, key))} {unit}".Trim();
                var need = J.Dec(d, "need_to_order");
                ReportView.SetTitle(info, $"Chi tiết: {J.Str(d, "ma_hang")} · {J.Str(d, "ten_hang")}");
                ReportView.Fill(info, [
                    ["Kho / ĐVT", $"{J.Str(d, "warehouse_name")} · {unit}"],
                    ["Tồn đầu kỳ", Q("opening")],
                    ["Nhập trong kỳ", Q("received")],
                    ["Xuất trong kỳ", Q("issued")],
                    ["Tồn cuối kỳ", Q("closing")],
                    ["Mức tối thiểu", Q("minimum") + (need > 0 ? $" · cần nhập {J.Qty(need)}" : "")],
                    ["Giá trị nhập", J.MoneyVnd(J.Dec(d, "purchase_value"))],
                    ["Nhà cung cấp", string.Join(", ", J.Items(d, "suppliers").Select(e => J.Str(e, "name"))) is { Length: > 0 } s ? s : "—"],
                    ["Số giao dịch", J.Qty(J.Int(d, "transaction_count"))]]);
                ReportView.Fill(moves, J.Items(d, "transactions").Select(e => new object?[]
                {
                    J.Time(e, "time") is { } t ? t.ToString("dd/MM/yy HH:mm") : "",
                    Labels.Of(J.Str(e, "type")), J.Qty(J.Dec(e, "quantity")), J.Str(e, "reference")
                }));
                ReportView.Fill(lots, J.Items(d, "lots").Select(e => new object?[]
                {
                    J.Str(e, "code"), J.Day(e, "expiry") is { } exp ? exp.ToString("dd/MM/yyyy") : "—",
                    J.Qty(J.Dec(e, "remaining")), J.Money(J.Dec(e, "unit_price"))
                }));
            }
            catch (ApiException ex) { if (!ex.IsUnauthorized && !r.IsDisposed) Ui.Error(r.FindForm(), ex.Message); }
        }
        grid.SelectionChanged += async (_, _) => await ShowItemAsync();

        r.Loader = async () =>
        {
            if (!ValidRange(f)) return;
            if (warehouse.Items.Count == 0)
            {
                foreach (var (text, value) in await lookups.WarehousesAsync(false)) warehouse.Items.Add(new Choice<long>(text, value));
                if (r.IsDisposed) return;
                if (warehouse.Items.Count > 0) warehouse.SelectedIndex = 0;
            }
            if (warehouse.SelectedItem is not Choice<long> w) { Ui.Info(FindForm(), "Chưa có kho nào."); return; }
            var rows = J.Items(await Report(f, "inventory", ("warehouseId", w.Value)));
            var purchases = await Report(f, "purchases", ("warehouseId", w.Value));
            if (r.IsDisposed) return;
            items.Value = rows.Count.ToString();
            below.Value = rows.Count(e => J.Bool(e, "below_minimum")).ToString();
            received.Value = J.Qty(rows.Sum(e => J.Dec(e, "received")));
            issued.Value = J.Qty(rows.Sum(e => J.Dec(e, "issued")));
            cost.Value = J.MoneyVnd(J.Dec(purchases, "total"));
            cost.Note = f.DateScope;
            var ordered = rows.OrderByDescending(e => J.Bool(e, "below_minimum")).ThenByDescending(e => J.Dec(e, "purchase_value")).ToList();
            ids.Clear();
            ids.AddRange(ordered.Select(e => J.Long(e, "item_id")));
            ReportView.Fill(grid, ordered.Select(e => new object?[]
            {
                $"{J.Str(e, "ma_hang")} · {J.Str(e, "ten_hang")}", J.Qty(J.Dec(e, "received")), J.Qty(J.Dec(e, "issued")),
                J.Qty(J.Dec(e, "closing")), J.Bool(e, "below_minimum") ? "⚠ Cần nhập" : ""
            }));
            var supplierRows = J.Items(purchases, "suppliers").Select(e => new object?[]
            {
                J.Str(e, "supplier_name"), J.Qty(J.Dec(e, "orders")), J.Money(J.Dec(e, "goods")), J.Money(J.Dec(e, "discount")),
                J.Money(J.Dec(e, "tax")), J.Money(J.Dec(e, "total"))
            }).ToList();
            // Dòng tổng = ô "Chi phí nhập hàng" → hai số kiểm tra chéo được.
            if (supplierRows.Count > 0)
                supplierRows.Add(["TỔNG CỘNG", J.Qty(J.Dec(purchases, "orders")), J.Money(J.Dec(purchases, "goods")), J.Money(J.Dec(purchases, "discount")),
                    J.Money(J.Dec(purchases, "tax")), J.Money(J.Dec(purchases, "total"))]);
            ReportView.Fill(suppliers, supplierRows);
            r.ExportTitle = $"Nhập – xuất – tồn kho {w.Text}, {f.DateScope}";
            await ShowItemAsync();
        };
        return r;
    }

    // =====================================================================
    private ReportView Operations()
    {
        var r = new ReportView(2);
        AddActions(r);
        var arrivals = r.Kpi("Khách đến (chưa nhận)", Glyph.ArrowIn, true);
        var departures = r.Kpi("Khách đi (chưa trả)", Glyph.ArrowOut);
        var cancels = r.Kpi("Yêu cầu hủy chờ duyệt", Glyph.Warning);
        var ready = r.Kpi("Phòng sẵn sàng", Glyph.Rooms);
        var donut = new DonutChart { Dock = DockStyle.Fill, CenterTitle = "Phòng" };
        r.Card("Tình trạng phòng hiện tại", donut, 0, 0);
        var grid = r.Grid("Số phòng theo trạng thái", 1, 0, ("Trạng thái", 140, false), ("Số phòng", 70, true));
        r.Loader = async () =>
        {
            var d = await Api.GetJsonAsync(ApiClient.Url("v1/reports/operations", ("date", DateOnly.FromDateTime(DateTime.Today))));
            if (r.IsDisposed) return;
            arrivals.Value = J.Int(d, "arrivals").ToString();
            departures.Value = J.Int(d, "departures").ToString();
            cancels.Value = J.Int(d, "pending_cancellations").ToString();
            var rooms = J.Items(d, "rooms");
            ready.Value = rooms.Where(e => J.Str(e, "status") == "SAN_SANG").Sum(e => J.Int(e, "count")).ToString();
            ready.Note = $"/{rooms.Sum(e => J.Int(e, "count"))} phòng";
            donut.SetData(rooms.Select(e => new ChartSegment(Labels.Of(J.Str(e, "status")), J.Int(e, "count"), StatusStyles.RoomChartColor(J.Str(e, "status")))));
            donut.CenterValue = rooms.Sum(e => J.Int(e, "count")).ToString();
            ReportView.Fill(grid, rooms.Select(e => new object?[] { Labels.Of(J.Str(e, "status")), J.Int(e, "count") }));
            r.ExportTitle = $"Vận hành ngày {DateTime.Today:dd/MM/yyyy}";
        };
        return r;
    }

    // =====================================================================
    /// <summary>
    /// "Xuất Excel" (05/12/2026): lưu các bảng của tab đang mở.
    ///  - Mặc định file Excel .xlsx có định dạng (SimpleXlsx): tiêu đề, phạm vi kỳ, thời điểm xuất; mỗi bảng có hàng tiêu đề tô màu,
    ///    viền, sọc, số tiền #,##0 (là SỐ, cộng / lọc / vẽ biểu đồ được), phần trăm 0.0%, dòng "Tổng" in đậm, độ rộng cột tự canh.
    ///  - Vẫn chọn được CSV ở ô "Save as type": dấu phân cách theo cài đặt vùng của Windows, số dạng số, chặn chèn công thức.
    /// </summary>
    private void ExportCsv()
    {
        if (CurrentView is not ReportView view) return;
        if (view.Grids.Count == 0 || view.Grids.All(g => g.Grid.Rows.Count == 0))
        {
            Ui.Info(FindForm(), "Tab này chưa có dữ liệu để xuất. Bấm \"Xem\" để tải báo cáo trước.");
            return;
        }
        var title = view.ExportTitle ?? "Báo cáo";
        using var save = new SaveFileDialog
        {
            Filter = "Excel có định dạng (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv",
            DefaultExt = "xlsx", AddExtension = true,
            FileName = $"{FileSafe(title)}-{DateTime.Now:yyyyMMdd-HHmm}"
        };
        if (save.ShowDialog(FindForm()) != DialogResult.OK) return;
        var asCsv = save.FilterIndex == 2 || save.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
        try
        {
            if (asCsv) File.WriteAllText(save.FileName, BuildCsv(view, title), new UTF8Encoding(true));
            else BuildXlsx(view, title).Save(save.FileName);
            Ui.Info(FindForm(), "Đã lưu " + save.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Error(FindForm(), $"Không lưu được file (có thể file đang mở trong Excel hoặc thư mục không cho ghi):\n{ex.Message}");
        }
    }

    /// <summary>File Excel có định dạng: 1 sheet, các bảng xếp dọc giống màn hình.</summary>
    private static SimpleXlsx BuildXlsx(ReportView view, string title)
    {
        var book = new SimpleXlsx();
        var sheet = book.AddSheet("Báo cáo");
        var span = Math.Max(2, view.Grids.Max(g => g.Grid.Columns.Cast<DataGridViewColumn>().Count(c => c.Visible)));
        sheet.Title(title, span);
        sheet.Note($"Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm} · Hệ thống quản lý khách sạn · Số tiền tính bằng đồng (VNĐ)", span);
        var single = view.Grids.Count(g => g.Grid.Rows.Count > 0) == 1;
        foreach (var (tableTitle, grid) in view.Grids)
        {
            if (grid.Rows.Count == 0) continue;
            var columns = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).ToList();
            sheet.Blank().TableTitle(tableTitle);
            sheet.Header(columns.Select(c => c.HeaderText), freeze: single);
            var index = 0;
            foreach (DataGridViewRow row in grid.Rows)
            {
                var cells = columns.Select(c => TypedCell(row.Cells[c.Index].Value?.ToString() ?? "")).ToList();
                var first = cells.Count > 0 ? cells[0].Text ?? "" : "";
                var total = first.StartsWith("Tổng", StringComparison.OrdinalIgnoreCase) || first.StartsWith("Cộng", StringComparison.OrdinalIgnoreCase);
                sheet.Row(cells, total, striped: !total && index++ % 2 == 1);
            }
        }
        return book;
    }

    /// <summary>Đổi chữ hiển thị trên bảng thành ô Excel: "8.283.582.500 đ" → số 8283582500 (#,##0); "72,5%" → 0,725 (0.0%).</summary>
    private static SimpleXlsx.Cell TypedCell(string text)
    {
        var t = text.Trim();
        var percent = false;
        if (t.EndsWith('%')) { percent = true; t = t[..^1].Trim(); }
        else if (t.EndsWith(" đ", StringComparison.Ordinal)) t = t[..^2].Trim();
        else if (t.EndsWith(" VND", StringComparison.Ordinal)) t = t[..^4].Trim();
        if (t.Length > 1 && t[0] == '0' && t[1] != ',') return SimpleXlsx.Cell.Of(text.Trim()); // SĐT, mã có số 0 đầu
        if (!ViNumber.IsMatch(t) || !decimal.TryParse(t, NumberStyles.Number, Vi, out var number)) return SimpleXlsx.Cell.Of(text.Trim());
        if (percent) return SimpleXlsx.Cell.Of(number / 100m, SimpleXlsx.Kind.Percent);
        return SimpleXlsx.Cell.Of(number, number == decimal.Truncate(number) ? SimpleXlsx.Kind.Integer : SimpleXlsx.Kind.Decimal);
    }

    /// <summary>CSV: dấu phân cách theo cài đặt vùng của Windows, số ghi dạng số, chặn chèn công thức.</summary>
    private static string BuildCsv(ReportView view, string title)
    {
        var culture = CultureInfo.CurrentCulture;
        var sep = culture.TextInfo.ListSeparator is { Length: 1 } ls ? ls : ",";
        var sb = new StringBuilder();
        sb.AppendLine(Csv(title, sep));
        foreach (var (tableTitle, grid) in view.Grids)
        {
            sb.AppendLine().AppendLine(Csv(tableTitle, sep));
            sb.AppendLine(string.Join(sep, grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).Select(c => Csv(c.HeaderText, sep))));
            foreach (DataGridViewRow row in grid.Rows)
                sb.AppendLine(string.Join(sep, row.Cells.Cast<DataGridViewCell>().Where(c => c.OwningColumn.Visible)
                    .Select(c => Csv(CellValue(c.Value?.ToString() ?? "", culture), sep))));
        }
        return sb.ToString();
    }

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Regex ViNumber = new(@"^-?(\d{1,3}(\.\d{3})+|\d+)(,\d+)?$", RegexOptions.Compiled);

    /// <summary>"8.283.582.500 đ" → 8283582500; "72,5%" → 72,5% (theo dấu thập phân của máy); chữ giữ nguyên.</summary>
    private static string CellValue(string text, CultureInfo culture)
    {
        var t = text.Trim();
        var percent = false;
        if (t.EndsWith('%')) { percent = true; t = t[..^1].Trim(); }
        else if (t.EndsWith(" đ", StringComparison.Ordinal)) t = t[..^2].Trim();
        else if (t.EndsWith(" VND", StringComparison.Ordinal)) t = t[..^4].Trim();
        // Mã có số 0 đầu (SĐT, mã phiếu) giữ nguyên dạng chữ.
        if (t.Length > 1 && t[0] == '0' && t[1] != ',') return text.Trim();
        if (!ViNumber.IsMatch(t) || !decimal.TryParse(t, NumberStyles.Number, Vi, out var number)) return text.Trim();
        return number.ToString("0.############", culture) + (percent ? "%" : "");
    }

    private static string Csv(string value, string sep)
    {
        // Chặn chèn công thức khi mở bằng Excel (tên khách, mô tả bắt đầu bằng = + @).
        if (value.Length > 0 && (value[0] is '=' or '+' or '@' or '\t' || (value[0] == '-' && !ViNumber.IsMatch(value) && !decimal.TryParse(value, out _))))
            value = "'" + value;
        return value.Contains(sep) || value.Contains('"') || value.Contains('\n') || value.Contains('\r') || value != value.Trim()
            ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    private static string FileSafe(string title)
    {
        var bad = Path.GetInvalidFileNameChars();
        var name = new string(title.Select(c => bad.Contains(c) || c == ',' ? '-' : c).ToArray()).Trim();
        return name.Length > 80 ? name[..80] : name;
    }
}

/// <summary>Bố cục một tab báo cáo: hàng thẻ KPI phía trên, lưới thẻ biểu đồ/bảng phía dưới.</summary>
public sealed class ReportView : UserControl, IReloadable
{
    /// <summary>Tag của nút "Xem" / "Xuất Excel" trong hàng bộ lọc.</summary>
    public const string ActionTag = "report-action";
    private readonly FlowLayoutPanel filters = new() { Dock = DockStyle.Top, Height = 0, WrapContents = true, AutoScroll = true, BackColor = AppTheme.Background };
    private readonly TableLayoutPanel kpis = new() { Dock = DockStyle.Top, Height = 140, RowCount = 1, BackColor = AppTheme.Background };
    private readonly TableLayoutPanel body = new() { Dock = DockStyle.Fill, BackColor = AppTheme.Background };
    private Control? last;

    public ReportView(int columns)
    {
        Dock = DockStyle.Fill;
        BackColor = AppTheme.Background;
        body.ColumnCount = columns;
        for (var i = 0; i < columns; i++) body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        Controls.Add(body);
        Controls.Add(kpis);
        Controls.Add(filters);
    }

    public Func<Task>? Loader { get; set; }

    /// <summary>Dòng tiêu đề khi xuất CSV.</summary>
    public string? ExportTitle { get; set; }

    public List<(string Title, ModernGrid Grid)> Grids { get; } = [];

    public async Task ReloadAsync()
    {
        if (Loader is null) return;
        UseWaitCursor = true;
        try { await Loader(); }
        catch (ApiException ex) { if (!ex.IsUnauthorized && !IsDisposed) Ui.Error(FindForm(), ex.Message); }
        // Trang đã bị đóng (chuyển trang) khi đang chờ API: bỏ qua, không còn control để vẽ.
        catch (Exception) when (IsDisposed || Disposing) { }
        finally { if (!IsDisposed) UseWaitCursor = false; }
    }

    public void AddFilter(Control control)
    {
        filters.Height = 96;
        control.Margin = new Padding(0, control is Label ? 12 : 6, 8, 0);
        filters.Controls.Add(control);
    }

    /// <summary>Đưa nút "Xem" / "Xuất Excel" về cuối hàng bộ lọc (sau các ô lọc riêng như "Kho").</summary>
    public void MoveActionsToEnd()
    {
        foreach (var c in filters.Controls.Cast<Control>().Where(c => Equals(c.Tag, ActionTag)).ToList())
            filters.Controls.SetChildIndex(c, filters.Controls.Count - 1);
    }

    public StatCard Kpi(string title, string glyph, bool highlight = false)
    {
        var card = new StatCard(title, glyph, highlight) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 12) };
        kpis.ColumnCount = kpis.Controls.Count + 1;
        kpis.ColumnStyles.Clear();
        for (var i = 0; i < kpis.ColumnCount; i++) kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / kpis.ColumnCount));
        kpis.Controls.Add(card, kpis.ColumnCount - 1, 0);
        return card;
    }

    /// <summary>Thẻ có tiêu đề chứa control (biểu đồ, bảng) ở ô (col, row).</summary>
    public RoundedPanel Card(string title, Control content, int col, int row, int colSpan = 1, int rowSpan = 1)
    {
        var card = new RoundedPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 12), Padding = new Padding(18, 12, 18, 14) };
        content.Dock = DockStyle.Fill;
        card.Controls.Add(content);
        card.Controls.Add(new Label { Text = title, Dock = DockStyle.Top, Height = 32, Font = AppTheme.CardTitle, ForeColor = AppTheme.Text, BackColor = Color.Transparent });
        while (body.RowCount < row + rowSpan)
        {
            body.RowCount++;
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        }
        body.Controls.Add(card, col, row);
        if (colSpan > 1) body.SetColumnSpan(card, colSpan);
        if (rowSpan > 1) body.SetRowSpan(card, rowSpan);
        last = card;
        return card;
    }

    /// <summary>Thẻ chứa bảng; cột: (tiêu đề, độ rộng, căn phải).</summary>
    public ModernGrid Grid(string title, int col, int row, params (string Header, float Weight, bool Right)[] cols)
    {
        var grid = new ModernGrid { AutoGenerateColumns = false };
        grid.RowTemplate.Height = 36;
        for (var i = 0; i < cols.Length; i++)
            grid.AddText("c" + i, cols[i].Header, cols[i].Weight, null,
                cols[i].Right ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.MiddleLeft);
        Card(title, grid, col, row);
        Grids.Add((title, grid));
        return grid;
    }

    /// <summary>Cho thẻ vừa thêm chiếm nhiều hàng.</summary>
    public void SpanLastRows(int rows)
    {
        if (last is null) return;
        while (body.RowCount < body.GetRow(last) + rows)
        {
            body.RowCount++;
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        }
        body.SetRowSpan(last, rows);
    }

    /// <summary>Đổi tiêu đề thẻ chứa control (bảng / biểu đồ) hoặc của chính thẻ.</summary>
    public static void SetTitle(Control cardOrContent, string title)
    {
        var card = cardOrContent as RoundedPanel ?? cardOrContent.Parent;
        if (card?.Controls.OfType<Label>().FirstOrDefault() is { } label) label.Text = title;
    }

    /// <summary>Cho thẻ vừa thêm chiếm nhiều cột.</summary>
    public void SpanLast(int columns)
    {
        if (last is not null) body.SetColumnSpan(last, columns);
    }

    public static void Fill(ModernGrid grid, IEnumerable<object?[]> rows)
    {
        // Bảng đã bị hủy / chưa có cột (trang đóng khi đang tải) → bỏ qua thay vì ném lỗi "No row can be added…".
        if (grid.IsDisposed || grid.ColumnCount == 0) return;
        grid.Rows.Clear();
        foreach (var row in rows) grid.Rows.Add(row.Select(v => v ?? "").ToArray());
    }
}
