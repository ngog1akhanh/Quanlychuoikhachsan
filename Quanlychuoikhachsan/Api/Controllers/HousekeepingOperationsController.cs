using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Authentication;
using Quanlychuoikhachsan.Infrastructure.Persistence;
using Quanlychuoikhachsan.Application.Housekeeping;

namespace Quanlychuoikhachsan.Api.Controllers;
public sealed record HousekeepingCreateRequest(long RoomId, long? BookingId, string Type, long? AssigneeId, string Priority, DateTime? PlannedStart, [param: StringLength(1000)] string? Note);
public sealed record AssignTaskRequest(long EmployeeId);
public sealed record ResolveConditionRequest(string Status, decimal ActualCost, bool ReleaseMaintenance, bool MoveToMaintenance = false);
public sealed record EditConditionRequest(long? BookingId, [param: Required, StringLength(40)] string Type, string Severity,
    [param: Required, StringLength(1500)] string Description, decimal EstimatedCost, bool CausedByGuest, [param: StringLength(1000)] string? Evidence);

[ApiController, Authorize, Route("v1")]
public sealed class HousekeepingOperationsController(HotelDbContext db, CurrentActor actor) : ControllerBase
{
    [HttpPost("housekeeping-tasks"), RequirePermission("HOUSEKEEPING_WRITE")]
    public async Task<IActionResult> Create(HousekeepingCreateRequest r, CancellationToken ct)
    {
        Input.OneOf(r.Type, "DON_CHECKOUT", "DON_HANG_NGAY", "KIEM_TRA"); Input.OneOf(r.Priority, "THAP", "BINH_THUONG", "CAO", "KHAN_CAP");
        if (!await db.Phongs.AnyAsync(x => x.Id == r.RoomId, ct)) throw new ResourceNotFoundException("Không tìm thấy phòng.");
        if (r.BookingId.HasValue && !await db.ChiTietDatPhongs.AnyAsync(x => x.DatPhongId == r.BookingId && x.PhongId == r.RoomId, ct)) throw new InvalidArgumentException("Booking đã chọn không có phòng này.");
        if (r.AssigneeId.HasValue) await ValidateAssignee(r.AssigneeId.Value, ct);
        var x = new CongViecBuongPhong { MaCongViec = $"HK{Guid.NewGuid():N}", PhongId = r.RoomId, DatPhongId = r.BookingId, LoaiCongViec = r.Type, NhanVienDuocGiaoId = r.AssigneeId,
            NhanVienPhanCongId = await actor.EmployeeIdAsync(ct), MucDoUuTien = r.Priority, BatDauDuKien = r.PlannedStart, GhiChu = r.Note };
        db.Add(x); await db.SaveChangesAsync(ct); return Created($"/v1/housekeeping-tasks/{x.Id}", x);
    }
    [HttpGet("housekeeping-tasks/{id:long}"), RequirePermission("HOUSEKEEPING_READ")]
    public async Task<IActionResult> Get(long id, CancellationToken ct) => Ok(await db.CongViecBuongPhongs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy công việc."));
    [HttpPut("housekeeping-tasks/{id:long}/assignee"), RequirePermission("HOUSEKEEPING_ASSIGN")]
    public async Task<IActionResult> Assign(long id, AssignTaskRequest r, CancellationToken ct)
    {
        await ValidateAssignee(r.EmployeeId, ct); var x = await db.CongViecBuongPhongs.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy công việc.");
        if (x.TrangThai == "HOAN_THANH") throw new InvalidArgumentException("Công việc đã hoàn thành, không phân công lại được.");
        x.NhanVienDuocGiaoId = r.EmployeeId; x.NhanVienPhanCongId = await actor.EmployeeIdAsync(ct); await db.SaveChangesAsync(ct); return Ok(x);
    }
    private async Task ValidateAssignee(long id, CancellationToken ct)
    {
        if (!await db.NhanViens.AnyAsync(x => x.Id == id && x.TrangThai == "DANG_LAM" && x.TaiKhoan.TrangThai == "HOAT_DONG", ct)) throw new ResourceNotFoundException("Nhân viên không tồn tại hoặc đã nghỉ / bị khóa tài khoản.");
    }
    [HttpPatch("housekeeping-tasks/{id:long}/status"), RequirePermission("HOUSEKEEPING_WRITE")]
    public async Task<IActionResult> Status(long id, StatusRequest r, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (db.Database.IsRelational()) await db.CongViecBuongPhongs.FromSqlInterpolated($"SELECT * FROM cong_viec_buong_phong WHERE id = {id} FOR UPDATE").ToListAsync(ct);
        var x = await db.CongViecBuongPhongs.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy công việc.");
        var employee = await actor.EmployeeIdAsync(ct);
        if (x.NhanVienDuocGiaoId.HasValue && x.NhanVienDuocGiaoId != employee && !await actor.HasPermissionAsync("HOUSEKEEPING_ASSIGN", ct)) throw new PermissionDeniedException("Công việc này đã giao cho nhân viên khác.");
        if (!((x.TrangThai == "CHO_XU_LY" && r.Status == "DANG_THUC_HIEN") || (x.TrangThai == "DANG_THUC_HIEN" && r.Status == "HOAN_THANH")))
            throw new InvalidArgumentException("Chỉ chuyển được Chờ xử lý → Đang thực hiện → Hoàn thành.");
        var room = await db.Phongs.SingleAsync(p => p.Id == x.PhongId, ct);
        if (r.Status == "DANG_THUC_HIEN")
        {
            x.NhanVienDuocGiaoId ??= employee; x.BatDauThucTe = DateTime.UtcNow;
            if (x.LoaiCongViec == "DON_CHECKOUT" && room.TrangThai == "DANG_O") throw new InvalidArgumentException("Khách chưa trả phòng, chưa dọn trả phòng được.");
            if (x.LoaiCongViec != "KIEM_TRA" && room.TrangThai is "CAN_DON" or "SAN_SANG") room.TrangThai = "DANG_DON";
        }
        else
        {
            x.HoanThanhLuc = DateTime.UtcNow;
            var occupied = await db.ChiTietDatPhongs.AnyAsync(d => d.PhongId == room.Id && d.TrangThai == "DANG_O", ct);
            var otherCleaning = await db.CongViecBuongPhongs.AnyAsync(t => t.Id != id && t.PhongId == room.Id && t.LoaiCongViec != "KIEM_TRA" && t.TrangThai != "HOAN_THANH", ct);
            // Còn sự cố nghiêm trọng chưa xử lý (vd ghi nhận lúc khách đang ở) → phòng vào Bảo trì, không mở bán lại.
            var severeOpen = await db.TinhTrangPhongs.AnyAsync(c => c.PhongId == room.Id && c.MucDo == "NGHIEM_TRONG" && c.TrangThaiXuLy != "DA_XU_LY", ct);
            if (x.LoaiCongViec != "KIEM_TRA" && !occupied && !otherCleaning && room.TrangThai is "DANG_DON" or "CAN_DON") room.TrangThai = severeOpen ? "BAO_TRI" : "SAN_SANG";
        }
        x.TrangThai = r.Status; await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Ok(x);
    }
    [HttpGet("room-conditions"), RequirePermission("HOUSEKEEPING_READ")]
    public async Task<IActionResult> Conditions([FromQuery] ListQuery q, long? roomId, long? bookingId, CancellationToken ct) => Ok(await db.TinhTrangPhongs.AsNoTracking().Where(x => (!roomId.HasValue || x.PhongId == roomId) && (!bookingId.HasValue || x.DatPhongId == bookingId) && (q.Status == null || x.TrangThaiXuLy == q.Status)).OrderByDescending(x => x.Id).PageAsync(q, ct));
    /// <summary>Sửa thông tin sự cố (loại, mức độ, mô tả, chi phí dự kiến, booking, ảnh) khi chưa xử lý xong.</summary>
    [HttpPut("room-conditions/{id:long}"), RequirePermission("HOUSEKEEPING_WRITE")]
    public async Task<IActionResult> EditCondition(long id, EditConditionRequest r, CancellationToken ct)
    {
        Input.OneOf(r.Severity, "NHE", "TRUNG_BINH", "NGHIEM_TRONG"); Input.Money(r.EstimatedCost, "estimated_cost");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var x = await db.TinhTrangPhongs.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy sự cố.");
        if (x.TrangThaiXuLy == "DA_XU_LY") throw new InvalidArgumentException("Sự cố đã xử lý xong, không sửa được nữa.");
        if (r.BookingId.HasValue && !await db.ChiTietDatPhongs.AnyAsync(d => d.DatPhongId == r.BookingId && d.PhongId == x.PhongId, ct))
            throw new InvalidArgumentException("Booking đã chọn không có phòng này.");
        if (r.CausedByGuest && !r.BookingId.HasValue) throw new InvalidArgumentException("Sự cố do khách gây ra cần chọn booking.");
        // Đã chốt hóa đơn phòng thì không đổi phần bồi thường của khách nữa.
        var guestBefore = x.DoKhachGayRa ? x.DatPhongId : null; var guestAfter = r.CausedByGuest ? r.BookingId : null;
        var chargeChanged = guestBefore != guestAfter && CompensationRules.Amount(x) > 0;
        foreach (var bookingId in new[] { guestBefore, guestAfter }.Where(b => b.HasValue).Distinct())
            if (chargeChanged && await db.HoaDonPhongs.AnyAsync(i => i.DatPhongId == bookingId && i.TrangThai != "NHAP" && i.TrangThai != "DA_HUY", ct))
                throw new InvalidArgumentException("Hóa đơn của booking đã chốt nên không đổi được phần bồi thường; hủy hóa đơn rồi lập lại trước.");
        x.DatPhongId = r.BookingId; x.LoaiTinhTrang = r.Type; x.MoTa = r.Description; x.ChiPhiDuKien = r.EstimatedCost; x.DoKhachGayRa = r.CausedByGuest;
        x.AnhMinhChung = string.IsNullOrWhiteSpace(r.Evidence) ? null : r.Evidence.Trim();
        if (r.Severity == "NGHIEM_TRONG" && x.MucDo != "NGHIEM_TRONG")
        {
            var room = await db.Phongs.SingleAsync(p => p.Id == x.PhongId, ct);
            if (room.TrangThai is not ("DANG_O" or "BAO_TRI" or "NGUNG_SU_DUNG")) room.TrangThai = "BAO_TRI";
        }
        x.MucDo = r.Severity;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Ok(x);
    }
    [HttpPatch("room-conditions/{id:long}"), RequirePermission("HOUSEKEEPING_WRITE")]
    public async Task<IActionResult> Resolve(long id, ResolveConditionRequest r, CancellationToken ct)
    {
        Input.OneOf(r.Status, "DANG_XU_LY", "DA_XU_LY"); Input.Money(r.ActualCost, "actual_cost");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var x = await db.TinhTrangPhongs.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy sự cố.");
        if (x.TrangThaiXuLy == "DA_XU_LY") throw new InvalidArgumentException("Sự cố đã xử lý xong.");
        // Khoản bồi thường tính vào hóa đơn: xem CompensationRules – xử lý xong thì lấy chi phí thực tế (0 = miễn bồi thường),
        // chưa xong thì chi phí thực tế nếu có, không thì chi phí dự kiến.
        // Hóa đơn đã chốt: vẫn cập nhật được tiến độ xử lý, chỉ không được đổi số tiền đã tính cho khách.
        var chargedBefore = CompensationRules.Amount(x);
        var chargedAfter = CompensationRules.Amount(r.Status, r.ActualCost, x.ChiPhiDuKien);
        if (x.DoKhachGayRa && x.DatPhongId.HasValue && chargedAfter != chargedBefore
            && await db.HoaDonPhongs.AnyAsync(i => i.DatPhongId == x.DatPhongId && i.TrangThai != "NHAP" && i.TrangThai != "DA_HUY", ct))
            throw new InvalidArgumentException($"Hóa đơn của khách đã chốt với khoản bồi thường {Money.Vnd(chargedBefore)} nên không đổi được số tiền. Giữ nguyên chi phí để cập nhật tiến độ, hoặc hủy và lập lại hóa đơn khi khách còn ở.");
        // Kiểm tra hết điều kiện TRƯỚC khi sửa dữ liệu, để lỗi không để lại thay đổi dở dang.
        var room = await db.Phongs.SingleAsync(p => p.Id == x.PhongId, ct);
        if (r.MoveToMaintenance)
        {
            // Đang sửa chữa: khóa phòng để không xếp khách. Phòng đang có khách thì giữ nguyên, chuyển sau khi trả phòng.
            if (r.Status != "DANG_XU_LY") throw new InvalidArgumentException("Chỉ chuyển phòng sang Bảo trì khi sự cố đang xử lý.");
            if (room.TrangThai == "DANG_O") throw new InvalidArgumentException("Phòng đang có khách, chưa chuyển sang Bảo trì được.");
        }
        if (r.ReleaseMaintenance)
        {
            if (r.Status != "DA_XU_LY") throw new InvalidArgumentException("Chỉ mở lại phòng khi sự cố đã xử lý xong.");
            if (await db.TinhTrangPhongs.AnyAsync(c => c.PhongId == x.PhongId && c.Id != id && c.MucDo == "NGHIEM_TRONG" && c.TrangThaiXuLy != "DA_XU_LY", ct))
                throw new InvalidArgumentException("Phòng còn sự cố nghiêm trọng khác chưa xử lý, chưa mở lại được.");
        }
        x.TrangThaiXuLy = r.Status; x.ChiPhiThucTe = r.ActualCost; if (r.Status == "DA_XU_LY") x.XuLyXongLuc = DateTime.UtcNow;
        if (r.MoveToMaintenance && room.TrangThai is not ("BAO_TRI" or "NGUNG_SU_DUNG")) room.TrangThai = "BAO_TRI";
        if (r.ReleaseMaintenance && room.TrangThai == "BAO_TRI") room.TrangThai = "CAN_DON";
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Ok(x);
    }
}
