using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Authentication;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Api.Controllers;

[ApiController, Authorize, RequirePermission("REPORT_READ"), Route("v1/reports")]
public sealed class OperationalReportsController(HotelDbContext db) : ControllerBase
{
    [HttpGet("bookings")]
    public async Task<IActionResult> Bookings(DateOnly from, DateOnly to, CancellationToken ct)
    {
        Input.ReportRange(from, to); var start = HotelTime.StartOfDayUtc(from); var end = HotelTime.StartOfDayUtc(to.AddDays(1));
        var bookings = await db.DatPhongs.Where(x => x.NgayDat >= start && x.NgayDat < end).GroupBy(x => x.TrangThai).Select(g => new { Status = g.Key, Count = g.Count(), Total = g.Sum(x => x.TongTienDuKien) }).ToListAsync(ct);
        return Ok(new { From = from, To = to, Bookings = bookings,
            Cancellations = await db.YeuCauHuyDatPhongs.Where(x => x.ThoiGianYeuCau >= start && x.ThoiGianYeuCau < end).GroupBy(x => x.TrangThai).Select(g => new { Status = g.Key, Count = g.Count(), ApprovedRefund = g.Sum(x => x.SoTienHoanDuyet) }).ToListAsync(ct),
            Deposits = await db.PhieuCocs.Where(x => x.ThoiGianCoc >= start && x.ThoiGianCoc < end && x.TrangThai == "DA_THANH_TOAN").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0,
            Refunds = await db.Set<PhieuHoanTien>().Where(x => x.ThoiGianHoan >= start && x.ThoiGianHoan < end && x.TrangThai == "THANH_CONG").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0 });
    }
    [HttpGet("services")]
    public async Task<IActionResult> Services(DateOnly from, DateOnly to, CancellationToken ct)
    {
        Input.ReportRange(from, to); var start = HotelTime.StartOfDayUtc(from); var end = HotelTime.StartOfDayUtc(to.AddDays(1));
        return Ok(await (from usage in db.Set<SuDungDichVu>() join service in db.Set<DichVu>() on usage.DichVuId equals service.Id
            where usage.TrangThai == "HOAN_THANH" && usage.ThoiGianPhucVu >= start && usage.ThoiGianPhucVu < end
                // Bỏ lượt dùng có hóa đơn dịch vụ đã hủy – khớp với báo cáo doanh thu (cũng loại hóa đơn DA_HUY).
                && !db.Set<ChiTietHoaDonDichVu>().Any(l => l.SuDungDichVuId == usage.Id
                    && db.Set<HoaDonDichVu>().Any(i => i.Id == l.HoaDonDichVuId && i.TrangThai == "DA_HUY"))
            group usage by new { service.Id, service.TenDichVu } into g orderby g.Sum(x => x.ThanhTien) descending
            select new { g.Key.Id, Name = g.Key.TenDichVu, Requests = g.Count(), Quantity = g.Sum(x => x.SoLuong), Amount = g.Sum(x => x.ThanhTien) }).ToListAsync(ct));
    }
    [HttpGet("customers")]
    public async Task<IActionResult> Customers(DateOnly from, DateOnly to, CancellationToken ct)
    {
        Input.ReportRange(from, to); var start = HotelTime.StartOfDayUtc(from); var end = HotelTime.StartOfDayUtc(to.AddDays(1));
        var customerIds = await db.DatPhongs.Where(x => x.DuKienNhan >= start && x.DuKienNhan < end && (x.TrangThai == "DANG_O" || x.TrangThai == "DA_TRA")).Select(x => x.KhachHangId).Distinct().ToListAsync(ct);
        var returning = await db.DatPhongs.Where(x => customerIds.Contains(x.KhachHangId) && x.DuKienNhan < start && x.TrangThai == "DA_TRA").Select(x => x.KhachHangId).Distinct().CountAsync(ct);
        var ratings = await db.Set<DanhGia>().Where(x => x.NgayDanhGia >= start && x.NgayDanhGia < end).Select(x => (double)x.DiemTong).ToListAsync(ct);
        // Khách nước ngoài: khách có người lưu trú mang quốc tịch khác Việt Nam trong các lượt ở của kỳ.
        var foreign = await (from guest in db.Set<KhachLuuTru>()
                             join detail in db.ChiTietDatPhongs on guest.ChiTietDatPhongId equals detail.Id
                             join booking in db.DatPhongs on detail.DatPhongId equals booking.Id
                             where booking.DuKienNhan >= start && booking.DuKienNhan < end && (booking.TrangThai == "DANG_O" || booking.TrangThai == "DA_TRA")
                                 && guest.QuocTich != null && guest.QuocTich != "" && guest.QuocTich != "Việt Nam" && guest.QuocTich != "Viet Nam" && guest.QuocTich != "VN"
                             select booking.KhachHangId).Distinct().CountAsync(ct);
        // Voucher bồi thường đã tặng trong kỳ (đợt BOI_THUONG).
        var compensation = await (from voucher in db.Set<VoucherTang>()
                                  join policy in db.ChinhSachGias on voucher.ChinhSachGiaId equals policy.Id
                                  join campaign in db.Set<DotKhuyenMai>() on policy.DotKhuyenMaiId equals (long?)campaign.Id
                                  where campaign.MaDot == "BOI_THUONG" && voucher.NgayTang >= start && voucher.NgayTang < end
                                  select voucher.Id).CountAsync(ct);
        // Top 5 khách chi tiêu: tổng hóa đơn phòng + dịch vụ đã lập (bỏ NHAP / DA_HUY) trong kỳ.
        var roomSpend = await (from invoice in db.HoaDonPhongs join booking in db.DatPhongs on invoice.DatPhongId equals booking.Id
                               where invoice.TrangThai != "NHAP" && invoice.TrangThai != "DA_HUY" && invoice.NgayLap >= start && invoice.NgayLap < end
                               select new { booking.KhachHangId, BookingId = booking.Id, invoice.TongTien }).ToListAsync(ct);
        var serviceSpend = await (from invoice in db.Set<HoaDonDichVu>() join booking in db.DatPhongs on invoice.DatPhongId equals booking.Id
                                  where invoice.TrangThai != "NHAP" && invoice.TrangThai != "DA_HUY" && invoice.NgayLap >= start && invoice.NgayLap < end
                                  select new { booking.KhachHangId, BookingId = booking.Id, invoice.TongTien }).ToListAsync(ct);
        var spend = roomSpend.Concat(serviceSpend).GroupBy(x => x.KhachHangId)
            .Select(g => new { CustomerId = g.Key, Bookings = g.Select(x => x.BookingId).Distinct().Count(), Amount = g.Sum(x => x.TongTien) })
            .OrderByDescending(x => x.Amount).Take(5).ToList();
        var topIds = spend.Select(x => x.CustomerId).ToList();
        var names = await db.KhachHangs.AsNoTracking().Where(x => topIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => new { x.MaKhachHang, x.HoTen }, ct);
        return Ok(new { Guests = customerIds.Count, Returning = returning, FirstTime = customerIds.Count - returning, NewProfiles = await db.KhachHangs.CountAsync(x => x.CreatedAt >= start && x.CreatedAt < end, ct), Reviews = ratings.Count, AverageRating = ratings.Count == 0 ? 0 : ratings.Average(),
            Foreign = foreign, LowRatings = ratings.Count(x => x <= 3), CompensationVouchers = compensation,
            TopSpenders = spend.Select(x => new { x.CustomerId, Code = names.TryGetValue(x.CustomerId, out var n) ? n.MaKhachHang : "", Name = n?.HoTen ?? $"KH #{x.CustomerId}", x.Bookings, x.Amount }) });
    }
    [HttpGet("inventory")]
    public async Task<IActionResult> Inventory(DateOnly from, DateOnly to, long warehouseId, CancellationToken ct)
    {
        Input.ReportRange(from, to); if (!await db.Khos.AnyAsync(x => x.Id == warehouseId, ct)) throw new ResourceNotFoundException("Warehouse was not found.");
        var start = HotelTime.StartOfDayUtc(from); var end = HotelTime.StartOfDayUtc(to.AddDays(1));
        var totals = await db.GiaoDichKhos.Where(x => x.KhoId == warehouseId && x.ThoiGian < end).GroupBy(x => x.DanhMucHangHoaId)
            .Select(g => new { ItemId = g.Key, Opening = g.Sum(x => x.ThoiGian < start ? x.SoLuongThayDoi : 0),
                Received = g.Sum(x => x.ThoiGian >= start && x.SoLuongThayDoi > 0 ? x.SoLuongThayDoi : 0),
                Issued = g.Sum(x => x.ThoiGian >= start && x.SoLuongThayDoi < 0 ? -x.SoLuongThayDoi : 0), Closing = g.Sum(x => x.SoLuongThayDoi) }).ToListAsync(ct);
        // Giá trị nhập = Σ thành tiền (SL × đơn giá) của phiếu nhập ĐÃ XÁC NHẬN trong kỳ, theo ngày xác nhận (= ngày hàng vào kho).
        // Chưa trừ chiết khấu / cộng thuế vì hai khoản này ghi chung cho cả phiếu (xem /reports/purchases).
        var purchaseValues = await (from line in db.Set<ChiTietPhieuNhap>()
                                    join order in db.PhieuNhaps on line.PhieuNhapId equals order.Id
                                    where order.KhoId == warehouseId && order.TrangThai == "DA_XAC_NHAN" && order.XacNhanLuc >= start && order.XacNhanLuc < end
                                    group line by line.DanhMucHangHoaId into g
                                    select new { ItemId = g.Key, Value = g.Sum(x => x.ThanhTien) }).ToListAsync(ct);
        var items = await db.DanhMucHangHoas.AsNoTracking().ToListAsync(ct);
        return Ok(items.Select(x => { var t = totals.SingleOrDefault(t => t.ItemId == x.Id); return new { ItemId = x.Id, x.MaHang, x.TenHang, Opening = t?.Opening ?? 0, Received = t?.Received ?? 0, Issued = t?.Issued ?? 0, Closing = t?.Closing ?? 0, Minimum = x.MucTonToiThieu, BelowMinimum = (t?.Closing ?? 0) < x.MucTonToiThieu,
            PurchaseValue = purchaseValues.Where(v => v.ItemId == x.Id).Sum(v => v.Value) }; }));
    }

