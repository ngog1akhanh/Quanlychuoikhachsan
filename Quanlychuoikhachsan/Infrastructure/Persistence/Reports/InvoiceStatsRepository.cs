using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Reports;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Infrastructure.Persistence.Reports;

/// <summary>
/// LỚP DỮ LIỆU (DAL) của 4 thống kê hóa đơn (InvoiceStatsService – tab HĐ theo thời gian, HĐ theo nhân viên,
/// Sản phẩm, Doanh thu – chi). Mỗi hàm = MỘT truy vấn database, trả về dòng dữ liệu thô (giờ UTC).
/// Không chia kỳ, không cộng theo kỳ – việc đó là của lớp nghiệp vụ.
/// Tham số start / end: khoảng thời gian UTC [start, end).
/// </summary>
public sealed class InvoiceStatsRepository(HotelDbContext db)
{
    // ---------------------------------------------------------------- HÓA ĐƠN (HD, NV, DT)

    /// <summary>[HD-B2] [NV-B2] [DT-B2] Hóa đơn phòng đã lập (bỏ nháp, đã hủy) trong khoảng.</summary>
    public async Task<List<InvoiceRow>> LoadRoomInvoicesAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.HoaDonPhongs.AsNoTracking()
            .Where(x => x.TrangThai != ReportStatus.InvoiceDraft && x.TrangThai != ReportStatus.InvoiceCancelled)
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Select(x => new { x.NgayLap, x.TongTien, x.NhanVienLapId })
            .ToListAsync(ct);
        return rows.Select(x => new InvoiceRow(x.NgayLap, x.TongTien, x.NhanVienLapId)).ToList();
    }

    /// <summary>[HD-B2] [NV-B2] [DT-B2] Hóa đơn dịch vụ đã lập (bỏ nháp, đã hủy) trong khoảng.</summary>
    public async Task<List<InvoiceRow>> LoadServiceInvoicesAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.Set<HoaDonDichVu>().AsNoTracking()
            .Where(x => x.TrangThai != ReportStatus.InvoiceDraft && x.TrangThai != ReportStatus.InvoiceCancelled)
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Select(x => new { x.NgayLap, x.TongTien, x.NhanVienLapId })
            .ToListAsync(ct);
        return rows.Select(x => new InvoiceRow(x.NgayLap, x.TongTien, x.NhanVienLapId)).ToList();
    }

    /// <summary>[NV-B2] Mã + họ tên mọi nhân viên (tra người lập hóa đơn).</summary>
    public async Task<Dictionary<long, StaffNameRow>> LoadStaffNamesAsync(CancellationToken ct)
        => await db.NhanViens.AsNoTracking()
            .Select(x => new { x.Id, x.MaNhanVien, x.HoTen })
            .ToDictionaryAsync(x => x.Id, x => new StaffNameRow(x.MaNhanVien, x.HoTen), ct);

    /// <summary>[KH-B2] Hóa đơn phòng + dịch vụ đã lập (bỏ nháp, đã hủy) trong khoảng, kèm khách hàng của booking.</summary>
    public async Task<List<CustomerInvoiceRow>> LoadInvoicesWithCustomerAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rooms = await db.HoaDonPhongs.AsNoTracking()
            .Where(x => x.TrangThai != ReportStatus.InvoiceDraft && x.TrangThai != ReportStatus.InvoiceCancelled)
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Join(db.DatPhongs.AsNoTracking(), h => h.DatPhongId, d => d.Id, (h, d) => new { h.NgayLap, h.TongTien, d.KhachHangId })
            .ToListAsync(ct);
        var services = await db.Set<HoaDonDichVu>().AsNoTracking()
            .Where(x => x.TrangThai != ReportStatus.InvoiceDraft && x.TrangThai != ReportStatus.InvoiceCancelled)
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Join(db.DatPhongs.AsNoTracking(), h => h.DatPhongId, d => d.Id, (h, d) => new { h.NgayLap, h.TongTien, d.KhachHangId })
            .ToListAsync(ct);
        return rooms.Select(x => new CustomerInvoiceRow(x.NgayLap, x.TongTien, x.KhachHangId, true))
            .Concat(services.Select(x => new CustomerInvoiceRow(x.NgayLap, x.TongTien, x.KhachHangId, false)))
            .ToList();
    }

    /// <summary>[KH-B2] Mã + họ tên các khách hàng cần hiển thị.</summary>
    public async Task<Dictionary<long, CustomerNameRow>> LoadCustomerNamesAsync(IReadOnlyCollection<long> ids, CancellationToken ct)
        => await db.KhachHangs.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.MaKhachHang, x.HoTen })
            .ToDictionaryAsync(x => x.Id, x => new CustomerNameRow(x.MaKhachHang, x.HoTen), ct);

    /// <summary>[HD-B2] Tiền phòng (dòng TIEN_PHONG) cộng theo (tên loại phòng, ngày lập hóa đơn).</summary>
    public async Task<List<RoomTypeAmountRow>> LoadRoomChargeByTypeAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        // Dòng tiền phòng -> hóa đơn -> chi tiết đặt phòng -> phòng -> loại phòng
        var rows = await (
            from line in db.ChiTietHoaDonPhongs
            join inv in db.HoaDonPhongs on line.HoaDonPhongId equals inv.Id
            join detail in db.ChiTietDatPhongs on line.ChiTietDatPhongId equals (long?)detail.Id
            join room in db.Phongs on detail.PhongId equals room.Id
            join type in db.LoaiPhongs on room.LoaiPhongId equals type.Id
            where line.LoaiDong == ReportStatus.LineRoomCharge
                && inv.TrangThai != ReportStatus.InvoiceDraft && inv.TrangThai != ReportStatus.InvoiceCancelled
                && inv.NgayLap >= start && inv.NgayLap < end
            group line by new { type.TenLoaiPhong, inv.NgayLap } into g
            select new { Name = g.Key.TenLoaiPhong, g.Key.NgayLap, Amount = g.Sum(x => x.ThanhTien) })
            .AsNoTracking()
            .ToListAsync(ct);
        return rows.Select(x => new RoomTypeAmountRow(x.Name, x.NgayLap, x.Amount)).ToList();
    }

    // ---------------------------------------------------------------- SẢN PHẨM (SP)

    /// <summary>[SP-B2] Dòng hóa đơn dịch vụ -> lần sử dụng -> danh mục dịch vụ.</summary>
    public async Task<List<ServiceLineRow>> LoadServiceLinesAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await (
            from line in db.Set<ChiTietHoaDonDichVu>()
            join inv in db.Set<HoaDonDichVu>() on line.HoaDonDichVuId equals inv.Id
            join use in db.Set<SuDungDichVu>() on line.SuDungDichVuId equals use.Id
            join svc in db.Set<DichVu>() on use.DichVuId equals svc.Id
            where inv.TrangThai != ReportStatus.InvoiceDraft && inv.TrangThai != ReportStatus.InvoiceCancelled
                && inv.NgayLap >= start && inv.NgayLap < end
            select new { inv.NgayLap, svc.Id, svc.TenDichVu, svc.DonViTinh, use.SoLuong, line.ThanhTien })
            .AsNoTracking()
            .ToListAsync(ct);
        return rows.Select(x => new ServiceLineRow(x.NgayLap, x.Id, x.TenDichVu, x.DonViTinh, x.SoLuong, x.ThanhTien)).ToList();
    }

    /// <summary>[SP-B2] Dòng TIEN_PHONG -> chi tiết đặt phòng -> phòng -> loại phòng (1 dòng = 1 đêm).</summary>
    public async Task<List<RoomLineRow>> LoadRoomLinesAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await (
            from line in db.ChiTietHoaDonPhongs
            join inv in db.HoaDonPhongs on line.HoaDonPhongId equals inv.Id
            join detail in db.ChiTietDatPhongs on line.ChiTietDatPhongId equals (long?)detail.Id
            join room in db.Phongs on detail.PhongId equals room.Id
            join type in db.LoaiPhongs on room.LoaiPhongId equals type.Id
            where line.LoaiDong == ReportStatus.LineRoomCharge
                && inv.TrangThai != ReportStatus.InvoiceDraft && inv.TrangThai != ReportStatus.InvoiceCancelled
                && inv.NgayLap >= start && inv.NgayLap < end
            select new { inv.NgayLap, type.Id, type.TenLoaiPhong, line.SoLuong, line.ThanhTien })
            .AsNoTracking()
            .ToListAsync(ct);
        return rows.Select(x => new RoomLineRow(x.NgayLap, x.Id, x.TenLoaiPhong, x.SoLuong, x.ThanhTien)).ToList();
    }

    // ---------------------------------------------------------------- TIỀN VÀO / RA (DT, HD)

    /// <summary>[DT-B2] [HD-B2] Phiếu nhập hàng đã xác nhận (tiền CHI cho nhà cung cấp), theo ngày xác nhận.</summary>
    public async Task<List<MoneyRow>> LoadPurchasesAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.PhieuNhaps.AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PurchaseConfirmed)
            .Where(x => x.XacNhanLuc >= start && x.XacNhanLuc < end)
            .Select(x => new { x.XacNhanLuc, x.TongThanhToan })
            .ToListAsync(ct);
        return rows.Select(x => new MoneyRow(x.XacNhanLuc!.Value, x.TongThanhToan)).ToList();
    }

    /// <summary>[DT-B2] Phiếu hoàn tiền đã chi cho khách (thành công), theo thời điểm hoàn.</summary>
    public async Task<List<MoneyRow>> LoadRefundsAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.Set<PhieuHoanTien>().AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PaymentSuccess)
            .Where(x => x.ThoiGianHoan >= start && x.ThoiGianHoan < end)
            .Select(x => new { x.ThoiGianHoan, x.SoTien })
            .ToListAsync(ct);
        return rows.Select(x => new MoneyRow(x.ThoiGianHoan, x.SoTien)).ToList();
    }

    /// <summary>[DT-B2] Thanh toán hóa đơn PHÒNG thành công trong khoảng.</summary>
    public async Task<List<MoneyRow>> LoadRoomPaymentsAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.ThanhToanHoaDonPhongs.AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PaymentSuccess)
            .Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end)
            .Select(x => new { x.ThoiGianThanhToan, x.SoTien })
            .ToListAsync(ct);
        return rows.Select(x => new MoneyRow(x.ThoiGianThanhToan, x.SoTien)).ToList();
    }

    /// <summary>[DT-B2] Thanh toán hóa đơn DỊCH VỤ thành công trong khoảng.</summary>
    public async Task<List<MoneyRow>> LoadServicePaymentsAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.Set<ThanhToanDichVu>().AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PaymentSuccess)
            .Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end)
            .Select(x => new { x.ThoiGianThanhToan, x.SoTien })
            .ToListAsync(ct);
        return rows.Select(x => new MoneyRow(x.ThoiGianThanhToan, x.SoTien)).ToList();
    }

    /// <summary>[DT-B2] Cọc khách đã trả (phiếu cọc Đã thanh toán), theo thời điểm nhận cọc.</summary>
    public async Task<List<MoneyRow>> LoadDepositsReceivedAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.PhieuCocs.AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.DepositPaid)
            .Where(x => x.ThoiGianCoc >= start && x.ThoiGianCoc < end)
            .Select(x => new { x.ThoiGianCoc, x.SoTien })
            .ToListAsync(ct);
        return rows.Select(x => new MoneyRow(x.ThoiGianCoc, x.SoTien)).ToList();
    }

    // ---------------------------------------------------------------- PHÍ HỦY / CỌC GIỮ (DT)

    /// <summary>[DT-B2] Booking Đã hủy / Không đến có giờ nhận phòng dự kiến trong [from, to).</summary>
    public async Task<List<ClosedBookingRow>> LoadClosedBookingsAsync(DateTime from, DateTime to, CancellationToken ct)
    {
        string[] closed = [ReportStatus.BookingCancelled, ReportStatus.BookingNoShow];
        var rows = await db.DatPhongs.AsNoTracking()
            .Where(x => closed.Contains(x.TrangThai) && x.DuKienNhan >= from && x.DuKienNhan < to)
            .Select(x => new { x.Id, x.TrangThai, x.DuKienNhan })
            .ToListAsync(ct);
        return rows.Select(x => new ClosedBookingRow(x.Id, x.TrangThai, x.DuKienNhan)).ToList();
    }

    /// <summary>[DT-B2] Phiếu cọc đã thanh toán của các booking.</summary>
    public async Task<List<DepositRow>> LoadPaidDepositsAsync(IReadOnlyCollection<long> bookingIds, CancellationToken ct)
    {
        var ids = bookingIds.ToList();
        var rows = await db.PhieuCocs.AsNoTracking()
            .Where(x => ids.Contains(x.DatPhongId) && x.TrangThai == ReportStatus.DepositPaid)
            .Select(x => new { x.Id, x.DatPhongId, x.SoTien })
            .ToListAsync(ct);
        return rows.Select(x => new DepositRow(x.Id, x.DatPhongId, x.SoTien)).ToList();
    }

    /// <summary>[DT-B2] Tổng tiền đã / sẽ hoàn của từng phiếu cọc (bỏ phiếu hoàn đã hủy). Khóa = id phiếu cọc.</summary>
    public async Task<Dictionary<long, decimal>> LoadRefundedByDepositAsync(IReadOnlyCollection<long> depositIds, CancellationToken ct)
    {
        var ids = depositIds.ToList();
        return await db.Set<PhieuHoanTien>().AsNoTracking()
            .Where(x => x.PhieuCocId != null && ids.Contains(x.PhieuCocId.Value) && x.TrangThai != ReportStatus.RefundCancelled)
            .GroupBy(x => x.PhieuCocId!.Value)
            .Select(x => new { DepositId = x.Key, Amount = x.Sum(v => v.SoTien) })
            .ToDictionaryAsync(x => x.DepositId, x => x.Amount, ct);
    }

    /// <summary>[DT-B2] Thời điểm (UTC) booking chuyển sang Đã hủy / Không đến, theo lịch sử trạng thái. Khóa = id booking.</summary>
    public async Task<Dictionary<long, DateTime>> LoadClosedAtAsync(IReadOnlyCollection<long> bookingIds, CancellationToken ct)
    {
        var ids = bookingIds.ToList();
        string[] closed = [ReportStatus.BookingCancelled, ReportStatus.BookingNoShow];
        return await db.Set<LichSuTrangThaiDatPhong>().AsNoTracking()
            .Where(x => ids.Contains(x.DatPhongId) && closed.Contains(x.TrangThaiMoi))
            .GroupBy(x => x.DatPhongId)
            .Select(x => new { BookingId = x.Key, At = x.Max(v => v.CreatedAt) })
            .ToDictionaryAsync(x => x.BookingId, x => x.At, ct);
    }
}
