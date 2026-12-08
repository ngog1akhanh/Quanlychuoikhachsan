using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Application.Payments;
using Quanlychuoikhachsan.Application.Promotions;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;
using Quanlychuoikhachsan.Application.Housekeeping;

namespace Quanlychuoikhachsan.Application.Bookings;

public sealed partial class BookingService(HotelDbContext dbContext, CurrentActor actor, NotificationWriter notifications,
    IOptions<VietQrSettings>? vietQrOptions = null, PromotionMailer? promotionMailer = null) : IBookingService
{
    /// <summary>Số phút giữ phòng chờ cọc (trang Thông tin &amp; chính sách đọc giá trị này qua API).</summary>
    public const int HoldMinutes = 15;
    private static readonly TimeSpan HoldDuration = TimeSpan.FromMinutes(HoldMinutes);
    public async Task<IReadOnlyList<RoomSummaryResponse>> FindAvailableRoomsAsync(RoomAvailabilityQuery query, CancellationToken cancellationToken)
    {
        ValidateDates(query.CheckInDate, query.CheckOutDate);
        var occupiedRoomIds = dbContext.KhoaLichPhongs
            .Where(x => x.NgayLuuTru >= query.CheckInDate && x.NgayLuuTru < query.CheckOutDate &&
                (x.TrangThai == "BOOKED" || x.TrangThai == "OCCUPIED" || (x.TrangThai == "HOLD" && x.HetHanGiuCho > DateTime.UtcNow)))
            .Select(x => x.PhongId);

        // 05/12/2026: đoàn đông hơn sức chứa của MỘT phòng (vd 6 người lớn, phòng lớn nhất 4) trước đây không ra phòng nào nên không
        // đặt được đơn nhóm. Nay: một phòng chứa đủ đoàn thì chỉ hiện phòng đủ chỗ như cũ; không phòng nào chứa đủ thì hiện mọi phòng
        // trống để khách chọn NHIỀU phòng (khi đặt, API vẫn kiểm tra tổng sức chứa các phòng đã chọn).
        var adults = query.Adults; var children = query.Children;
        var fitsOneRoom = await dbContext.LoaiPhongs.AnyAsync(t => t.TrangThai == "HOAT_DONG" && t.SoNguoiLonToiDa >= adults && t.SoTreEmToiDa >= children, cancellationToken);
        if (!fitsOneRoom) { adults = 1; children = 0; }
        return await dbContext.Phongs.AsNoTracking()
            .Where(x => x.TrangThai != "BAO_TRI" && x.TrangThai != "NGUNG_SU_DUNG" && x.LoaiPhong.TrangThai == "HOAT_DONG" && !occupiedRoomIds.Contains(x.Id))
            .Where(x => x.LoaiPhong.SoNguoiLonToiDa >= adults && x.LoaiPhong.SoTreEmToiDa >= children)
            .Select(x => new RoomSummaryResponse(x.Id, x.MaPhong, x.SoPhong, x.LoaiPhong.MaLoaiPhong, x.LoaiPhong.TenLoaiPhong, x.LoaiPhong.GiaCoBanDem))
            .ToListAsync(cancellationToken);
    }

    public async Task<BookingResponse> UpdateBookingAsync(long accountId, long bookingId, PatchBookingRequest request, CancellationToken ct)
    {
        if (request.SpecialRequest?.Length > 1000)
            throw new InvalidArgumentException("Yêu cầu đặc biệt tối đa 1000 ký tự.");

        var booking = await dbContext.DatPhongs.SingleOrDefaultAsync(
            x => x.Id == bookingId && x.KhachHang.TaiKhoanId == accountId, ct)
            ?? throw new ResourceNotFoundException($"Không tìm thấy booking (mã {bookingId}).");

        if (booking.TrangThai is not ("HOLD" or "BOOKED"))
            throw new InvalidArgumentException("Chỉ sửa yêu cầu đặc biệt trước khi nhận phòng.");

        booking.YeuCauDacBiet = request.SpecialRequest;
        booking.UpdatedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct);
        return await LoadBookingResponseAsync(bookingId, ct);
    }
    public async Task<InvoiceResponse> CheckInAsync(long bookingId, CheckInRequest request, CancellationToken ct)
    {
        var employee = await actor.EmployeeIdAsync(ct);
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(bookingId, ct);
        var booking = await LoadBookingForBillingAsync(bookingId, ct);
        if (booking.TrangThai != "BOOKED") throw new InvalidArgumentException("Chỉ booking đã xác nhận (đã cọc) mới nhận phòng được.");
        if (HotelTime.StayDate(booking.DuKienNhan) > HotelTime.Today) throw new InvalidArgumentException("Chưa đến ngày nhận phòng.");
        if (DateTime.UtcNow >= booking.DuKienTra) throw new InvalidArgumentException("Thời gian lưu trú của booking đã kết thúc.");
        var ids = booking.ChiTietDatPhongs.Select(x => x.PhongId).ToArray();
        var rooms = await dbContext.Phongs.Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        if (rooms.Count == 0 || rooms.Any(x => x.TrangThai != "SAN_SANG")) throw new InvalidArgumentException("Tất cả phòng phải ở trạng thái sẵn sàng trước khi nhận phòng.");
        foreach (var d in booking.ChiTietDatPhongs) { d.NhanPhongLuc = DateTime.UtcNow; d.TrangThai = "DANG_O"; }
        foreach (var room in rooms) room.TrangThai = "DANG_O";
        var detailIds = booking.ChiTietDatPhongs.Select(x => x.Id).ToArray();
        foreach (var l in await dbContext.KhoaLichPhongs.Where(x => detailIds.Contains(x.ChiTietDatPhongId)).ToListAsync(ct)) l.TrangThai = "OCCUPIED";
        booking.TrangThai = "DANG_O"; booking.UpdatedAt = DateTime.UtcNow;
        var invoice = await CreateInvoiceAsync(booking, employee, 0, 0, ct);
        invoice.TrangThai = "NHAP";
        await notifications.BookingAsync(booking, actor.AccountId, "BOOKED", "Khách đã nhận phòng.", ct);
        await dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return await InvoiceResponseAsync(invoice, ct);
    }
    public async Task<InvoiceResponse> CheckOutAsync(long bookingId, CheckOutRequest request, CancellationToken ct)
    {
        var employee = await actor.EmployeeIdAsync(ct);
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(bookingId, ct);
        var booking = await LoadBookingForBillingAsync(bookingId, ct);
        if (booking.TrangThai != "DANG_O") throw new InvalidArgumentException("Chỉ booking đang ở mới trả phòng được.");
        var invoice = await dbContext.HoaDonPhongs.SingleOrDefaultAsync(x => x.DatPhongId == bookingId && x.TrangThai != "DA_HUY", ct)
            ?? throw new InvalidArgumentException("Hãy lập hóa đơn phòng trước khi trả phòng.");
        var response = await InvoiceResponseAsync(invoice, ct);
        if (invoice.TrangThai == "NHAP" || response.Due > 0) throw new InvalidArgumentException("Hãy lập hóa đơn và thu đủ tiền trước khi trả phòng.");
        if (request.EarlyOrLateSurcharge != 0) throw new InvalidArgumentException("Phụ thu nhận sớm / trả trễ nhập lúc lập hóa đơn.");
        foreach (var detail in booking.ChiTietDatPhongs)
        {
            detail.TraPhongLuc = DateTime.UtcNow; detail.TrangThai = "DA_TRA";
            var room = await dbContext.Phongs.SingleAsync(x => x.Id == detail.PhongId, ct); room.TrangThai = "CAN_DON";
            dbContext.CongViecBuongPhongs.Add(new CongViecBuongPhong { MaCongViec = $"HK{Guid.NewGuid():N}", PhongId = room.Id, DatPhongId = bookingId, LoaiCongViec = "DON_CHECKOUT", NhanVienPhanCongId = employee, MucDoUuTien = "CAO", TrangThai = "CHO_XU_LY" });
        }
        var detailIds = booking.ChiTietDatPhongs.Select(x => x.Id).ToArray();
        dbContext.KhoaLichPhongs.RemoveRange(await dbContext.KhoaLichPhongs.Where(x => detailIds.Contains(x.ChiTietDatPhongId) && x.NgayLuuTru >= HotelTime.Today).ToListAsync(ct));
        booking.TrangThai = "DA_TRA"; booking.UpdatedAt = DateTime.UtcNow;
        // Đợt khuyến mãi có "tự tặng voucher khi ở từ N đêm": tặng khách một voucher riêng.
        var gift = await IssueStayVoucherAsync(booking, ct);
        await notifications.BookingAsync(booking, actor.AccountId, "DANG_O", gift is null ? "Khách đã trả phòng." : "Khách đã trả phòng. Khách được tặng 1 voucher (xem mục Voucher của tôi).", ct);
        await dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        if (gift is not null && promotionMailer is not null) await promotionMailer.NotifyGiftAsync(dbContext, notifications, gift, actor.AccountId, ct);
        return response;
    }
    public async Task<InvoiceResponse> AddInvoicePaymentAsync(long invoiceId, AddInvoicePaymentRequest request, CancellationToken ct)
    {
        Input.Money(request.Amount, "amount"); Input.Text(request.TransactionId, 150, "transaction_id");
        var employee = await actor.EmployeeIdAsync(ct);
        if (request.Amount <= 0) throw new InvalidArgumentException("Số tiền thanh toán phải lớn hơn 0.");
        if (string.Equals(request.PaymentGateway?.Trim(), "VietQR", StringComparison.OrdinalIgnoreCase))
            throw new InvalidArgumentException("Thanh toán VietQR chỉ được ghi nhận sau khi đã kiểm tra giao dịch với ngân hàng.");
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        if (dbContext.Database.IsRelational()) await dbContext.HoaDonPhongs.FromSqlInterpolated($"SELECT * FROM hoa_don_phong WHERE id = {invoiceId} FOR UPDATE").ToListAsync(ct);
        var invoice = await dbContext.HoaDonPhongs.Include(x => x.ChiTiet).SingleOrDefaultAsync(x => x.Id == invoiceId, ct) ?? throw new ResourceNotFoundException("Không tìm thấy hóa đơn phòng.");
        var existing = await dbContext.ThanhToanHoaDonPhongs.SingleOrDefaultAsync(x => x.HoaDonPhongId == invoiceId && x.MaGiaoDich == request.TransactionId, ct);
        if (existing is not null)
        {
            if (existing.SoTien != request.Amount || existing.PhuongThucId != request.PaymentMethodId) throw new AlreadyExistsException("Mã giao dịch này đã được dùng cho một khoản thanh toán khác.");
            return await InvoiceResponseAsync(invoice, ct);
        }
        if (invoice.TrangThai is not ("DA_PHAT_HANH" or "TT_MOT_PHAN")) throw new InvalidArgumentException("Chỉ hóa đơn đã lập và chưa thanh toán đủ mới nhận thanh toán.");
        // Không gửi ca thì tự gắn ca đang mở của thu ngân → khoản thu vào đối soát ca.
        var shiftId = await CashierShift.ResolveAsync(dbContext, request.ShiftId, employee, ct);
        if (await dbContext.YeuCauThanhToanVietQrs.AnyAsync(
            x => x.HoaDonPhongId == invoiceId && x.TrangThai != "PAID" && x.TrangThai != "REFUNDED", ct))
            throw new InvalidArgumentException("Hóa đơn đang có lệnh VietQR chưa xử lý. Hãy kiểm tra / hủy lệnh đó trước khi thu tiền bằng cách khác (đổi trạng thái tại máy không làm mã QR hết hiệu lực).");
        var paymentMethod = await dbContext.PhuongThucThanhToans.SingleOrDefaultAsync(
            x => x.Id == request.PaymentMethodId && x.TrangThai == "HOAT_DONG", ct)
            ?? throw new ResourceNotFoundException("Không tìm thấy phương thức thanh toán.");
        if (string.Equals(paymentMethod.MaPhuongThuc, "VIETQR", StringComparison.OrdinalIgnoreCase))
            throw new InvalidArgumentException("Thanh toán VietQR chỉ được ghi nhận sau khi đã kiểm tra giao dịch với ngân hàng.");
        Input.OneOf(paymentMethod.MaPhuongThuc, "TIEN_MAT", "CHUYEN_KHOAN", "THE", "CASH", "BANK_TRANSFER", "CARD");
        if (request.PaymentGateway is not null) Input.OneOf(request.PaymentGateway, "MANUAL", "CASH", "BANK_TRANSFER", "CARD");
        var paid = await dbContext.ThanhToanHoaDonPhongs.Where(x => x.HoaDonPhongId == invoiceId && x.TrangThai == "THANH_CONG").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
        var deposit = await dbContext.ApDungCocHoaDons.Where(x => x.HoaDonPhongId == invoiceId).SumAsync(x => (decimal?)x.SoTienApDung, ct) ?? 0;
        if (paid + deposit + request.Amount > invoice.TongTien) throw new InvalidArgumentException("Số tiền thanh toán vượt quá số tiền còn lại của hóa đơn.");
        dbContext.ThanhToanHoaDonPhongs.Add(new ThanhToanHoaDonPhong { MaThanhToan = $"TT{Guid.NewGuid():N}", HoaDonPhongId = invoiceId, NhanVienThuId = employee, CaLamViecId = shiftId, PhuongThucId = request.PaymentMethodId, SoTien = request.Amount, ThoiGianThanhToan = DateTime.UtcNow, CongThanhToan = request.PaymentGateway, MaGiaoDich = request.TransactionId });
        invoice.TrangThai = paid + deposit + request.Amount >= invoice.TongTien ? "DA_THANH_TOAN" : "TT_MOT_PHAN";
        await dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return await InvoiceResponseAsync(invoice, ct);
    }

    public async Task<CancellationRequestResponse> CancelAsync(long accountId, long bookingId, CancelBookingRequest request, CancellationToken ct)
    {
        Input.Text(request.Reason, 1500, "reason");
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(bookingId, ct);
        var booking = await actor.BookingAsync(bookingId, "BOOKING_WRITE", ct);
        if (booking.TrangThai is not ("HOLD" or "BOOKED")) throw new InvalidArgumentException("Booking ở trạng thái hiện tại không hủy được (chỉ hủy booking đang giữ chỗ hoặc đã đặt).");
        var oldStatus = booking.TrangThai;
        var now = DateTime.UtcNow;
        // 05/12/2026: booking CHƯA đặt cọc (không có tiền phải hoàn) → hủy ngay, không cần quản lý duyệt; phòng, voucher tặng
        // và lượt khuyến mãi được trả lại ngay. Booking đã cọc vẫn tạo yêu cầu chờ duyệt (quản lý quyết định số tiền hoàn).
        // VietQR thật còn đơn QR chờ thanh toán (khách có thể đang chuyển khoản) → vẫn chờ duyệt để đối soát trước.
        var paidDeposit = await dbContext.PhieuCocs.Where(x => x.DatPhongId == bookingId && x.TrangThai == "DA_THANH_TOAN").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
        var pendingQr = await dbContext.Set<DepositPaymentOrder>().Where(x => x.BookingId == bookingId && x.Status == "PENDING").ToListAsync(ct);
        if (paidDeposit == 0 && (pendingQr.Count == 0 || IsVietQrDemo))
        {
            var done = new YeuCauHuyDatPhong
            {
                MaYeuCau = $"YC{Guid.NewGuid():N}", DatPhongId = bookingId, KhachHangId = booking.KhachHangId, LyDo = request.Reason, ThoiGianYeuCau = now,
                SoTienHoanDuKien = 0, SoTienHoanDuyet = 0, TrangThai = "DA_DUYET", ThoiGianXuLy = now,
                GhiChuXuLy = "Tự động hủy: booking chưa đặt cọc nên không cần duyệt."
            };
            var details = await dbContext.ChiTietDatPhongs.Where(d => d.DatPhongId == bookingId).ToListAsync(ct);
            var detailIds = details.Select(d => d.Id).ToList();
            booking.TrangThai = "DA_HUY"; booking.UpdatedAt = now;
            foreach (var d in details) d.TrangThai = "DA_HUY";
            foreach (var order in pendingQr) order.Status = "CANCELLED";
            dbContext.KhoaLichPhongs.RemoveRange(await dbContext.KhoaLichPhongs.Where(x => detailIds.Contains(x.ChiTietDatPhongId)).ToListAsync(ct));
            dbContext.YeuCauHuyDatPhongs.Add(done);
            await notifications.BookingAsync(booking, accountId, oldStatus, $"Đã hủy booking (chưa đặt cọc, không cần duyệt). Lý do: {request.Reason.Trim()}", ct);
            await dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new(done.Id, $"cancellation-requests/{done.Id}", bookingId, done.TrangThai, 0, 0);
        }
        var item = new YeuCauHuyDatPhong { MaYeuCau = $"YC{Guid.NewGuid():N}", DatPhongId = bookingId, KhachHangId = booking.KhachHangId, LyDo = request.Reason, ThoiGianYeuCau = now, SoTienHoanDuKien = await ExpectedRefundAsync(booking, ct) };
        booking.TrangThai = "CHO_DUYET_HUY"; booking.UpdatedAt = now;
        dbContext.YeuCauHuyDatPhongs.Add(item); await notifications.BookingAsync(booking, accountId, oldStatus, request.Reason, ct);
        await dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct); return new(item.Id, $"cancellation-requests/{item.Id}", bookingId, item.TrangThai, item.SoTienHoanDuKien, item.SoTienHoanDuyet);
    }

    public async Task<CancellationRequestResponse> ApproveCancellationAsync(long requestId, ApproveCancellationRequest request, CancellationToken ct)
    {
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        var item = await dbContext.YeuCauHuyDatPhongs.SingleOrDefaultAsync(x => x.Id == requestId, ct) ?? throw new ResourceNotFoundException("Không tìm thấy yêu cầu hủy.");
        await LockBookingAsync(item.DatPhongId, ct);
        if (item.TrangThai != "CHO_DUYET") throw new InvalidArgumentException("Yêu cầu hủy này đã được xử lý.");
        if (request.ApprovedRefund < 0) throw new InvalidArgumentException("Số tiền hoàn không được âm.");
        // A3: hoàn vượt mức chính sách (ngoại lệ do quản lý quyết định) bắt buộc ghi lý do; trần vẫn là tiền cọc còn hoàn được (kiểm tra bên dưới).
        if (request.ApprovedRefund > item.SoTienHoanDuKien && string.IsNullOrWhiteSpace(request.Note))
            throw new InvalidArgumentException($"Số tiền hoàn vượt mức theo chính sách ({Money.Vnd(item.SoTienHoanDuKien)}). Hãy nhập lý do hoàn vượt chính sách.");
        var booking = await LoadBookingForBillingAsync(item.DatPhongId, ct);
        if (booking.TrangThai != "CHO_DUYET_HUY") throw new InvalidArgumentException("Booking không ở trạng thái chờ duyệt hủy.");
        // Kiểm tra trần (tiền cọc còn hoàn được) TRƯỚC khi đổi dữ liệu.
        var depositIds = await dbContext.PhieuCocs.Where(x => x.DatPhongId == booking.Id && x.TrangThai == "DA_THANH_TOAN").Select(x => x.Id).ToListAsync(ct);
        var paidDeposit = await dbContext.PhieuCocs.Where(x => depositIds.Contains(x.Id)).SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
        var reservedRefund = await dbContext.Set<PhieuHoanTien>().Where(x => x.PhieuCocId != null && depositIds.Contains(x.PhieuCocId.Value) && x.TrangThai != "DA_HUY").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
        if (request.ApprovedRefund > paidDeposit - reservedRefund)
            throw new InvalidArgumentException($"Số tiền hoàn vượt quá tiền cọc còn có thể hoàn ({Money.Vnd(Math.Max(0, paidDeposit - reservedRefund))}).");
        booking.TrangThai = "DA_HUY"; booking.UpdatedAt = DateTime.UtcNow;
        foreach (var d in booking.ChiTietDatPhongs) d.TrangThai = "DA_HUY";
        item.TrangThai = "DA_DUYET"; item.SoTienHoanDuyet = request.ApprovedRefund; item.NhanVienXuLyId = await actor.EmployeeIdAsync(ct); item.ThoiGianXuLy = DateTime.UtcNow; item.GhiChuXuLy = request.Note;
        if (request.ApprovedRefund > item.SoTienHoanDuKien)
        {
            // Ràng buộc DB: hoàn duyệt ≤ hoàn dự kiến → nâng mức dự kiến, ghi lại mức theo chính sách trong ghi chú xử lý.
            item.GhiChuXuLy = $"Hoàn ngoại lệ vượt chính sách (mức chính sách {Money.Vnd(item.SoTienHoanDuKien)}): {request.Note!.Trim()}";
            if (item.GhiChuXuLy.Length > 1500) item.GhiChuXuLy = item.GhiChuXuLy[..1500];
            item.SoTienHoanDuKien = request.ApprovedRefund;
        }
        var remainingRefund = request.ApprovedRefund;
        var createdAt = DateTime.UtcNow;
        var totalRefund = 0m;
        foreach (var deposit in await dbContext.PhieuCocs.Where(x => x.DatPhongId == booking.Id && x.TrangThai == "DA_THANH_TOAN").OrderBy(x => x.Id).ToListAsync(ct))
        {
            var reserved = await dbContext.Set<PhieuHoanTien>().Where(x => x.PhieuCocId == deposit.Id && x.TrangThai != "DA_HUY").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
            var amount = Math.Min(remainingRefund, Math.Max(0, deposit.SoTien - reserved));
            if (amount > 0)
            {
                // Duyệt hủy = đồng ý hoàn, CHƯA chi tiền: phiếu ở trạng thái CHO_XU_LY.
                // Thu ngân chi tiền xong bấm "Xác nhận đã hoàn" (POST /v1/refunds/{id}:confirm) → THANH_CONG,
                // khi đó mới trừ vào ca thu ngân của người chi, đánh dấu đơn QR REFUNDED và báo khách "đã hoàn".
                dbContext.Add(new PhieuHoanTien { MaPhieuHoan = $"HT{Guid.NewGuid():N}", PhieuCocId = deposit.Id, YeuCauHuyId = item.Id, NhanVienId = item.NhanVienXuLyId, PhuongThucId = deposit.PhuongThucId, SoTien = amount, LyDo = request.Note ?? "Hoàn cọc do hủy đặt phòng", TrangThai = "CHO_XU_LY", ThoiGianHoan = createdAt });
                totalRefund += amount;
            }
            remainingRefund -= amount;
        }
        if (remainingRefund > 0) throw new InvalidArgumentException("Số tiền hoàn vượt quá tiền cọc còn có thể hoàn.");
        dbContext.KhoaLichPhongs.RemoveRange(await dbContext.KhoaLichPhongs.Where(x => x.ChiTietDatPhongId != 0 && dbContext.ChiTietDatPhongs.Where(d => d.DatPhongId == item.DatPhongId).Select(d => d.Id).Contains(x.ChiTietDatPhongId)).ToListAsync(ct));
        await dbContext.SaveChangesAsync(ct);
        await notifications.BookingAsync(booking, actor.AccountId, "CHO_DUYET_HUY", request.Note ?? "Đã duyệt hủy đặt phòng.", ct);
        if (totalRefund > 0)
        {
            var customerAccountId = await dbContext.KhachHangs.Where(k => k.Id == booking.KhachHangId).Select(k => k.TaiKhoanId).SingleOrDefaultAsync(ct);
            if (customerAccountId.HasValue) await notifications.SendAsync("PAYMENT", "Đã duyệt hoàn tiền cọc", $"Booking {booking.MaDatPhong}: khách sạn sẽ hoàn {Money.Vnd(totalRefund)} tiền cọc. Bạn sẽ nhận thông báo khi tiền được chuyển.", [customerAccountId.Value], actor.AccountId, booking, ct);
        }
        await dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct); return new(item.Id, $"cancellation-requests/{item.Id}", item.DatPhongId, item.TrangThai, item.SoTienHoanDuKien, item.SoTienHoanDuyet);
    }

    public async Task<BookingResponse> MarkNoShowAsync(long bookingId, MarkNoShowRequest request, CancellationToken ct)
    {
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(bookingId, ct);
        var booking = await LoadBookingForBillingAsync(bookingId, ct);
        if (booking.TrangThai != "BOOKED" || DateTime.UtcNow < booking.DuKienNhan) throw new InvalidArgumentException("Chỉ đánh dấu No-show cho booking đã xác nhận và đã quá giờ nhận phòng.");
        booking.TrangThai = "NO_SHOW"; booking.UpdatedAt = DateTime.UtcNow;
        foreach (var detail in booking.ChiTietDatPhongs) detail.TrangThai = "NO_SHOW";
        var ids = booking.ChiTietDatPhongs.Select(x => x.Id).ToArray();
        dbContext.KhoaLichPhongs.RemoveRange(await dbContext.KhoaLichPhongs.Where(x => ids.Contains(x.ChiTietDatPhongId)).ToListAsync(ct));
        // D3 (phương án a): khách không đến → khách sạn GIỮ TOÀN BỘ tiền cọc (thông lệ), không lập phiếu hoàn.
        // Ghi rõ lý do + số cọc giữ lại vào lịch sử trạng thái booking (hiện ở chi tiết booking) và thông báo.
        var kept = await dbContext.PhieuCocs.Where(x => x.DatPhongId == bookingId && x.TrangThai == "DA_THANH_TOAN").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
        var depositText = kept > 0 ? $"Giữ toàn bộ tiền cọc {Money.Vnd(kept)} (không hoàn)." : "Booking không có tiền cọc.";
        var reason = $"Khách không đến (No-show). {depositText}" + (string.IsNullOrWhiteSpace(request.Note) ? "" : $" Ghi chú: {request.Note.Trim()}");
        await notifications.BookingAsync(booking, actor.AccountId, "BOOKED", reason, ct);
        await dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct); return await LoadBookingResponseAsync(bookingId, ct);
    }

    private async Task<DatPhong> LoadBookingForBillingAsync(long id, CancellationToken ct) => await dbContext.DatPhongs.Include(x => x.ChiTietDatPhongs).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy booking.");
    private async Task<HoaDonPhong> CreateInvoiceAsync(DatPhong booking, long employeeId, decimal surcharge, decimal vatRate, CancellationToken ct)
    {
        Input.Money(surcharge, "surcharge");
        if (vatRate is < 0 or > 1) throw new InvalidArgumentException("Thuế VAT phải từ 0 đến 1 (0% – 100%).");
        var invoice = await dbContext.HoaDonPhongs.Include(x => x.ChiTiet).SingleOrDefaultAsync(x => x.DatPhongId == booking.Id && x.TrangThai != "DA_HUY", ct);
        if (invoice is not null && invoice.TrangThai != "NHAP") throw new InvalidArgumentException("Hóa đơn đã chốt không sửa được; hãy hủy hóa đơn rồi lập lại.");
        var detailIds = booking.ChiTietDatPhongs.Select(x => x.Id).ToArray();
        var nights = await dbContext.GiaDemDatPhongs.Where(x => detailIds.Contains(x.ChiTietDatPhongId)).ToListAsync(ct);
        var conditions = await dbContext.TinhTrangPhongs.Where(x => x.DatPhongId == booking.Id && x.DoKhachGayRa).ToListAsync(ct);
        // Bồi thường do khách gây ra: xem CompensationRules (đã xử lý xong với chi phí thực tế 0 = miễn bồi thường).
        static decimal Charge(TinhTrangPhong c) => CompensationRules.Amount(c);
        var roomAmount = nights.Sum(x => x.GiaSauDieuChinh); var compensation = conditions.Sum(Charge);
        var taxable = roomAmount + surcharge + compensation;
        HoaDonPhong? replaced = null;
        var createdInvoice = false;
        if (invoice is null)
        {
            createdInvoice = true;
            replaced = await dbContext.HoaDonPhongs.Where(x => x.DatPhongId == booking.Id && x.TrangThai == "DA_HUY" && x.HoaDonThayTheId == null).OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
            invoice = new HoaDonPhong { MaHoaDon = $"HD{Guid.NewGuid():N}", DatPhongId = booking.Id, NhanVienLapId = employeeId, NgayLap = DateTime.UtcNow };
            dbContext.Add(invoice);
        }
        else { dbContext.RemoveRange(invoice.ChiTiet); invoice.ChiTiet.Clear(); }
        invoice.TienPhong = roomAmount; invoice.TienPhuThu = surcharge; invoice.TienBoiThuong = compensation; invoice.TienThue = Input.Round(taxable * vatRate); invoice.TongTien = taxable + invoice.TienThue; invoice.TrangThai = "NHAP";
        Input.Money(invoice.TongTien, "invoice_total");
        // Nội dung dòng hóa đơn bằng tiếng Việt (khớp dữ liệu mẫu và bản in); kèm số phòng khi booking có nhiều phòng.
        var roomNumbers = await dbContext.ChiTietDatPhongs.Where(d => detailIds.Contains(d.Id)).Select(d => new { d.Id, d.Phong.SoPhong }).ToDictionaryAsync(d => d.Id, d => d.SoPhong, ct);
        string NightText(GiaDemDatPhong n) => $"Tiền phòng đêm {n.NgayLuuTru:dd/MM/yyyy}" + (roomNumbers.Count > 1 && roomNumbers.TryGetValue(n.ChiTietDatPhongId, out var no) ? $" – phòng {no}" : "");
        string ConditionText(TinhTrangPhong c) { var text = $"Bồi thường: {(string.IsNullOrWhiteSpace(c.MoTa) ? c.LoaiTinhTrang : c.MoTa.Trim())}"; return text.Length > 255 ? text[..252] + "..." : text; }
        foreach (var night in nights) invoice.ChiTiet.Add(new ChiTietHoaDonPhong { ChiTietDatPhongId = night.ChiTietDatPhongId, LoaiDong = "TIEN_PHONG", NoiDung = NightText(night), NgayApDung = night.NgayLuuTru, SoLuong = 1, DonGia = night.GiaSauDieuChinh, ThanhTien = night.GiaSauDieuChinh });
        foreach (var condition in conditions.Where(c => Charge(c) > 0)) invoice.ChiTiet.Add(new ChiTietHoaDonPhong { TinhTrangPhongId = condition.Id, LoaiDong = "BOI_THUONG", NoiDung = ConditionText(condition), SoLuong = 1, DonGia = Charge(condition), ThanhTien = Charge(condition) });
        if (surcharge > 0) invoice.ChiTiet.Add(new ChiTietHoaDonPhong { LoaiDong = "PHU_THU", NoiDung = "Phụ thu nhận phòng sớm / trả phòng trễ", SoLuong = 1, DonGia = surcharge, ThanhTien = surcharge });
        if (invoice.TienThue > 0) invoice.ChiTiet.Add(new ChiTietHoaDonPhong { LoaiDong = "THUE", NoiDung = $"VAT {vatRate * 100:0.##}%", SoLuong = 1, DonGia = invoice.TienThue, ThanhTien = invoice.TienThue });
        await dbContext.SaveChangesAsync(ct);
        // 07/12/2026: mã hóa đơn gọn theo id như mã booking (HD-0170, HD-8359); mã GUID ở trên chỉ là mã tạm trước khi có id.
        if (createdInvoice) invoice.MaHoaDon = "HD-" + invoice.Id.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
        if (replaced is not null) replaced.HoaDonThayTheId = invoice.Id;
        dbContext.ApDungCocHoaDons.RemoveRange(await dbContext.ApDungCocHoaDons.Where(x => x.HoaDonPhongId == invoice.Id).ToListAsync(ct)); await dbContext.SaveChangesAsync(ct);
        var remaining = invoice.TongTien;
        foreach (var deposit in await dbContext.PhieuCocs.Where(x => x.DatPhongId == booking.Id && x.TrangThai == "DA_THANH_TOAN").OrderBy(x => x.Id).ToListAsync(ct))
        {
            var used = await dbContext.ApDungCocHoaDons.Where(x => x.PhieuCocId == deposit.Id && dbContext.HoaDonPhongs.Any(i => i.Id == x.HoaDonPhongId && i.TrangThai != "DA_HUY")).SumAsync(x => (decimal?)x.SoTienApDung, ct) ?? 0;
            var refunded = await dbContext.Set<PhieuHoanTien>().Where(x => x.PhieuCocId == deposit.Id && x.TrangThai != "DA_HUY").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
            var take = Math.Min(remaining, Math.Max(0, deposit.SoTien - used - refunded));
            if (take > 0) { dbContext.ApDungCocHoaDons.Add(new ApDungCocHoaDon { HoaDonPhongId = invoice.Id, PhieuCocId = deposit.Id, SoTienApDung = take }); remaining -= take; }
        }
        await dbContext.SaveChangesAsync(ct); return invoice;
    }
    private static InvoiceResponse ToInvoiceResponse(HoaDonPhong invoice, long bookingId) => new(invoice.Id, $"invoices/{invoice.Id}", bookingId, invoice.TienPhong, invoice.TienPhuThu, invoice.TienBoiThuong, invoice.TienThue, invoice.TongTien, 0, 0, invoice.TongTien, invoice.TrangThai);

    public Task<PricePreviewResponse> PreviewPriceAsync(long roomId, DateOnly checkIn, DateOnly checkOut, CancellationToken cancellationToken)
        => PreviewPriceAsync(roomId, checkIn, checkOut, null, cancellationToken);

    public Task<PricePreviewResponse> PreviewPriceAsync(long roomId, DateOnly checkIn, DateOnly checkOut, long? promotionId, CancellationToken cancellationToken)
        => PreviewPriceAsync(roomId, checkIn, checkOut, promotionId, null, 1, cancellationToken);

    /// <param name="voucherCode">Mã voucher khách nhập (không dùng cùng promotionId).</param>
    /// <param name="roomCount">Số phòng khách định đặt trong cùng booking – để báo giá giảm giá đơn nhóm.</param>
    /// <param name="customerId">Báo giá tại quầy: khách của booking (để áp đợt hợp đồng riêng của khách đó).</param>
    /// <param name="internalAllowed">Báo giá tại quầy (nhân viên): được dùng đợt khuyến mãi nội bộ.</param>
    public async Task<PricePreviewResponse> PreviewPriceAsync(long roomId, DateOnly checkIn, DateOnly checkOut, long? promotionId, string? voucherCode, int roomCount, CancellationToken cancellationToken,
        long? customerId = null, bool internalAllowed = false)
    {
        ValidateDates(checkIn, checkOut);
        if (roomCount < 1 || roomCount > 100) throw new InvalidArgumentException("room_count phải từ 1 đến 100.");
        var room = await dbContext.Phongs.AsNoTracking().Include(x => x.LoaiPhong)
            .SingleOrDefaultAsync(x => x.Id == roomId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Không tìm thấy phòng (mã {roomId}).");
        var chosen = await ResolvePromotionAsync(promotionId, voucherCode, [room.LoaiPhongId], checkIn, checkOut, roomCount, cancellationToken,
            customerId, internalAllowed);
        var prices = await CalculateNightsAsync(room, checkIn, checkOut, cancellationToken, chosen);
        return new PricePreviewResponse(roomId, checkIn, checkOut, prices, prices.Sum(x => x.FinalPrice));
    }
    public async Task<BookingResponse> CreateBookingAsync(long accountId, CreateBookingRequest request, CancellationToken cancellationToken)
        => await CreateBookingCoreAsync(accountId, null, "WEB", request, cancellationToken);

    public async Task<BookingResponse> CreateCounterBookingAsync(long customerId, string channel, CreateBookingRequest request, CancellationToken ct)
    {
        Input.OneOf(channel, "QUAY", "DIEN_THOAI");
        await actor.EmployeeIdAsync(ct);
        return await CreateBookingCoreAsync(actor.AccountId, customerId, channel, request, ct);
    }

    private async Task<BookingResponse> CreateBookingCoreAsync(long accountId, long? customerId, string channel, CreateBookingRequest request, CancellationToken cancellationToken)
    {
        var checkIn = HotelTime.StayDate(HotelTime.ToUtc(request.CheckIn));
        var checkOut = HotelTime.StayDate(HotelTime.ToUtc(request.CheckOut));
        ValidateDates(checkIn, checkOut);
        if (HotelTime.ToUtc(request.CheckOut) <= DateTime.UtcNow) throw new InvalidArgumentException("Thời gian lưu trú đã qua.");
        Input.Optional(request.SpecialRequest, 1000, "special_request");
        if (request.RoomIds is null || request.RoomIds.Count == 0 || request.RoomIds.Distinct().Count() != request.RoomIds.Count)
            throw new InvalidArgumentException("Chọn ít nhất một phòng (không trùng).");
        if (request.Adults < 1 || request.Children < 0)
            throw new InvalidArgumentException("Cần ít nhất 1 người lớn; số trẻ em không được âm.");

        var customer = await dbContext.KhachHangs.SingleOrDefaultAsync(x => customerId.HasValue ? x.Id == customerId : x.TaiKhoanId == accountId, cancellationToken)
            ?? throw new PermissionDeniedException("Tài khoản chưa có hồ sơ khách hàng.");
        var rooms = await dbContext.Phongs.Include(x => x.LoaiPhong)
            .Where(x => request.RoomIds.Contains(x.Id)).ToListAsync(cancellationToken);
        if (rooms.Count != request.RoomIds.Count)
            throw new ResourceNotFoundException("Không tìm thấy một hoặc nhiều phòng đã chọn.");
        if (rooms.Any(x => x.TrangThai is "BAO_TRI" or "NGUNG_SU_DUNG" || x.LoaiPhong.TrangThai != "HOAT_DONG"))
            throw new AlreadyExistsException("Một hoặc nhiều phòng đã chọn đang bảo trì / ngừng sử dụng.");
        if (rooms.Sum(x => x.LoaiPhong.SoNguoiLonToiDa) < request.Adults || rooms.Sum(x => x.LoaiPhong.SoTreEmToiDa) < request.Children)
            throw new InvalidArgumentException("Các phòng đã chọn không đủ sức chứa cho số khách.");
        // Khuyến mãi khách chọn (tối đa một): ưu đãi / đơn nhóm theo promotion_id, hoặc voucher theo mã.
        var choice = await ResolvePromotionAsync(request.PromotionId, request.VoucherCode,
            rooms.Select(x => x.LoaiPhongId).Distinct().ToList(), checkIn, checkOut, rooms.Count, cancellationToken,
            customer.Id, internalAllowed: channel != "WEB");

        var now = DateTime.UtcNow;
        var holdExpiresAt = now.Add(HoldDuration);
        await using var transaction = await BookingTransaction.BeginAsync(dbContext, cancellationToken);
        try
        {
            // 05/12 (Rà soát #8): khóa dòng khuyến mãi / voucher tặng rồi kiểm tra lại lượt TRONG giao dịch –
            // 2 booking gửi cùng lúc không thể cùng vượt giới hạn lượt (booking sau phải chờ booking trước xong).
            if (choice is not null)
            {
                if (dbContext.Database.IsRelational())
                {
                    await dbContext.ChinhSachGias.FromSqlInterpolated($"SELECT * FROM chinh_sach_gia WHERE id = {choice.PolicyId} FOR UPDATE").ToListAsync(cancellationToken);
                    if (choice.GiftVoucherId is { } lockedGift)
                        await dbContext.Set<VoucherTang>().FromSqlInterpolated($"SELECT * FROM voucher_tang WHERE id = {lockedGift} FOR UPDATE").ToListAsync(cancellationToken);
                }
                if (choice.GiftVoucherId is null)
                    await PromotionRules.EnsureQuotaAsync(dbContext,
                        await PromotionRules.LoadPolicyQuery(dbContext).SingleAsync(x => x.Id == choice.PolicyId, cancellationToken), cancellationToken);
            }
            dbContext.KhoaLichPhongs.RemoveRange(await dbContext.KhoaLichPhongs
                .Where(x => x.TrangThai == "HOLD" && x.HetHanGiuCho <= now).ToListAsync(cancellationToken));
            await dbContext.SaveChangesAsync(cancellationToken);

            var booking = new DatPhong
            {
                MaDatPhong = $"DP{Guid.NewGuid():N}",
                KhachHangId = customer.Id,
                TaiKhoanTaoId = accountId,
                NgayDat = now,
                DuKienNhan = HotelTime.ToUtc(request.CheckIn),
                DuKienTra = HotelTime.ToUtc(request.CheckOut),
                SoNguoiLon = request.Adults,
                SoTreEm = request.Children,
                KenhDat = channel,
                TrangThai = "HOLD",
                YeuCauDacBiet = request.SpecialRequest,
                ContactName = request.ContactName?.Trim(),
                ContactPhone = request.ContactPhone?.Trim(),
                ContactEmail = request.ContactEmail?.Trim(),
                CreatedAt = now,
                UpdatedAt = now,
                KhuyenMaiId = choice?.PolicyId,
                VoucherTangId = choice?.GiftVoucherId
            };
            dbContext.DatPhongs.Add(booking);
            booking.ChinhSachCocId = await dbContext.Set<ChinhSachCoc>().Where(x => x.TrangThai == "HOAT_DONG" && (x.TuNgay == null || x.TuNgay <= checkIn) && (x.DenNgay == null || x.DenNgay >= checkIn)).OrderByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefaultAsync(cancellationToken);
            booking.ChinhSachHuyId = await dbContext.Set<ChinhSachHuy>().Where(x => x.TrangThai == "HOAT_DONG").OrderByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefaultAsync(cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);

            // The database allocates the ID atomically, including concurrent bookings.
            // D4 pads short IDs without truncating IDs above 9999.
            booking.MaDatPhong = "DP-" + booking.Id.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

            var details = new List<(ChiTietDatPhong Detail, IReadOnlyList<NightPriceResponse> Prices)>();
            // 05/12 (B-09): chia khách đều cho các phòng (mỗi phòng có ít nhất 1 người lớn nếu đủ người), không dồn hết vào phòng đầu.
            var adultsLeft = request.Adults; var childrenLeft = request.Children; var roomsLeft = rooms.Count;
            foreach (var room in rooms)
            {
                var adultShare = Math.Min(room.LoaiPhong.SoNguoiLonToiDa, (adultsLeft + roomsLeft - 1) / roomsLeft);
                var childShare = Math.Min(room.LoaiPhong.SoTreEmToiDa, (childrenLeft + roomsLeft - 1) / roomsLeft);
                roomsLeft--;
                var prices = await CalculateNightsAsync(room, checkIn, checkOut, cancellationToken, choice);
                var detail = new ChiTietDatPhong
                {
                    DatPhongId = booking.Id,
                    PhongId = room.Id,
                    SoNguoiLon = adultShare,
                    SoTreEm = childShare,
                    TienPhongDuKien = prices.Sum(x => x.FinalPrice),
                    TrangThai = "HOLD"
                };
                details.Add((detail, prices));
                adultsLeft -= detail.SoNguoiLon; childrenLeft -= detail.SoTreEm;
                dbContext.ChiTietDatPhongs.Add(detail);
            }
            // Phòng sức chứa khác nhau: khách còn dư (do phòng nhỏ đã đầy) xếp tiếp vào phòng còn chỗ.
            foreach (var (detail, _) in details)
            {
                var type = rooms.First(r => r.Id == detail.PhongId).LoaiPhong;
                var moreAdults = Math.Min(adultsLeft, type.SoNguoiLonToiDa - detail.SoNguoiLon);
                var moreChildren = Math.Min(childrenLeft, type.SoTreEmToiDa - detail.SoTreEm);
                if (moreAdults > 0) { detail.SoNguoiLon += moreAdults; adultsLeft -= moreAdults; }
                if (moreChildren > 0) { detail.SoTreEm += moreChildren; childrenLeft -= moreChildren; }
            }
            booking.TongTienPhongGoc = details.Sum(x => x.Prices.Sum(p => p.BasePrice));
            booking.TongTienDuKien = details.Sum(x => x.Prices.Sum(p => p.FinalPrice));
            await dbContext.SaveChangesAsync(cancellationToken);

            foreach (var (detail, prices) in details)
            {
                dbContext.GiaDemDatPhongs.AddRange(prices.Select(price => new GiaDemDatPhong
                {
                    ChiTietDatPhongId = detail.Id,
                    NgayLuuTru = price.StayDate,
                    GiaCoBan = price.BasePrice,
                    PhuThuPhong = price.RoomSurcharge,
                    ChinhSachGiaId = price.PricingPolicyId,
                    TienDieuChinh = price.Adjustment,
                    GiaSauDieuChinh = price.FinalPrice
                }));
                dbContext.KhoaLichPhongs.AddRange(prices.Select(price => new KhoaLichPhong
                {
                    ChiTietDatPhongId = detail.Id,
                    PhongId = detail.PhongId,
                    NgayLuuTru = price.StayDate,
                    TrangThai = "HOLD",
                    HetHanGiuCho = holdExpiresAt,
                    CreatedAt = now
                }));
            }

            // Voucher tặng: gắn với booking này (kiểm tra lại trong giao dịch để 2 booking không cùng dùng một mã).
            if (choice?.GiftVoucherId is { } giftId)
            {
                var gift = await dbContext.Set<VoucherTang>().SingleAsync(x => x.Id == giftId, cancellationToken);
                if (await PromotionRules.GiftProblemAsync(dbContext, gift, cancellationToken) is { } problem) throw new InvalidArgumentException(problem);
                gift.DatPhongSuDungId = booking.Id;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await notifications.BookingAsync(booking, accountId, "", "Đặt phòng mới đang chờ cọc.", cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            var requiredDeposit = await RequiredDepositAsync(booking, cancellationToken);
            return ToResponse(booking, details.SelectMany(x => x.Prices).ToArray(), holdExpiresAt, requiredDeposit);
        }
        catch (DbUpdateException exception) when (IsDuplicateKey(exception))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw new AlreadyExistsException("Một hoặc nhiều phòng đã có khách giữ chỗ / đặt trong các đêm đã chọn. Hãy chọn phòng khác.");
        }
        catch (MySqlException exception) when (exception.Number is 1213 or 1205)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw new AlreadyExistsException("Hệ thống đang xử lý nhiều đặt phòng cùng lúc, vui lòng thử lại.");
        }
    }
    public async Task<BookingResponse> ConfirmDepositAsync(long accountId, long bookingId, ConfirmDepositRequest request, CancellationToken cancellationToken)
    {
        Input.Money(request.Amount, "amount"); Input.Text(request.TransactionId, 150, "transaction_id");
        if (request.Amount <= 0 || string.IsNullOrWhiteSpace(request.PaymentGateway) || string.IsNullOrWhiteSpace(request.TransactionId))
            throw new InvalidArgumentException("Số tiền cọc phải lớn hơn 0 và cần có phương thức, mã giao dịch.");
        if (string.Equals(request.PaymentGateway.Trim(), "VietQR", StringComparison.OrdinalIgnoreCase))
            throw new InvalidArgumentException("Cọc VietQR chỉ được ghi nhận sau khi đối soát với ngân hàng; tại quầy hãy chọn Tiền mặt / Chuyển khoản / Thẻ.");

        await using var transaction = await BookingTransaction.BeginAsync(dbContext, cancellationToken);
        await LockBookingAsync(bookingId, cancellationToken);
        var booking = await dbContext.DatPhongs.Include(x => x.ChiTietDatPhongs)
            .SingleOrDefaultAsync(x => x.Id == bookingId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Không tìm thấy booking #{bookingId}.");

        var existingPayment = await dbContext.PhieuCocs.SingleOrDefaultAsync(x =>
            x.CongThanhToan == request.PaymentGateway && x.MaGiaoDich == request.TransactionId, cancellationToken);
        if (existingPayment is not null)
        {
            if (existingPayment.DatPhongId != bookingId || existingPayment.SoTien != request.Amount || existingPayment.PhuongThucId != request.PaymentMethodId)
                throw new AlreadyExistsException("Mã giao dịch này đã được dùng cho một phiếu cọc khác.");
            return await LoadBookingResponseAsync(bookingId, cancellationToken);
        }

        if (booking.TrangThai is not ("HOLD" or "BOOKED"))
            throw new InvalidArgumentException($"Booking đang ở trạng thái {booking.TrangThai}, không thể xác nhận cọc (chỉ booking đang giữ chỗ hoặc đã đặt).");
        var previousStatus = booking.TrangThai;
        // Khách đã tạo QR cọc (đơn VietQR PENDING).
        // - Chế độ demo: ngân hàng không bao giờ báo về, nên nhân viên xác nhận cọc = coi như đã nhận tiền;
        //   đơn QR được đóng (PAID) ngay bên dưới để trang web của khách tự chuyển sang "Hoàn tất".
        // - VietQR thật: chặn để tránh thu cọc 2 lần (khách có thể đã chuyển khoản qua QR).
        var pendingQr = await dbContext.Set<DepositPaymentOrder>().SingleOrDefaultAsync(x => x.BookingId == bookingId && x.Status == "PENDING", cancellationToken);
        if (pendingQr is not null && !IsVietQrDemo)
            throw new InvalidArgumentException("Khách đang có mã QR cọc chờ thanh toán. Vào Hóa đơn → Đơn cọc QR, bấm \"Kiểm tra ngay\" để đối soát VietQR trước khi ghi nhận cọc thủ công.");
        var now = DateTime.UtcNow;
        var locks = await dbContext.KhoaLichPhongs.Where(x => x.ChiTietDatPhongId != 0 && booking.ChiTietDatPhongs.Select(d => d.Id).Contains(x.ChiTietDatPhongId)).ToListAsync(cancellationToken);
        if (previousStatus == "HOLD" && (locks.Count == 0 || locks.Any(x => x.TrangThai != "HOLD" || x.HetHanGiuCho <= now)))
            throw new AlreadyExistsException("Booking đã hết hạn giữ chỗ (quá thời gian chờ cọc), phòng có thể đã được nhả. Hãy hủy và tạo booking mới.");
        var received = await dbContext.PhieuCocs.Where(x => x.DatPhongId == bookingId && x.TrangThai == "DA_THANH_TOAN").SumAsync(x => (decimal?)x.SoTien, cancellationToken) ?? 0;
        if (request.Amount + received > booking.TongTienDuKien)
            throw new InvalidArgumentException("Tổng tiền cọc không được vượt quá tổng tiền phòng.");
        var minimumDeposit = await RequiredDepositAsync(booking, cancellationToken);
        if (request.Amount + received < minimumDeposit) throw new InvalidArgumentException($"Tiền cọc thấp hơn mức tối thiểu theo chính sách cọc: cần ít nhất {Money.Vnd(minimumDeposit - received)}.");
        var method = await dbContext.PhuongThucThanhToans.SingleOrDefaultAsync(x => x.Id == request.PaymentMethodId, cancellationToken) ?? throw new ResourceNotFoundException("Không tìm thấy phương thức thanh toán.");
        Input.OneOf(method.MaPhuongThuc, "TIEN_MAT", "CHUYEN_KHOAN", "THE", "CASH", "BANK_TRANSFER", "CARD");
        Input.OneOf(request.PaymentGateway, "MANUAL", "CASH", "BANK_TRANSFER", "CARD");
        var cashierId = await dbContext.NhanViens.Where(n => n.TaiKhoanId == accountId).Select(n => (long?)n.Id).FirstOrDefaultAsync(cancellationToken);
        var shiftId = await CashierShift.ResolveAsync(dbContext, request.ShiftId, cashierId, cancellationToken);
        if (!await dbContext.PhuongThucThanhToans.AnyAsync(x => x.Id == request.PaymentMethodId && x.TrangThai == "HOAT_DONG", cancellationToken))
            throw new ResourceNotFoundException("Phương thức thanh toán không tồn tại hoặc đã ngừng sử dụng.");

        dbContext.PhieuCocs.Add(new PhieuCoc
        {
            MaPhieuCoc = $"PC{Guid.NewGuid():N}",
            DatPhongId = bookingId,
            TaiKhoanThanhToanId = accountId,
            NhanVienXacNhanId = await actor.EmployeeIdAsync(cancellationToken),
            CaLamViecId = shiftId,
            PhuongThucId = request.PaymentMethodId,
            SoTien = request.Amount,
            CongThanhToan = request.PaymentGateway,
            MaGiaoDich = request.TransactionId,
            ThoiGianCoc = now,
            TrangThai = "DA_THANH_TOAN"
        });
        if (pendingQr is not null)
        {
            // Liên kết đơn QR với phiếu cọc thủ công qua mã giao dịch (để luồng hoàn cọc cập nhật được REFUNDED).
            pendingQr.Status = "PAID";
            pendingQr.Amount = request.Amount;
            pendingQr.TransactionId = request.TransactionId;
            pendingQr.PaidAt = now;
        }
        booking.TrangThai = "BOOKED";
        booking.UpdatedAt = now;
        foreach (var detail in booking.ChiTietDatPhongs) detail.TrangThai = "BOOKED";
        foreach (var hold in locks) { hold.TrangThai = "BOOKED"; hold.HetHanGiuCho = null; }
        await dbContext.SaveChangesAsync(cancellationToken);
        await notifications.BookingAsync(booking, accountId, previousStatus,
            pendingQr is null ? "Đã xác nhận cọc tại quầy." : "Nhân viên đã xác nhận nhận tiền cọc (QR demo).", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await LoadBookingResponseAsync(bookingId, cancellationToken);
    }

    /// <summary>VietQR đang chạy demo (không có tài khoản sandbox / Mode = Demo). Không có cấu hình thì coi như demo.</summary>
    public bool IsVietQrDemo => vietQrOptions?.Value.IsDemo ?? true;

    /// <summary>
    /// Kiểm tra khuyến mãi khách chọn: promotionId = hình thức Ưu đãi / Đơn nhóm; voucherCode = mã voucher chung hoặc voucher tặng.
    /// Mỗi booking tối đa một. Hình thức phải đang mở (hình thức + đợt bật), giảm cho ít nhất một loại phòng đã chọn,
    /// có ít nhất một đêm trong ngày/thứ áp dụng và còn lượt; đơn nhóm cần đủ số phòng.
    /// </summary>
    /// <param name="internalAllowed">Tại quầy (nhân viên): được chọn đợt nội bộ; web: chỉ đợt công khai.</param>
    private async Task<PromotionChoice?> ResolvePromotionAsync(long? promotionId, string? voucherCode, IReadOnlyCollection<long> roomTypeIds,
        DateOnly checkIn, DateOnly checkOut, int roomCount, CancellationToken ct, long? customerId = null, bool internalAllowed = false)
    {
        var hasVoucher = !string.IsNullOrWhiteSpace(voucherCode);
        if (hasVoucher && promotionId.HasValue) throw new InvalidArgumentException("Mỗi booking chỉ dùng một khuyến mãi: chọn ưu đãi / đơn nhóm hoặc nhập voucher.");
        ChinhSachGia promo;
        VoucherTang? gift = null;
        if (hasVoucher) (promo, gift) = await PromotionRules.FindVoucherAsync(dbContext, voucherCode!, ct, internalAllowed, customerId);
        else if (promotionId.HasValue)
        {
            promo = await PromotionRules.LoadPolicyQuery(dbContext)
                .SingleOrDefaultAsync(x => x.Id == promotionId && (x.LoaiKhuyenMai == PromotionRules.Offer || x.LoaiKhuyenMai == PromotionRules.Group), ct)
                ?? throw new InvalidArgumentException("Khuyến mãi không tồn tại.");
            PromotionRules.EnsureScope(promo, customerId, internalAllowed);
            if (!PromotionRules.IsOpen(promo)) throw new InvalidArgumentException($"Khuyến mãi \"{promo.TenChinhSach}\" đã ngừng áp dụng.");
            if (promo.LoaiKhuyenMai == PromotionRules.Group && roomCount < (promo.SoPhongToiThieu ?? 2))
                throw new InvalidArgumentException($"Giảm giá đơn nhóm cần đặt từ {promo.SoPhongToiThieu} phòng trở lên trong một booking.");
        }
        else return null;
        var label = PromotionRules.TypeName(promo.LoaiKhuyenMai);
        if (gift?.KieuGiam is null && !promo.ChiTiet.Any(d => roomTypeIds.Contains(d.LoaiPhongId)))
            throw new InvalidArgumentException($"{label} này không áp dụng cho loại phòng đã chọn.");
        var anyNight = false;
        for (var date = checkIn; date < checkOut && !anyNight; date = date.AddDays(1))
        {
            var weekday = (byte)(date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek);
            anyNight = (gift is null ? promo.TuNgay <= date && promo.DenNgay >= date : date <= gift.HanDung) && promo.CacThuApDung.Any(d => d.Thu == weekday);
        }
        if (!anyNight)
            throw new InvalidArgumentException(gift is null ? $"{label} này không áp dụng cho ngày lưu trú đã chọn."
                : $"Voucher {gift.MaVoucher} chỉ dùng cho các đêm đến hết {gift.HanDung:dd/MM/yyyy}.");
        if (gift is null) await PromotionRules.EnsureQuotaAsync(dbContext, promo, ct);
        return new PromotionChoice(promo.Id, gift?.Id, gift?.HanDung, gift?.KieuGiam, gift?.GiaTriGiam);
    }

    /// <summary>Khuyến mãi booking đã chọn – giữ nguyên khi đổi ngày / đổi phòng (kể cả khi đã hết lượt).</summary>
    private async Task<PromotionChoice?> BookingChoiceAsync(long bookingId, CancellationToken ct)
    {
        var booking = await dbContext.DatPhongs.AsNoTracking().Where(x => x.Id == bookingId)
            .Select(x => new { x.KhuyenMaiId, x.VoucherTangId }).SingleOrDefaultAsync(ct);
        if (booking?.KhuyenMaiId is not { } policyId) return null;
        var gift = booking.VoucherTangId is { } giftId
            ? await dbContext.Set<VoucherTang>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == giftId, ct)
            : null;
        return new PromotionChoice(policyId, booking.VoucherTangId, gift?.HanDung, gift?.KieuGiam, gift?.GiaTriGiam);
    }

    /// <summary>
    /// Giá từng đêm – tính 2 lớp (chốt 05/12/2026):
    ///  1. Giá theo mùa / ngày lễ (loai_khuyen_mai null, vd phụ thu cuối tuần, Tết) áp dụng tự động; nhiều chính sách cùng khớp
    ///     một đêm thì lấy mức ưu tiên cao nhất → "giá của đêm đó".
    ///  2. Khuyến mãi khách chọn (choice) giảm TRÊN giá của đêm đó: GIAM_% nhân trên giá đã có phụ thu, GIAM_TIEN trừ thẳng.
    ///     Riêng giá hợp đồng cố định (GIA_CO_DINH) thay hẳn giá của đêm.
    ///     Ví dụ Deluxe thứ Bảy: 1.200.000 + 15% cuối tuần = 1.380.000 → ưu đãi 10% → 1.242.000.
    /// Voucher tặng: áp cho các đêm đến hết hạn dùng của voucher, không phụ thuộc ngày của đợt.
    /// Lưu vào gia_dem_dat_phong:
    ///  - Đêm có khuyến mãi: gia_co_ban = giá của đêm (đã gồm giá mùa), chinh_sach_gia_id = khuyến mãi, tien_dieu_chinh = số tiền KM giảm.
    ///  - Đêm không có khuyến mãi: như cũ (gia_co_ban = giá gốc loại phòng, chinh_sach_gia_id = giá mùa nếu có).
    ///  → Lịch sử khuyến mãi (tổng giảm = −tien_dieu_chinh) chỉ tính đúng phần khuyến mãi giảm.
    /// </summary>
    private async Task<IReadOnlyList<NightPriceResponse>> CalculateNightsAsync(Phong room, DateOnly checkIn, DateOnly checkOut, CancellationToken cancellationToken,
        PromotionChoice? choice = null)
    {
        var chosenId = choice?.PolicyId ?? 0;
        var policies = await dbContext.ChinhSachGias.AsNoTracking().Include(x => x.CacThuApDung).Include(x => x.ChiTiet).Include(x => x.DotKhuyenMai)
            .Where(x => x.TrangThai == "HOAT_DONG" && x.TuNgay <= checkOut && x.DenNgay >= checkIn
                        && (x.LoaiKhuyenMai == null || x.Id == chosenId))
            .ToListAsync(cancellationToken);
        policies.RemoveAll(x => x.LoaiKhuyenMai != null && !PromotionRules.IsOpen(x));
        if (choice?.GiftUntil is { } until)
        {
            // Voucher tặng: dùng mức giảm của hình thức Voucher trong hạn dùng của voucher (kể cả khi đợt đã kết thúc / tắt).
            policies.RemoveAll(x => x.Id == choice.PolicyId);
            var gift = await PromotionRules.LoadPolicyQuery(dbContext).SingleOrDefaultAsync(x => x.Id == choice.PolicyId, cancellationToken);
            if (gift is not null)
            {
                gift.TuNgay = DateOnly.MinValue; gift.DenNgay = until;
                if (choice.GiftAdjustType is { } adjust && choice.GiftAdjustValue is { } value)
                {
                    // Mức giảm riêng của voucher (vd bồi thường 30% hoặc 200.000đ / đêm) áp cho mọi loại phòng.
                    gift.ChiTiet.Clear();
                    gift.ChiTiet.Add(new ChiTietChinhSachGia { ChinhSachGiaId = gift.Id, LoaiPhongId = room.LoaiPhongId, KieuDieuChinh = adjust, GiaTri = value });
                }
                policies.Add(gift);
            }
        }
        var seasonal = policies.Where(x => x.LoaiKhuyenMai == null).ToList();
        var promotion = policies.Where(x => x.LoaiKhuyenMai != null).ToList();
        var result = new List<NightPriceResponse>();
        for (var date = checkIn; date < checkOut; date = date.AddDays(1))
        {
            var weekday = (byte)(date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek);
            bool Matches(ChinhSachGia x) => x.TuNgay <= date && x.DenNgay >= date && x.CacThuApDung.Any(d => d.Thu == weekday) && x.ChiTiet.Any(d => d.LoaiPhongId == room.LoaiPhongId);
            var basePrice = room.LoaiPhong.GiaCoBanDem;

            // Lớp 1: giá mùa / ngày lễ
            var season = seasonal.Where(Matches).OrderByDescending(x => x.MucUuTien).ThenByDescending(x => x.Id).FirstOrDefault();
            var nightPrice = season is null ? basePrice : Adjust(basePrice, season.ChiTiet.Single(x => x.LoaiPhongId == room.LoaiPhongId));

            // Lớp 2: khuyến mãi khách chọn, giảm trên giá của đêm
            var promo = promotion.Where(Matches).OrderByDescending(x => x.MucUuTien).ThenByDescending(x => x.Id).FirstOrDefault();
            if (promo is null)
            {
                result.Add(new NightPriceResponse(date, basePrice, room.PhuThuDemMacDinh, season?.Id, nightPrice - basePrice, nightPrice + room.PhuThuDemMacDinh));
                continue;
            }
            var final = Adjust(nightPrice, promo.ChiTiet.Single(x => x.LoaiPhongId == room.LoaiPhongId));
            result.Add(new NightPriceResponse(date, nightPrice, room.PhuThuDemMacDinh, promo.Id, final - nightPrice, final + room.PhuThuDemMacDinh));
        }
        return result;
    }

    /// <summary>Áp một mức điều chỉnh lên giá; làm tròn, không âm.</summary>
    private static decimal Adjust(decimal price, ChiTietChinhSachGia detail)
    {
        var adjusted = detail.KieuDieuChinh switch
        {
            "GIA_CO_DINH" => detail.GiaTri,
            "TANG_%" => price * (1 + detail.GiaTri / 100m),
            "GIAM_%" => price * (1 - detail.GiaTri / 100m),
            "TANG_TIEN" => price + detail.GiaTri,
            "GIAM_TIEN" => price - detail.GiaTri,
            _ => throw new InvalidArgumentException($"Kiểu điều chỉnh giá không hợp lệ: {detail.KieuDieuChinh}.")
        };
        return Input.Round(Math.Max(0, adjusted));
    }

    private async Task<BookingResponse> LoadBookingResponseAsync(long bookingId, CancellationToken cancellationToken)
    {
        var booking = await dbContext.DatPhongs.Include(x => x.ChiTietDatPhongs).SingleAsync(x => x.Id == bookingId, cancellationToken);
        var detailIds = booking.ChiTietDatPhongs.Select(x => x.Id).ToArray();
        var prices = await dbContext.GiaDemDatPhongs.Where(x => detailIds.Contains(x.ChiTietDatPhongId)).OrderBy(x => x.NgayLuuTru).ToListAsync(cancellationToken);
        var responsePrices = prices.Select(x => new NightPriceResponse(x.NgayLuuTru, x.GiaCoBan, x.PhuThuPhong, x.ChinhSachGiaId, x.TienDieuChinh, x.GiaSauDieuChinh)).ToArray();
        var hold = await dbContext.KhoaLichPhongs.Where(x => detailIds.Contains(x.ChiTietDatPhongId)).Select(x => x.HetHanGiuCho).MaxAsync(cancellationToken);
        return ToResponse(booking, responsePrices, hold, await RequiredDepositAsync(booking, cancellationToken));
    }

    private static BookingResponse ToResponse(DatPhong booking, IReadOnlyList<NightPriceResponse> prices, DateTime? hold, decimal requiredDeposit) => new(
        $"bookings/{booking.Id}", booking.Id, booking.MaDatPhong, booking.TrangThai,
        DateTime.SpecifyKind(booking.DuKienNhan, DateTimeKind.Utc), DateTime.SpecifyKind(booking.DuKienTra, DateTimeKind.Utc),
        booking.TongTienDuKien, hold, prices, decimal.Ceiling(requiredDeposit));

    private static void ValidateDates(DateOnly checkIn, DateOnly checkOut)
    {
        if (checkOut <= checkIn) throw new InvalidArgumentException("Ngày trả phòng phải sau ngày nhận phòng.");
        if (checkIn < HotelTime.Today) throw new InvalidArgumentException("Ngày nhận phòng không được ở quá khứ.");
        if (checkOut.DayNumber - checkIn.DayNumber > 365) throw new InvalidArgumentException("Một booking tối đa 365 đêm.");
    }

    private static bool IsDuplicateKey(DbUpdateException exception) => exception.InnerException is MySqlException { Number: 1062 };
}