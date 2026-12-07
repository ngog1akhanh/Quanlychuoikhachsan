using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// Tab "HĐ theo nhân viên". API: v1/reports/invoice-stats/staff.
public sealed partial class ReportsPage
{
    // =====================================================================
    // 2. Tổng tiền hóa đơn theo nhân viên theo tháng / quý / năm
    private ReportView InvoicesByStaff()
    {
        var r = new ReportView(2);
        // [NV-G1] Bộ lọc (kỳ / ngày / lựa chọn riêng của tab)
        var f = AddPeriodFilter(r, 0,
            new Choice<string>("Tháng", "month"),
            new Choice<string>("Quý", "quarter"),
            new Choice<string>("Năm (so sánh các năm)", "year"));
        r.AddFilter(Inputs.Caption("Tính theo nhân viên LẬP hóa đơn (thường là lễ tân / thu ngân); chỉ hiện người có lập hóa đơn trong kỳ.",
            AppTheme.Small, AppTheme.TextMuted));
        // [NV-G2] Thẻ số (KPI) phía trên
        var total = r.Kpi("Tổng tiền hóa đơn", Glyph.Money, true);
        var rooms = r.Kpi("Hóa đơn phòng", Glyph.Bed);
        var services = r.Kpi("Hóa đơn dịch vụ", Glyph.Shop);
        var people = r.Kpi("Nhân viên lập HĐ", Glyph.People);
        var top = r.Kpi("Nhân viên dẫn đầu", Glyph.User);
        var count = r.Kpi("Số hóa đơn", Glyph.Card);

        // Bấm thẻ "Nhân viên dẫn đầu" -> hộp thoại chi tiết (dữ liệu của lần xem gần nhất)
        List<StaffTotal> lastStaff = [];
        var lastScope = "";
        top.DetailRequested += (_, _) =>
        {
            if (lastStaff.Count == 0) return;
            using var dlg = new StaffLeaderDialog(Api, lastStaff, lastScope);
            dlg.ShowDialog(FindForm());
        };
        // [NV-G3] Biểu đồ
        var chart = MoneyChart();
        r.Card("Tổng tiền hóa đơn của từng nhân viên theo kỳ", chart, 0, 0);
        // [NV-G4] Bảng chi tiết
        var grid = r.Grid("Chi tiết theo kỳ", 1, 0, ("Kỳ", 70, false), ("Nhân viên", 130, false), ("Số HĐ", 50, true),
            ("HĐ phòng", 95, true), ("HĐ dịch vụ", 90, true), ("Tổng tiền", 100, true));
        // [NV-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 vẽ biểu đồ → G5.4 đổ bảng
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            // [NV-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var data = await Stats("staff", f.Query());
            if (IsDisposed) return;
            chart.FadeCurrent = !f.SameSpan;
            var labels = J.Items(data, "periods").Select(e => e.GetString() ?? "").ToArray();
            var staff = J.Items(data, "staff");
            var rows = J.Items(data, "rows");
            var scope = f.Scope(labels);

            // [NV-G5.2] Đổ số vào thẻ
            total.Value = AppTheme.Money(staff.Sum(e => J.Dec(e, "total")));
            total.Note = scope;
            total.Detail = J.MoneyVnd(staff.Sum(e => J.Dec(e, "total")));
            rooms.Value = AppTheme.Money(rows.Sum(e => J.Dec(e, "room_total")));
            rooms.Detail = J.MoneyVnd(rows.Sum(e => J.Dec(e, "room_total")));
            services.Value = AppTheme.Money(rows.Sum(e => J.Dec(e, "service_total")));
            services.Detail = J.MoneyVnd(rows.Sum(e => J.Dec(e, "service_total")));
            people.Value = staff.Count.ToString();
            people.Note = "có lập hóa đơn trong kỳ";
            top.Value = staff.Count == 0 ? "—" : J.Str(staff[0], "employee_name");
            top.Note = staff.Count == 0 ? "" : $"{J.MoneyVnd(J.Dec(staff[0], "total"))} · {J.Int(staff[0], "invoice_count"):#,0} HĐ";
            lastScope = scope;
            lastStaff = staff.Select(e => new StaffTotal(
                J.Long(e, "employee_id") is var id and > 0 ? id : (long?)null,
                J.Str(e, "employee_code"), J.Str(e, "employee_name"), J.Int(e, "invoice_count"),
                J.Dec(e, "room_total"), J.Dec(e, "service_total"), J.Dec(e, "total"))).ToList();
            count.Value = staff.Sum(e => J.Int(e, "invoice_count")).ToString("#,0");
            count.Note = "gộp theo " + choice.Text.ToLowerInvariant();

            // Mỗi nhân viên một cột màu trong từng kỳ
            var series = staff.Select((s, i) =>
            {
                var id = J.Str(s, "employee_id");
                var byLabel = rows.Where(e => J.Str(e, "employee_id") == id).ToDictionary(e => J.Str(e, "label"), e => (double)J.Dec(e, "total"));
                return new BarSeries(J.Str(s, "employee_name"), SeriesPalette[i % SeriesPalette.Length], labels.Select(l => byLabel.GetValueOrDefault(l)).ToArray());
            }).ToArray();
            // [NV-G5.3] Vẽ biểu đồ
            chart.SetData(labels, series);

            // Từng kỳ × nhân viên, sau đó tổng của từng nhân viên và tổng cộng (như dòng "Tổng cộng" của HĐ theo thời gian).
            // [NV-G5.4] Đổ bảng
            ReportView.Fill(grid, rows.Select(e => new object?[]
            {
                J.Str(e, "label"), J.Str(e, "employee_name"), J.Int(e, "invoice_count"), J.Money(J.Dec(e, "room_total")), J.Money(J.Dec(e, "service_total")), J.Money(J.Dec(e, "total"))
            }).Concat(staff.Select(e => new object?[]
            {
                "Tổng", J.Str(e, "employee_name"), J.Int(e, "invoice_count"), J.Money(J.Dec(e, "room_total")), J.Money(J.Dec(e, "service_total")), J.Money(J.Dec(e, "total"))
            })).Append(new object?[]
            {
                "Tổng cộng", $"{staff.Count} nhân viên", staff.Sum(e => J.Int(e, "invoice_count")),
                J.Money(rows.Sum(e => J.Dec(e, "room_total"))), J.Money(rows.Sum(e => J.Dec(e, "service_total"))), J.Money(staff.Sum(e => J.Dec(e, "total")))
            }));
            r.ExportTitle = $"Tổng tiền hóa đơn theo nhân viên, theo {choice.Text.ToLowerInvariant()}, {scope}";
        };
        return r;
    }
}
