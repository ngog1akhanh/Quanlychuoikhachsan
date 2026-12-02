using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Application.Promotions;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Bookings;

/// <summary>Kết quả hủy bớt một phòng của booking nhiều phòng.</summary>
/// <param name="LostPromotion">Tên khuyến mãi đơn nhóm bị bỏ vì booking không còn đủ số phòng (null nếu không mất).</param>
public sealed record CancelRoomResult(string RoomNumber, string? LostPromotion, decimal OldTotal, decimal NewTotal);

/// <summary>Khuyến mãi gắn với booking: voucher tặng khi trả phòng, hủy bớt phòng (mất điều kiện đơn nhóm).</summary>
public sealed partial class BookingService
{
    /// <summary>
    /// Sau khi trả phòng: nếu đợt khuyến mãi đang chạy có hình thức Voucher "tự tặng khi ở từ N đêm" và booking đủ N đêm,
    /// tặng khách một voucher riêng (đợt ưu tiên cao nhất, mỗi booking tối đa 1). Không SaveChanges – gọi trong giao dịch trả phòng.
    /// </summary>
    private async Task<VoucherTang?> IssueStayVoucherAsync(DatPhong booking, CancellationToken ct)
    {
        if (await dbContext.Set<VoucherTang>().AnyAsync(x => x.DatPhongNguonId == booking.Id && x.CachTang == "TU_DONG", ct)) return null;
        var detailIds = booking.ChiTietDatPhongs.Select(x => x.Id).ToArray();
        var nights = await dbContext.GiaDemDatPhongs.Where(x => detailIds.Contains(x.ChiTietDatPhongId)).Select(x => x.NgayLuuTru).Distinct().CountAsync(ct);
        if (nights == 0) return null;
        var today = HotelTime.Today;
        var candidates = await PromotionRules.LoadPolicyQuery(dbContext)
            .Where(x => x.LoaiKhuyenMai == PromotionRules.Voucher && x.VoucherTangKhiOTuDem != null && x.VoucherTangKhiOTuDem <= nights
                        && x.DotKhuyenMai != null && x.DotKhuyenMai.TuNgay <= today && x.DotKhuyenMai.DenNgay >= today)
            .ToListAsync(ct);
        var policy = candidates.Where(PromotionRules.IsOpen).OrderByDescending(x => x.DotKhuyenMai!.MucUuTien).ThenByDescending(x => x.Id).FirstOrDefault();
        if (policy is null) return null;
        return await PromotionRules.NewGiftAsync(dbContext, policy, booking.KhachHangId, booking.Id, "TU_DONG",
            $"Cảm ơn bạn đã ở {nights} đêm (booking {booking.MaDatPhong})", actor.AccountId, policy.HanVoucherTangNgay ?? 90, ct);
    }

