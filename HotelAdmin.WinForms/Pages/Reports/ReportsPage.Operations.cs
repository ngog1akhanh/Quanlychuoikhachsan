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

// Tab "Vận hành hôm nay". API: v1/reports/operations.
public sealed partial class ReportsPage
{
    // =====================================================================
    private ReportView Operations()
    {
        var r = new ReportView(2);
        AddActions(r);
        // [VH-G2] Thẻ số (KPI) phía trên
        var arrivals = r.Kpi("Khách đến (chưa nhận)", Glyph.ArrowIn, true);
        var departures = r.Kpi("Khách đi (chưa trả)", Glyph.ArrowOut);
        var cancels = r.Kpi("Yêu cầu hủy chờ duyệt", Glyph.Warning);
        var ready = r.Kpi("Phòng sẵn sàng", Glyph.Rooms);
        // [VH-G3] Biểu đồ
        var donut = new DonutChart { Dock = DockStyle.Fill, CenterTitle = "Phòng" };
        r.Card("Tình trạng phòng hiện tại", donut, 0, 0);
        // [VH-G4] Bảng chi tiết
        var grid = r.Grid("Số phòng theo trạng thái", 1, 0, ("Trạng thái", 140, false), ("Số phòng", 70, true));
        // [VH-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 vẽ biểu đồ → G5.4 đổ bảng
        r.Loader = async () =>
        {
            // [VH-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var d = await Api.GetJsonAsync(ApiClient.Url("v1/reports/operations", ("date", DateOnly.FromDateTime(DateTime.Today))));
            if (r.IsDisposed) return;
            // [VH-G5.2] Đổ số vào thẻ
            arrivals.Value = J.Int(d, "arrivals").ToString();
            departures.Value = J.Int(d, "departures").ToString();
            cancels.Value = J.Int(d, "pending_cancellations").ToString();
            var rooms = J.Items(d, "rooms");
            ready.Value = rooms.Where(e => J.Str(e, "status") == "SAN_SANG").Sum(e => J.Int(e, "count")).ToString();
            ready.Note = $"/{rooms.Sum(e => J.Int(e, "count"))} phòng";
            // [VH-G5.3] Vẽ biểu đồ
            donut.SetData(rooms.Select(e => new ChartSegment(Labels.Of(J.Str(e, "status")), J.Int(e, "count"), StatusStyles.RoomChartColor(J.Str(e, "status")))));
            donut.CenterValue = rooms.Sum(e => J.Int(e, "count")).ToString();
            // [VH-G5.4] Đổ bảng
            ReportView.Fill(grid, rooms.Select(e => new object?[] { Labels.Of(J.Str(e, "status")), J.Int(e, "count") }));
            r.ExportTitle = $"Vận hành ngày {DateTime.Today:dd/MM/yyyy}";
        };
        return r;
    }
}
