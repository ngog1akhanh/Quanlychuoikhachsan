using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Bookings;

public sealed record BookingGuest(long DetailId, string FullName, DateOnly? BirthDate, string? Gender,
    string? DocumentType, string? DocumentNumber, string? Nationality, bool Representative);

public sealed partial class BookingService
{
    // Quy tắc khai báo lưu trú dùng chung cho thao tác thêm và thay danh sách.
    private static KhachLuuTru GuestEntity(BookingGuest guest)
    {
        if (guest.BirthDate > HotelTime.Today) throw new InvalidArgumentException("Ngày sinh không được ở tương lai.");
        Input.Optional(guest.Gender, 20, "gender");
        Input.Optional(guest.DocumentType, 30, "document_type");
        Input.Optional(guest.Nationality, 80, "nationality");
        return new KhachLuuTru
        {
            ChiTietDatPhongId = guest.DetailId, HoTen = Input.Text(guest.FullName, 120, "full_name"),
            NgaySinh = guest.BirthDate, GioiTinh = guest.Gender, LoaiGiayTo = guest.DocumentType,
            SoGiayTo = Input.Text(guest.DocumentNumber, 50, "document_number"),
            QuocTich = guest.Nationality, LaKhachDaiDien = guest.Representative
        };
    }

    public async Task<KhachLuuTru> AddGuestAsync(long bookingId, BookingGuest guest, CancellationToken ct)
    {
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(bookingId, ct);
        var detail = await dbContext.ChiTietDatPhongs.SingleOrDefaultAsync(x => x.Id == guest.DetailId && x.DatPhongId == bookingId && (x.TrangThai == "BOOKED" || x.TrangThai == "DANG_O"), ct)
            ?? throw new ResourceNotFoundException("Không tìm thấy phòng đang đặt của booking.");
        if (await dbContext.Set<KhachLuuTru>().CountAsync(x => x.ChiTietDatPhongId == detail.Id, ct) >= detail.SoNguoiLon + detail.SoTreEm)
            throw new InvalidArgumentException("Số khách vượt quá số khách đã đặt cho phòng này.");
        if (guest.Representative && await dbContext.Set<KhachLuuTru>().AnyAsync(x => x.ChiTietDatPhongId == detail.Id && x.LaKhachDaiDien, ct))
            throw new InvalidArgumentException("Phòng này đã có khách đại diện.");
        var entity = GuestEntity(guest);
        dbContext.Add(entity);
        await dbContext.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return entity;
    }

    public async Task ReplaceGuestsAsync(long bookingId, IReadOnlyList<BookingGuest> guests, CancellationToken ct)
    {
        await using var tx = await BookingTransaction.BeginAsync(dbContext, ct);
        await LockBookingAsync(bookingId, ct);
        var details = await dbContext.ChiTietDatPhongs.Where(x => x.DatPhongId == bookingId && (x.TrangThai == "BOOKED" || x.TrangThai == "DANG_O")).ToListAsync(ct);
        if (details.Count == 0) throw new ResourceNotFoundException("Không tìm thấy phòng đang đặt của booking.");
        foreach (var group in guests.GroupBy(x => x.DetailId))
        {
            var detail = details.SingleOrDefault(x => x.Id == group.Key) ?? throw new InvalidArgumentException("Phòng của khách không thuộc booking này.");
            if (group.Count() > detail.SoNguoiLon + detail.SoTreEm || group.Count(x => x.Representative) > 1)
                throw new InvalidArgumentException("Số khách không hợp lệ hoặc có nhiều hơn một khách đại diện.");
        }
        var entities = guests.Select(GuestEntity).ToList();
        var ids = details.Select(x => x.Id).ToArray();
        dbContext.RemoveRange(await dbContext.Set<KhachLuuTru>().Where(x => ids.Contains(x.ChiTietDatPhongId)).ToListAsync(ct));
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
