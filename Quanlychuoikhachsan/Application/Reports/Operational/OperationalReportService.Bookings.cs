namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>[DP] Báo cáo đặt phòng trong kỳ: theo trạng thái, yêu cầu hủy, tiền cọc đã thu, tiền đã hoàn.</summary>
    public async Task<BookingReport> BookingsAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        // [DP-B1] Khoảng ngày -> UTC
        var (start, end) = UtcRange(from, to);

        // [DP-B2] Đọc dữ liệu (DAL): booking theo trạng thái, yêu cầu hủy theo trạng thái, tiền cọc, tiền hoàn
        var bookings = await data.LoadBookingsByStatusAsync(start, end, ct);
        var cancellations = await data.LoadCancellationsByStatusAsync(start, end, ct);
        var deposits = await data.SumDepositsAsync(start, end, ct);
        var refunds = await data.SumRefundsAsync(start, end, ct);

        // [DP-B3] (DAL đã nhóm sẵn theo trạng thái)
        // [DP-B4] (không cần tính thêm)

        // [DP-B5] Trả kết quả
        return new BookingReport(from, to,
            bookings.Select(x => new BookingStatusRow(x.Status, x.Count, x.Total)).ToList(),
            cancellations.Select(x => new CancellationStatusRow(x.Status, x.Count, x.Total)).ToList(),
            deposits, refunds);
    }
}
