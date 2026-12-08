using System.Globalization;
using HotelAdmin.Controls;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

/// <summary>
/// Dashboard tổng quan (mục 18.1): khách đến/đi hôm nay, tình trạng phòng, doanh thu hôm nay,
/// công suất phòng, biểu đồ doanh thu 6 tháng, lượt nhận phòng 7 ngày, booking theo trạng thái, danh sách booking.
/// </summary>
public sealed partial class DashboardPage : PageBase
{
    private static readonly CultureInfo Vi = new("vi-VN");

    // [TQ-G2] Thẻ số (KPI)
    private readonly StatCard cardArrivals = new("Khách đến hôm nay", Glyph.ArrowIn, highlight: true);
    private readonly StatCard cardDepartures = new("Khách trả phòng hôm nay", Glyph.ArrowOut);
    private readonly StatCard cardRevenue = new("Doanh thu hôm nay", Glyph.Money);
    private readonly StatCard cardOccupancy = new("Công suất phòng hôm nay", Glyph.Rooms);

    // [TQ-G3] Biểu đồ
    private readonly SegmentBar roomBar = new() { Dock = DockStyle.Fill };
    private readonly AreaChart revenueChart = new() { Dock = DockStyle.Fill };
    private readonly BarChart arrivalsChart = new() { Dock = DockStyle.Fill };
    private readonly DonutChart statusDonut = new() { Dock = DockStyle.Fill, CenterTitle = "booking" };
    private readonly MetricList monthMetrics = new() { Dock = DockStyle.Fill };
    private readonly TimelineList todayList = new() { Dock = DockStyle.Fill };

    // Danh sách booking
    private readonly ModernGrid grid = new() { Dock = DockStyle.Fill };
    private readonly RoundedTextBox search = new(Glyph.Search) { Width = 220, Height = 36, Margin = new Padding(8, 2, 0, 0), PlaceholderText = "Tìm mã booking..." };
    private readonly ComboBox statusFilter = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        FlatStyle = FlatStyle.Flat,
        Width = 150,
        Font = AppTheme.Body,
        Margin = new Padding(8, 8, 0, 0)
    };
    private readonly Label todayTitle = new();
    private readonly Label monthTitle = new();

    private List<BookingListItem> bookings = [];
    private CancellationTokenSource? loading;

    public DashboardPage(ApiClient api, UserSession session) : base(api, session)
    {
        Padding = new Padding(16, 0, 16, 16);
        revenueChart.Format = v => AppTheme.Money((decimal)v);
        arrivalsChart.Format = v => v.ToString("0");
        BuildUi();
    }

    public override string Title => "Tổng quan";

    protected override void Dispose(bool disposing)
    {
        if (disposing) loading?.Cancel();
        base.Dispose(disposing);
    }
}
