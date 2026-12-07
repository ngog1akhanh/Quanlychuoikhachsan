using System.Globalization;
using HotelAdmin.Controls;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// [TQ-G5] Trang Tổng quan – phần NẠP DỮ LIỆU: gọi API báo cáo / booking / phòng rồi đổ vào thẻ và biểu đồ.
public sealed partial class DashboardPage
{
    // ======================================================================
    // Nạp dữ liệu
    // ======================================================================
    public override async Task LoadDataAsync()
    {
        loading?.Cancel();
        loading = new CancellationTokenSource();
        var ct = loading.Token;

        var today = DateOnly.FromDateTime(DateTime.Today);
        var monthStart = new DateOnly(today.Year, today.Month, 1);

        // [TQ-G5.1] Gọi API song song; mỗi khối tự xử lý lỗi riêng (ví dụ không có quyền ROOM_READ).
        var bookingsTask = Try(() => Api.GetAllBookingsAsync(ct: ct));
        var roomsTask = Try(() => Api.GetRoomsAsync(ct));
        var todayRevenueTask = Try(() => Api.GetRevenueAsync(today, today, ct));
        var yesterdayRevenueTask = Try(() => Api.GetRevenueAsync(today.AddDays(-1), today.AddDays(-1), ct));
        var occupancyTask = Try(() => Api.GetOccupancyAsync(today, today, ct));
        var monthTask = Try(() => Api.GetDashboardAsync(monthStart, today, ct));
        var months = Enumerable.Range(0, 6).Select(i => monthStart.AddMonths(i - 5)).ToArray();
        var revenueTasks = months
            .Select(m => Try(() => Api.GetRevenueAsync(m, Min(m.AddMonths(1).AddDays(-1), today), ct)))
            .ToArray();

        await Task.WhenAll(bookingsTask, roomsTask, todayRevenueTask, yesterdayRevenueTask, occupancyTask, monthTask, Task.WhenAll(revenueTasks));
        if (ct.IsCancellationRequested || IsDisposed) return;

        // [TQ-G5.2 / G5.3 / G5.4] Đổ số vào thẻ, vẽ biểu đồ, đổ bảng – mỗi hàm Apply… lo một khối
        ApplyBookings(bookingsTask.Result, today);
        ApplyRooms(roomsTask.Result);
        ApplyRevenueToday(todayRevenueTask.Result, yesterdayRevenueTask.Result);
        ApplyOccupancy(occupancyTask.Result);
        ApplyMonth(monthTask.Result, today);
        ApplyRevenueChart(months, revenueTasks.Select(t => t.Result).ToArray());
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    private static async Task<Result<T>> Try<T>(Func<Task<T>> call)
    {
        try { return new Result<T>(await call(), null); }
        catch (ApiException ex) { return new Result<T>(default, ex); }
        catch (OperationCanceledException) { return new Result<T>(default, new ApiException(System.Net.HttpStatusCode.RequestTimeout, "Đã hủy")); }
    }

    private sealed record Result<T>(T? Value, ApiException? Error)
    {
        public string ErrorText => Error is null ? "" : Error.IsForbidden ? "Không có quyền xem dữ liệu này" : Error.Message;
    }

    private void ApplyBookings(Result<List<BookingListItem>> result, DateOnly today)
    {
        bookings = result.Value ?? [];
        var active = new[] { "HOLD", "CHO_COC", "BOOKED", "DANG_O", "DA_TRA" };

        // KPI khách đến / đi
        var arrivals = bookings.Where(b => DateOnly.FromDateTime(b.CheckIn) == today && active.Contains(b.Status)).ToList();
        var departures = bookings.Where(b => DateOnly.FromDateTime(b.CheckOut) == today && b.Status is "DANG_O" or "DA_TRA").ToList();
        cardArrivals.Value = result.Error is null ? arrivals.Count.ToString() : "—";
        cardArrivals.Note = result.Error?.Message is { } e1 ? Short(e1) : $"{arrivals.Count(b => b.Status == "DANG_O")} đã nhận phòng";
        cardArrivals.SetPill(null);
        cardDepartures.Value = result.Error is null ? departures.Count.ToString() : "—";
        cardDepartures.Note = result.Error is null ? $"{departures.Count(b => b.Status == "DA_TRA")} đã trả phòng" : "";

        // Biểu đồ lượt nhận phòng ±3 ngày
        var days = Enumerable.Range(-3, 7).Select(today.AddDays).ToArray();
        var booked = days.Select(d => (double)bookings.Count(b => DateOnly.FromDateTime(b.CheckIn) == d && b.Status is not ("DA_HUY" or "NO_SHOW"))).ToArray();
        var cancelled = days.Select(d => (double)bookings.Count(b => DateOnly.FromDateTime(b.CheckIn) == d && b.Status is "DA_HUY" or "NO_SHOW")).ToArray();
        arrivalsChart.EmptyText = result.Error is null ? "Chưa có dữ liệu" : result.ErrorText;
        if (result.Error is null)
            arrivalsChart.SetData(days.Select(d => d == today ? "Hôm nay" : d.ToString("dd/MM")).ToArray(),
                new BarSeries("Đặt phòng", AppTheme.MintDark, booked),
                new BarSeries("Hủy / không đến", AppTheme.Lime, cancelled));
        else
            arrivalsChart.SetData([]);

        // Donut trạng thái
        statusDonut.EmptyText = arrivalsChart.EmptyText;
        statusDonut.CenterValue = bookings.Count.ToString("#,0");
        var donutColors = new Dictionary<string, Color>
        {
            ["BOOKED"] = AppTheme.MintDark,
            ["DANG_O"] = AppTheme.LimeDark,
            ["DA_TRA"] = AppTheme.Sage,
            ["CHO_COC"] = AppTheme.Lime,
            ["HOLD"] = AppTheme.Lime,
            ["DA_HUY"] = ColorTranslator.FromHtml("#F2B8B5"),
            ["NO_SHOW"] = ColorTranslator.FromHtml("#E8D9A8"),
        };
        statusDonut.SetData(bookings.GroupBy(b => b.Status)
            .OrderByDescending(g => g.Count())
            .Select(g => new ChartSegment(StatusStyles.ForBooking(g.Key).Label, g.Count(),
                donutColors.TryGetValue(g.Key, out var c) ? c : AppTheme.NeutralBg)));

        // Lịch hôm nay: khách đến + khách trả phòng
        var dateText = today.ToString("dddd, dd/MM/yyyy", Vi);
        todayTitle.Text = $"{dateText} · {arrivals.Count} đến · {departures.Count} đi";
        todayList.EmptyText = result.Error is null ? "Hôm nay không có lịch đến/đi" : result.ErrorText;
        var items = arrivals.OrderBy(b => b.CheckIn)
            .Select(b => new TimelineItem($"Nhận phòng · {b.CheckIn:HH:mm} · {StatusStyles.ForBooking(b.Status).Label}",
                $"{b.BookingCode}  ·  {Nights(b)} đêm", b.Status == "DANG_O" ? AppTheme.MintSoft : AppTheme.Mint))
            .Concat(departures.OrderBy(b => b.CheckOut)
            .Select(b => new TimelineItem($"Trả phòng · {b.CheckOut:HH:mm} · {StatusStyles.ForBooking(b.Status).Label}",
                $"{b.BookingCode}  ·  {AppTheme.MoneyFull(b.Total)}", b.Status == "DA_TRA" ? AppTheme.NeutralBg : AppTheme.Lime)));
        todayList.SetData(items);

        grid.Tag = result.ErrorText;
        BindGrid();
    }

    private void ApplyRooms(Result<List<RoomResponse>> result)
    {
        roomBar.EmptyText = result.ErrorText;
        if (result.Value is null) { roomBar.SetData([]); return; }
        var order = new[] { "DANG_O", "SAN_SANG", "CAN_DON", "DANG_DON", "BAO_TRI" };
        var groups = result.Value.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count());
        roomBar.SetData(order.Select(code => new ChartSegment(
            StatusStyles.ForRoom(code).Label, groups.GetValueOrDefault(code), StatusStyles.RoomChartColor(code))));
    }

