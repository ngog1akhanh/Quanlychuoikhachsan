using HotelAdmin.Controls;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// Tab "HĐ theo khách hàng" (mới 07/12/2026). API: v1/reports/invoice-stats/customers.
public sealed partial class ReportsPage
{
    // =====================================================================
    // 2b. Tổng tiền hóa đơn theo khách hàng (khách của booking) theo tháng / quý / năm – xếp hạng Top 5 / Top 10 / Tất cả
    private ReportView InvoicesByCustomer()
    {
        var r = new ReportView(2);
        // [KH-G1] Bộ lọc (kỳ, mặc định quý của năm hiện hành) + Hiển thị
        var f = AddPeriodFilter(r, 0, false,
            new Choice<string>("Quý", "quarter"),
            new Choice<string>("Tháng", "month"),
            new Choice<string>("Năm (so sánh các năm)", "year"));
        // [KH-G2] Thẻ số (KPI) phía trên
        var total = r.Kpi("Tổng tiền hóa đơn", Glyph.Money, true);
        var rooms = r.Kpi("Hóa đơn phòng", Glyph.Bed);
        var services = r.Kpi("Hóa đơn dịch vụ", Glyph.Shop);
        var people = r.Kpi("Khách có hóa đơn", Glyph.People);
        var top = r.Kpi("Khách hàng dẫn đầu", Glyph.User);
        var count = r.Kpi("Số hóa đơn", Glyph.Card);
        // [KH-G3] [KH-G4] Biểu đồ top 5 (trái) + bảng xếp hạng theo kỳ (phải) + ô "Hiển thị"
        var ranking = AddRanking(r, "Tổng tiền hóa đơn của khách hàng theo kỳ (top 5)", "Chi tiết theo kỳ", "khách hàng");
        r.AddFilter(Inputs.Caption("Tính theo khách hàng của booking; gồm hóa đơn phòng và hóa đơn dịch vụ đã lập (bỏ nháp, đã hủy).",
            AppTheme.Small, AppTheme.TextMuted));
        // [KH-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 + G5.4 vẽ biểu đồ và bảng
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            // [KH-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var data = await Stats("customers", f.Query());
            if (IsDisposed) return;
            var labels = J.Items(data, "periods").Select(e => e.GetString() ?? "").ToArray();
            var customers = J.Items(data, "customers");
            var rows = J.Items(data, "rows");
            var scope = f.Scope(labels);

            // [KH-G5.2] Đổ số vào thẻ
            var sum = customers.Sum(e => J.Dec(e, "total"));
            total.Value = AppTheme.Money(sum);
            total.Note = scope;
            total.Detail = J.MoneyVnd(sum);
            rooms.Value = AppTheme.Money(customers.Sum(e => J.Dec(e, "room_total")));
            rooms.Detail = J.MoneyVnd(customers.Sum(e => J.Dec(e, "room_total")));
            services.Value = AppTheme.Money(customers.Sum(e => J.Dec(e, "service_total")));
            services.Detail = J.MoneyVnd(customers.Sum(e => J.Dec(e, "service_total")));
            people.Value = customers.Count.ToString("#,0");
            people.Note = "có hóa đơn đã lập trong kỳ";
            top.Value = customers.Count == 0 ? "—" : J.Str(customers[0], "customer_name");
            top.Note = customers.Count == 0 ? "" : $"{J.MoneyVnd(J.Dec(customers[0], "total"))} · {J.Int(customers[0], "invoice_count"):#,0} HĐ";
            count.Value = customers.Sum(e => J.Int(e, "invoice_count")).ToString("#,0");
            count.Note = "gộp theo " + choice.Text.ToLowerInvariant();

            // [KH-G5.3] [KH-G5.4] Mỗi khách một dòng (API đã sắp giảm dần theo tổng tiền)
            ranking.SetData(labels, customers.Select(c =>
            {
                var id = J.Long(c, "customer_id");
                var mine = rows.Where(e => J.Long(e, "customer_id") == id);
                return new RankItem("KH:" + id, J.Str(c, "customer_name"),
                    $"{J.Str(c, "customer_code")} · {J.Int(c, "invoice_count"):#,0} HĐ · phòng {AppTheme.Money(J.Dec(c, "room_total"))} · DV {AppTheme.Money(J.Dec(c, "service_total"))}",
                    ByLabel(labels, mine.Select(e => (J.Str(e, "label"), J.Dec(e, "total")))), J.Dec(c, "total"));
            }).ToList());
            r.ExportTitle = $"Tổng tiền hóa đơn theo khách hàng, theo {choice.Text.ToLowerInvariant()}, {scope}";
        };
        return r;
    }
}
