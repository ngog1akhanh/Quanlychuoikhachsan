using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Reports;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Infrastructure.Persistence.Reports;

/// <summary>
/// LỚP DỮ LIỆU (DAL) của báo cáo tổng quan (ReportService): trang Tổng quan [TQ], doanh thu theo khoảng ngày [DTN],
/// công suất phòng [CS]. Mỗi hàm = MỘT truy vấn database. start / end: khoảng thời gian UTC [start, end).
/// </summary>
public sealed class OverviewReportRepository(HotelDbContext db)
{
    /// <summary>[TQ-B2] Số đặt phòng được tạo trong khoảng (theo ngày đặt).</summary>
    public Task<int> CountBookingsAsync(DateTime start, DateTime end, CancellationToken ct)
        => db.DatPhongs.CountAsync(x => x.NgayDat >= start && x.NgayDat < end, ct);

    /// <summary>[TQ-B2] Số tiền còn phải thu của TỪNG hóa đơn phòng đã phát hành chưa thanh toán xong
    /// (= tổng tiền − cọc đã áp dụng − thanh toán thành công; có thể âm nếu trả dư).</summary>
    public Task<List<decimal>> LoadInvoiceDuesAsync(CancellationToken ct)
        => db.HoaDonPhongs
            .Where(x => x.TrangThai != ReportStatus.InvoicePaid
                && x.TrangThai != ReportStatus.InvoiceCancelled
                && x.TrangThai != ReportStatus.InvoiceDraft)
            .Select(x => x.TongTien
                - (db.ApDungCocHoaDons.Where(d => d.HoaDonPhongId == x.Id).Sum(d => (decimal?)d.SoTienApDung) ?? 0)
                - (db.ThanhToanHoaDonPhongs.Where(p => p.HoaDonPhongId == x.Id && p.TrangThai == ReportStatus.PaymentSuccess).Sum(p => (decimal?)p.SoTien) ?? 0))
            .ToListAsync(ct);

    /// <summary>[DTN-B2] Hóa đơn phòng đã lập (bỏ nháp, đã hủy) trong khoảng – đủ các cột tiền.</summary>
    public Task<List<HoaDonPhong>> LoadRoomInvoicesAsync(DateTime start, DateTime end, CancellationToken ct)
        => db.HoaDonPhongs
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Where(x => x.TrangThai != ReportStatus.InvoiceCancelled && x.TrangThai != ReportStatus.InvoiceDraft)
            .ToListAsync(ct);

    /// <summary>[DTN-B2] Tổng tiền hóa đơn dịch vụ đã lập (bỏ nháp, đã hủy) trong khoảng.</summary>
    public async Task<decimal> SumServiceInvoicesAsync(DateTime start, DateTime end, CancellationToken ct)
        => await db.Set<HoaDonDichVu>()
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Where(x => x.TrangThai != ReportStatus.InvoiceCancelled && x.TrangThai != ReportStatus.InvoiceDraft)
            .SumAsync(x => (decimal?)x.TongTien, ct) ?? 0;

    /// <summary>[CS-B2] Số phòng đang hoạt động (bỏ phòng ngừng sử dụng).</summary>
    public Task<int> CountActiveRoomsAsync(CancellationToken ct)
        => db.Phongs.CountAsync(x => x.TrangThai != ReportStatus.RoomOutOfService, ct);

    /// <summary>[CS-B2] Giá các đêm đã bán (khách đang ở hoặc đã trả phòng) có ngày lưu trú trong [fromDay, toDay].</summary>
    public Task<List<decimal>> LoadSoldNightPricesAsync(DateOnly fromDay, DateOnly toDay, CancellationToken ct)
        => (from night in db.GiaDemDatPhongs
            join detail in db.ChiTietDatPhongs on night.ChiTietDatPhongId equals detail.Id
            where night.NgayLuuTru >= fromDay && night.NgayLuuTru <= toDay
                && (detail.TrangThai == ReportStatus.StayInHouse || detail.TrangThai == ReportStatus.StayCheckedOut)
            select night.GiaSauDieuChinh)
            .ToListAsync(ct);
}
