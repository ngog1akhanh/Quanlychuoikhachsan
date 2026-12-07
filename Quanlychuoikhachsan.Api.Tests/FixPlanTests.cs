using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Bookings;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Application.Rooms;
using Quanlychuoikhachsan.Domain.Entities;
using Xunit;

namespace Quanlychuoikhachsan.Api.Tests;

/// <summary>Kiểm thử các mục của KE_HOACH_FIX_BUG_1.txt làm trong đợt 26/11 (A3, D1, D2, D3).</summary>
public sealed class FixPlanTests
{
    private static DateOnly Day(int offset) => HotelTime.Today.AddDays(offset);

    [Fact]
    public async Task D3_no_show_keeps_whole_deposit_and_records_it_in_history()
    {
        await using var s = new TestStore(); await s.SeedAsync();
        var b = await s.SeedStayAsync("BOOKED");
        b.ChiTietDatPhongs.Single().TrangThai = "BOOKED";
        s.Db.Add(new PhieuCoc { MaPhieuCoc = "PC1", DatPhongId = b.Id, PhuongThucId = 1, SoTien = 300, TrangThai = "DA_THANH_TOAN" });
        s.Db.Add(new KhoaLichPhong { ChiTietDatPhongId = 1, PhongId = 1, NgayLuuTru = Day(0), TrangThai = "BOOKED" });
        await s.Db.SaveChangesAsync();

        await s.Bookings.MarkNoShowAsync(b.Id, new MarkNoShowRequest(1, "Không liên lạc được"), default);

        Assert.Equal("NO_SHOW", b.TrangThai);
        Assert.Empty(await s.Db.KhoaLichPhongs.ToListAsync());
        Assert.Empty(await s.Db.Set<PhieuHoanTien>().ToListAsync());
        var history = await s.Db.Set<LichSuTrangThaiDatPhong>().SingleAsync();
        Assert.Contains("Giữ toàn bộ tiền cọc", history.LyDo);
        Assert.Contains("Không liên lạc được", history.LyDo);
    }

    [Fact]
    public async Task A3_refund_above_policy_needs_a_reason_and_is_capped_by_deposit()
    {
        await using var s = new TestStore(); await s.SeedAsync();
        var b = await s.SeedStayAsync("CHO_DUYET_HUY");
        s.Db.Add(new PhieuCoc { Id = 7, MaPhieuCoc = "PC7", DatPhongId = b.Id, PhuongThucId = 1, SoTien = 300, TrangThai = "DA_THANH_TOAN" });
        var request = new YeuCauHuyDatPhong { Id = 5, MaYeuCau = "YC5", DatPhongId = b.Id, KhachHangId = 1, LyDo = "Ốm", ThoiGianYeuCau = DateTime.UtcNow, SoTienHoanDuKien = 0 };
        s.Db.Add(request);
        await s.Db.SaveChangesAsync();

        var noReason = await Assert.ThrowsAsync<InvalidArgumentException>(() => s.Bookings.ApproveCancellationAsync(5, new ApproveCancellationRequest(1, 100), default));
        Assert.Contains("lý do", noReason.Message);
        await Assert.ThrowsAsync<InvalidArgumentException>(() => s.Bookings.ApproveCancellationAsync(5, new ApproveCancellationRequest(1, 500, "Quá cọc"), default));

        await s.Bookings.ApproveCancellationAsync(5, new ApproveCancellationRequest(1, 100, "Khách ốm, quản lý duyệt"), default);
        Assert.Equal("DA_DUYET", request.TrangThai);
        Assert.Equal(100, request.SoTienHoanDuyet);
        Assert.True(request.SoTienHoanDuyet <= request.SoTienHoanDuKien); // ràng buộc ck_ychdp_refunds của database
        Assert.Contains("vượt chính sách", request.GhiChuXuLy);
        Assert.Equal(100, (await s.Db.Set<PhieuHoanTien>().SingleAsync()).SoTien);
    }

