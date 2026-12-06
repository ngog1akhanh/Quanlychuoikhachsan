using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// Tab "HĐ theo thời gian". API: v1/reports/invoice-stats/periods.
public sealed partial class ReportsPage
{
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
            total.Detail = J.MoneyVnd(J.Dec(data, "total"));
            rooms.Value = AppTheme.Money(J.Dec(data, "room_total"));
            rooms.Detail = J.MoneyVnd(J.Dec(data, "room_total"));
            services.Value = AppTheme.Money(J.Dec(data, "service_total"));
            services.Detail = J.MoneyVnd(J.Dec(data, "service_total"));
            expense.Value = AppTheme.Money(J.Dec(data, "expense_total"));
            expense.Note = "Tiền nhập hàng";
            expense.Detail = $"{J.MoneyVnd(J.Dec(data, "expense_total"))}\nHoàn tiền cho khách không tính là chi";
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
}
