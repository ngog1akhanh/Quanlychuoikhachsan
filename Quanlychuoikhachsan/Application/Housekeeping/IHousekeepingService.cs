using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Housekeeping;

public interface IHousekeepingService
{
    Task<HousekeepingTaskResponse> CreateCheckoutTaskAsync(CheckoutRequest request, CancellationToken ct);
    Task<IReadOnlyList<HousekeepingTaskResponse>> ListTasksAsync(CancellationToken ct);
    Task<RoomConditionResponse> RecordConditionAsync(CreateRoomConditionRequest request, CancellationToken ct);
}
public sealed class HousekeepingService(HotelDbContext db, CurrentActor actor) : IHousekeepingService
{
    public async Task<HousekeepingTaskResponse> CreateCheckoutTaskAsync(CheckoutRequest request, CancellationToken ct)
    {
        var employee = await actor.EmployeeIdAsync(ct);
        if (!await db.ChiTietDatPhongs.AnyAsync(x => x.DatPhongId == request.BookingId && x.PhongId == request.RoomId && x.TrangThai == "DA_TRA", ct)) throw new InvalidArgumentException("Phòng chưa được trả trong booking này.");
        var existing = await db.CongViecBuongPhongs.FirstOrDefaultAsync(x => x.DatPhongId == request.BookingId && x.PhongId == request.RoomId && x.LoaiCongViec == "DON_CHECKOUT", ct);
        if (existing is not null) return ToResponse(existing);
        if (!await db.Phongs.AnyAsync(x => x.Id == request.RoomId, ct)) throw new ResourceNotFoundException("Không tìm thấy phòng.");
        var task = new CongViecBuongPhong { MaCongViec = $"HK{Guid.NewGuid():N}", PhongId = request.RoomId, DatPhongId = request.BookingId, LoaiCongViec = "DON_CHECKOUT", NhanVienPhanCongId = request.EmployeeId, MucDoUuTien = "CAO", TrangThai = "CHO_XU_LY" };
        db.CongViecBuongPhongs.Add(task); await db.SaveChangesAsync(ct); return ToResponse(task);
    }

    public async Task<IReadOnlyList<HousekeepingTaskResponse>> ListTasksAsync(CancellationToken ct) => await db.CongViecBuongPhongs.AsNoTracking().OrderBy(x => x.TrangThai).ThenBy(x => x.Id).Select(x => new HousekeepingTaskResponse(x.Id, $"housekeeping-tasks/{x.Id}", x.PhongId, x.DatPhongId, x.LoaiCongViec, x.TrangThai)).ToListAsync(ct);

    public async Task<RoomConditionResponse> RecordConditionAsync(CreateRoomConditionRequest request, CancellationToken ct)
    {
        Input.OneOf(request.Severity, "NHE", "TRUNG_BINH", "NGHIEM_TRONG"); Input.Text(request.Description, 1500, "description"); Input.Text(request.Type, 40, "type");
        Input.Money(request.EstimatedCost, "estimated_cost"); Input.Money(request.ActualCost, "actual_cost");
        if (request.BookingId.HasValue && !await db.ChiTietDatPhongs.AnyAsync(x => x.DatPhongId == request.BookingId && x.PhongId == request.RoomId, ct)) throw new InvalidArgumentException("Booking đã chọn không có phòng này.");
        if (request.AssetId.HasValue && !await db.TaiSanCaThes.AnyAsync(x => x.Id == request.AssetId && x.PhongId == request.RoomId, ct)) throw new InvalidArgumentException("Tài sản đã chọn không nằm trong phòng này.");
        if (request.CausedByGuest && !request.BookingId.HasValue) throw new InvalidArgumentException("Sự cố do khách gây ra cần chọn booking.");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (request.CausedByGuest && await db.HoaDonPhongs.AnyAsync(x => x.DatPhongId == request.BookingId && x.TrangThai != "NHAP" && x.TrangThai != "DA_HUY", ct)) throw new InvalidArgumentException("Hóa đơn của booking đã chốt nên không thêm được khoản bồi thường; hủy và lập lại hóa đơn trước (khi khách còn ở).");
        if (request.EstimatedCost < 0 || request.ActualCost < 0) throw new InvalidArgumentException("Chi phí không được âm.");
        var room = await db.Phongs.SingleOrDefaultAsync(x => x.Id == request.RoomId, ct) ?? throw new ResourceNotFoundException("Không tìm thấy phòng.");
        var condition = new TinhTrangPhong { PhongId = request.RoomId, DatPhongId = request.BookingId, TaiSanCaTheId = request.AssetId, LoaiTinhTrang = request.Type, MucDo = request.Severity, MoTa = request.Description, AnhMinhChung = request.Evidence, ChiPhiDuKien = request.EstimatedCost, ChiPhiThucTe = request.ActualCost, DoKhachGayRa = request.CausedByGuest, GhiNhanLuc = DateTime.UtcNow };
        condition.NhanVienGhiNhanId = await actor.EmployeeIdAsync(ct);
        if (request.Severity == "NGHIEM_TRONG")
        {
            // Phòng đang có khách thì giữ trạng thái DANG_O; chuyển bảo trì khi dọn xong sau trả phòng (xem housekeeping-tasks/status).
            if (room.TrangThai != "DANG_O") room.TrangThai = "BAO_TRI";
        }
        db.TinhTrangPhongs.Add(condition); await db.SaveChangesAsync(ct);
        await NotifyAsync(room.SoPhong, condition, ct);
        await tx.CommitAsync(ct);
        return new(condition.Id, condition.PhongId, condition.LoaiTinhTrang, condition.TrangThaiXuLy, condition.ChiPhiThucTe, condition.DoKhachGayRa);
    }

    /// <summary>Báo ngay cho người phân công / xử lý buồng phòng (quyền HOUSEKEEPING_ASSIGN) khi có sự cố mới.</summary>
    private async Task NotifyAsync(string roomNumber, TinhTrangPhong condition, CancellationToken ct)
    {
        var recipients = await db.TaiKhoanVaiTros
            .Where(x => x.TaiKhoan.TrangThai == "HOAT_DONG" && x.VaiTro.TrangThai == "HOAT_DONG" && x.VaiTro.VaiTroQuyens.Any(p => p.Quyen.MaQuyen == "HOUSEKEEPING_ASSIGN"))
            .Select(x => x.TaiKhoanId).Distinct().ToListAsync(ct);
        recipients.Remove(actor.AccountId);
        if (recipients.Count == 0) return;
        var severity = condition.MucDo switch { "NGHIEM_TRONG" => "Nghiêm trọng", "TRUNG_BINH" => "Trung bình", _ => "Nhẹ" };
        var content = $"Phòng {roomNumber} · mức {severity}: {condition.MoTa}" + (condition.DoKhachGayRa ? $" (do khách gây ra, dự kiến {Money.Vnd(condition.ChiPhiDuKien)})" : "");
        await new NotificationWriter(db).SendAsync("MAINTENANCE", $"Sự cố mới phòng {roomNumber}", content, recipients, actor.AccountId, null, ct,
            condition.MucDo == "NGHIEM_TRONG" ? "QUAN_TRONG" : "THONG_THUONG");
    }

    private static HousekeepingTaskResponse ToResponse(CongViecBuongPhong x) => new(x.Id, $"housekeeping-tasks/{x.Id}", x.PhongId, x.DatPhongId, x.LoaiCongViec, x.TrangThai);
}
