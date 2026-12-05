using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>
/// Lớp nghiệp vụ (BLL) của 4 thống kê hóa đơn. Class được chia thành nhiều file (partial), mỗi file một thống kê:
///  - InvoiceStatsService.cs          : phần dùng chung (file này)
///  - InvoiceStatsService.ByPeriod.cs : 1. hóa đơn theo kỳ
///  - InvoiceStatsService.ByStaff.cs  : 2. hóa đơn theo nhân viên
///  - InvoiceStatsService.ByProduct.cs: 3. doanh thu theo sản phẩm
///  - InvoiceStatsService.Revenue.cs  : 4. doanh thu – chi
/// Quy ước:
///  - "Tổng tiền hóa đơn" = tong_tien của hóa đơn phòng + hóa đơn dịch vụ đã lập (bỏ NHAP và DA_HUY).
///  - Nhóm theo ngày lập tính bằng giờ Việt Nam (ngay_lap lưu UTC).
/// </summary>
public sealed partial class InvoiceStatsService(HotelDbContext db) : IInvoiceStatsService
{
    /// <summary>Một hóa đơn (phòng hoặc dịch vụ) đã quy về giờ Việt Nam.</summary>
    /// <param name="Local">Ngày lập (giờ Việt Nam).</param>
    /// <param name="Total">Tổng tiền hóa đơn.</param>
    /// <param name="EmployeeId">Nhân viên lập (null = hệ thống / website).</param>
    /// <param name="IsRoom">true = hóa đơn phòng, false = hóa đơn dịch vụ.</param>
    private sealed record InvoiceItem(DateTime Local, decimal Total, long? EmployeeId, bool IsRoom);

    /// <summary>Đọc mọi hóa đơn phòng + hóa đơn dịch vụ đã lập (bỏ nháp, đã hủy) trong khoảng [start, end) UTC.</summary>
    private async Task<List<InvoiceItem>> LoadInvoicesAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        // B1. Hóa đơn phòng
        var rooms = await db.HoaDonPhongs.AsNoTracking()
            .Where(x => x.TrangThai != ReportStatus.InvoiceDraft && x.TrangThai != ReportStatus.InvoiceCancelled)
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Select(x => new { x.NgayLap, x.TongTien, x.NhanVienLapId })
            .ToListAsync(ct);

        // B2. Hóa đơn dịch vụ
        var services = await db.Set<HoaDonDichVu>().AsNoTracking()
            .Where(x => x.TrangThai != ReportStatus.InvoiceDraft && x.TrangThai != ReportStatus.InvoiceCancelled)
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Select(x => new { x.NgayLap, x.TongTien, x.NhanVienLapId })
            .ToListAsync(ct);

        // B3. Gộp 2 loại, đổi ngày lập sang giờ Việt Nam
        var roomItems = rooms.Select(x => new InvoiceItem(HotelTime.Local(x.NgayLap), x.TongTien, x.NhanVienLapId, true));
        var serviceItems = services.Select(x => new InvoiceItem(HotelTime.Local(x.NgayLap), x.TongTien, x.NhanVienLapId, false));
        return roomItems.Concat(serviceItems).ToList();
    }

    /// <summary>Đọc phiếu nhập hàng đã xác nhận trong khoảng (CHI loại 1: tiền trả nhà cung cấp), theo ngày xác nhận.</summary>
    private async Task<List<(DateTime Local, decimal Amount)>> LoadPurchasesAsync(ReportScope scope, CancellationToken ct)
    {
        var rows = await db.PhieuNhaps.AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PurchaseConfirmed)
            .Where(x => x.XacNhanLuc >= scope.Start && x.XacNhanLuc < scope.End)
            .Select(x => new { x.XacNhanLuc, x.TongThanhToan })
            .ToListAsync(ct);
        return rows
            .Select(x => (Local: HotelTime.Local(x.XacNhanLuc!.Value), Amount: x.TongThanhToan))
            .Where(x => scope.Keep(x.Local))
            .ToList();
    }

    /// <summary>
    /// Đọc phiếu hoàn tiền đã chi cho khách trong khoảng (CHI loại 2) – CHỈ hoàn lại tiền thanh toán hóa đơn.
    /// 06/12/2026: KHÔNG tính phiếu hoàn CỌC. Tiền cọc chưa bao giờ được tính là doanh thu (doanh thu = hóa đơn đã lập),
    /// nên trả lại cọc khi khách hủy chỉ là trả lại tiền của khách, không phải chi phí của khách sạn.
    /// (Trước đây hoàn cọc bị trừ như chi phí → "Thu – chi" bị thấp sai.)
    /// </summary>
    private async Task<List<(DateTime Local, decimal Amount)>> LoadRefundsAsync(ReportScope scope, CancellationToken ct)
    {
        var rows = await db.Set<PhieuHoanTien>().AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PaymentSuccess && x.PhieuCocId == null)
            .Where(x => x.ThoiGianHoan >= scope.Start && x.ThoiGianHoan < scope.End)
            .Select(x => new { x.ThoiGianHoan, x.SoTien })
            .ToListAsync(ct);
        return rows
            .Select(x => (Local: HotelTime.Local(x.ThoiGianHoan), Amount: x.SoTien))
            .Where(x => scope.Keep(x.Local))
            .ToList();
    }
}
