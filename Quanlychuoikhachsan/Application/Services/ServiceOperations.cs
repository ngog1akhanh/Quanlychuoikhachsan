using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Application.Promotions;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Services;

public sealed record ServiceRequest([param: Required, StringLength(30)] string Code, [param: Required, StringLength(120)] string Name,
    [param: StringLength(80)] string? Group, [param: Required, StringLength(30)] string Unit, decimal Price,
    [param: StringLength(1000)] string? Description, string Status = "HOAT_DONG");
public sealed record UseServiceRequest(long BookingId, long? RoomId, long ServiceId, decimal Quantity, [param: StringLength(500)] string? Note);
public sealed record ServicePaymentRequest(long PaymentMethodId, decimal Amount, [param: Required, StringLength(150)] string Reference, long? ShiftId = null);

// notifications là tùy chọn để test cũ (new ServiceOperations(db, actor)) vẫn chạy; DI luôn truyền vào.
public sealed class ServiceOperations(HotelDbContext db, CurrentActor actor, NotificationWriter? notifications = null)
{
    public async Task<SuDungDichVu> RequestAsync(UseServiceRequest r, CancellationToken ct)
    {
        var booking = await actor.BookingAsync(r.BookingId, "SERVICE_WRITE", ct);
        if (booking.TrangThai != "DANG_O") throw new InvalidArgumentException("Chỉ ghi nhận dịch vụ cho booking đang ở.");
        if (r.RoomId.HasValue && !await db.ChiTietDatPhongs.AnyAsync(x => x.DatPhongId == booking.Id && x.PhongId == r.RoomId && x.TrangThai == "DANG_O", ct))
            throw new InvalidArgumentException("Phòng phải thuộc booking đang ở.");
        Input.Quantity(r.Quantity);
        if (decimal.Round(r.Quantity, 2) != r.Quantity || r.Quantity > 9999999999.99m) throw new InvalidArgumentException("Số lượng dịch vụ tối đa 2 chữ số thập phân.");
        var service = await db.Set<DichVu>().SingleOrDefaultAsync(x => x.Id == r.ServiceId && x.TrangThai == "HOAT_DONG", ct) ?? throw new ResourceNotFoundException("Không tìm thấy dịch vụ (hoặc dịch vụ đã ngừng).");
        var total = Input.Round(r.Quantity * service.DonGia); Input.Money(total, "total");
        var row = new SuDungDichVu
        {
            MaSuDung = $"DV{Guid.NewGuid():N}",
            DatPhongId = booking.Id,
            PhongId = r.RoomId,
            DichVuId = service.Id,
            TaiKhoanYeuCauId = actor.AccountId,
            ThoiGianYeuCau = DateTime.UtcNow,
            SoLuong = r.Quantity,
            DonGia = service.DonGia,
            ThanhTien = total,
            GhiChu = r.Note,
            TrangThai = "CHO_XU_LY"
        };
        // Quà tặng khuyến mãi của booking (ăn sáng, spa, giặt ủi...): phần còn trong hạn mức tính 0đ, phần vượt tính giá thường.
        await PromotionGifts.ApplyAsync(db, row, ct);
        db.Add(row); await db.SaveChangesAsync(ct);
        await NotifyNewRequestAsync(booking, service, r, ct);
        return row;
    }

    /// <summary>Báo cho nhân viên có quyền SERVICE_WRITE (trừ người vừa tạo) khi có yêu cầu dịch vụ mới.</summary>
    private async Task NotifyNewRequestAsync(DatPhong booking, DichVu service, UseServiceRequest r, CancellationToken ct)
    {
        if (notifications is null) return;
        var recipients = await db.TaiKhoanVaiTros.Where(x => x.TaiKhoan.TrangThai == "HOAT_DONG" && x.VaiTro.TrangThai == "HOAT_DONG"
                && x.VaiTro.VaiTroQuyens.Any(p => p.Quyen.MaQuyen == "SERVICE_WRITE"))
            .Select(x => x.TaiKhoanId).Distinct().ToListAsync(ct);
        recipients.Remove(actor.AccountId);
        if (recipients.Count == 0) return;
        var room = r.RoomId.HasValue ? await db.Phongs.Where(p => p.Id == r.RoomId).Select(p => p.SoPhong).SingleOrDefaultAsync(ct) : null;
        var content = $"{(room is null ? $"Booking {booking.MaDatPhong}" : $"Phòng {room}")} · số lượng {r.Quantity:0.##}"
            + (string.IsNullOrWhiteSpace(r.Note) ? "" : $" · ghi chú: {r.Note.Trim()}");
        await notifications.SendAsync("SERVICE_REQUEST", $"Yêu cầu dịch vụ mới: {service.TenDichVu}", content, recipients, actor.AccountId, booking, ct);
    }

