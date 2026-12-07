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
    // Thu = hóa đơn phòng + hóa đơn dịch vụ đã lập + phí hủy / cọc giữ (cọc không hoàn của booking hủy / không đến);
    // Chi = phiếu nhập hàng đã xác nhận (tiền hoàn cho khách không phải chi phí);
    // Tiền đã thu = thanh toán + cọc nhận − tiền đã hoàn cho khách.
    private ReportView Revenue()
    {
        var r = new ReportView(2);
        // [DT-G1] Bộ lọc (kỳ / ngày / lựa chọn riêng của tab)
        var f = AddPeriodFilter(r, 0,
            new Choice<string>("Tháng", "month"),
            new Choice<string>("Quý", "quarter"),
            new Choice<string>("Năm (so sánh các năm)", "year"));
        // [DT-G2] Thẻ số (KPI) phía trên
        var total = r.Kpi("Tổng doanh thu", Glyph.Money, true);
        var rooms = r.Kpi("Doanh thu phòng", Glyph.Bed);
        var services = r.Kpi("Doanh thu dịch vụ", Glyph.Shop);
        var expense = r.Kpi("Tổng tiền chi", Glyph.ArrowOut);
        var profit = r.Kpi("Chênh lệch thu – chi", Glyph.Calculator);
        var collected = r.Kpi("Tiền đã thu", Glyph.Card);
        // [DT-G3] Biểu đồ
        var chart = MoneyChart();
        r.Card("Doanh thu và tiền chi theo kỳ (hóa đơn đã lập + phí hủy / cọc giữ; chi = nhập hàng)", chart, 0, 0);
        // [DT-G4] Bảng chi tiết
        var grid = r.Grid("Chi tiết theo kỳ", 1, 0, ("Kỳ", 70, false), ("DT phòng", 95, true), ("DT dịch vụ", 90, true),
            ("Phí hủy / cọc giữ", 95, true), ("Tổng doanh thu", 100, true), ("Chi nhập hàng", 95, true), ("Thu – chi", 100, true));
        // [DT-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 vẽ biểu đồ → G5.4 đổ bảng
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            // [DT-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var data = await Stats("revenue", f.Query());
            if (IsDisposed) return;
            chart.FadeCurrent = !f.SameSpan;
            var periods = J.Items(data, "periods");
            var labels = periods.Select(e => J.Str(e, "label")).ToList();
            var scope = f.Scope(labels);

            var retained = J.Dec(data, "retained_deposit");
            // [DT-G5.2] Đổ số vào thẻ
            total.Value = AppTheme.Money(J.Dec(data, "revenue"));
            total.Note = scope;
            total.Detail = $"{J.MoneyVnd(J.Dec(data, "revenue"))}\nGồm phí hủy / cọc giữ: {J.MoneyVnd(retained)}";
            rooms.Value = AppTheme.Money(J.Dec(data, "room_revenue"));
            rooms.Detail = J.MoneyVnd(J.Dec(data, "room_revenue"));
            services.Value = AppTheme.Money(J.Dec(data, "service_revenue"));
            services.Detail = J.MoneyVnd(J.Dec(data, "service_revenue"));
            expense.Value = AppTheme.Money(J.Dec(data, "expense"));
            expense.Note = $"nhập hàng · {J.Int(data, "purchase_count"):#,0} phiếu";
            expense.Detail = $"{J.MoneyVnd(J.Dec(data, "expense"))}\nHoàn tiền cho khách ({J.MoneyVnd(J.Dec(data, "refund_expense"))}) không tính là chi";
            profit.Value = AppTheme.Money(J.Dec(data, "profit"));
            profit.Note = J.Dec(data, "revenue") == 0 ? "" : $"{J.Dec(data, "profit") * 100 / J.Dec(data, "revenue"):0.#}% doanh thu";
            profit.Detail = J.MoneyVnd(J.Dec(data, "profit"));
            collected.Value = AppTheme.Money(J.Dec(data, "collected"));
            collected.Note = "thanh toán + cọc nhận − tiền hoàn";
            collected.Detail = $"{J.MoneyVnd(J.Dec(data, "collected"))}\nCọc nhận: {J.MoneyVnd(J.Dec(data, "deposits_received"))} · đã hoàn: {J.MoneyVnd(J.Dec(data, "refund_expense"))}";

            // [DT-G5.3] Vẽ biểu đồ
            chart.SetData(labels.ToArray(),
                new BarSeries("Phòng", AppTheme.LimeDark, periods.Select(e => (double)J.Dec(e, "room_revenue")).ToArray()),
                new BarSeries("Dịch vụ", AppTheme.MintDark, periods.Select(e => (double)J.Dec(e, "service_revenue")).ToArray()),
                new BarSeries("Tiền chi", ExpenseColor, periods.Select(e => (double)J.Dec(e, "expense")).ToArray()));
            // [DT-G5.4] Đổ bảng
            ReportView.Fill(grid, periods.Select(e => new object?[]
            {
                J.Str(e, "label"), J.Money(J.Dec(e, "room_revenue")), J.Money(J.Dec(e, "service_revenue")),
                J.Money(J.Dec(e, "retained_deposit")), J.Money(J.Dec(e, "revenue")), J.Money(J.Dec(e, "expense")), J.Money(J.Dec(e, "profit"))
            }).Append(new object?[]
            {
                "Tổng cộng", J.Money(J.Dec(data, "room_revenue")), J.Money(J.Dec(data, "service_revenue")),
                J.Money(retained), J.Money(J.Dec(data, "revenue")), J.Money(J.Dec(data, "expense")), J.Money(J.Dec(data, "profit"))
            }));
            r.ExportTitle = $"Doanh thu và tiền chi theo {choice.Text.ToLowerInvariant()}, {scope}";
        };
        return r;
    }
}
