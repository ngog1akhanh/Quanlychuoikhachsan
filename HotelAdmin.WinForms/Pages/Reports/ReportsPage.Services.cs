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
}