    /// <summary>
    /// Báo cho nhân viên làm việc với dịch vụ (quyền SERVICE_READ/SERVICE_WRITE, trừ người thao tác) khi danh mục thay đổi:
    /// thêm dịch vụ mới đang bán, mở bán lại / ngừng bán, đổi đơn giá. Sửa mô tả, tên... không gửi để tránh làm phiền.
    /// </summary>
    public async Task NotifyCatalogAsync(DichVu x, bool created, string? oldStatus, decimal? oldPrice, CancellationToken ct)
    {
        if (notifications is null) return;
        string? title = null;
        if (created) title = x.TrangThai == "HOAT_DONG" ? $"Dịch vụ mới: {x.TenDichVu}" : null;
        else if (oldStatus != x.TrangThai) title = x.TrangThai == "HOAT_DONG" ? $"Mở bán lại dịch vụ: {x.TenDichVu}" : $"Ngừng bán dịch vụ: {x.TenDichVu}";
        else if (oldPrice != x.DonGia) title = $"Đổi giá dịch vụ: {x.TenDichVu}";
        if (title is null) return;
        var recipients = await db.TaiKhoanVaiTros.Where(a => a.TaiKhoan.TrangThai == "HOAT_DONG" && a.VaiTro.TrangThai == "HOAT_DONG"
                && a.VaiTro.VaiTroQuyens.Any(p => p.Quyen.MaQuyen == "SERVICE_READ" || p.Quyen.MaQuyen == "SERVICE_WRITE"))
            .Select(a => a.TaiKhoanId).Distinct().ToListAsync(ct);
        recipients.Remove(actor.AccountId);
        if (recipients.Count == 0) return;
        var vi = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
        var content = $"{(string.IsNullOrWhiteSpace(x.NhomDichVu) ? "Dịch vụ" : x.NhomDichVu)} · {x.DonGia.ToString("#,0", vi)} đ/{x.DonViTinh}"
            + (!created && oldPrice is { } p && p != x.DonGia ? $" (giá cũ {p.ToString("#,0", vi)} đ)" : "")
            + (string.IsNullOrWhiteSpace(x.MoTa) ? "" : $" · {x.MoTa.Trim()}");
        await notifications.SendAsync("SERVICE_CATALOG", title, content, recipients, actor.AccountId, null, ct);
    }

    public async Task<object> TransitionAsync(long id, string status, CancellationToken ct)
    {
        Input.OneOf(status, "DANG_XU_LY", "HOAN_THANH", "DA_HUY");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (db.Database.IsRelational()) await db.Set<SuDungDichVu>().FromSqlInterpolated($"SELECT * FROM su_dung_dich_vu WHERE id = {id} FOR UPDATE").ToListAsync(ct);
        var row = await db.Set<SuDungDichVu>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy yêu cầu dịch vụ.");
        if (!((row.TrangThai == "CHO_XU_LY" && status is "DANG_XU_LY" or "DA_HUY") || (row.TrangThai == "DANG_XU_LY" && status == "HOAN_THANH")))
            throw new InvalidArgumentException("Không chuyển được sang trạng thái này.");
        row.TrangThai = status;
        HoaDonDichVu? invoice = null;
        if (status == "HOAN_THANH")
        {
            row.ThoiGianPhucVu = DateTime.UtcNow;
            invoice = new HoaDonDichVu
            {
                MaHoaDon = $"HDV{Guid.NewGuid():N}",
                DatPhongId = row.DatPhongId,
                NhanVienLapId = await actor.EmployeeIdAsync(ct),
                NgayLap = DateTime.UtcNow,
                TongTien = row.ThanhTien,
                TrangThai = row.ThanhTien == 0 ? "DA_THANH_TOAN" : "DA_PHAT_HANH"
            };
            db.Add(invoice); await db.SaveChangesAsync(ct);
            // 07/12/2026: mã hóa đơn dịch vụ gọn theo id (HDV-0042); mã GUID ở trên chỉ là mã tạm trước khi có id.
            invoice.MaHoaDon = "HDV-" + invoice.Id.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
            db.Add(new ChiTietHoaDonDichVu { HoaDonDichVuId = invoice.Id, SuDungDichVuId = row.Id, ThanhTien = row.ThanhTien });
        }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return new { Request = row, Invoice = invoice };
    }

    public async Task<HoaDonDichVu> VoidAsync(long id, string reason, CancellationToken ct)
    {
        Input.Text(reason, 500, "reason");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (db.Database.IsRelational()) await db.Set<HoaDonDichVu>().FromSqlInterpolated($"SELECT * FROM hoa_don_dich_vu WHERE id = {id} FOR UPDATE").ToListAsync(ct);
        var invoice = await db.Set<HoaDonDichVu>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy hóa đơn dịch vụ.");
        if (invoice.TrangThai == "DA_HUY") throw new InvalidArgumentException("Hóa đơn đã bị hủy.");
        invoice.TrangThai = "DA_HUY";
        db.Add(new NhatKyHeThong { TaiKhoanId = actor.AccountId, HanhDong = "VOID", DoiTuong = "hoa_don_dich_vu", DoiTuongId = id.ToString(), DuLieuMoi = System.Text.Json.JsonSerializer.Serialize(new { reason }), CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return invoice;
    }

    public async Task<ThanhToanDichVu> PayAsync(long id, ServicePaymentRequest r, CancellationToken ct)
    {
        Input.Money(r.Amount, "amount"); Input.Text(r.Reference, 150, "reference");
        if (r.Amount <= 0) throw new InvalidArgumentException("Số tiền phải lớn hơn 0.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (db.Database.IsRelational()) await db.Set<HoaDonDichVu>().FromSqlInterpolated($"SELECT * FROM hoa_don_dich_vu WHERE id = {id} FOR UPDATE").ToListAsync(ct);
        var invoice = await db.Set<HoaDonDichVu>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy hóa đơn dịch vụ.");
        var existing = await db.Set<ThanhToanDichVu>().SingleOrDefaultAsync(x => x.HoaDonDichVuId == id && x.MaGiaoDich == r.Reference, ct);
        if (existing is not null)
        {
            if (existing.SoTien != r.Amount || existing.PhuongThucId != r.PaymentMethodId) throw new AlreadyExistsException("Mã giao dịch đã được dùng với dữ liệu khác.");
            return existing;
        }
        if (invoice.TrangThai is not ("DA_PHAT_HANH" or "TT_MOT_PHAN")) throw new InvalidArgumentException("Hóa đơn này không nhận thanh toán.");
        var method = await db.PhuongThucThanhToans.SingleOrDefaultAsync(x => x.Id == r.PaymentMethodId && x.TrangThai == "HOAT_DONG", ct) ?? throw new ResourceNotFoundException("Không tìm thấy phương thức thanh toán.");
        Input.OneOf(method.MaPhuongThuc, "TIEN_MAT", "CHUYEN_KHOAN", "THE", "CASH", "BANK_TRANSFER", "CARD");
        var employee = await actor.EmployeeIdAsync(ct);
        var shiftId = await CashierShift.ResolveAsync(db, r.ShiftId, employee, ct);
        var paid = await db.Set<ThanhToanDichVu>().Where(x => x.HoaDonDichVuId == id && x.TrangThai == "THANH_CONG").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
        if (paid + r.Amount > invoice.TongTien) throw new InvalidArgumentException("Số tiền vượt quá số còn phải trả.");
        var row = new ThanhToanDichVu
        {
            MaThanhToan = $"TDV{Guid.NewGuid():N}",
            HoaDonDichVuId = id,
            NhanVienThuId = employee,
            PhuongThucId = r.PaymentMethodId,
            CaLamViecId = shiftId,
            SoTien = r.Amount,
            ThoiGianThanhToan = DateTime.UtcNow,
            MaGiaoDich = r.Reference,
            TrangThai = "THANH_CONG"
        };
        db.Add(row); invoice.TrangThai = paid + r.Amount == invoice.TongTien ? "DA_THANH_TOAN" : "TT_MOT_PHAN";
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return row;
    }
}