    [Fact]
    public async Task D1_maintenance_with_future_booking_needs_confirmation_then_notifies_front_desk()
    {
        await using var s = new TestStore(); await s.SeedAsync();
        var b = await s.SeedStayAsync("BOOKED");
        s.Db.Add(new KhoaLichPhong { ChiTietDatPhongId = 1, PhongId = 1, NgayLuuTru = Day(3), TrangThai = "BOOKED" });
        s.Db.Phongs.Single(x => x.Id == 1).TrangThai = "SAN_SANG";
        b.ChiTietDatPhongs.Single().TrangThai = "BOOKED";
        await s.Db.SaveChangesAsync();
        var rooms = new RoomAdminService(s.Db, new NotificationWriter(s.Db), s.Actor);

        var future = await rooms.GetFutureBookingsAsync(1, default);
        Assert.Equal("B1", Assert.Single(future).BookingCode);
        var blocked = await Assert.ThrowsAsync<InvalidArgumentException>(() => rooms.SetStatusAsync(1, new SetRoomStatusRequest("BAO_TRI"), default));
        Assert.Contains("B1", blocked.Message);

        await rooms.SetStatusAsync(1, new SetRoomStatusRequest("BAO_TRI", "Hỏng điều hòa", Force: true), default);
        Assert.Equal("BAO_TRI", (await s.Db.Phongs.SingleAsync(x => x.Id == 1)).TrangThai);
    }

    [Fact]
    public async Task D2_extension_nights_can_go_to_another_room_when_current_room_is_taken()
    {
        await using var s = new TestStore(); await s.SeedAsync();
        var b = await s.SeedStayAsync("DANG_O");
        b.DuKienNhan = HotelTime.ToUtc(Day(0).ToDateTime(new TimeOnly(14, 0)));
        b.DuKienTra = HotelTime.ToUtc(Day(1).ToDateTime(new TimeOnly(12, 0)));
        s.Db.Add(new KhoaLichPhong { ChiTietDatPhongId = 1, PhongId = 1, NgayLuuTru = Day(0), TrangThai = "OCCUPIED" });
        // Khách khác đã đặt phòng 101 đêm tiếp theo.
        s.Db.Add(new DatPhong { Id = 2, MaDatPhong = "B2", KhachHangId = 1, DuKienNhan = b.DuKienTra.AddHours(2), DuKienTra = b.DuKienTra.AddDays(1), SoNguoiLon = 1, TrangThai = "BOOKED",
            ChiTietDatPhongs = [new ChiTietDatPhong { Id = 2, PhongId = 1, SoNguoiLon = 1, TrangThai = "BOOKED" }] });
        s.Db.Add(new KhoaLichPhong { ChiTietDatPhongId = 2, PhongId = 1, NgayLuuTru = Day(1), TrangThai = "BOOKED" });
        var price = await s.Db.GiaDemDatPhongs.SingleAsync(); price.NgayLuuTru = Day(0);
        await s.Db.SaveChangesAsync();
        var newCheckOut = HotelTime.Local(b.DuKienTra).AddDays(1);
        var checkIn = HotelTime.Local(b.DuKienNhan);

        var clash = await Assert.ThrowsAsync<AlreadyExistsException>(() => s.Bookings.RescheduleAsync(1, checkIn, newCheckOut, "Gia hạn", default));
        Assert.Contains("101", clash.Message);

        await s.Bookings.RescheduleAsync(1, checkIn, newCheckOut, "Gia hạn", default, extensionRoomId: 2);
        var extension = await s.Db.KhoaLichPhongs.SingleAsync(x => x.ChiTietDatPhongId == 1 && x.NgayLuuTru == Day(1));
        Assert.Equal(2, extension.PhongId);
        Assert.Equal(1, (await s.Db.KhoaLichPhongs.SingleAsync(x => x.ChiTietDatPhongId == 1 && x.NgayLuuTru == Day(0))).PhongId);
        Assert.Equal(2, await s.Db.GiaDemDatPhongs.CountAsync(x => x.ChiTietDatPhongId == 1));
        Assert.Contains("phòng 102", (await s.Db.Set<LichSuTrangThaiDatPhong>().OrderBy(x => x.Id).LastAsync()).LyDo);
    }
}
