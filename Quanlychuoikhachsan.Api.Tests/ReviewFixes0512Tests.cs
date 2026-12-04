using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Application.Housekeeping;
using Quanlychuoikhachsan.Domain.Entities;
using Xunit;

namespace Quanlychuoikhachsan.Api.Tests;

/// <summary>Kiểm thử các thay đổi đợt sửa lỗi 05/12/2026 (theo file rà soát test case pull 04/12).</summary>
public sealed class ReviewFixes0512Tests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly byte[] AllDays = [1, 2, 3, 4, 5, 6, 7];

    private static ChinhSachGia Policy(string code, DateOnly day, string? type, string adjust, decimal value, int priority = 1) => new()
    {
        MaChinhSach = code, TenChinhSach = code, TuNgay = day, DenNgay = day, MucUuTien = priority, LoaiKhuyenMai = type,
        CacThuApDung = AllDays.Select(d => new ChinhSachGiaThu { Thu = d }).ToList(),
        ChiTiet = [new() { LoaiPhongId = 1, KieuDieuChinh = adjust, GiaTri = value }]
    };

    [Fact]
    public async Task Promotion_discounts_on_top_of_seasonal_surcharge()
    {
        // Q-04 / W-02: giá gốc 100, giá mùa +20% = 120, ưu đãi 10% giảm TRÊN giá mùa = 108 (không phải 90).
        await using var s = new TestStore(); await s.SeedAsync();
        var day = HotelTime.Today.AddDays(3);
        s.Db.Add(Policy("MUA", day, null, "TANG_%", 20, priority: 5));
        var offer = Policy("UD", day, "UU_DAI", "GIAM_%", 10, priority: 20);
        s.Db.Add(offer);
        await s.Db.SaveChangesAsync();

        var regular = await s.Bookings.PreviewPriceAsync(1, day, day.AddDays(1), Ct);
        Assert.Equal(120, regular.Total);
        var discounted = await s.Bookings.PreviewPriceAsync(1, day, day.AddDays(1), offer.Id, Ct);
        Assert.Equal(108, discounted.Total);
        var night = Assert.Single(discounted.Nights);
        Assert.Equal(120, night.BasePrice);   // giá của đêm (đã gồm giá mùa)
        Assert.Equal(-12, night.Adjustment);  // chỉ phần khuyến mãi giảm
        Assert.Equal(offer.Id, night.PricingPolicyId);
    }

    [Fact]
    public async Task Wallet_voucher_is_only_for_the_customer_it_was_given_to()
    {
        await using var s = new TestStore(); await s.SeedAsync();
        var day = HotelTime.Today.AddDays(3);
        var policy = Policy("BT_VC", day.AddDays(-30), "VOUCHER", "GIAM_%", 50);
        policy.DenNgay = day.AddDays(30);
        s.Db.Add(policy);
        s.Db.Add(new KhachHang { Id = 2, MaKhachHang = "KH2", TaiKhoanId = 3, HoTen = "Other" });
        await s.Db.SaveChangesAsync();
        s.Db.Add(new VoucherTang { MaVoucher = "BT-OWN01", ChinhSachGiaId = policy.Id, KhachHangId = 1, HanDung = day.AddDays(10), ChoPhepChuyenNhuong = false });
        s.Db.Add(new VoucherTang { MaVoucher = "BT-GIVE1", ChinhSachGiaId = policy.Id, KhachHangId = 1, HanDung = day.AddDays(10), ChoPhepChuyenNhuong = true });
        await s.Db.SaveChangesAsync();

        // Đúng khách được tặng: dùng được
        var own = await s.Bookings.PreviewPriceAsync(1, day, day.AddDays(1), null, "bt-own01", 1, Ct, customerId: 1);
        Assert.Equal(50, own.Total);
        // Khách khác / chưa đăng nhập: bị chặn
        var other = await Assert.ThrowsAsync<InvalidArgumentException>(() => s.Bookings.PreviewPriceAsync(1, day, day.AddDays(1), null, "BT-OWN01", 1, Ct, customerId: 2));
        Assert.Contains("chỉ dành cho khách được tặng", other.Message);
        await Assert.ThrowsAsync<InvalidArgumentException>(() => s.Bookings.PreviewPriceAsync(1, day, day.AddDays(1), null, "BT-OWN01", 1, Ct));
        // Voucher cho phép chuyển nhượng: ai có mã cũng dùng được
        Assert.Equal(50, (await s.Bookings.PreviewPriceAsync(1, day, day.AddDays(1), null, "BT-GIVE1", 1, Ct, customerId: 2)).Total);
    }

    [Fact]
    public async Task Cancelling_unpaid_booking_is_immediate()
    {
        await using var s = new TestStore(); await s.SeedAsync(); var b = await s.SeedStayAsync("HOLD"); s.UseAccount(2);
        var r = await s.Bookings.CancelAsync(2, b.Id, new("Đổi kế hoạch"), Ct);
        Assert.Equal("DA_DUYET", r.Status);
        Assert.Equal("DA_HUY", b.TrangThai);
        Assert.All(await s.Db.ChiTietDatPhongs.Where(x => x.DatPhongId == b.Id).ToListAsync(), d => Assert.Equal("DA_HUY", d.TrangThai));
    }

    [Fact]
    public void Resolved_incident_with_zero_actual_cost_waives_compensation()
    {
        // H-03: đã xử lý xong + chi phí thực tế 0 = miễn bồi thường; chưa xong thì vẫn tạm tính chi phí dự kiến.
        Assert.Equal(0, CompensationRules.Amount("DA_XU_LY", 0, 500_000));
        Assert.Equal(300_000, CompensationRules.Amount("DA_XU_LY", 300_000, 500_000));
        Assert.Equal(500_000, CompensationRules.Amount("DANG_XU_LY", 0, 500_000));
        Assert.Equal(400_000, CompensationRules.Amount("MOI_GHI_NHAN", 400_000, 500_000));
    }

    [Fact]
    public void Search_ignores_vietnamese_accents_d_and_phone_spacing()
    {
        Assert.True(SearchText.Matches("Đỗ Thùy Linh", "do thuy"));
        Assert.True(SearchText.Matches("Nguyễn Văn An", "NGUYEN van"));
        Assert.False(SearchText.Matches("Trần Thị Bình", "an nguyen"));
        Assert.Equal("Do Duc", SearchText.FoldD("Đo Đuc"));
        Assert.Equal("0901234567", SearchText.PhoneDigits("0901 234 567"));
        Assert.Equal("0901234567", SearchText.PhoneDigits("+84 901.234.567"));
        Assert.Null(SearchText.PhoneDigits("Nguyễn"));
        Assert.True(SearchText.PhoneMatches("0901234567", "901-234"));
    }

    [Fact]
    public async Task Desk_customer_search_finds_d_without_stroke_and_spaced_phone()
    {
        await using var s = new TestStore(); await s.SeedAsync();
        s.Db.Add(new KhachHang { Id = 5, MaKhachHang = "KH5", HoTen = "Đỗ Đức Anh", SoDienThoai = "0912345678" });
        await s.Db.SaveChangesAsync();
        var service = new Quanlychuoikhachsan.Application.FrontDesk.FrontDeskService(s.Db, s.Bookings, s.Actor);
        Assert.Contains(await service.FindCustomersAsync("Đỗ Đức", Ct), x => x.Id == 5);
        Assert.Contains(await service.FindCustomersAsync("0912 345 678", Ct), x => x.Id == 5);
        Assert.Contains(await service.FindCustomersAsync("KH5", Ct), x => x.Id == 5);
    }

    [Fact]
    public void Money_uses_dot_thousand_separator_on_any_server()
    {
        Assert.Equal("276.000 đ", Money.Vnd(276_000));
    }
}
