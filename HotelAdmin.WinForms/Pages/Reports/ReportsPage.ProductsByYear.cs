using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// Tab "Sản phẩm theo năm". API: v1/reports/invoice-stats/products.
public sealed partial class ReportsPage
{
    // =====================================================================
    // 3. Tổng tiền về sản phẩm (dịch vụ + loại phòng) theo năm (hoặc quý / tháng)
    private ReportView ProductsByYear()
    {
        var r = new ReportView(2);
        // [SP-G1] Bộ lọc (kỳ / ngày / lựa chọn riêng của tab)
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
        // [SP-G2] Thẻ số (KPI) phía trên
        var totalKpi = r.Kpi("Tổng doanh thu sản phẩm", Glyph.Money, true);
        var roomKpi = r.Kpi("Tiền phòng (chưa VAT)", Glyph.Bed);
        var serviceKpi = r.Kpi("Doanh thu dịch vụ", Glyph.Shop);
        var topKpi = r.Kpi("Sản phẩm dẫn đầu", Glyph.Chart);
        var topTypeKpi = r.Kpi("Loại phòng doanh thu cao nhất", Glyph.Rooms);
        var countKpi = r.Kpi("Số sản phẩm có doanh thu", Glyph.Package);

        // Bấm thẻ "Sản phẩm dẫn đầu" / "Loại phòng doanh thu cao nhất" -> hộp thoại chi tiết
        List<ProductTotal> lastProducts = [];
        string[] lastLabels = [];
        var lastScope = "";
        void OpenDetail(bool roomsOnly)
        {
            if (lastProducts.Count == 0) return;
            if (roomsOnly && lastProducts.All(p => p.Kind != "LOAI_PHONG")) return;
            using var dlg = new ProductLeaderDialog(lastProducts, lastLabels, lastScope, roomsOnly);
            dlg.ShowDialog(FindForm());
        }
        topKpi.DetailRequested += (_, _) => OpenDetail(false);
        topTypeKpi.DetailRequested += (_, _) => OpenDetail(true);
        // [SP-G3] Biểu đồ
        var chart = MoneyChart();
        r.Card("Top 5 sản phẩm: doanh thu theo kỳ", chart, 0, 0);
        // [SP-G4] Bảng chi tiết
        var grid = r.Grid("Chi tiết theo kỳ", 1, 0, ("Kỳ", 70, false), ("Loại", 80, false), ("Sản phẩm", 150, false), ("Số lượng", 70, true), ("ĐVT", 50, false), ("Doanh thu", 110, true));
        // [SP-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 vẽ biểu đồ → G5.4 đổ bảng
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            var filter = ((Choice<string>)kind.SelectedItem!).Value;
            // [SP-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var data = await Stats("products", f.Query());
            if (IsDisposed) return;
            chart.FadeCurrent = !f.SameSpan;
            var labels = J.Items(data, "periods").Select(e => e.GetString() ?? "").ToArray();
            var rows = J.Items(data, "rows").Where(e => filter == "" || J.Str(e, "kind") == filter).ToList();
            var scope = f.Scope(labels);

            // [SP-G5.2] Đổ số vào thẻ
            totalKpi.Value = AppTheme.Money(rows.Sum(e => J.Dec(e, "amount")));
            totalKpi.Note = scope;
            totalKpi.Detail = J.MoneyVnd(rows.Sum(e => J.Dec(e, "amount")));
            // S-06: lọc "Chỉ dịch vụ" / "Chỉ loại phòng" áp luôn cho 2 thẻ Tiền phòng / Doanh thu dịch vụ.
            var roomTotal = filter == "DICH_VU" ? 0 : J.Dec(data, "room_total");
            var serviceTotal = filter == "LOAI_PHONG" ? 0 : J.Dec(data, "service_total");
            roomKpi.Value = AppTheme.Money(roomTotal);
            roomKpi.Note = filter == "DICH_VU" ? "Đang lọc chỉ dịch vụ" : "Dòng tiền phòng của hóa đơn, cộng theo loại phòng";
            roomKpi.Detail = J.MoneyVnd(roomTotal);
            serviceKpi.Value = AppTheme.Money(serviceTotal);
            serviceKpi.Note = filter == "LOAI_PHONG" ? "Đang lọc chỉ loại phòng" : "Hóa đơn dịch vụ đã lập";
            serviceKpi.Detail = J.MoneyVnd(serviceTotal);

            var products = rows.GroupBy(e => (Kind: J.Str(e, "kind"), Id: J.Long(e, "product_id")))
                .Select(g => (g.Key, Name: J.Str(g.First(), "name"), Total: g.Sum(e => J.Dec(e, "amount")),
                    ByPeriod: g.GroupBy(e => J.Str(e, "label")).ToDictionary(x => x.Key, x => (double)x.Sum(e => J.Dec(e, "amount")))))
                .OrderByDescending(x => x.Total).ToList();
            topKpi.Value = products.Count == 0 ? "—" : products[0].Name;
            topKpi.Note = products.Count == 0 ? "" : $"{AppTheme.Money(products[0].Total)} · {(products[0].Key.Kind == "LOAI_PHONG" ? "loại phòng" : "dịch vụ")}";
            topKpi.Detail = products.Count == 0 ? null : J.MoneyVnd(products[0].Total);
            var bestType = products.FirstOrDefault(p => p.Key.Kind == "LOAI_PHONG");
            topTypeKpi.Value = bestType.Name ?? "—";
            topTypeKpi.Note = bestType.Name is null ? "" : AppTheme.Money(bestType.Total);
            topTypeKpi.Detail = bestType.Name is null ? null : J.MoneyVnd(bestType.Total);
            lastScope = scope;
            lastLabels = labels;
            lastProducts = products.Select(p =>
            {
                var lines = rows.Where(e => J.Str(e, "kind") == p.Key.Kind && J.Long(e, "product_id") == p.Key.Id).ToList();
                return new ProductTotal(p.Key.Kind, p.Key.Id, p.Name, lines.Count == 0 ? "" : J.Str(lines[0], "unit"),
                    lines.Sum(e => J.Dec(e, "quantity")), p.Total, p.ByPeriod);
            }).ToList();
            countKpi.Value = products.Count.ToString();
            countKpi.Note = (filter == "" ? "Dịch vụ + loại phòng" : ((Choice<string>)kind.SelectedItem!).Text) + ", gộp theo " + choice.Text.ToLowerInvariant();

            // [SP-G5.3] Vẽ biểu đồ
            chart.SetData(labels,
                products.Take(5).Select((p, i) => new BarSeries(p.Name, SeriesPalette[i % SeriesPalette.Length], labels.Select(l => p.ByPeriod.GetValueOrDefault(l)).ToArray())).ToArray());

            // [SP-G5.4] Đổ bảng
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
