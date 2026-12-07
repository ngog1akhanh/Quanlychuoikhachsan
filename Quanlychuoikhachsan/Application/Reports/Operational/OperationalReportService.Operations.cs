using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// Tình hình vận hành trong một ngày: số phòng theo trạng thái, khách dự kiến đến / đi, yêu cầu hủy đang chờ duyệt.
    /// </summary>
    public async Task<OperationsReport> OperationsAsync(DateOnly date, CancellationToken ct)
    {
        var from = HotelTime.StartOfDayUtc(date);
        var to = from.AddDays(1);

        // B1. Số phòng theo trạng thái
        var rooms = await db.Phongs
            .GroupBy(x => x.TrangThai)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        // B2. Khách dự kiến đến (đặt phòng chưa nhận) và dự kiến đi (đang ở) trong ngày
        var arrivals = await db.DatPhongs.CountAsync(x => x.DuKienNhan >= from && x.DuKienNhan < to && x.TrangThai == ReportStatus.BookingBooked, ct);
        var departures = await db.DatPhongs.CountAsync(x => x.DuKienTra >= from && x.DuKienTra < to && x.TrangThai == ReportStatus.StayInHouse, ct);

        // B3. Yêu cầu hủy đang chờ duyệt (không phụ thuộc ngày)
        var pendingCancellations = await db.YeuCauHuyDatPhongs.CountAsync(x => x.TrangThai == ReportStatus.CancellationPending, ct);

        return new OperationsReport(
            rooms.Select(x => new RoomStatusCount(x.Status, x.Count)).ToList(),
            arrivals, departures, pendingCancellations);
    }
}
