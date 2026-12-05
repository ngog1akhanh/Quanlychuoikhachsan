using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// Tab "Doanh thu". API: v1/reports/invoice-stats/revenue.
public sealed partial class ReportsPage
{
    // =====================================================================
    // 0. Doanh thu – chi theo kỳ
    // Thu = hóa đơn phòng + hóa đơn dịch vụ đã lập; Chi = phiếu nhập hàng đã xác nhận + phiếu hoàn lại tiền thanh toán (hoàn cọc không tính là chi vì cọc chưa là doanh thu).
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
        r.Card("Doanh thu và tiền chi theo kỳ (hóa đơn đã lập; chi = nhập hàng + hoàn tiền thanh toán)", chart, 0, 0);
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
            total.Detail = J.MoneyVnd(J.Dec(data, "revenue"));
            total.Note = scope;
            rooms.Value = AppTheme.Money(J.Dec(data, "room_revenue"));
            rooms.Detail = J.MoneyVnd(J.Dec(data, "room_revenue"));
            services.Value = AppTheme.Money(J.Dec(data, "service_revenue"));
            services.Detail = J.MoneyVnd(J.Dec(data, "service_revenue"));
            expense.Value = AppTheme.Money(J.Dec(data, "expense"));
            expense.Detail = J.MoneyVnd(J.Dec(data, "expense"));
            expense.Note = $"nhập hàng {AppTheme.Money(J.Dec(data, "purchase_expense"))} · hoàn tiền {AppTheme.Money(J.Dec(data, "refund_expense"))}";
            profit.Value = AppTheme.Money(J.Dec(data, "profit"));
            profit.Detail = J.MoneyVnd(J.Dec(data, "profit"));
            profit.Note = J.Dec(data, "revenue") == 0 ? "" : $"{J.Dec(data, "profit") * 100 / J.Dec(data, "revenue"):0.#}% doanh thu";
            collected.Value = AppTheme.Money(J.Dec(data, "collected"));
            collected.Detail = J.MoneyVnd(J.Dec(data, "collected"));
            collected.Note = "thanh toán + tiền cọc nhận − tiền đã hoàn";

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
}
