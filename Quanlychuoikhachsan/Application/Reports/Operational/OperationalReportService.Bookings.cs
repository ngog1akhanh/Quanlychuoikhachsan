using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>Báo cáo đặt phòng trong kỳ: theo trạng thái, yêu cầu hủy, tiền cọc đã thu, tiền đã hoàn.</summary>
    public async Task<BookingReport> BookingsAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (start, end) = UtcRange(from, to);

        // B1. Đặt phòng tạo trong kỳ, nhóm theo trạng thái
        var bookings = await db.DatPhongs
            .Where(x => x.NgayDat >= start && x.NgayDat < end)
            .GroupBy(x => x.TrangThai)
            .Select(g => new { Status = g.Key, Count = g.Count(), Total = g.Sum(x => x.TongTienDuKien) })
            .ToListAsync(ct);

        // B2. Yêu cầu hủy gửi trong kỳ, nhóm theo trạng thái
        var cancellations = await db.YeuCauHuyDatPhongs
            .Where(x => x.ThoiGianYeuCau >= start && x.ThoiGianYeuCau < end)
            .GroupBy(x => x.TrangThai)
            .Select(g => new { Status = g.Key, Count = g.Count(), ApprovedRefund = g.Sum(x => x.SoTienHoanDuyet) })
            .ToListAsync(ct);

        // B3. Tiền cọc đã thu
        var deposits = await db.PhieuCocs
            .Where(x => x.ThoiGianCoc >= start && x.ThoiGianCoc < end && x.TrangThai == ReportStatus.DepositPaid)
            .SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;

        // B4. Tiền đã hoàn cho khách
        var refunds = await db.Set<PhieuHoanTien>()
            .Where(x => x.ThoiGianHoan >= start && x.ThoiGianHoan < end && x.TrangThai == ReportStatus.PaymentSuccess)
            .SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;

        return new BookingReport(from, to,
            bookings.Select(x => new BookingStatusRow(x.Status, x.Count, x.Total)).ToList(),
            cancellations.Select(x => new CancellationStatusRow(x.Status, x.Count, x.ApprovedRefund)).ToList(),
            deposits, refunds);
    }
}