    /// <summary>
    /// Hủy bớt một phòng của booking nhiều phòng trước khi nhận phòng (HOLD / BOOKED): xóa phòng cùng giá đêm, khóa lịch,
    /// khai báo lưu trú. Nếu booking đang dùng khuyến mãi Đơn nhóm mà không còn đủ số phòng thì bỏ khuyến mãi và tính lại
    /// các đêm của các phòng còn lại theo giá thường (lễ tân được cảnh báo trước ở app). Tiền cọc thừa hoàn qua phiếu hoàn tiền.
    /// </summary>
    public async Task<CancelRoomResult> CancelRoomAsync(long bookingId, long detailId, string reason, CancellationToken ct)
    {
        Input.Text(reason, 1000, "reason");
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(bookingId, ct);
        var booking = await LoadBookingForBillingAsync(bookingId, ct);
        if (booking.TrangThai is not ("HOLD" or "BOOKED"))
            throw new InvalidArgumentException("Chỉ hủy bớt phòng trước khi nhận phòng. Khách đang ở muốn trả sớm một phòng: dùng Đổi ngày / Trả phòng.");
        var detail = booking.ChiTietDatPhongs.SingleOrDefault(x => x.Id == detailId) ?? throw new ResourceNotFoundException("Không tìm thấy phòng trong booking.");
        if (booking.ChiTietDatPhongs.Count <= 1) throw new InvalidArgumentException("Booking chỉ còn một phòng: hãy dùng Hủy booking.");
        var pendingQr = await dbContext.Set<DepositPaymentOrder>().SingleOrDefaultAsync(x => x.BookingId == bookingId && x.Status == "PENDING", ct);
        if (pendingQr is not null && !IsVietQrDemo) throw new InvalidArgumentException("Khách đang có mã QR cọc chờ thanh toán. Hãy đối soát VietQR trước khi hủy bớt phòng.");
        if (pendingQr is not null) pendingQr.Status = "FAILED";

        var oldTotal = booking.TongTienDuKien;
        var roomNumber = await dbContext.Phongs.Where(x => x.Id == detail.PhongId).Select(x => x.SoPhong).SingleAsync(ct);
        dbContext.RemoveRange(await dbContext.GiaDemDatPhongs.Where(x => x.ChiTietDatPhongId == detailId).ToListAsync(ct));
        dbContext.RemoveRange(await dbContext.KhoaLichPhongs.Where(x => x.ChiTietDatPhongId == detailId).ToListAsync(ct));
        dbContext.RemoveRange(await dbContext.Set<KhachLuuTru>().Where(x => x.ChiTietDatPhongId == detailId).ToListAsync(ct));
        dbContext.RemoveRange(await dbContext.Set<LichSuDoiPhong>().Where(x => x.ChiTietDatPhongId == detailId).ToListAsync(ct));
        booking.ChiTietDatPhongs.Remove(detail);
        dbContext.Remove(detail);
        booking.SoNguoiLon = Math.Max(1, booking.SoNguoiLon - detail.SoNguoiLon);
        booking.SoTreEm = Math.Max(0, booking.SoTreEm - detail.SoTreEm);
        await dbContext.SaveChangesAsync(ct);

        string? lost = null;
        if (booking.KhuyenMaiId is { } policyId)
        {
            var policy = await dbContext.ChinhSachGias.AsNoTracking().SingleOrDefaultAsync(x => x.Id == policyId, ct);
            if (policy is { LoaiKhuyenMai: PromotionRules.Group } && booking.ChiTietDatPhongs.Count < (policy.SoPhongToiThieu ?? 2))
            {
                // Chưa nhận phòng nên chưa có đêm nào đã ở: tính lại toàn bộ các đêm theo giá thường (giá theo mùa vẫn áp dụng).
                lost = policy.TenChinhSach;
                booking.KhuyenMaiId = null;
                var from = HotelTime.StayDate(booking.DuKienNhan); var to = HotelTime.StayDate(booking.DuKienTra);
                foreach (var remaining in booking.ChiTietDatPhongs)
                {
                    dbContext.RemoveRange(await dbContext.GiaDemDatPhongs.Where(x => x.ChiTietDatPhongId == remaining.Id).ToListAsync(ct));
                    var room = await dbContext.Phongs.Include(x => x.LoaiPhong).SingleAsync(x => x.Id == remaining.PhongId, ct);
                    foreach (var price in await CalculateNightsAsync(room, from, to, ct)) dbContext.Add(ToNight(remaining.Id, price));
                }
                await dbContext.SaveChangesAsync(ct);
            }
        }
        await RecalculateBookingAsync(booking, ct);
        var note = $"Hủy bớt phòng {roomNumber}: {reason}" + (lost is null ? "" : $" · Không còn đủ điều kiện \"{lost}\": các phòng còn lại tính giá thường, không còn quà tặng.");
        if (note.Length > 1000) note = note[..1000];
        booking.UpdatedAt = DateTime.UtcNow;
        await notifications.BookingAsync(booking, actor.AccountId, booking.TrangThai, note, ct);
        await dbContext.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new CancelRoomResult(roomNumber, lost, oldTotal, booking.TongTienDuKien);
    }
}
