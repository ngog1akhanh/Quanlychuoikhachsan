using System.Data;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Bookings;

public sealed partial class BookingService
{
    private async Task LockBookingAsync(long id, CancellationToken ct)
    {
        if (dbContext.Database.IsRelational()) await dbContext.DatPhongs.FromSqlInterpolated($"SELECT * FROM dat_phong WHERE id = {id} FOR UPDATE").ToListAsync(ct);
    }
    public async Task<InvoiceResponse> InvoiceResponseAsync(HoaDonPhong invoice, CancellationToken ct)
    {
        var deposit = await dbContext.ApDungCocHoaDons.Where(x => x.HoaDonPhongId == invoice.Id).SumAsync(x => (decimal?)x.SoTienApDung, ct) ?? 0;
        var paid = await dbContext.ThanhToanHoaDonPhongs.Where(x => x.HoaDonPhongId == invoice.Id && x.TrangThai == "THANH_CONG").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
        return new(invoice.Id, $"invoices/{invoice.Id}", invoice.DatPhongId, invoice.TienPhong, invoice.TienPhuThu, invoice.TienBoiThuong, invoice.TienThue, invoice.TongTien, deposit, paid, invoice.TrangThai == "DA_HUY" ? 0 : Math.Max(0, invoice.TongTien - deposit - paid), invoice.TrangThai);
    }
    public async Task<decimal> RequiredDepositAsync(DatPhong booking, CancellationToken ct)
    {
        var policy = booking.ChinhSachCocId.HasValue ? await dbContext.Set<ChinhSachCoc>().SingleOrDefaultAsync(x => x.Id == booking.ChinhSachCocId, ct) : null;
        if (policy is null) return Input.Round(booking.TongTienDuKien * 0.3m);
        var first = HotelTime.StayDate(booking.DuKienNhan);
        var firstNight = await dbContext.GiaDemDatPhongs.Where(x => x.NgayLuuTru == first && dbContext.ChiTietDatPhongs.Any(d => d.Id == x.ChiTietDatPhongId && d.DatPhongId == booking.Id)).SumAsync(x => (decimal?)x.GiaSauDieuChinh, ct) ?? 0;
        return Math.Min(booking.TongTienDuKien, Input.Round(policy.KieuTinh switch { "PHAN_TRAM" => booking.TongTienDuKien * policy.GiaTri / 100, "DEM_DAU" => firstNight, "SO_TIEN_CO_DINH" => policy.GiaTri, _ => throw new InvalidArgumentException("Kiểu chính sách cọc không hợp lệ.") }));
    }
    public async Task<decimal> ExpectedRefundAsync(DatPhong booking, CancellationToken ct)
    {
        var total = await dbContext.PhieuCocs.Where(x => x.DatPhongId == booking.Id && x.TrangThai == "DA_THANH_TOAN").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
        var hours = (booking.DuKienNhan - DateTime.UtcNow).TotalHours;
        var rule = await dbContext.Set<ChiTietChinhSachHuy>().Where(x => x.ChinhSachHuyId == booking.ChinhSachHuyId && x.SoGioTruocToiThieu <= hours).OrderByDescending(x => x.SoGioTruocToiThieu).FirstOrDefaultAsync(ct);
        return rule is null ? 0 : Math.Max(0, Math.Min(total, Input.Round(total * rule.PhanTramHoan / 100 - rule.PhiHuyCoDinh)));
    }
    public async Task<InvoiceResponse> PrepareInvoiceAsync(long bookingId, CheckOutRequest request, CancellationToken ct)
    {
        var employee = await actor.EmployeeIdAsync(ct);
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(bookingId, ct);
        var booking = await LoadBookingForBillingAsync(bookingId, ct);
        if (booking.TrangThai != "DANG_O") throw new InvalidArgumentException("Chỉ lập hóa đơn cho booking đang ở.");
        var automatic = await SurchargeAsync(booking, ct);
        var invoice = await CreateInvoiceAsync(booking, employee, automatic + request.EarlyOrLateSurcharge, request.VatRate, ct);
        var response = await InvoiceResponseAsync(invoice, ct);
        invoice.TrangThai = response.Due == 0 ? "DA_THANH_TOAN" : response.DepositApplied > 0 ? "TT_MOT_PHAN" : "DA_PHAT_HANH";
        // Hóa đơn tạm được tạo lúc nhận phòng; khi chốt (phát hành) thì ngày lập = lúc chốt, người lập = người chốt.
        // Báo cáo doanh thu nhóm theo ngay_lap nên nếu giữ ngày nhận phòng, doanh thu sẽ rơi về quá khứ.
        invoice.NgayLap = DateTime.UtcNow;
        invoice.NhanVienLapId = employee;
        await dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct); return await InvoiceResponseAsync(invoice, ct);
    }
    private async Task<decimal> SurchargeAsync(DatPhong booking, CancellationToken ct)
    {
        var parts = await SurchargePartsAsync(booking, ct);
        return parts.Early + parts.Late;
    }
    private async Task<(decimal Early, decimal Late)> SurchargePartsAsync(DatPhong booking, CancellationToken ct)
    {
        var rules = await dbContext.Set<ChinhSachPhuThu>().Where(x => x.TrangThai == "HOAT_DONG").ToListAsync(ct);
        var arrived = booking.ChiTietDatPhongs.Min(x => x.NhanPhongLuc) ?? booking.DuKienNhan;
        var early = (booking.DuKienNhan - arrived).TotalMinutes; var late = (DateTime.UtcNow - booking.DuKienTra).TotalMinutes;
        var ids = booking.ChiTietDatPhongs.Select(x => x.Id).ToArray();
        var nights = await dbContext.GiaDemDatPhongs.Where(x => ids.Contains(x.ChiTietDatPhongId)).ToListAsync(ct);
        if (nights.Count == 0) throw new InvalidArgumentException("Booking chưa có giá từng đêm.");
        decimal earlyAmount = 0, lateAmount = 0;
        foreach (var (kind, minutes, date) in new[] { ("NHAN_SOM", early, nights.Min(x => x.NgayLuuTru)), ("TRA_TRE", late, nights.Max(x => x.NgayLuuTru)) })
        {
            if (minutes <= 0) continue;
            var rule = rules.Where(x => x.Loai == kind && x.TuPhut <= minutes && (!x.DenPhut.HasValue || x.DenPhut >= minutes)).OrderByDescending(x => x.TuPhut).ThenByDescending(x => x.Id).FirstOrDefault();
            if (rule is not null)
            {
                var amount = rule.KieuTinh == "PHAN_TRAM" ? nights.Where(x => x.NgayLuuTru == date).Sum(x => x.GiaSauDieuChinh) * rule.GiaTri / 100 : rule.GiaTri;
                if (kind == "NHAN_SOM") earlyAmount = amount; else lateAmount = amount;
            }
        }
        return (Input.Round(earlyAmount), Input.Round(lateAmount));
    }

    /// <param name="extensionRoomId">
    /// D2 (phương án a): khách đang ở gia hạn nhưng phòng hiện tại đã có người đặt các đêm thêm → các đêm gia hạn
    /// xếp sang phòng trống này (khách ở phòng cũ đến hết hạn cũ). Đến ngày chuyển, lễ tân bấm "Đổi phòng" để chuyển khách.
    /// </param>
    public async Task<BookingResponse> RescheduleAsync(long id, DateTime checkIn, DateTime checkOut, string reason, CancellationToken ct, long? extensionRoomId = null)
    {
        Input.Text(reason, 1000, "reason");
        checkIn = HotelTime.ToUtc(checkIn); checkOut = HotelTime.ToUtc(checkOut);
        var from = HotelTime.StayDate(checkIn); var to = HotelTime.StayDate(checkOut);
        if (to <= from || to.DayNumber - from.DayNumber > 365 || checkOut <= DateTime.UtcNow) throw new InvalidArgumentException("Ngày lưu trú mới không hợp lệ (ngày trả phải sau ngày nhận, tối đa 365 đêm, chưa qua).");
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(id, ct); var booking = await LoadBookingForBillingAsync(id, ct);
        if (booking.TrangThai is not ("HOLD" or "BOOKED" or "DANG_O")) throw new InvalidArgumentException("Booking ở trạng thái hiện tại không đổi ngày được.");
        var pendingQr = await dbContext.Set<DepositPaymentOrder>().SingleOrDefaultAsync(x => x.BookingId == id && x.Status == "PENDING", ct);
        if (pendingQr is not null && !IsVietQrDemo) throw new InvalidArgumentException("Khách đang có mã QR cọc chờ thanh toán. Hãy đối soát VietQR trước khi đổi ngày.");
        // Demo: đổi ngày làm thay đổi tiền cọc → hủy QR cũ, khách tạo lại QR mới với số tiền mới.
        if (pendingQr is not null) pendingQr.Status = "FAILED";
        if (booking.TrangThai == "DANG_O" && checkIn.ToUniversalTime() != booking.DuKienNhan) throw new InvalidArgumentException("Đã nhận phòng thì không đổi ngày nhận phòng được.");
        if (booking.TrangThai != "DANG_O" && checkIn < DateTime.UtcNow) throw new InvalidArgumentException("Ngày nhận phòng không được ở quá khứ.");
        if (await dbContext.HoaDonPhongs.AnyAsync(x => x.DatPhongId == id && x.TrangThai != "NHAP" && x.TrangThai != "DA_HUY", ct)) throw new InvalidArgumentException("Hóa đơn đã chốt: hãy hủy hóa đơn trước khi đổi ngày lưu trú.");
        var detailIds = booking.ChiTietDatPhongs.Select(x => x.Id).ToArray();
        var locks = await dbContext.KhoaLichPhongs.Where(x => detailIds.Contains(x.ChiTietDatPhongId)).ToListAsync(ct);
        if (booking.TrangThai == "HOLD" && (locks.Count == 0 || locks.Any(x => x.HetHanGiuCho <= DateTime.UtcNow))) throw new InvalidArgumentException("Booking đã hết hạn giữ chỗ.");
        Phong? extensionRoom = null;
        var oldTo = HotelTime.StayDate(booking.DuKienTra);
        if (extensionRoomId is { } extId)
        {
            if (booking.TrangThai != "DANG_O" || to <= oldTo) throw new InvalidArgumentException("Chỉ chọn phòng khác cho các đêm gia hạn của khách đang ở.");
            if (booking.ChiTietDatPhongs.Count != 1) throw new InvalidArgumentException("Booking nhiều phòng: hãy gia hạn ở phòng hiện tại hoặc đổi phòng từng phòng.");
            extensionRoom = await dbContext.Phongs.Include(x => x.LoaiPhong).SingleOrDefaultAsync(x => x.Id == extId && x.LoaiPhong.TrangThai == "HOAT_DONG", ct)
                ?? throw new ResourceNotFoundException("Không tìm thấy phòng cho các đêm gia hạn.");
            var only = booking.ChiTietDatPhongs.Single();
            if (extensionRoom.Id == only.PhongId) extensionRoom = null;
            else if (extensionRoom.TrangThai is "BAO_TRI" or "NGUNG_SU_DUNG" || extensionRoom.LoaiPhong.SoNguoiLonToiDa < only.SoNguoiLon || extensionRoom.LoaiPhong.SoTreEmToiDa < only.SoTreEm)
                throw new InvalidArgumentException($"Phòng {extensionRoom.SoPhong} đang bảo trì / ngừng sử dụng hoặc không đủ chỗ cho số khách của booking.");
        }
        // Đêm mới trùng với booking khác → báo rõ (trước đây chỉ lỗi ràng buộc database khó hiểu).
        var now = DateTime.UtcNow;
        foreach (var detail in booking.ChiTietDatPhongs)
        {
            var roomId = extensionRoom?.Id ?? detail.PhongId;
            var newDays = Enumerable.Range(0, to.DayNumber - from.DayNumber).Select(i => from.AddDays(i))
                .Where(d => !locks.Any(x => x.ChiTietDatPhongId == detail.Id && x.NgayLuuTru == d)).ToList();
            if (newDays.Count == 0) continue;
            var clash = await dbContext.KhoaLichPhongs.Where(x => x.PhongId == roomId && newDays.Contains(x.NgayLuuTru) && !detailIds.Contains(x.ChiTietDatPhongId)
                    && (x.TrangThai != "HOLD" || x.HetHanGiuCho > now))
                .OrderBy(x => x.NgayLuuTru).Select(x => x.NgayLuuTru).ToListAsync(ct);
            if (clash.Count > 0)
            {
                var number = await dbContext.Phongs.Where(x => x.Id == roomId).Select(x => x.SoPhong).SingleAsync(ct);
                throw new AlreadyExistsException($"Phòng {number} đã có khách khác đặt đêm {string.Join(", ", clash.Select(d => d.ToString("dd/MM")))}. " +
                    (booking.TrangThai == "DANG_O" ? "Chọn phòng trống khác cho các đêm gia hạn." : "Hãy đổi phòng hoặc chọn ngày khác."));
            }
        }
        var expiry = locks.Select(x => x.HetHanGiuCho).FirstOrDefault(x => x.HasValue);
        dbContext.KhoaLichPhongs.RemoveRange(locks.Where(x => x.NgayLuuTru < from || x.NgayLuuTru >= to));
        var promotion = await BookingChoiceAsync(id, ct);
        var oldPrices = await dbContext.GiaDemDatPhongs.Where(x => detailIds.Contains(x.ChiTietDatPhongId)).ToListAsync(ct);
        dbContext.GiaDemDatPhongs.RemoveRange(oldPrices.Where(x => x.NgayLuuTru < from || x.NgayLuuTru >= to));
        foreach (var detail in booking.ChiTietDatPhongs)
        {
            var room = await dbContext.Phongs.Include(x => x.LoaiPhong).SingleAsync(x => x.Id == detail.PhongId, ct);
            if (room.TrangThai is "BAO_TRI" or "NGUNG_SU_DUNG") throw new InvalidArgumentException("Phòng không còn trống trong các đêm đã chọn.");
            var newPrices = await CalculateNightsAsync(room, from, to, ct, promotion);
            // Đêm gia hạn ở phòng khác: giá theo phòng mới.
            var extensionPrices = extensionRoom is null ? [] : (await CalculateNightsAsync(extensionRoom, from, to, ct, promotion)).ToDictionary(x => x.StayDate);
            foreach (var basePrice in newPrices)
            {
                var isExtension = extensionRoom is not null && basePrice.StayDate >= oldTo;
                var price = isExtension ? extensionPrices[basePrice.StayDate] : basePrice;
                if (!locks.Any(x => x.ChiTietDatPhongId == detail.Id && x.NgayLuuTru == price.StayDate))
                    dbContext.Add(new KhoaLichPhong { ChiTietDatPhongId = detail.Id, PhongId = isExtension ? extensionRoom!.Id : room.Id, NgayLuuTru = price.StayDate, TrangThai = booking.TrangThai == "DANG_O" ? "OCCUPIED" : booking.TrangThai, HetHanGiuCho = expiry, CreatedAt = DateTime.UtcNow });
                if (!oldPrices.Any(x => x.ChiTietDatPhongId == detail.Id && x.NgayLuuTru == price.StayDate)) dbContext.Add(ToNight(detail.Id, price));
            }
        }
        if (extensionRoom is not null)
            reason = $"{reason} · Gia hạn {oldTo:dd/MM}–{to:dd/MM} ở phòng {extensionRoom.SoPhong} (phòng cũ đã có khách đặt). Ngày {oldTo:dd/MM} lễ tân bấm \"Đổi phòng\" để chuyển khách sang phòng {extensionRoom.SoPhong}.";
        if (reason.Length > 1000) reason = reason[..1000];
        booking.DuKienNhan = checkIn.ToUniversalTime(); booking.DuKienTra = checkOut.ToUniversalTime(); booking.UpdatedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct); await RecalculateBookingAsync(booking, ct);
        await notifications.BookingAsync(booking, actor.AccountId, booking.TrangThai, reason, ct); await tx.CommitAsync(ct); return await LoadBookingResponseAsync(id, ct);
    }

    public async Task<BookingResponse> MoveRoomAsync(long bookingId, long detailId, long newRoomId, string reason, CancellationToken ct)
    {
        Input.Text(reason, 1000, "reason"); var employee = await actor.EmployeeIdAsync(ct);
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(bookingId, ct); var booking = await LoadBookingForBillingAsync(bookingId, ct);
        if (booking.TrangThai is not ("BOOKED" or "DANG_O")) throw new InvalidArgumentException("Chỉ đổi phòng cho booking đã xác nhận hoặc đang ở.");
        var detail = booking.ChiTietDatPhongs.SingleOrDefault(x => x.Id == detailId) ?? throw new ResourceNotFoundException("Không tìm thấy phòng trong booking.");
        if (booking.ChiTietDatPhongs.Any(x => x.PhongId == newRoomId)) throw new InvalidArgumentException("Phòng này đã thuộc booking.");
        if (await dbContext.HoaDonPhongs.AnyAsync(x => x.DatPhongId == bookingId && x.TrangThai != "NHAP" && x.TrangThai != "DA_HUY", ct)) throw new InvalidArgumentException("Hóa đơn đã chốt: hãy hủy hóa đơn trước khi đổi phòng.");
        var room = await dbContext.Phongs.Include(x => x.LoaiPhong).SingleOrDefaultAsync(x => x.Id == newRoomId && x.LoaiPhong.TrangThai == "HOAT_DONG", ct) ?? throw new ResourceNotFoundException("Không tìm thấy phòng mới.");
        if (room.TrangThai is "BAO_TRI" or "NGUNG_SU_DUNG" || (booking.TrangThai == "DANG_O" && room.TrangThai != "SAN_SANG") || room.LoaiPhong.SoNguoiLonToiDa < detail.SoNguoiLon || room.LoaiPhong.SoTreEmToiDa < detail.SoTreEm) throw new InvalidArgumentException("Phòng mới không trống, đang bảo trì hoặc không đủ sức chứa.");
        var from = HotelTime.StayDate(booking.TrangThai == "DANG_O" ? DateTime.UtcNow : booking.DuKienNhan); var to = HotelTime.StayDate(booking.DuKienTra);
        if (from >= to) throw new InvalidArgumentException("Không còn đêm nào để đổi phòng.");
        var promotion = await BookingChoiceAsync(bookingId, ct);
        var locks = await dbContext.KhoaLichPhongs.Where(x => x.ChiTietDatPhongId == detailId && x.NgayLuuTru >= from).ToListAsync(ct); dbContext.RemoveRange(locks);
        var prices = await dbContext.GiaDemDatPhongs.Where(x => x.ChiTietDatPhongId == detailId && x.NgayLuuTru >= from).ToListAsync(ct); dbContext.RemoveRange(prices);
        await dbContext.SaveChangesAsync(ct);
        foreach (var price in await CalculateNightsAsync(room, from, to, ct, promotion))
        {
            dbContext.Add(ToNight(detailId, price));
            dbContext.Add(new KhoaLichPhong { ChiTietDatPhongId = detailId, PhongId = room.Id, NgayLuuTru = price.StayDate, TrangThai = booking.TrangThai == "DANG_O" ? "OCCUPIED" : "BOOKED", CreatedAt = DateTime.UtcNow });
        }
        dbContext.Add(new LichSuDoiPhong { DatPhongId = bookingId, ChiTietDatPhongId = detailId, PhongCuId = detail.PhongId, PhongMoiId = room.Id, NhanVienId = employee, LyDo = reason, DoiLuc = DateTime.UtcNow });
        if (booking.TrangThai == "DANG_O")
        {
            var oldRoom = await dbContext.Phongs.SingleAsync(x => x.Id == detail.PhongId, ct); oldRoom.TrangThai = "CAN_DON"; room.TrangThai = "DANG_O";
            dbContext.Add(new CongViecBuongPhong { MaCongViec = $"HK{Guid.NewGuid():N}", PhongId = oldRoom.Id, DatPhongId = bookingId, LoaiCongViec = "DON_CHECKOUT", NhanVienPhanCongId = employee });
        }
        detail.PhongId = room.Id; booking.UpdatedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct); await RecalculateBookingAsync(booking, ct); await notifications.BookingAsync(booking, actor.AccountId, booking.TrangThai, reason, ct);
        await tx.CommitAsync(ct); return await LoadBookingResponseAsync(bookingId, ct);
    }
    private static GiaDemDatPhong ToNight(long detailId, NightPriceResponse p) => new() { ChiTietDatPhongId = detailId, NgayLuuTru = p.StayDate, GiaCoBan = p.BasePrice, PhuThuPhong = p.RoomSurcharge, ChinhSachGiaId = p.PricingPolicyId, TienDieuChinh = p.Adjustment, GiaSauDieuChinh = p.FinalPrice };
    private async Task RecalculateBookingAsync(DatPhong booking, CancellationToken ct)
    {
        var ids = booking.ChiTietDatPhongs.Select(x => x.Id).ToArray(); var prices = await dbContext.GiaDemDatPhongs.Where(x => ids.Contains(x.ChiTietDatPhongId)).ToListAsync(ct);
        booking.TongTienDuKien = prices.Sum(x => x.GiaSauDieuChinh); booking.TongTienPhongGoc = prices.Sum(x => x.GiaCoBan);
        foreach (var d in booking.ChiTietDatPhongs) d.TienPhongDuKien = prices.Where(x => x.ChiTietDatPhongId == d.Id).Sum(x => x.GiaSauDieuChinh);
        await dbContext.SaveChangesAsync(ct);
        // Đổi ngày/phòng khi đang ở phải cập nhật cả hóa đơn nháp, không sửa hóa đơn đã phát hành.
        var draft = await dbContext.HoaDonPhongs.SingleOrDefaultAsync(x => x.DatPhongId == booking.Id && x.TrangThai == "NHAP", ct);
        if (draft is not null)
            await CreateInvoiceAsync(booking, draft.NhanVienLapId ?? await actor.EmployeeIdAsync(ct), draft.TienPhuThu, 0, ct);
    }
}