    private void ApplyRevenueToday(Result<RevenueReportResponse> today, Result<RevenueReportResponse> yesterday)
    {
        if (today.Value is null)
        {
            cardRevenue.Value = "—";
            cardRevenue.Note = Short(today.ErrorText);
            return;
        }
        cardRevenue.Value = AppTheme.Money(today.Value.TotalRevenue);
        var prev = yesterday.Value?.TotalRevenue ?? 0;
        if (prev > 0)
        {
            var change = (today.Value.TotalRevenue - prev) / prev * 100;
            cardRevenue.SetPill($"{(change >= 0 ? "▲" : "▼")} {Math.Abs(change):0.#}%", change >= 0);
            cardRevenue.Note = "so với hôm qua";
        }
        else
        {
            cardRevenue.SetPill(null);
            cardRevenue.Note = $"Phòng {AppTheme.Money(today.Value.RoomRevenue)} · DV {AppTheme.Money(today.Value.ServiceRevenue)}";
        }
    }

    private void ApplyOccupancy(Result<OccupancyReportResponse> result)
    {
        if (result.Value is null)
        {
            cardOccupancy.Value = "—";
            cardOccupancy.Note = Short(result.ErrorText);
            return;
        }
        cardOccupancy.Value = $"{result.Value.Occupancy:0.#}%";
        cardOccupancy.SetPill(null);
        cardOccupancy.Note = $"{result.Value.OccupiedRoomNights}/{result.Value.AvailableRoomNights} phòng có khách";
    }

