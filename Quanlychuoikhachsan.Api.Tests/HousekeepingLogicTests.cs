using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Api.Controllers;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Xunit;

namespace Quanlychuoikhachsan.Api.Tests;

public sealed class HousekeepingLogicTests
{
    [Fact]
    public async Task Cleaning_a_room_with_an_open_severe_incident_sends_it_to_maintenance_not_ready()
    {
        await using var s = new TestStore(); await s.SeedAsync(); await s.SeedStayAsync();
        // Khách đã trả phòng 101; trong lúc ở có ghi nhận sự cố nghiêm trọng (phòng khi đó giữ Đang ở).
        (await s.Db.ChiTietDatPhongs.SingleAsync(x => x.Id == 1)).TrangThai = "DA_TRA";
        (await s.Db.Phongs.SingleAsync(x => x.Id == 1)).TrangThai = "CAN_DON";
        s.Db.Add(new TinhTrangPhong { PhongId = 1, LoaiTinhTrang = "HONG_THIET_BI", MucDo = "NGHIEM_TRONG", MoTa = "Hỏng điều hòa", GhiNhanLuc = DateTime.UtcNow });
        var task = new CongViecBuongPhong { MaCongViec = "HK1", PhongId = 1, DatPhongId = 1, LoaiCongViec = "DON_CHECKOUT", MucDoUuTien = "CAO", TrangThai = "CHO_XU_LY" };
        s.Db.Add(task); await s.Db.SaveChangesAsync();
        var housekeeping = new HousekeepingOperationsController(s.Db, s.Actor);

        await housekeeping.Status(task.Id, new("DANG_THUC_HIEN"), default);
        Assert.Equal("DANG_DON", (await s.Db.Phongs.SingleAsync(x => x.Id == 1)).TrangThai);
        await housekeeping.Status(task.Id, new("HOAN_THANH"), default);
        Assert.Equal("BAO_TRI", (await s.Db.Phongs.SingleAsync(x => x.Id == 1)).TrangThai);
    }

    [Fact]
    public async Task Guest_damage_is_invoiced_at_estimate_and_can_still_be_resolved_after_invoicing()
    {
        await using var s = new TestStore(); await s.SeedAsync(); await s.SeedStayAsync("BOOKED");
        await s.Bookings.CheckInAsync(1, new(1), default);
        var damage = new TinhTrangPhong { PhongId = 1, DatPhongId = 1, LoaiTinhTrang = "VET_BAN", MucDo = "NHE", MoTa = "Ga giường bẩn", ChiPhiDuKien = 50, DoKhachGayRa = true, GhiNhanLuc = DateTime.UtcNow };
        s.Db.Add(damage); await s.Db.SaveChangesAsync();

        // Chưa nhập chi phí thực tế → hóa đơn tính theo chi phí dự kiến (trước đây = 0đ, khách không bị tính).
        var invoice = await s.Bookings.PrepareInvoiceAsync(1, new(1, 0, 0), default);
        Assert.Equal(50, invoice.Compensation);

        var housekeeping = new HousekeepingOperationsController(s.Db, s.Actor);
        // Hóa đơn đã chốt: không đổi được số tiền bồi thường…
        await Assert.ThrowsAsync<InvalidArgumentException>(() => housekeeping.Resolve(damage.Id, new("DA_XU_LY", 80, false), default));
        // …nhưng vẫn đóng được sự cố khi giữ nguyên số tiền (trước đây bị chặn hẳn).
        await housekeeping.Resolve(damage.Id, new("DA_XU_LY", 50, false), default);
        Assert.Equal("DA_XU_LY", (await s.Db.TinhTrangPhongs.SingleAsync(x => x.Id == damage.Id)).TrangThaiXuLy);
    }

    [Fact]
    public async Task In_progress_repair_can_lock_an_empty_room_but_not_an_occupied_one()
    {
        await using var s = new TestStore(); await s.SeedAsync(); await s.SeedStayAsync();
        (await s.Db.Phongs.SingleAsync(x => x.Id == 1)).TrangThai = "DANG_O";
        var empty = new TinhTrangPhong { PhongId = 2, LoaiTinhTrang = "HONG_THIET_BI", MoTa = "Vòi sen rỉ nước", GhiNhanLuc = DateTime.UtcNow };
        var occupied = new TinhTrangPhong { PhongId = 1, LoaiTinhTrang = "HONG_THIET_BI", MoTa = "Bóng đèn hỏng", GhiNhanLuc = DateTime.UtcNow };
        s.Db.AddRange(empty, occupied); await s.Db.SaveChangesAsync();
        var housekeeping = new HousekeepingOperationsController(s.Db, s.Actor);

        await housekeeping.Resolve(empty.Id, new("DANG_XU_LY", 0, false, MoveToMaintenance: true), default);
        Assert.Equal("BAO_TRI", (await s.Db.Phongs.SingleAsync(x => x.Id == 2)).TrangThai);
        await Assert.ThrowsAsync<InvalidArgumentException>(() => housekeeping.Resolve(occupied.Id, new("DANG_XU_LY", 0, false, MoveToMaintenance: true), default));
        Assert.Equal("DANG_O", (await s.Db.Phongs.SingleAsync(x => x.Id == 1)).TrangThai);

        await housekeeping.Resolve(empty.Id, new("DA_XU_LY", 120, true), default);
        Assert.Equal("CAN_DON", (await s.Db.Phongs.SingleAsync(x => x.Id == 2)).TrangThai);
    }
}
