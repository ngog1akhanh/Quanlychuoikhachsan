using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Authentication;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Api.Controllers;

public sealed record ReviewRequest(long BookingId, [param: Range(1, 5)] byte Rating, [param: Range(1, 5)] byte? RoomRating,
    [param: Range(1, 5)] byte? ServiceRating, [param: StringLength(3000)] string? Content);
public sealed record ReviewReplyRequest([param: Required, StringLength(3000)] string Reply);

[ApiController, Authorize, Route("v1/reviews")]
public sealed class ReviewsController(HotelDbContext db, CurrentActor actor) : ControllerBase
{
    /// <summary>
    /// Đánh giá công khai cho web khách (E3): kèm tên khách đã che bớt (vd. "Nguyễn T."), loại phòng đã ở,
    /// điểm trung bình và tổng số đánh giá đang hiển thị.
    /// </summary>
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> List([FromQuery] ListQuery q, CancellationToken ct)
    {
        var visible = db.Set<DanhGia>().AsNoTracking().Where(x => x.TrangThai == "HIEN_THI");
        var rows = await visible.OrderByDescending(x => x.NgayDanhGia).ThenByDescending(x => x.Id).Skip(q.Offset).Take(q.Size)
            .Join(db.KhachHangs, x => x.KhachHangId, k => k.Id, (x, k) => new
            {
                x.Id, x.DatPhongId, Rating = x.DiemTong, RoomRating = x.DiemPhong, ServiceRating = x.DiemDichVu, Content = x.NoiDung,
                CreatedAt = x.NgayDanhGia, Reply = x.PhanHoiKhachSan, RepliedAt = x.NgayPhanHoi, k.HoTen
            }).ToListAsync(ct);
        var bookingIds = rows.Select(x => x.DatPhongId).ToArray();
        var types = (await db.ChiTietDatPhongs.AsNoTracking().Where(d => bookingIds.Contains(d.DatPhongId))
                .Select(d => new { d.DatPhongId, d.Phong.LoaiPhong.TenLoaiPhong }).ToListAsync(ct))
            .GroupBy(x => x.DatPhongId).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.TenLoaiPhong).Distinct()));
        var total = await visible.CountAsync(ct);
        var average = total == 0 ? 0 : await visible.AverageAsync(x => (double)x.DiemTong, ct);
        return Ok(new
        {
            Items = rows.Select(x => new
            {
                x.Id, x.Rating, x.RoomRating, x.ServiceRating, x.Content, x.CreatedAt, x.Reply, x.RepliedAt,
                CustomerName = MaskName(x.HoTen), RoomTypes = types.GetValueOrDefault(x.DatPhongId)
            }),
            Total = total, Page = Math.Clamp(q.Page, 1, 100000), PageSize = q.Size, Average = Math.Round(average, 1)
        });
    }

    /// <summary>"Nguyễn Văn An" → "Nguyễn A." (không lộ họ tên đầy đủ của khách trên web công khai).</summary>
    private static string MaskName(string? name)
    {
        var parts = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch { 0 => "Khách", 1 => parts[0], _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}." };
    }
    [HttpGet("manage"), RequirePermission("REVIEW_MANAGE")]
    public async Task<IActionResult> Manage([FromQuery] ListQuery q, CancellationToken ct) => Ok(await db.Set<DanhGia>().AsNoTracking().Where(x => q.Status == null || x.TrangThai == q.Status).OrderByDescending(x => x.Id).PageAsync(q, ct));
    [HttpGet("mine")]
    public async Task<IActionResult> Mine([FromQuery] ListQuery q, CancellationToken ct) => Ok(await db.Set<DanhGia>().AsNoTracking().Where(x => db.KhachHangs.Any(c => c.Id == x.KhachHangId && c.TaiKhoanId == actor.AccountId)).OrderByDescending(x => x.Id).PageAsync(q, ct));
    [HttpPost]
    public async Task<IActionResult> Create(ReviewRequest r, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var booking = await db.DatPhongs.SingleOrDefaultAsync(x => x.Id == r.BookingId && x.KhachHang.TaiKhoanId == actor.AccountId, ct) ?? throw new ResourceNotFoundException("Không tìm thấy booking.");
        if (booking.TrangThai != "DA_TRA") throw new InvalidArgumentException("Chỉ đánh giá được sau khi đã trả phòng.");
        if (await db.Set<DanhGia>().AnyAsync(x => x.DatPhongId == booking.Id, ct)) throw new AlreadyExistsException("Booking này đã có đánh giá.");
        var row = new DanhGia { MaDanhGia = $"DG{Guid.NewGuid():N}", DatPhongId = booking.Id, KhachHangId = booking.KhachHangId, DiemTong = r.Rating, DiemPhong = r.RoomRating, DiemDichVu = r.ServiceRating, NoiDung = r.Content, NgayDanhGia = DateTime.UtcNow, TrangThai = "HIEN_THI" };
        db.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Created($"/v1/reviews/{row.Id}", row);
    }
    [HttpPut("{id:long}/reply"), RequirePermission("REVIEW_MANAGE")]
    public async Task<IActionResult> Reply(long id, ReviewReplyRequest r, CancellationToken ct)
    {
        var x = await db.Set<DanhGia>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy đánh giá.");
        x.PhanHoiKhachSan = r.Reply; x.NhanVienPhanHoiId = await actor.EmployeeIdAsync(ct); x.NgayPhanHoi = DateTime.UtcNow; await db.SaveChangesAsync(ct); return Ok(x);
    }
    [HttpPatch("{id:long}/status"), RequirePermission("REVIEW_MANAGE")]
    public async Task<IActionResult> Visibility(long id, StatusRequest r, CancellationToken ct)
    {
        Input.OneOf(r.Status, "HIEN_THI", "AN"); var x = await db.Set<DanhGia>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy đánh giá.");
        x.TrangThai = r.Status; await db.SaveChangesAsync(ct); return Ok(x);
    }
}
