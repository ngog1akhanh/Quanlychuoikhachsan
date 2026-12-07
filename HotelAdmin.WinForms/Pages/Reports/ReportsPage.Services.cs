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

// Tab "Dịch vụ". API: v1/reports/services.
public sealed partial class ReportsPage
{
    // =====================================================================
    // Dịch vụ: trái = cột ngang top dịch vụ; phải = bảng chi tiết có dòng "Tổng cộng".
    private ReportView Services()
    {
        var r = new ReportView(2);
        // [DV-G1] Bộ lọc (kỳ / ngày / lựa chọn riêng của tab)
        var f = AddPeriodFilter(r, 0);
        // [DV-G2] Thẻ số (KPI) phía trên
        var amount = r.Kpi("Doanh thu dịch vụ", Glyph.Shop, true);
        var requests = r.Kpi("Lượt phục vụ", Glyph.Check);
        var top = r.Kpi("Dịch vụ dẫn đầu", Glyph.Chart);
        // [DV-G3] Biểu đồ
        var chart = new HBarChart { Dock = DockStyle.Fill, Format = v => AppTheme.Money((decimal)v) };
        r.Card("Top 10 dịch vụ theo doanh thu", chart, 0, 0);
        // [DV-G4] Bảng chi tiết
        var grid = r.Grid("Chi tiết dịch vụ đã phục vụ", 1, 0, ("Dịch vụ", 140, false), ("Lượt", 50, true), ("Số lượng", 60, true), ("Doanh thu", 90, true));
        // [DV-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 vẽ biểu đồ → G5.4 đổ bảng
        r.Loader = async () =>
        {
            if (!ValidRange(f)) return;
            // [DV-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var rows = J.Items(await Report(f, "services"));
            if (r.IsDisposed) return;
            // [DV-G5.2] Đổ số vào thẻ
            amount.Value = AppTheme.Money(rows.Sum(e => J.Dec(e, "amount")));
            amount.Note = f.DateScope;
            requests.Value = rows.Sum(e => J.Int(e, "requests")).ToString("#,0");
            top.Value = rows.Count == 0 ? "—" : J.Str(rows[0], "name");
            top.Note = rows.Count == 0 ? "" : AppTheme.Money(J.Dec(rows[0], "amount"));
            // [DV-G5.3] Vẽ biểu đồ
            chart.SetData(rows.Take(10).Select(e => (J.Str(e, "name"), (double)J.Dec(e, "amount"))));
            // [DV-G5.4] Đổ bảng
            ReportView.Fill(grid, rows.Select(e => new object?[] { J.Str(e, "name"), J.Int(e, "requests"), J.Qty(J.Dec(e, "quantity")), J.Money(J.Dec(e, "amount")) })
                .Append(new object?[] { "Tổng cộng", rows.Sum(e => J.Int(e, "requests")), "", J.Money(rows.Sum(e => J.Dec(e, "amount"))) }));
            r.ExportTitle = "Dịch vụ đã phục vụ, " + f.DateScope;
        };
        return r;
    }
}