    /// <summary>
    /// Chi tiết một mặt hàng trong kho cho khung bên phải tab "Nhập – xuất – tồn":
    /// tồn đầu/cuối, nhập/xuất trong kỳ, giá trị nhập, nhà cung cấp, giao dịch trong kỳ và các lô còn tồn.
    /// </summary>
    [HttpGet("inventory/item")]
    public async Task<IActionResult> InventoryItem(DateOnly from, DateOnly to, long warehouseId, long itemId, CancellationToken ct)
    {
        Input.ReportRange(from, to);
        var warehouse = await db.Khos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == warehouseId, ct) ?? throw new ResourceNotFoundException("Warehouse was not found.");
        var item = await db.DanhMucHangHoas.AsNoTracking().SingleOrDefaultAsync(x => x.Id == itemId, ct) ?? throw new ResourceNotFoundException("Item was not found.");
        var unit = await db.DonViTinhs.AsNoTracking().Where(x => x.Id == item.DonViTinhId).Select(x => x.TenDonVi).SingleOrDefaultAsync(ct);
        var start = HotelTime.StartOfDayUtc(from); var end = HotelTime.StartOfDayUtc(to.AddDays(1));
        var moves = await db.GiaoDichKhos.AsNoTracking().Where(x => x.KhoId == warehouseId && x.DanhMucHangHoaId == itemId && x.ThoiGian < end)
            .Select(x => new { x.MaGiaoDich, x.LoaiGiaoDich, x.SoLuongThayDoi, x.ThoiGian, x.ThamChieu, x.GhiChu, x.LoHangId }).ToListAsync(ct);
        var inPeriod = moves.Where(x => x.ThoiGian >= start).ToList();
        var purchases = await (from line in db.ChiTietPhieuNhaps
                               join order in db.PhieuNhaps on line.PhieuNhapId equals order.Id
                               join supplier in db.NhaCungCaps on order.NhaCungCapId equals supplier.Id
                               where line.DanhMucHangHoaId == itemId && order.KhoId == warehouseId && order.TrangThai == "DA_XAC_NHAN" && order.XacNhanLuc >= start && order.XacNhanLuc < end
                               select new { supplier.TenNhaCungCap, line.SoLuong, line.ThanhTien }).ToListAsync(ct);
        // Lô còn tồn = Σ giao dịch theo lô (tính đến cuối kỳ) > 0.
        var lotBalance = moves.Where(x => x.LoHangId.HasValue).GroupBy(x => x.LoHangId!.Value)
            .Select(g => new { LotId = g.Key, Remaining = g.Sum(x => x.SoLuongThayDoi) }).Where(x => x.Remaining > 0).ToList();
        var lotIds = lotBalance.Select(x => x.LotId).ToList();
        var lots = await db.LoHangs.AsNoTracking().Where(x => lotIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var closing = moves.Sum(x => x.SoLuongThayDoi);
        return Ok(new
        {
            ItemId = item.Id, item.MaHang, item.TenHang, Unit = unit ?? "", WarehouseName = warehouse.TenKho,
            Opening = moves.Where(x => x.ThoiGian < start).Sum(x => x.SoLuongThayDoi),
            Received = inPeriod.Where(x => x.SoLuongThayDoi > 0).Sum(x => x.SoLuongThayDoi),
            Issued = -inPeriod.Where(x => x.SoLuongThayDoi < 0).Sum(x => x.SoLuongThayDoi),
            Closing = closing, Minimum = item.MucTonToiThieu, NeedToOrder = Math.Max(0, item.MucTonToiThieu - closing),
            PurchaseValue = purchases.Sum(x => x.ThanhTien),
            Suppliers = purchases.GroupBy(x => x.TenNhaCungCap).Select(g => new { Name = g.Key, Quantity = g.Sum(x => x.SoLuong), Amount = g.Sum(x => x.ThanhTien) }).OrderByDescending(x => x.Amount),
            TransactionCount = inPeriod.Count,
            Transactions = inPeriod.OrderByDescending(x => x.ThoiGian).Take(50).Select(x => new { Code = x.MaGiaoDich, Type = x.LoaiGiaoDich, Quantity = x.SoLuongThayDoi, Time = x.ThoiGian, Reference = x.ThamChieu, Note = x.GhiChu }),
            Lots = lotBalance.Select(x => new { Code = lots.TryGetValue(x.LotId, out var l) ? l.MaLo : $"LO #{x.LotId}", Expiry = l?.HanSuDung, x.Remaining, UnitPrice = l?.DonGiaNhap ?? 0 })
                .OrderBy(x => x.Expiry ?? DateOnly.MaxValue)
        });
    }