    private void ApplyMonth(Result<DashboardResponse> result, DateOnly today)
    {
        if (result.Value is not { } d)
        {
            monthTitle.Text = "—";
            monthMetrics.EmptyText = result.ErrorText;
            monthMetrics.SetData([]);
            return;
        }
        var total = d.RoomRevenue + d.ServiceRevenue + d.Compensation;
        monthTitle.Text = AppTheme.Money(total);
        monthMetrics.SetData(
        [
            new MetricItem($"Công suất phòng (tháng {today.Month})", $"{d.Occupancy:0.#}%", (double)d.Occupancy / 100),
            new MetricItem("Giá phòng bình quân (ADR)", AppTheme.MoneyFull(d.Adr)),
            new MetricItem("RevPAR", AppTheme.MoneyFull(d.RevPar)),
            new MetricItem("Doanh thu tiền phòng", AppTheme.Money(d.RoomRevenue), total == 0 ? 0 : (double)(d.RoomRevenue / total)),
            new MetricItem("Doanh thu dịch vụ", AppTheme.Money(d.ServiceRevenue), total == 0 ? 0 : (double)(d.ServiceRevenue / total)),
            new MetricItem("Booking mới trong tháng", d.Bookings.ToString("#,0")),
            new MetricItem("Hóa đơn chưa thu", AppTheme.Money(d.OutstandingInvoices)),
        ]);
    }

    private void ApplyRevenueChart(DateOnly[] months, Result<RevenueReportResponse>[] results)
    {
        var failed = results.FirstOrDefault(r => r.Error is not null);
        if (failed is not null)
        {
            revenueChart.EmptyText = failed.ErrorText;
            revenueChart.SetData([], []);
            return;
        }
        revenueChart.SetData(
            months.Select(m => $"Th{m.Month}/{m.Year % 100:00}").ToArray(),
            results.Select(r => (double)(r.Value?.TotalRevenue ?? 0)).ToArray());
    }
}
