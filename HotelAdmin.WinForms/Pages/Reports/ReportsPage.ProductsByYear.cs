using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// Tab "Sản phẩm" (trước 07/12/2026 tên "Sản phẩm theo năm"; đã gộp luôn tab "Dịch vụ"). API: v1/reports/invoice-stats/products.
public sealed partial class ReportsPage
{
    // =====================================================================
    // 3. Tổng tiền bán sản phẩm (loại phòng + dịch vụ) theo tháng / quý / năm – xếp hạng Top 5 / Top 10 / Tất cả
    private ReportView ProductsByYear()
    {
        var r = new ReportView(2);
        // [SP-G1] Bộ lọc: kỳ (mặc định quý của năm hiện hành, không có "Gồm kỳ hiện tại" / "So sánh cùng kỳ") + Sản phẩm + Hiển thị
        var f = AddPeriodFilter(r, 0, false,
            new Choice<string>("Quý", "quarter"),
            new Choice<string>("Tháng", "month"),
            new Choice<string>("Năm (so sánh các năm)", "year"));
        var kind = Inputs.Combo([
            new Choice<string>("Tất cả", ""),
            new Choice<string>("Chỉ loại phòng", "LOAI_PHONG"),
            new Choice<string>("Chỉ dịch vụ", "DICH_VU")]);
        kind.Width = 160;
        r.AddFilter(Inputs.Caption("Sản phẩm", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(kind);
        kind.SelectionChangeCommitted += async (_, _) => await r.ReloadAsync();
        // [SP-G2] Thẻ số (KPI) phía trên
        var totalKpi = r.Kpi("Tổng doanh thu sản phẩm", Glyph.Money, true);
        var roomKpi = r.Kpi("Tiền phòng (chưa VAT)", Glyph.Bed);
        var serviceKpi = r.Kpi("Doanh thu dịch vụ", Glyph.Shop);
        var topKpi = r.Kpi("Sản phẩm dẫn đầu", Glyph.Chart);
        var countKpi = r.Kpi("Số sản phẩm có doanh thu", Glyph.Package);

        // Bấm thẻ "Sản phẩm dẫn đầu" -> hộp thoại chi tiết
        List<ProductTotal> lastProducts = [];
        string[] lastLabels = [];
        var lastScope = "";
        topKpi.DetailRequested += (_, _) =>
        {
            if (lastProducts.Count == 0) return;
            using var dlg = new ProductLeaderDialog(lastProducts, lastLabels, lastScope, false);
            dlg.ShowDialog(FindForm());
        };
        // [SP-G3] [SP-G4] Biểu đồ top 5 (trái) + bảng xếp hạng theo kỳ (phải) + ô "Hiển thị"
        var ranking = AddRanking(r, "Top 5 sản phẩm: doanh thu theo kỳ", "Chi tiết theo kỳ", "sản phẩm");
        // [SP-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 + G5.4 vẽ biểu đồ và bảng
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            var filter = ((Choice<string>)kind.SelectedItem!).Value;
            // [SP-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var data = await Stats("products", f.Query());
            if (IsDisposed) return;
            var labels = J.Items(data, "periods").Select(e => e.GetString() ?? "").ToArray();
            var rows = J.Items(data, "rows").Where(e => filter == "" || J.Str(e, "kind") == filter).ToList();
            var scope = f.Scope(labels);

            // [SP-G5.2] Đổ số vào thẻ
            totalKpi.Value = AppTheme.Money(rows.Sum(e => J.Dec(e, "amount")));
            totalKpi.Note = scope;
            totalKpi.Detail = J.MoneyVnd(rows.Sum(e => J.Dec(e, "amount")));
            // Lọc "Chỉ dịch vụ" / "Chỉ loại phòng" áp luôn cho 2 thẻ Tiền phòng / Doanh thu dịch vụ.
            var roomTotal = filter == "DICH_VU" ? 0 : J.Dec(data, "room_total");
            var serviceTotal = filter == "LOAI_PHONG" ? 0 : J.Dec(data, "service_total");
            roomKpi.Value = AppTheme.Money(roomTotal);
            roomKpi.Note = filter == "DICH_VU" ? "Đang lọc chỉ dịch vụ" : "Dòng tiền phòng của hóa đơn, cộng theo loại phòng";
            roomKpi.Detail = J.MoneyVnd(roomTotal);
            serviceKpi.Value = AppTheme.Money(serviceTotal);
            serviceKpi.Note = filter == "LOAI_PHONG" ? "Đang lọc chỉ loại phòng" : "Hóa đơn dịch vụ đã lập";
            serviceKpi.Detail = J.MoneyVnd(serviceTotal);

            // Gộp các dòng (kỳ × sản phẩm) của API thành từng sản phẩm, sắp giảm dần theo doanh thu cả khoảng
            var products = rows.GroupBy(e => (Kind: J.Str(e, "kind"), Id: J.Long(e, "product_id")))
                .Select(g => new
                {
                    g.Key, Name = J.Str(g.First(), "name"), Unit = J.Str(g.First(), "unit"),
                    Quantity = g.Sum(e => J.Dec(e, "quantity")), Total = g.Sum(e => J.Dec(e, "amount")),
                    Values = ByLabel(labels, g.Select(e => (J.Str(e, "label"), J.Dec(e, "amount"))))
                })
                .OrderByDescending(x => x.Total).ToList();
            topKpi.Value = products.Count == 0 ? "—" : products[0].Name;
            topKpi.Note = products.Count == 0 ? "" : $"{AppTheme.Money(products[0].Total)} · {(products[0].Key.Kind == "LOAI_PHONG" ? "loại phòng" : "dịch vụ")}";
            topKpi.Detail = products.Count == 0 ? null : J.MoneyVnd(products[0].Total);
            lastScope = scope;
            lastLabels = labels;
            lastProducts = products.Select(p => new ProductTotal(p.Key.Kind, p.Key.Id, p.Name, p.Unit, p.Quantity, p.Total,
                labels.Select((l, i) => (l, i)).ToDictionary(x => x.l, x => (double)p.Values[x.i]))).ToList();
            countKpi.Value = products.Count.ToString();
            countKpi.Note = ((Choice<string>)kind.SelectedItem!).Text + ", gộp theo " + choice.Text.ToLowerInvariant();

            // [SP-G5.3] [SP-G5.4] Biểu đồ + bảng xếp hạng
            ranking.SetData(labels, products.Select(p => new RankItem($"{p.Key.Kind}:{p.Key.Id}", p.Name,
                $"{(p.Key.Kind == "LOAI_PHONG" ? "Loại phòng" : "Dịch vụ")} · Đã bán {J.Qty(p.Quantity)} {p.Unit}".TrimEnd(),
                p.Values, p.Total)).ToList());
            r.ExportTitle = $"Doanh thu theo sản phẩm theo {choice.Text.ToLowerInvariant()}, {scope}";
        };
        return r;
    }
}