    /// <summary>
    /// Công suất phòng theo kỳ (tháng / quý / năm) cho biểu đồ tab "Đặt phòng &amp; công suất".
    /// Partial = kỳ chưa trọn (khoảng chọn cắt ngang kỳ hoặc kỳ chưa kết thúc); Current = kỳ chứa ngày hôm nay.
    /// </summary>
    [HttpGet("occupancy-periods")]
    public async Task<IActionResult> OccupancyPeriods(DateOnly from, DateOnly to, string groupBy = "month", CancellationToken ct = default)
    {
        Input.ReportRange(from, to); Input.OneOf(groupBy, "day", "month", "quarter", "year");
        var rooms = await db.Phongs.CountAsync(x => x.TrangThai != "NGUNG_SU_DUNG", ct);
        var nights = await (from night in db.GiaDemDatPhongs join detail in db.ChiTietDatPhongs on night.ChiTietDatPhongId equals detail.Id
                            where night.NgayLuuTru >= @from && night.NgayLuuTru <= @to && (detail.TrangThai == "DANG_O" || detail.TrangThai == "DA_TRA")
                            select new { night.NgayLuuTru, night.GiaSauDieuChinh }).ToListAsync(ct);
        var today = HotelTime.Today;
        DateOnly Start(DateOnly d) => groupBy switch { "day" => d, "month" => new(d.Year, d.Month, 1), "quarter" => new(d.Year, (d.Month - 1) / 3 * 3 + 1, 1), _ => new(d.Year, 1, 1) };
        DateOnly Next(DateOnly d) => groupBy switch { "day" => d.AddDays(1), "month" => d.AddMonths(1), "quarter" => d.AddMonths(3), _ => d.AddYears(1) };
        string Label(DateOnly d) => groupBy switch { "day" => d.ToString("dd/MM/yyyy"), "month" => $"{d.Month:00}/{d.Year}", "quarter" => $"Q{(d.Month - 1) / 3 + 1}/{d.Year}", _ => d.Year.ToString() };
        var byPeriod = nights.ToLookup(x => Start(x.NgayLuuTru));
        var list = new List<object>();
        for (var p = Start(from); p <= to; p = Next(p))
        {
            var periodEnd = Next(p).AddDays(-1);
            var first = p < from ? from : p; var last = periodEnd > to ? to : periodEnd;
            var days = last.DayNumber - first.DayNumber + 1;
            var available = rooms * days; var sold = byPeriod[p].ToList();
            list.Add(new
            {
                Key = p, Label = Label(p), p.Year, p.Month, Days = days, Available = available, Occupied = sold.Count,
                Occupancy = available == 0 ? 0 : decimal.Round(sold.Count * 100m / available, 2), Revenue = sold.Sum(x => x.GiaSauDieuChinh),
                Partial = first != p || last != periodEnd || periodEnd >= today, Current = p <= today && today <= periodEnd
            });
        }
        return Ok(new { From = from, To = to, GroupBy = groupBy, Rooms = rooms, Periods = list });
    }

