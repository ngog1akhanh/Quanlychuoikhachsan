using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// Cơ cấu doanh thu trong kỳ:
    ///  - Daily: tiền hóa đơn phòng và hóa đơn dịch vụ từng ngày (theo ngày lập, giờ Việt Nam).
    ///  - PaymentMethods: tiền thực thu theo phương thức thanh toán.
    ///  - RoomTypes: tiền phòng (dòng TIEN_PHONG) theo loại phòng.
    /// </summary>
    public async Task<RevenueBreakdownReport> RevenueBreakdownAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (start, end) = UtcRange(from, to);

        // B1. Hóa đơn phòng và hóa đơn dịch vụ đã lập trong kỳ
        var roomInvoices = await db.HoaDonPhongs
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Where(x => x.TrangThai != ReportStatus.InvoiceCancelled && x.TrangThai != ReportStatus.InvoiceDraft)
            .Select(x => new { x.NgayLap, x.TongTien })
            .ToListAsync(ct);
        var serviceInvoices = await db.Set<HoaDonDichVu>()
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Where(x => x.TrangThai != ReportStatus.InvoiceCancelled && x.TrangThai != ReportStatus.InvoiceDraft)
            .Select(x => new { x.NgayLap, x.TongTien })
            .ToListAsync(ct);

        // B2. Thanh toán thành công (phòng + dịch vụ)
        var roomPayments = await db.ThanhToanHoaDonPhongs
            .Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end && x.TrangThai == ReportStatus.PaymentSuccess)
            .Select(x => new { x.PhuongThucId, x.SoTien })
            .ToListAsync(ct);
        var servicePayments = await db.Set<ThanhToanDichVu>()
            .Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end && x.TrangThai == ReportStatus.PaymentSuccess)
            .Select(x => new { x.PhuongThucId, x.SoTien })
            .ToListAsync(ct);

        // B3. Tiền phòng theo loại phòng: dòng TIEN_PHONG -> chi tiết đặt phòng -> phòng -> loại phòng
        var byType = await (
            from line in db.ChiTietHoaDonPhongs
            join invoice in db.HoaDonPhongs on line.HoaDonPhongId equals invoice.Id
            join detail in db.ChiTietDatPhongs on line.ChiTietDatPhongId equals (long?)detail.Id
            join physical in db.Phongs on detail.PhongId equals physical.Id
            where line.LoaiDong == ReportStatus.LineRoomCharge
                && invoice.TrangThai != ReportStatus.InvoiceCancelled && invoice.TrangThai != ReportStatus.InvoiceDraft
                && invoice.NgayLap >= start && invoice.NgayLap < end
            group line by physical.LoaiPhongId into g
            select new { RoomTypeId = g.Key, Revenue = g.Sum(x => x.ThanhTien) })
            .ToListAsync(ct);

        // B4. Doanh thu từng ngày trong khoảng (ngày không có hóa đơn = 0)
        var daily = new List<DailyRevenueRow>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var day = d;
            var rooms = roomInvoices.Where(x => HotelTime.StayDate(x.NgayLap) == day).Sum(x => x.TongTien);
            var services = serviceInvoices.Where(x => HotelTime.StayDate(x.NgayLap) == day).Sum(x => x.TongTien);
            daily.Add(new DailyRevenueRow(day, rooms, services));
        }

        // B5. Gộp thực thu theo phương thức thanh toán
        var paymentMethods = roomPayments.Concat(servicePayments)
            .GroupBy(x => x.PhuongThucId)
            .Select(g => new PaymentMethodRow(g.Key, g.Sum(x => x.SoTien)))
            .ToList();

        var roomTypes = byType.Select(x => new RoomTypeRevenueRow(x.RoomTypeId, x.Revenue)).ToList();
        return new RevenueBreakdownReport(daily, paymentMethods, roomTypes);
    }
}
