using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Reports;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Infrastructure.Persistence.Reports;

/// <summary>
/// LỚP DỮ LIỆU (DAL) của các báo cáo vận hành (OperationalReportService): [DP] đặt phòng, [DV] dịch vụ, [KH] khách hàng,
/// [KHO] nhập – xuất – tồn, [KHOCT] chi tiết mặt hàng, [CSK] công suất theo kỳ, [NH] nhập hàng, [CC] cơ cấu doanh thu,
/// [VH] vận hành trong ngày. Mỗi hàm = MỘT truy vấn database. start / end: khoảng thời gian UTC [start, end).
/// </summary>
public sealed class OperationalReportRepository(HotelDbContext db)
{
    // ================================================================ [DP] ĐẶT PHÒNG

    /// <summary>[DP-B2] Đặt phòng tạo trong khoảng, cộng theo trạng thái (số booking, tổng tiền dự kiến).</summary>
    public async Task<List<StatusTotalRow>> LoadBookingsByStatusAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.DatPhongs
            .Where(x => x.NgayDat >= start && x.NgayDat < end)
            .GroupBy(x => x.TrangThai)
            .Select(g => new { Status = g.Key, Count = g.Count(), Total = g.Sum(x => x.TongTienDuKien) })
            .ToListAsync(ct);
        return rows.Select(x => new StatusTotalRow(x.Status, x.Count, x.Total)).ToList();
    }

    /// <summary>[DP-B2] Yêu cầu hủy gửi trong khoảng, cộng theo trạng thái (số yêu cầu, tiền hoàn được duyệt).</summary>
    public async Task<List<StatusTotalRow>> LoadCancellationsByStatusAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.YeuCauHuyDatPhongs
            .Where(x => x.ThoiGianYeuCau >= start && x.ThoiGianYeuCau < end)
            .GroupBy(x => x.TrangThai)
            .Select(g => new { Status = g.Key, Count = g.Count(), ApprovedRefund = g.Sum(x => x.SoTienHoanDuyet) })
            .ToListAsync(ct);
        return rows.Select(x => new StatusTotalRow(x.Status, x.Count, x.ApprovedRefund)).ToList();
    }

    /// <summary>[DP-B2] Tổng tiền cọc đã thu trong khoảng.</summary>
    public async Task<decimal> SumDepositsAsync(DateTime start, DateTime end, CancellationToken ct)
        => await db.PhieuCocs
            .Where(x => x.ThoiGianCoc >= start && x.ThoiGianCoc < end && x.TrangThai == ReportStatus.DepositPaid)
            .SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;

    /// <summary>[DP-B2] Tổng tiền đã hoàn cho khách (thành công) trong khoảng.</summary>
    public async Task<decimal> SumRefundsAsync(DateTime start, DateTime end, CancellationToken ct)
        => await db.Set<PhieuHoanTien>()
            .Where(x => x.ThoiGianHoan >= start && x.ThoiGianHoan < end && x.TrangThai == ReportStatus.PaymentSuccess)
            .SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;

    // ================================================================ [DV] DỊCH VỤ

    /// <summary>[DV-B2] Lượt dùng dịch vụ đã phục vụ xong trong khoảng, cộng theo dịch vụ (bỏ lượt thuộc hóa đơn dịch vụ đã hủy).</summary>
    public async Task<List<ServiceUsageDataRow>> LoadServiceUsageAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await (
            from usage in db.Set<SuDungDichVu>()
            join service in db.Set<DichVu>() on usage.DichVuId equals service.Id
            where usage.TrangThai == ReportStatus.ServiceDone
                && usage.ThoiGianPhucVu >= start && usage.ThoiGianPhucVu < end
                // Lượt dùng KHÔNG nằm trong hóa đơn dịch vụ đã hủy
                && !db.Set<ChiTietHoaDonDichVu>().Any(l => l.SuDungDichVuId == usage.Id
                    && db.Set<HoaDonDichVu>().Any(i => i.Id == l.HoaDonDichVuId && i.TrangThai == ReportStatus.InvoiceCancelled))
            group usage by new { service.Id, service.TenDichVu } into g
            orderby g.Sum(x => x.ThanhTien) descending
            select new { g.Key.Id, Name = g.Key.TenDichVu, Requests = g.Count(), Quantity = g.Sum(x => x.SoLuong), Amount = g.Sum(x => x.ThanhTien) })
            .ToListAsync(ct);
        return rows.Select(x => new ServiceUsageDataRow(x.Id, x.Name, x.Requests, x.Quantity, x.Amount)).ToList();
    }

    // ================================================================ [KH] KHÁCH HÀNG

    /// <summary>[KH-B2] Khách có lượt ở trong khoảng (dự kiến nhận phòng trong khoảng, đang ở hoặc đã trả).</summary>
    public Task<List<long>> LoadStayingCustomerIdsAsync(DateTime start, DateTime end, CancellationToken ct)
        => db.DatPhongs
            .Where(x => x.DuKienNhan >= start && x.DuKienNhan < end)
            .Where(x => x.TrangThai == ReportStatus.StayInHouse || x.TrangThai == ReportStatus.StayCheckedOut)
            .Select(x => x.KhachHangId)
            .Distinct()
            .ToListAsync(ct);

    /// <summary>[KH-B2] Trong các khách đã cho, số khách đã từng trả phòng TRƯỚC thời điểm start (khách quay lại).</summary>
    public Task<int> CountReturningAsync(IReadOnlyCollection<long> customerIds, DateTime start, CancellationToken ct)
    {
        var ids = customerIds.ToList();
        return db.DatPhongs
            .Where(x => ids.Contains(x.KhachHangId) && x.DuKienNhan < start && x.TrangThai == ReportStatus.StayCheckedOut)
            .Select(x => x.KhachHangId)
            .Distinct()
            .CountAsync(ct);
    }

    /// <summary>[KH-B2] Điểm tổng các đánh giá trong khoảng.</summary>
    public Task<List<double>> LoadRatingsAsync(DateTime start, DateTime end, CancellationToken ct)
        => db.Set<DanhGia>()
            .Where(x => x.NgayDanhGia >= start && x.NgayDanhGia < end)
            .Select(x => (double)x.DiemTong)
            .ToListAsync(ct);

    /// <summary>[KH-B2] Số khách có người lưu trú quốc tịch khác Việt Nam trong các lượt ở của khoảng.</summary>
    public Task<int> CountForeignCustomersAsync(DateTime start, DateTime end, CancellationToken ct)
        => (from guest in db.Set<KhachLuuTru>()
            join detail in db.ChiTietDatPhongs on guest.ChiTietDatPhongId equals detail.Id
            join booking in db.DatPhongs on detail.DatPhongId equals booking.Id
            where booking.DuKienNhan >= start && booking.DuKienNhan < end
                && (booking.TrangThai == ReportStatus.StayInHouse || booking.TrangThai == ReportStatus.StayCheckedOut)
                && guest.QuocTich != null && guest.QuocTich != ""
                && guest.QuocTich != "Việt Nam" && guest.QuocTich != "Viet Nam" && guest.QuocTich != "VN"
            select booking.KhachHangId)
            .Distinct()
            .CountAsync(ct);

    /// <summary>[KH-B2] Số voucher bồi thường (đợt BOI_THUONG) đã tặng trong khoảng.</summary>
    public Task<int> CountCompensationVouchersAsync(DateTime start, DateTime end, CancellationToken ct)
        => (from voucher in db.Set<VoucherTang>()
            join policy in db.ChinhSachGias on voucher.ChinhSachGiaId equals policy.Id
            join campaign in db.Set<DotKhuyenMai>() on policy.DotKhuyenMaiId equals (long?)campaign.Id
            where campaign.MaDot == ReportStatus.CompensationCampaign && voucher.NgayTang >= start && voucher.NgayTang < end
            select voucher.Id)
            .CountAsync(ct);

    /// <summary>[KH-B2] Số hồ sơ khách tạo mới trong khoảng.</summary>
    public Task<int> CountNewProfilesAsync(DateTime start, DateTime end, CancellationToken ct)
        => db.KhachHangs.CountAsync(x => x.CreatedAt >= start && x.CreatedAt < end, ct);

    /// <summary>[KH-B2] Tiền hóa đơn PHÒNG đã lập trong khoảng, gắn với khách + booking.</summary>
    public async Task<List<CustomerSpendRow>> LoadRoomSpendAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await (
            from invoice in db.HoaDonPhongs
            join booking in db.DatPhongs on invoice.DatPhongId equals booking.Id
            where invoice.TrangThai != ReportStatus.InvoiceDraft && invoice.TrangThai != ReportStatus.InvoiceCancelled
                && invoice.NgayLap >= start && invoice.NgayLap < end
            select new { booking.KhachHangId, BookingId = booking.Id, invoice.TongTien })
            .ToListAsync(ct);
        return rows.Select(x => new CustomerSpendRow(x.KhachHangId, x.BookingId, x.TongTien)).ToList();
    }

    /// <summary>[KH-B2] Tiền hóa đơn DỊCH VỤ đã lập trong khoảng, gắn với khách + booking.</summary>
    public async Task<List<CustomerSpendRow>> LoadServiceSpendAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await (
            from invoice in db.Set<HoaDonDichVu>()
            join booking in db.DatPhongs on invoice.DatPhongId equals booking.Id
            where invoice.TrangThai != ReportStatus.InvoiceDraft && invoice.TrangThai != ReportStatus.InvoiceCancelled
                && invoice.NgayLap >= start && invoice.NgayLap < end
            select new { booking.KhachHangId, BookingId = booking.Id, invoice.TongTien })
            .ToListAsync(ct);
        return rows.Select(x => new CustomerSpendRow(x.KhachHangId, x.BookingId, x.TongTien)).ToList();
    }

    /// <summary>[KH-B2] Mã + họ tên của các khách. Khóa = id khách.</summary>
    public async Task<Dictionary<long, (string Code, string Name)>> LoadCustomerNamesAsync(IReadOnlyCollection<long> customerIds, CancellationToken ct)
    {
        var ids = customerIds.ToList();
        var rows = await db.KhachHangs.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.MaKhachHang, x.HoTen })
            .ToListAsync(ct);
        return rows.ToDictionary(x => x.Id, x => (x.MaKhachHang, x.HoTen));
    }

    // ================================================================ [KHO] NHẬP – XUẤT – TỒN

    /// <summary>[KHO-B1] Kho có tồn tại không.</summary>
    public Task<bool> WarehouseExistsAsync(long warehouseId, CancellationToken ct)
        => db.Khos.AnyAsync(x => x.Id == warehouseId, ct);

    /// <summary>[KHO-B2] Cộng giao dịch kho theo mặt hàng: tồn đầu (trước start), nhập / xuất trong khoảng, tồn cuối (đến end).</summary>
    public async Task<List<StockTotalRow>> LoadStockTotalsAsync(long warehouseId, DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.GiaoDichKhos
            .Where(x => x.KhoId == warehouseId && x.ThoiGian < end)
            .GroupBy(x => x.DanhMucHangHoaId)
            .Select(g => new
            {
                ItemId = g.Key,
                Opening = g.Sum(x => x.ThoiGian < start ? x.SoLuongThayDoi : 0),
                Received = g.Sum(x => x.ThoiGian >= start && x.SoLuongThayDoi > 0 ? x.SoLuongThayDoi : 0),
                Issued = g.Sum(x => x.ThoiGian >= start && x.SoLuongThayDoi < 0 ? -x.SoLuongThayDoi : 0),
                Closing = g.Sum(x => x.SoLuongThayDoi)
            })
            .ToListAsync(ct);
        return rows.Select(x => new StockTotalRow(x.ItemId, x.Opening, x.Received, x.Issued, x.Closing)).ToList();
    }

    /// <summary>[KHO-B2] Giá trị nhập (Σ thành tiền dòng phiếu nhập ĐÃ XÁC NHẬN trong khoảng) theo mặt hàng.</summary>
    public async Task<List<ItemValueRow>> LoadPurchaseValuesAsync(long warehouseId, DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await (
            from line in db.Set<ChiTietPhieuNhap>()
            join order in db.PhieuNhaps on line.PhieuNhapId equals order.Id
            where order.KhoId == warehouseId && order.TrangThai == ReportStatus.PurchaseConfirmed
                && order.XacNhanLuc >= start && order.XacNhanLuc < end
            group line by line.DanhMucHangHoaId into g
            select new { ItemId = g.Key, Value = g.Sum(x => x.ThanhTien) })
            .ToListAsync(ct);
        return rows.Select(x => new ItemValueRow(x.ItemId, x.Value)).ToList();
    }

    /// <summary>[KHO-B2] Toàn bộ danh mục hàng hóa.</summary>
    public Task<List<DanhMucHangHoa>> LoadItemsAsync(CancellationToken ct)
        => db.DanhMucHangHoas.AsNoTracking().ToListAsync(ct);

    // ================================================================ [KHOCT] CHI TIẾT MẶT HÀNG

    /// <summary>[KHOCT-B2] Một kho (null nếu không có).</summary>
    public Task<Kho?> FindWarehouseAsync(long warehouseId, CancellationToken ct)
        => db.Khos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == warehouseId, ct);

    /// <summary>[KHOCT-B2] Một mặt hàng (null nếu không có).</summary>
    public Task<DanhMucHangHoa?> FindItemAsync(long itemId, CancellationToken ct)
        => db.DanhMucHangHoas.AsNoTracking().SingleOrDefaultAsync(x => x.Id == itemId, ct);

    /// <summary>[KHOCT-B2] Tên đơn vị tính.</summary>
    public Task<string?> FindUnitNameAsync(long unitId, CancellationToken ct)
        => db.DonViTinhs.AsNoTracking()
            .Where(x => x.Id == unitId)
            .Select(x => x.TenDonVi)
            .SingleOrDefaultAsync(ct);

    /// <summary>[KHOCT-B2] Mọi giao dịch của mặt hàng trong kho đến trước end.</summary>
    public async Task<List<StockMoveRow>> LoadStockMovesAsync(long warehouseId, long itemId, DateTime end, CancellationToken ct)
    {
        var rows = await db.GiaoDichKhos.AsNoTracking()
            .Where(x => x.KhoId == warehouseId && x.DanhMucHangHoaId == itemId && x.ThoiGian < end)
            .Select(x => new { x.MaGiaoDich, x.LoaiGiaoDich, x.SoLuongThayDoi, x.ThoiGian, x.ThamChieu, x.GhiChu, x.LoHangId })
            .ToListAsync(ct);
        return rows.Select(x => new StockMoveRow(x.MaGiaoDich, x.LoaiGiaoDich, x.SoLuongThayDoi, x.ThoiGian, x.ThamChieu, x.GhiChu, x.LoHangId)).ToList();
    }

    /// <summary>[KHOCT-B2] Các lần nhập mặt hàng (phiếu nhập đã xác nhận trong khoảng) kèm nhà cung cấp.</summary>
    public async Task<List<ItemPurchaseRow>> LoadItemPurchasesAsync(long warehouseId, long itemId, DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await (
            from line in db.ChiTietPhieuNhaps
            join order in db.PhieuNhaps on line.PhieuNhapId equals order.Id
            join supplier in db.NhaCungCaps on order.NhaCungCapId equals supplier.Id
            where line.DanhMucHangHoaId == itemId && order.KhoId == warehouseId && order.TrangThai == ReportStatus.PurchaseConfirmed
                && order.XacNhanLuc >= start && order.XacNhanLuc < end
            select new { supplier.TenNhaCungCap, line.SoLuong, line.ThanhTien })
            .ToListAsync(ct);
        return rows.Select(x => new ItemPurchaseRow(x.TenNhaCungCap, x.SoLuong, x.ThanhTien)).ToList();
    }

    /// <summary>[KHOCT-B2] Các lô hàng theo id. Khóa = id lô.</summary>
    public Task<Dictionary<long, LoHang>> LoadLotsAsync(IReadOnlyCollection<long> lotIds, CancellationToken ct)
    {
        var ids = lotIds.ToList();
        return db.LoHangs.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
    }

    // ================================================================ [CSK] CÔNG SUẤT THEO KỲ

    /// <summary>[CSK-B2] Các đêm đã bán (khách đang ở hoặc đã trả) có ngày lưu trú trong [fromDay, toDay].</summary>
    public async Task<List<SoldNightRow>> LoadSoldNightsAsync(DateOnly fromDay, DateOnly toDay, CancellationToken ct)
    {
        var rows = await (
            from night in db.GiaDemDatPhongs
            join detail in db.ChiTietDatPhongs on night.ChiTietDatPhongId equals detail.Id
            where night.NgayLuuTru >= fromDay && night.NgayLuuTru <= toDay
                && (detail.TrangThai == ReportStatus.StayInHouse || detail.TrangThai == ReportStatus.StayCheckedOut)
            select new { night.NgayLuuTru, night.GiaSauDieuChinh })
            .ToListAsync(ct);
        return rows.Select(x => new SoldNightRow(x.NgayLuuTru, x.GiaSauDieuChinh)).ToList();
    }

    /// <summary>[CSK-B2] Số phòng đang hoạt động (bỏ phòng ngừng sử dụng).</summary>
    public Task<int> CountActiveRoomsAsync(CancellationToken ct)
        => db.Phongs.CountAsync(x => x.TrangThai != ReportStatus.RoomOutOfService, ct);

    // ================================================================ [NH] NHẬP HÀNG

    /// <summary>[NH-B2] Phiếu nhập đã xác nhận trong khoảng (theo ngày xác nhận), cộng theo nhà cung cấp. warehouseId null = mọi kho.</summary>
    public async Task<List<SupplierPurchaseDataRow>> LoadPurchasesBySupplierAsync(DateTime start, DateTime end, long? warehouseId, CancellationToken ct)
    {
        var rows = await db.PhieuNhaps.AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PurchaseConfirmed && x.XacNhanLuc >= start && x.XacNhanLuc < end)
            .Where(x => !warehouseId.HasValue || x.KhoId == warehouseId)
            .GroupBy(x => x.NhaCungCapId)
            .Select(g => new
            {
                SupplierId = g.Key,
                Orders = g.Count(),
                Goods = g.Sum(x => x.TongTienHang),
                Discount = g.Sum(x => x.ChietKhau),
                Tax = g.Sum(x => x.TienThue),
                Total = g.Sum(x => x.TongThanhToan)
            })
            .ToListAsync(ct);
        return rows.Select(x => new SupplierPurchaseDataRow(x.SupplierId, x.Orders, x.Goods, x.Discount, x.Tax, x.Total)).ToList();
    }

    /// <summary>[NH-B2] Tên nhà cung cấp. Khóa = id.</summary>
    public Task<Dictionary<long, string>> LoadSupplierNamesAsync(IReadOnlyCollection<long> supplierIds, CancellationToken ct)
    {
        var ids = supplierIds.ToList();
        return db.NhaCungCaps.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.TenNhaCungCap, ct);
    }

    // ================================================================ [CC] CƠ CẤU DOANH THU

    /// <summary>[CC-B2] Hóa đơn phòng đã lập trong khoảng: ngày lập + tổng tiền.</summary>
    public async Task<List<MoneyRow>> LoadRoomInvoiceTotalsAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.HoaDonPhongs
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Where(x => x.TrangThai != ReportStatus.InvoiceCancelled && x.TrangThai != ReportStatus.InvoiceDraft)
            .Select(x => new { x.NgayLap, x.TongTien })
            .ToListAsync(ct);
        return rows.Select(x => new MoneyRow(x.NgayLap, x.TongTien)).ToList();
    }

    /// <summary>[CC-B2] Hóa đơn dịch vụ đã lập trong khoảng: ngày lập + tổng tiền.</summary>
    public async Task<List<MoneyRow>> LoadServiceInvoiceTotalsAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.Set<HoaDonDichVu>()
            .Where(x => x.NgayLap >= start && x.NgayLap < end)
            .Where(x => x.TrangThai != ReportStatus.InvoiceCancelled && x.TrangThai != ReportStatus.InvoiceDraft)
            .Select(x => new { x.NgayLap, x.TongTien })
            .ToListAsync(ct);
        return rows.Select(x => new MoneyRow(x.NgayLap, x.TongTien)).ToList();
    }

    /// <summary>[CC-B2] Thanh toán hóa đơn phòng thành công trong khoảng: phương thức + số tiền.</summary>
    public async Task<List<PaymentRow>> LoadRoomPaymentsByMethodAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.ThanhToanHoaDonPhongs
            .Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end && x.TrangThai == ReportStatus.PaymentSuccess)
            .Select(x => new { x.PhuongThucId, x.SoTien })
            .ToListAsync(ct);
        return rows.Select(x => new PaymentRow(x.PhuongThucId, x.SoTien)).ToList();
    }

    /// <summary>[CC-B2] Thanh toán hóa đơn dịch vụ thành công trong khoảng: phương thức + số tiền.</summary>
    public async Task<List<PaymentRow>> LoadServicePaymentsByMethodAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.Set<ThanhToanDichVu>()
            .Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end && x.TrangThai == ReportStatus.PaymentSuccess)
            .Select(x => new { x.PhuongThucId, x.SoTien })
            .ToListAsync(ct);
        return rows.Select(x => new PaymentRow(x.PhuongThucId, x.SoTien)).ToList();
    }

    /// <summary>[CC-B2] Tiền phòng (dòng TIEN_PHONG) theo loại phòng trong khoảng.</summary>
    public async Task<List<RoomTypeRevenueDataRow>> LoadRoomRevenueByTypeAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await (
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
        return rows.Select(x => new RoomTypeRevenueDataRow(x.RoomTypeId, x.Revenue)).ToList();
    }

    // ================================================================ [VH] VẬN HÀNH TRONG NGÀY

    /// <summary>[VH-B2] Số phòng theo trạng thái.</summary>
    public async Task<List<StatusCountRow>> LoadRoomStatusCountsAsync(CancellationToken ct)
    {
        var rows = await db.Phongs
            .GroupBy(x => x.TrangThai)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        return rows.Select(x => new StatusCountRow(x.Status, x.Count)).ToList();
    }

    /// <summary>[VH-B2] Số booking BOOKED có giờ nhận phòng dự kiến trong khoảng (khách dự kiến đến).</summary>
    public Task<int> CountArrivalsAsync(DateTime start, DateTime end, CancellationToken ct)
        => db.DatPhongs.CountAsync(x => x.DuKienNhan >= start && x.DuKienNhan < end && x.TrangThai == ReportStatus.BookingBooked, ct);

    /// <summary>[VH-B2] Số booking đang ở có giờ trả phòng dự kiến trong khoảng (khách dự kiến đi).</summary>
    public Task<int> CountDeparturesAsync(DateTime start, DateTime end, CancellationToken ct)
        => db.DatPhongs.CountAsync(x => x.DuKienTra >= start && x.DuKienTra < end && x.TrangThai == ReportStatus.StayInHouse, ct);

    /// <summary>[VH-B2] Số yêu cầu hủy đang chờ duyệt.</summary>
    public Task<int> CountPendingCancellationsAsync(CancellationToken ct)
        => db.YeuCauHuyDatPhongs.CountAsync(x => x.TrangThai == ReportStatus.CancellationPending, ct);
}
