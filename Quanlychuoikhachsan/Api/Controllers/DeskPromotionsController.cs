using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Application.Promotions;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Authentication;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Api.Controllers;

/// <summary>
/// Khuyến mãi lễ tân chọn được khi tạo booking tại quầy (App quản lý): Ưu đãi / Đơn nhóm của đợt đang bật, còn hiệu lực, còn lượt.
/// Gồm cả đợt NỘI BỘ (không hiện trên web) và giá hợp đồng riêng của khách customerId (công ty tour / đối tác).
/// </summary>
[ApiController, Authorize, Route("v1/front-desk/promotions"), RequirePermission("BOOKING_WRITE")]
public sealed class DeskPromotionsController(HotelDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Options(long? customerId, CancellationToken ct)
    {
        var today = HotelTime.Today;
        var offers = await PromotionRules.LoadPolicyQuery(db).Include(x => x.QuaTang)
            .Where(x => x.TrangThai == "HOAT_DONG" && x.DenNgay >= today
                        && (x.LoaiKhuyenMai == PromotionRules.Offer || x.LoaiKhuyenMai == PromotionRules.Group)
                        && x.DotKhuyenMai != null && x.DotKhuyenMai.TrangThai == "HOAT_DONG"
                        && (x.DotKhuyenMai.KhachHangId == null || x.DotKhuyenMai.KhachHangId == customerId))
            .ToListAsync(ct);
        var used = await PromotionRules.UsageCountsAsync(db, offers.Select(x => x.Id).ToList(), ct);
        offers.RemoveAll(x => x.SoLuotToiDa is { } max && used.GetValueOrDefault(x.Id) >= max);
        var serviceIds = offers.SelectMany(x => x.QuaTang).Select(x => x.DichVuId).Distinct().ToList();
        var services = await db.Set<DichVu>().AsNoTracking().Where(x => serviceIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        return Ok(offers
            // Giá hợp đồng của đúng khách lên đầu, rồi theo mức ưu tiên của đợt
            .OrderByDescending(x => x.DotKhuyenMai!.KhachHangId != null).ThenByDescending(x => x.DotKhuyenMai!.MucUuTien).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id, Type = x.LoaiKhuyenMai, TypeName = PromotionRules.TypeName(x.LoaiKhuyenMai),
                CampaignId = x.DotKhuyenMaiId, CampaignCode = x.DotKhuyenMai!.MaDot, CampaignName = x.DotKhuyenMai.TenDot,
                Scope = x.DotKhuyenMai.PhamVi, Partner = x.DotKhuyenMai.KhachHangId != null,
                Priority = x.DotKhuyenMai.MucUuTien, MinRooms = x.SoPhongToiThieu, From = x.TuNgay, To = x.DenNgay,
                Discount = PromotionMailer.DiscountText(x),
                Gifts = x.QuaTang.Where(g => services.ContainsKey(g.DichVuId))
                    .Select(g => $"{services[g.DichVuId].TenDichVu}: {PromotionGifts.RuleText(g, services[g.DichVuId].DonViTinh)}").ToList()
            }).ToList());
    }
    /// <summary>
    /// 05/12/2026: voucher trong ví của khách (chưa dùng, còn hạn) để lễ tân chọn khi tạo booking tại quầy –
    /// gồm cả voucher chỉ dành cho khách này (bồi thường, cảm ơn khi ở đủ đêm). Khách không cần nhớ mã.
    /// </summary>
    [HttpGet("vouchers")]
    public async Task<IActionResult> Vouchers(long customerId, CancellationToken ct)
    {
        var gifts = await PromotionRules.WalletAsync(db, customerId, ct);
        var policyIds = gifts.Select(x => x.ChinhSachGiaId).Distinct().ToList();
        var policies = await PromotionRules.LoadPolicyQuery(db).Where(x => policyIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        return Ok(gifts.Select(g =>
        {
            var p = policies.GetValueOrDefault(g.ChinhSachGiaId);
            return new
            {
                g.Id, Code = g.MaVoucher, CampaignName = p?.DotKhuyenMai?.TenDot ?? p?.TenChinhSach ?? "",
                Discount = p is null ? "" : PromotionMailer.DiscountText(p, g), ExpiresOn = g.HanDung, Reason = g.LyDo,
                Transferable = g.ChoPhepChuyenNhuong
            };
        }).ToList());
    }
}
