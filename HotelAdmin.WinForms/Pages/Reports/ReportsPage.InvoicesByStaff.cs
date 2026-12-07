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
    // 2. Tổng tiền hóa đơn theo nhân viên theo tháng / quý / năm – xếp hạng Top 5 / Top 10 / Tất cả
    private ReportView InvoicesByStaff()
    {
        var r = new ReportView(2);
        // [NV-G1] Bộ lọc (kỳ, mặc định quý của năm hiện hành; không có "Gồm kỳ hiện tại" / "So sánh cùng kỳ") + Hiển thị
        var f = AddPeriodFilter(r, 0, false,
            new Choice<string>("Quý", "quarter"),
            new Choice<string>("Tháng", "month"),
            new Choice<string>("Năm (so sánh các năm)", "year"));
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
        // [NV-G3] [NV-G4] Biểu đồ top 5 (trái) + bảng xếp hạng theo kỳ (phải) + ô "Hiển thị"
        var ranking = AddRanking(r, "Tổng tiền hóa đơn của nhân viên theo kỳ (top 5)", "Chi tiết theo kỳ", "nhân viên");
        r.AddFilter(Inputs.Caption("Tính theo nhân viên LẬP hóa đơn (thường là lễ tân / thu ngân); chỉ hiện người có lập hóa đơn trong kỳ.",
            AppTheme.Small, AppTheme.TextMuted));
        // [NV-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 + G5.4 vẽ biểu đồ và bảng
        r.Loader = async () =>
        {
            if (!Valid(f)) return;
            var choice = f.Group;
            // [NV-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var data = await Stats("staff", f.Query());
            if (IsDisposed) return;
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

            // [NV-G5.3] [NV-G5.4] Mỗi nhân viên một dòng (API đã sắp giảm dần theo tổng tiền)
            ranking.SetData(labels, staff.Select(s =>
            {
                var id = J.Str(s, "employee_id");
                var mine = rows.Where(e => J.Str(e, "employee_id") == id);
                return new RankItem("NV:" + id, J.Str(s, "employee_name"),
                    $"{J.Str(s, "employee_code")} · {J.Int(s, "invoice_count"):#,0} HĐ · phòng {AppTheme.Money(J.Dec(s, "room_total"))} · DV {AppTheme.Money(J.Dec(s, "service_total"))}",
                    ByLabel(labels, mine.Select(e => (J.Str(e, "label"), J.Dec(e, "total")))), J.Dec(s, "total"));
            }).ToList());
            r.ExportTitle = $"Tổng tiền hóa đơn theo nhân viên, theo {choice.Text.ToLowerInvariant()}, {scope}";
        };
        return r;
    }
}
