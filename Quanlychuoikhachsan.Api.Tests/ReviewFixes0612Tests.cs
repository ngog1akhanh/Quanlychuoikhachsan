using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Infrastructure.Persistence;
using Quanlychuoikhachsan.Application.Promotions;
using Quanlychuoikhachsan.Application.Reports;
using Quanlychuoikhachsan.Domain.Entities;
using Xunit;

namespace Quanlychuoikhachsan.Api.Tests;

/// <summary>Kiểm thử các thay đổi đợt sửa 06/12/2026: L-02 cọc giữ, L-03 câu lỗi tiếng Việt, trạng thái hiển thị voucher tặng,
/// và các sửa làm lại S-01 (khóa tài khoản), S-04 (định dạng tiền), S-07 (bỏ kỳ hiện tại), S-11 (mã khách ngắn).</summary>
public sealed class ReviewFixes0612Tests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static DateTime Utc(int month, int day, int hourVn = 10) => HotelTime.ToUtc(new DateTime(2025, month, day, hourVn, 0, 0));

    [Theory]
    [InlineData("DA_THU_HOI", 10, "BOOKED", "DA_THU_HOI")]  // thu hồi luôn ưu tiên
    [InlineData("HOAT_DONG", 10, "BOOKED", "DA_DUNG")]      // đang gắn với booking còn hiệu lực
    [InlineData("HOAT_DONG", -1, "DA_TRA", "DA_DUNG")]      // đã dùng xong rồi mới hết hạn: vẫn là Đã dùng
    [InlineData("HOAT_DONG", 10, "DA_HUY", "CHUA_DUNG")]    // booking dùng voucher bị hủy -> voucher rảnh lại
    [InlineData("HOAT_DONG", 10, "NO_SHOW", "CHUA_DUNG")]
    [InlineData("HOAT_DONG", 10, "HET_HAN", "CHUA_DUNG")]
    [InlineData("HOAT_DONG", -1, null, "HET_HAN")]
    [InlineData("HOAT_DONG", 0, null, "CHUA_DUNG")]          // dùng được đến hết ngày hạn
    public void Gift_voucher_display_status_is_computed_not_stored(string stored, int daysLeft, string? usedBookingStatus, string expected)
    {
        var today = new DateOnly(2026, 12, 6);
        Assert.Equal(expected, PromotionRules.GiftDisplayStatus(stored, today.AddDays(daysLeft), usedBookingStatus, today));
    }

    [Fact]
    public async Task Locked_account_with_correct_password_gets_locked_message()
    {
        // S-01: đúng mật khẩu nhưng tài khoản khóa -> "Tài khoản đã bị khóa…"; sai mật khẩu vẫn chỉ báo sai mật khẩu.
        await using var f = new ApiFactory(); await f.SeedAsync();
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HotelDbContext>();
            var account = await db.TaiKhoans.SingleAsync(x => x.Id == 2);
            account.MatKhauHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<TaiKhoan>>().HashPassword(account, "12345");
            account.TrangThai = "KHOA";
            await db.SaveChangesAsync();
        }
        var c = f.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var locked = await c.PostAsJsonAsync("/v1/auth/login", new { identifier = "customer@example.test", password = "12345" });
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Contains("Tài khoản đã bị khóa", await locked.Content.ReadAsStringAsync());
        var wrong = await c.PostAsJsonAsync("/v1/auth/login", new { identifier = "customer@example.test", password = "sai-mat-khau" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Contains("mật khẩu không đúng", await wrong.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Customer_code_is_short_and_unique()
    {
        // S-11 / L-04: KH + 8 ký tự hex, không trùng mã đã có.
        Assert.Matches("^KH[0-9A-F]{8}$", CustomerCode.Random());
        await using var s = new TestStore(); await s.SeedAsync();
        var code = await CustomerCode.NewAsync(s.Db, Ct);
        Assert.Matches("^KH[0-9A-F]{8}$", code);
        Assert.False(await s.Db.KhachHangs.AnyAsync(x => x.MaKhachHang == code));
        // 08/12/2026: mã chính thức sau khi lưu = KH-<id>, cùng quy tắc mã đặt phòng DP-<id>.
        Assert.Equal("KH-0203", CustomerCode.FromId(203));
        Assert.Equal("KH-12345", CustomerCode.FromId(12345));
    }

    [Fact]
    public void Money_in_notifications_uses_vietnamese_format()
    {
        // S-04: thông báo hoàn tiền "360.000 đ" (không còn "360,000.00 VND").
        Assert.Equal("360.000 đ", Money.Vnd(360000m));
    }

    [Fact]
    public void Excluding_current_period_also_works_when_it_is_the_first_period()
    {
        // S-07: chỉ chọn năm nay, gộp theo năm, bỏ kỳ đang chạy -> không còn kỳ nào (trước đây vẫn giữ năm nay).
        var year = HotelTime.Local(DateTime.UtcNow).Year;
        var scope = ReportPeriods.Resolve(year, year, "year", 0, new PeriodOptions(IncludeCurrent: false), "month", "quarter", "year");
        Assert.Empty(scope.Periods);
        var withCurrent = ReportPeriods.Resolve(year, year, "year", 0, new PeriodOptions(IncludeCurrent: true), "month", "quarter", "year");
        Assert.Single(withCurrent.Periods);
    }

    [Fact]
    public void Invalid_choice_message_is_vietnamese()
    {
        var error = Assert.Throws<InvalidArgumentException>(() => Input.OneOf("XYZ", "HOAT_DONG", "KHOA"));
        Assert.Equal("Giá trị không hợp lệ. Chọn một trong: HOAT_DONG, KHOA.", error.Message);
    }

    [Fact]
    public async Task Retained_deposit_is_revenue_and_refunds_are_not_expense()
    {
        await using var s = new TestStore(); await s.SeedAsync();
        // Booking đã trả phòng: hóa đơn 1.000, thu đủ (trong đó 300 là cọc trừ vào hóa đơn, 700 thu khi trả phòng).
        s.Db.Add(new DatPhong { Id = 10, MaDatPhong = "B-OK", KhachHangId = 1, NgayDat = Utc(3, 1), DuKienNhan = Utc(3, 10, 14), DuKienTra = Utc(3, 11, 12), TrangThai = "DA_TRA" });
        s.Db.Add(new PhieuCoc { Id = 10, MaPhieuCoc = "PC-OK", DatPhongId = 10, PhuongThucId = 1, SoTien = 300, ThoiGianCoc = Utc(3, 1), TrangThai = "DA_THANH_TOAN" });
        s.Db.Add(new HoaDonPhong { Id = 10, MaHoaDon = "HD-OK", DatPhongId = 10, NgayLap = Utc(3, 11, 11), TienPhong = 1000, TongTien = 1000, TrangThai = "DA_THANH_TOAN" });
        s.Db.Add(new ThanhToanHoaDonPhong { Id = 10, MaThanhToan = "TT-OK", HoaDonPhongId = 10, PhuongThucId = 1, SoTien = 700, ThoiGianThanhToan = Utc(3, 11, 11) });
        // Hủy giữa 24–48 giờ: cọc 400, hoàn 50% = 200 -> khách sạn giữ 200 (phí hủy).
        s.Db.Add(new DatPhong { Id = 11, MaDatPhong = "B-HUY", KhachHangId = 1, NgayDat = Utc(4, 1), DuKienNhan = Utc(4, 20, 14), DuKienTra = Utc(4, 21, 12), TrangThai = "DA_HUY" });
        s.Db.Add(new PhieuCoc { Id = 11, MaPhieuCoc = "PC-HUY", DatPhongId = 11, PhuongThucId = 1, SoTien = 400, ThoiGianCoc = Utc(4, 1), TrangThai = "DA_THANH_TOAN" });
        s.Db.Add(new LichSuTrangThaiDatPhong { DatPhongId = 11, TrangThaiCu = "BOOKED", TrangThaiMoi = "DA_HUY", CreatedAt = Utc(4, 19) });
        s.Db.Add(new PhieuHoanTien { MaPhieuHoan = "HT-HUY", PhieuCocId = 11, PhuongThucId = 1, SoTien = 200, LyDo = "Hoàn 50%", ThoiGianHoan = Utc(4, 19, 15), TrangThai = "THANH_CONG" });
        // Không đến: cọc 250 giữ toàn bộ. Phiếu hoàn đã hủy không được trừ.
        s.Db.Add(new DatPhong { Id = 12, MaDatPhong = "B-NS", KhachHangId = 1, NgayDat = Utc(5, 1), DuKienNhan = Utc(5, 10, 14), DuKienTra = Utc(5, 11, 12), TrangThai = "NO_SHOW" });
        s.Db.Add(new PhieuCoc { Id = 12, MaPhieuCoc = "PC-NS", DatPhongId = 12, PhuongThucId = 1, SoTien = 250, ThoiGianCoc = Utc(5, 1), TrangThai = "DA_THANH_TOAN" });
        s.Db.Add(new PhieuHoanTien { MaPhieuHoan = "HT-NS", PhieuCocId = 12, PhuongThucId = 1, SoTien = 250, LyDo = "Lập nhầm", ThoiGianHoan = Utc(5, 11), TrangThai = "DA_HUY" });
        await s.Db.SaveChangesAsync();

        var stats = await new InvoiceStatsService(s.Db).RevenueAsync(2025, 2025, "year", Ct,
            options: new PeriodOptions(new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31)));

        Assert.Equal(450, stats.RetainedDeposit);               // 200 (hủy) + 250 (không đến)
        Assert.Equal(1000 + 450, stats.Revenue);                // hóa đơn + phí hủy / cọc giữ
        Assert.Equal(0, stats.Expense);                         // hoàn cọc không phải chi phí
        Assert.Equal(200, stats.RefundExpense);                 // chỉ để tham khảo
        Assert.Equal(950, stats.DepositsReceived);              // 300 + 400 + 250
        Assert.Equal(700 + 950 - 200, stats.Collected);         // thanh toán + cọc nhận − tiền hoàn
        Assert.Equal(stats.Revenue, stats.Collected);           // đã thu đủ: doanh thu = tiền đã thu
    }
}