    /// <summary>
    /// Chi phí nhập hàng trong kỳ theo nhà cung cấp: chỉ phiếu nhập đã xác nhận (theo ngày xác nhận); bỏ phiếu nháp / đã hủy.
    /// Đây là tiền khách sạn CHI RA – tách riêng, không gộp vào doanh thu và không liên quan ca thu ngân.
    /// </summary>
    [HttpGet("purchases")]
    public async Task<IActionResult> Purchases(DateOnly from, DateOnly to, long? warehouseId, CancellationToken ct)
    {
        Input.ReportRange(from, to); var start = HotelTime.StartOfDayUtc(from); var end = HotelTime.StartOfDayUtc(to.AddDays(1));
        var rows = await db.PhieuNhaps.AsNoTracking()
            .Where(x => x.TrangThai == "DA_XAC_NHAN" && x.XacNhanLuc >= start && x.XacNhanLuc < end && (!warehouseId.HasValue || x.KhoId == warehouseId))
            .GroupBy(x => x.NhaCungCapId)
            .Select(g => new { SupplierId = g.Key, Orders = g.Count(), Goods = g.Sum(x => x.TongTienHang), Discount = g.Sum(x => x.ChietKhau), Tax = g.Sum(x => x.TienThue), Total = g.Sum(x => x.TongThanhToan) })
            .ToListAsync(ct);
        var ids = rows.Select(x => x.SupplierId).ToList();
        var names = await db.NhaCungCaps.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.TenNhaCungCap, ct);
        return Ok(new
        {
            From = from, To = to, WarehouseId = warehouseId,
            Orders = rows.Sum(x => x.Orders), Goods = rows.Sum(x => x.Goods), Discount = rows.Sum(x => x.Discount), Tax = rows.Sum(x => x.Tax), Total = rows.Sum(x => x.Total),
            Suppliers = rows.OrderByDescending(x => x.Total).Select(x => new { x.SupplierId, SupplierName = names.GetValueOrDefault(x.SupplierId, $"NCC #{x.SupplierId}"), x.Orders, x.Goods, x.Discount, x.Tax, x.Total })
        });
    }
    [HttpGet("revenue-breakdown")]
    public async Task<IActionResult> Revenue(DateOnly from, DateOnly to, CancellationToken ct)
    {
        Input.ReportRange(from, to); var start = HotelTime.StartOfDayUtc(from); var end = HotelTime.StartOfDayUtc(to.AddDays(1));
        var room = await db.HoaDonPhongs.Where(x => x.NgayLap >= start && x.NgayLap < end && x.TrangThai != "DA_HUY" && x.TrangThai != "NHAP").Select(x => new { x.NgayLap, x.TongTien }).ToListAsync(ct);
        var services = await db.Set<HoaDonDichVu>().Where(x => x.NgayLap >= start && x.NgayLap < end && x.TrangThai != "DA_HUY" && x.TrangThai != "NHAP").Select(x => new { x.NgayLap, x.TongTien }).ToListAsync(ct);
        var payments = await db.ThanhToanHoaDonPhongs.Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end && x.TrangThai == "THANH_CONG").Select(x => new { x.PhuongThucId, x.SoTien }).ToListAsync(ct);
        var servicePayments = await db.Set<ThanhToanDichVu>().Where(x => x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end && x.TrangThai == "THANH_CONG").Select(x => new { x.PhuongThucId, x.SoTien }).ToListAsync(ct);
        var byType = await (from line in db.ChiTietHoaDonPhongs join invoice in db.HoaDonPhongs on line.HoaDonPhongId equals invoice.Id join detail in db.ChiTietDatPhongs on line.ChiTietDatPhongId equals (long?)detail.Id join physical in db.Phongs on detail.PhongId equals physical.Id
            where line.LoaiDong == "TIEN_PHONG" && invoice.TrangThai != "DA_HUY" && invoice.TrangThai != "NHAP" && invoice.NgayLap >= start && invoice.NgayLap < end
            group line by physical.LoaiPhongId into g select new { RoomTypeId = g.Key, Revenue = g.Sum(x => x.ThanhTien) }).ToListAsync(ct);
        return Ok(new { Daily = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(i => { var d = from.AddDays(i); return new { Date = d, Rooms = room.Where(x => HotelTime.StayDate(x.NgayLap) == d).Sum(x => x.TongTien), Services = services.Where(x => HotelTime.StayDate(x.NgayLap) == d).Sum(x => x.TongTien) }; }),
            PaymentMethods = payments.Concat(servicePayments).GroupBy(x => x.PhuongThucId).Select(g => new { PaymentMethodId = g.Key, Collected = g.Sum(x => x.SoTien) }), RoomTypes = byType });
    }
    [HttpGet("operations")]
    public async Task<IActionResult> Operations(DateOnly date, CancellationToken ct)
    {
        var from = HotelTime.StartOfDayUtc(date); var to = from.AddDays(1);
        return Ok(new { Rooms = await db.Phongs.GroupBy(x => x.TrangThai).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(ct),
            Arrivals = await db.DatPhongs.CountAsync(x => x.DuKienNhan >= from && x.DuKienNhan < to && x.TrangThai == "BOOKED", ct),
            Departures = await db.DatPhongs.CountAsync(x => x.DuKienTra >= from && x.DuKienTra < to && x.TrangThai == "DANG_O", ct),
            PendingCancellations = await db.YeuCauHuyDatPhongs.CountAsync(x => x.TrangThai == "CHO_DUYET", ct) });
    }
}
