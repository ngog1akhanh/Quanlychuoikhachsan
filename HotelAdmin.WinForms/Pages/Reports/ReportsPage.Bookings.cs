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

// Tab "Đặt phòng & công suất". API: v1/reports/bookings, v1/reports/occupancy, v1/reports/occupancy-periods.
public sealed partial class ReportsPage
{
    // =====================================================================
    // Đặt phòng & công suất: trái = donut trạng thái + cột công suất theo kỳ; phải = bảng trạng thái, công suất, yêu cầu hủy.
    private ReportView Bookings()
    {
        var r = new ReportView(2);
        // [DP-G1] Bộ lọc (kỳ / ngày / lựa chọn riêng của tab)
        var f = AddPeriodFilter(r, 0);
        // [DP-G2] Thẻ số (KPI) phía trên
        var occupancy = r.Kpi("Công suất phòng", Glyph.Rooms, true);
        var adr = r.Kpi("ADR (giá TB/đêm)", Glyph.Money);
        var revpar = r.Kpi("RevPAR", Glyph.Chart);
        var deposits = r.Kpi("Cọc thu / hoàn", Glyph.Card);
        // [DP-G3] Biểu đồ
        var donut = new DonutChart { Dock = DockStyle.Fill, CenterTitle = "Booking" };
        r.Card("Booking tạo trong kỳ theo trạng thái", donut, 0, 0);
        var occChart = new BarChart { Dock = DockStyle.Fill, FixedMax = 100, Format = v => $"{v:0.#}%" };
        var occCard = r.Card("Công suất phòng theo kỳ", occChart, 0, 1, rowSpan: 2);
        // [DP-G4] Bảng chi tiết
        var statuses = r.Grid("Chi tiết theo trạng thái", 1, 0, ("Trạng thái", 110, false), ("Số booking", 60, true), ("Giá trị", 90, true));
        var occ = r.Grid("Công suất", 1, 1, ("Chỉ tiêu", 120, false), ("Giá trị", 90, true));
        var cancels = r.Grid("Yêu cầu hủy trong kỳ", 1, 2, ("Trạng thái", 110, false), ("Số yêu cầu", 60, true), ("Hoàn đã duyệt", 90, true));
        // [DP-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 vẽ biểu đồ → G5.4 đổ bảng
        r.Loader = async () =>
        {
            if (!ValidRange(f)) return;
            var (from, to) = f.Dates;
            // [DP-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var data = await Report(f, "bookings");
            var o = await Api.GetOccupancyAsync(from, to);
            var group = OccupancyGroup(from, to);
            var periods = await Api.GetJsonAsync(ApiClient.Url("v1/reports/occupancy-periods", ("from", from), ("to", to), ("groupBy", group)));
            if (r.IsDisposed) return;

            var rows = J.Items(data, "bookings");
            var palette = new[] { AppTheme.LimeDark, AppTheme.MintDark, ColorTranslator.FromHtml("#9DB8F2"), ColorTranslator.FromHtml("#F5D86B"),
                ColorTranslator.FromHtml("#F2A3A3"), AppTheme.Sage, ColorTranslator.FromHtml("#D9DDD6") };
            // [DP-G5.3] Vẽ biểu đồ
            donut.SetData(rows.Select((e, i) => new ChartSegment(Labels.Of(J.Str(e, "status")), J.Int(e, "count"), palette[i % palette.Length])));
            donut.CenterValue = rows.Sum(e => J.Int(e, "count")).ToString();
            // [DP-G5.4] Đổ bảng
            ReportView.Fill(statuses, rows.Select(e => new object?[] { Labels.Of(J.Str(e, "status")), J.Int(e, "count"), J.Money(J.Dec(e, "total")) })
                .Append(new object?[] { "Tổng cộng", rows.Sum(e => J.Int(e, "count")), J.Money(rows.Sum(e => J.Dec(e, "total"))) }));
            ReportView.Fill(cancels, J.Items(data, "cancellations").Select(e => new object?[] { Labels.Of(J.Str(e, "status")), J.Int(e, "count"), J.Money(J.Dec(e, "approved_refund")) }));
            // [DP-G5.2] Đổ số vào thẻ
            deposits.Value = AppTheme.Money(J.Dec(data, "deposits"));
            deposits.Note = "hoàn: " + AppTheme.Money(J.Dec(data, "refunds"));

            occupancy.Value = $"{o.Occupancy:0.#}%";
            occupancy.Note = $"{o.OccupiedRoomNights}/{o.AvailableRoomNights} đêm phòng";
            adr.Value = AppTheme.Money(o.Adr);
            revpar.Value = AppTheme.Money(o.RevPar);
            ReportView.Fill(occ, [
                ["Đêm phòng có khách", J.Qty(o.OccupiedRoomNights)],
                ["Đêm phòng khả dụng", J.Qty(o.AvailableRoomNights)],
                ["Công suất", o.Occupancy.ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")) + "%"],
                ["ADR", J.MoneyVnd(o.Adr)],
                ["RevPAR", J.MoneyVnd(o.RevPar)]]);

            var ps = J.Items(periods, "periods");
            occChart.SetData(ps.Select(e => J.Str(e, "label")).ToArray(),
                new BarSeries("Công suất", AppTheme.LimeDark, ps.Select(e => (double)J.Dec(e, "occupancy")).ToArray()));
            ReportView.SetTitle(occCard, "Công suất phòng theo " + (group == "day" ? "ngày" : group == "month" ? "tháng" : "quý") + " · " + f.DateScope);
            r.ExportTitle = "Đặt phòng & công suất, " + f.DateScope;
        };
        return r;
    }
}
