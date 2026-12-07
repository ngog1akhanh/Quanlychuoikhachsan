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

// Tab "Khách hàng". API: v1/reports/customers.
public sealed partial class ReportsPage
{
    // =====================================================================
    // Khách hàng: trái = donut khách mới / quay lại + cột ngang top 5 khách chi tiêu; phải = bảng chỉ tiêu.
    private ReportView Customers()
    {
        var r = new ReportView(2);
        // [KH-G1] Bộ lọc (kỳ / ngày / lựa chọn riêng của tab)
        var f = AddPeriodFilter(r, 0);
        // [KH-G2] Thẻ số (KPI) phía trên
        var guests = r.Kpi("Khách lưu trú", Glyph.People, true);
        var returning = r.Kpi("Khách quay lại", Glyph.Refresh);
        var profiles = r.Kpi("Hồ sơ mới", Glyph.User);
        var rating = r.Kpi("Điểm đánh giá TB", Glyph.Check);
        // [KH-G3] Biểu đồ
        var donut = new DonutChart { Dock = DockStyle.Fill, CenterTitle = "Khách" };
        r.Card("Khách mới và khách quay lại", donut, 0, 0);
        var spenders = new HBarChart { Dock = DockStyle.Fill, BarColor = AppTheme.MintDark, Format = v => AppTheme.Money((decimal)v) };
        r.Card("Top 5 khách chi tiêu (hóa đơn đã lập trong kỳ)", spenders, 0, 1);
        // [KH-G4] Bảng chi tiết
        var grid = r.Grid("Chỉ tiêu khách hàng", 1, 0, ("Chỉ tiêu", 140, false), ("Giá trị", 80, true));
        r.SpanLastRows(2);
        // [KH-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 vẽ biểu đồ → G5.4 đổ bảng
        r.Loader = async () =>
        {
            if (!ValidRange(f)) return;
            // [KH-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var d = await Report(f, "customers");
            if (r.IsDisposed) return;
            // [KH-G5.2] Đổ số vào thẻ
            guests.Value = J.Int(d, "guests").ToString("#,0");
            guests.Note = f.DateScope;
            returning.Value = J.Int(d, "returning").ToString("#,0");
            returning.Note = J.Int(d, "guests") == 0 ? "" : $"{J.Int(d, "returning") * 100.0 / J.Int(d, "guests"):0.#}% số khách";
            profiles.Value = J.Int(d, "new_profiles").ToString("#,0");
            rating.Value = J.Int(d, "reviews") == 0 ? "—" : $"{J.Dec(d, "average_rating"):0.0}/5";
            rating.Note = $"{J.Int(d, "reviews")} đánh giá";
            // [KH-G5.3] Vẽ biểu đồ
            donut.SetData([new ChartSegment("Lần đầu", J.Int(d, "first_time"), AppTheme.LimeDark), new ChartSegment("Quay lại", J.Int(d, "returning"), AppTheme.MintDark)]);
            donut.CenterValue = J.Int(d, "guests").ToString();
            spenders.SetData(J.Items(d, "top_spenders").Select(e => (J.Str(e, "name"), (double)J.Dec(e, "amount"))));
            // [KH-G5.4] Đổ bảng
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
}
