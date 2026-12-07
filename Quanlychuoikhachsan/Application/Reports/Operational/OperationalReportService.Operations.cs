using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// [VH] Tình hình vận hành trong một ngày: số phòng theo trạng thái, khách dự kiến đến / đi, yêu cầu hủy đang chờ duyệt.
    /// </summary>
    public async Task<OperationsReport> OperationsAsync(DateOnly date, CancellationToken ct)
    {
        // [VH-B1] Ngày -> khoảng UTC [00:00, 00:00 hôm sau)
        var start = HotelTime.StartOfDayUtc(date);
        var end = start.AddDays(1);

        // [VH-B2] Đọc dữ liệu (DAL)
        var rooms = await data.LoadRoomStatusCountsAsync(ct);                       // số phòng theo trạng thái
        var arrivals = await data.CountArrivalsAsync(start, end, ct);               // khách dự kiến đến
        var departures = await data.CountDeparturesAsync(start, end, ct);           // khách dự kiến đi
        var pendingCancellations = await data.CountPendingCancellationsAsync(ct);   // yêu cầu hủy chờ duyệt

        // [VH-B3] (DAL đã nhóm phòng theo trạng thái)  [VH-B4] (không cần tính thêm)

        // [VH-B5] Trả kết quả
        return new OperationsReport(
            rooms.Select(x => new RoomStatusCount(x.Status, x.Count)).ToList(),
            arrivals, departures, pendingCancellations);
    }
}
