using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>Báo cáo khách hàng: số khách, khách quay lại, đánh giá, khách nước ngoài, voucher bồi thường, top 5 chi tiêu.</summary>
    public async Task<CustomerReport> CustomersAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (start, end) = UtcRange(from, to);

        // B1. Khách có lượt ở trong kỳ (dự kiến nhận phòng trong kỳ, đang ở hoặc đã trả)
        var customerIds = await db.DatPhongs
            .Where(x => x.DuKienNhan >= start && x.DuKienNhan < end)
            .Where(x => x.TrangThai == ReportStatus.StayInHouse || x.TrangThai == ReportStatus.StayCheckedOut)
            .Select(x => x.KhachHangId)
            .Distinct()
            .ToListAsync(ct);

        // B2. Khách quay lại = trong số đó, đã từng trả phòng TRƯỚC kỳ
        var returning = await db.DatPhongs
            .Where(x => customerIds.Contains(x.KhachHangId) && x.DuKienNhan < start && x.TrangThai == ReportStatus.StayCheckedOut)
            .Select(x => x.KhachHangId)
            .Distinct()
            .CountAsync(ct);

        // B3. Điểm đánh giá trong kỳ
        var ratings = await db.Set<DanhGia>()
            .Where(x => x.NgayDanhGia >= start && x.NgayDanhGia < end)
            .Select(x => (double)x.DiemTong)
            .ToListAsync(ct);

        // B4. Khách nước ngoài: có người lưu trú mang quốc tịch khác Việt Nam trong các lượt ở của kỳ
        var foreign = await (
            from guest in db.Set<KhachLuuTru>()
            join detail in db.ChiTietDatPhongs on guest.ChiTietDatPhongId equals detail.Id
            join booking in db.DatPhongs on detail.DatPhongId equals booking.Id
            where booking.DuKienNhan >= start && booking.DuKienNhan < end
                && (booking.TrangThai == ReportStatus.StayInHouse || booking.TrangThai == ReportStatus.StayCheckedOut)
                && guest.QuocTich != null && guest.QuocTich != ""
                && guest.QuocTich != "Việt Nam" && guest.QuocTich != "Viet Nam" && guest.QuocTich != "VN"
            select booking.KhachHangId)
            .Distinct()
            .CountAsync(ct);

        // B5. Voucher bồi thường đã tặng trong kỳ (đợt BOI_THUONG)
        var compensation = await (
            from voucher in db.Set<VoucherTang>()
            join policy in db.ChinhSachGias on voucher.ChinhSachGiaId equals policy.Id
            join campaign in db.Set<DotKhuyenMai>() on policy.DotKhuyenMaiId equals (long?)campaign.Id
            where campaign.MaDot == ReportStatus.CompensationCampaign && voucher.NgayTang >= start && voucher.NgayTang < end
            select voucher.Id)
            .CountAsync(ct);

        // B6. Hồ sơ khách tạo mới trong kỳ
        var newProfiles = await db.KhachHangs.CountAsync(x => x.CreatedAt >= start && x.CreatedAt < end, ct);

        // B7. Top 5 khách chi tiêu
        var topSpenders = await TopSpendersAsync(start, end, ct);

        return new CustomerReport(
            Guests: customerIds.Count,
            Returning: returning,
            FirstTime: customerIds.Count - returning,
            NewProfiles: newProfiles,
            Reviews: ratings.Count,
            AverageRating: ratings.Count == 0 ? 0 : ratings.Average(),
            Foreign: foreign,
            LowRatings: ratings.Count(x => x <= 3),
            CompensationVouchers: compensation,
            TopSpenders: topSpenders);
    }

    /// <summary>Top 5 khách chi tiêu: tổng hóa đơn phòng + dịch vụ đã lập (bỏ nháp / đã hủy) trong kỳ.</summary>
    private async Task<IReadOnlyList<TopSpenderRow>> TopSpendersAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        // B1. Tiền hóa đơn phòng theo khách
        var roomSpend = await (
            from invoice in db.HoaDonPhongs
            join booking in db.DatPhongs on invoice.DatPhongId equals booking.Id
            where invoice.TrangThai != ReportStatus.InvoiceDraft && invoice.TrangThai != ReportStatus.InvoiceCancelled
                && invoice.NgayLap >= start && invoice.NgayLap < end
            select new { booking.KhachHangId, BookingId = booking.Id, invoice.TongTien })
            .ToListAsync(ct);

        // B2. Tiền hóa đơn dịch vụ theo khách
        var serviceSpend = await (
            from invoice in db.Set<HoaDonDichVu>()
            join booking in db.DatPhongs on invoice.DatPhongId equals booking.Id
            where invoice.TrangThai != ReportStatus.InvoiceDraft && invoice.TrangThai != ReportStatus.InvoiceCancelled
                && invoice.NgayLap >= start && invoice.NgayLap < end
            select new { booking.KhachHangId, BookingId = booking.Id, invoice.TongTien })
            .ToListAsync(ct);

        // B3. Cộng theo khách, lấy 5 khách cao nhất
        var spend = roomSpend.Concat(serviceSpend)
            .GroupBy(x => x.KhachHangId)
            .Select(g => new { CustomerId = g.Key, Bookings = g.Select(x => x.BookingId).Distinct().Count(), Amount = g.Sum(x => x.TongTien) })
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToList();

        // B4. Tra mã + họ tên khách
        var topIds = spend.Select(x => x.CustomerId).ToList();
        var names = await db.KhachHangs.AsNoTracking()
            .Where(x => topIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => new { x.MaKhachHang, x.HoTen }, ct);

        return spend.Select(x =>
        {
            names.TryGetValue(x.CustomerId, out var n);
            return new TopSpenderRow(x.CustomerId, n?.MaKhachHang ?? "", n?.HoTen ?? $"KH #{x.CustomerId}", x.Bookings, x.Amount);
        }).ToList();
    }
}
