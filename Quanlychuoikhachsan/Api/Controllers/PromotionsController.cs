using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Application.Promotions;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Authentication;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Api.Controllers;

/// <summary>Một dòng mức áp dụng: loại phòng + cách giảm (GIAM_% hoặc GIAM_TIEN) + giá trị.</summary>
public sealed record PromotionLine(long RoomTypeId, string AdjustmentType, decimal Value);

/// <summary>Quà tặng dịch vụ. Unit: MOI_BOOKING / MOI_PHONG / MOI_KHACH / MOI_DEM / MOI_PHONG_MOI_DEM / MOI_KHACH_MOI_DEM.</summary>
public sealed record PromotionGiftLine(long ServiceId, string Unit, decimal Quantity, decimal? MaxPerUse = null);

/// <summary>
/// Một hình thức trong đợt. Enabled = bật hình thức (bỏ chọn một hình thức đã có thì chỉ tắt, không xóa – giữ lịch sử).
/// Voucher: VoucherCode (mã chung), GiftAfterNights / GiftValidDays (tự tặng voucher riêng khi trả phòng). Đơn nhóm: MinRooms.
/// </summary>
public sealed record CampaignOfferRequest(bool Enabled, IReadOnlyList<PromotionLine> Lines, int? MaxUses = null,
    [param: StringLength(40)] string? VoucherCode = null, int? GiftAfterNights = null, int? GiftValidDays = null,
    int? MinRooms = null, IReadOnlyList<PromotionGiftLine>? Gifts = null);

public sealed record CampaignRequest(
    [param: Required, StringLength(40)] string Code,
    [param: Required, StringLength(150)] string Name,
    DateOnly From, DateOnly To, int Priority,
    [param: Required, MinLength(1), MaxLength(7)] IReadOnlyList<byte> Weekdays,
    CampaignOfferRequest? Offer = null, CampaignOfferRequest? Voucher = null, CampaignOfferRequest? Group = null,
    [param: StringLength(1000)] string? Description = null,
    string Status = "HOAT_DONG",
    string Scope = "CONG_KHAI", long? CustomerId = null);

/// <summary>
/// Tặng voucher tay. OfferId: hình thức Voucher của đợt (vd đợt nội bộ "Bồi thường"). CustomerId hoặc BookingId (lấy khách của booking).
/// DiscountType / DiscountValue: mức giảm riêng của voucher này (GIAM_% hoặc GIAM_TIEN mỗi đêm); để trống = theo mức của đợt.
/// Transferable (05/12): true = voucher trao tay / in giấy, ai có mã cũng dùng được; false (mặc định) = chỉ khách được tặng dùng.
/// </summary>
public sealed record GiftVoucherRequest(long OfferId, long? CustomerId, long? BookingId,
    [param: Required, StringLength(500)] string Reason, int? ValidDays = null, string? DiscountType = null, decimal? DiscountValue = null,
    bool Transferable = false);

/// <summary>
/// Mục Khuyến mãi (App quản lý): đợt khuyến mãi với 3 hình thức (ưu đãi, voucher, đơn nhóm), quà tặng dịch vụ,
/// voucher tặng riêng và lịch sử sử dụng. Giá theo mùa / ngày lễ vẫn ở /v1/pricing-policies.
/// </summary>
[ApiController, Authorize, Route("v1/promotions"), RequirePermission("PRICING_WRITE")]
public sealed class PromotionsController(HotelDbContext db, CurrentActor actor, NotificationWriter notifications, PromotionMailer mailer) : ControllerBase
{
    private static readonly Regex CodePattern = new("^[A-Z0-9_-]{2,40}$", RegexOptions.Compiled);
    private static readonly Regex VoucherPattern = new("^[A-Z0-9_-]{3,40}$", RegexOptions.Compiled);
    private static readonly (string Type, string Suffix)[] Kinds = [(PromotionRules.Offer, "UD"), (PromotionRules.Voucher, "VC"), (PromotionRules.Group, "DN")];

    // =====================================================================
    // Đợt khuyến mãi
    // =====================================================================

    /// <summary>Danh sách đợt (mới nhất trước) kèm các hình thức, số lượt đã dùng, tổng tiền đã giảm, quà tặng.</summary>
    [HttpGet("campaigns")]
    public async Task<IActionResult> Campaigns(string? status, string? q, CancellationToken ct)
    {
        var query = db.Set<DotKhuyenMai>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.TrangThai == status);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(x => x.MaDot.Contains(term) || x.TenDot.Contains(term)
                || x.HinhThuc.Any(h => h.MaVoucher != null && h.MaVoucher.Contains(term)));
        }
        var campaigns = await query.OrderByDescending(x => x.Id).ToListAsync(ct);
        return Ok(await CampaignViewsAsync(campaigns, ct));
    }

    [HttpGet("campaigns/{id:long}")]
    public async Task<IActionResult> Campaign(long id, CancellationToken ct)
    {
        var campaign = await db.Set<DotKhuyenMai>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy đợt khuyến mãi.");
        return Ok((await CampaignViewsAsync([campaign], ct))[0]);
    }

    [HttpPost("campaigns")]
    public async Task<IActionResult> CreateCampaign(CampaignRequest r, CancellationToken ct)
    {
        var id = await SaveCampaignAsync(null, r, ct);
        return Created($"/v1/promotions/campaigns/{id}", new { Id = id });
    }

    /// <summary>Sửa đợt. Booking đã đặt giữ nguyên giá đã chốt; chỉ booking mới / đổi ngày sau này tính theo mức mới.</summary>
    [HttpPut("campaigns/{id:long}")]
    public async Task<IActionResult> UpdateCampaign(long id, CampaignRequest r, CancellationToken ct) => Ok(new { Id = await SaveCampaignAsync(id, r, ct) });

    /// <summary>Bật / tắt cả đợt (tắt đợt thì mọi hình thức trong đợt ngừng áp dụng cho booking mới; voucher tặng vẫn dùng được đến hạn).</summary>
    [HttpPatch("campaigns/{id:long}/status")]
    public async Task<IActionResult> SetCampaignStatus(long id, StatusRequest r, CancellationToken ct)
    {
        Input.OneOf(r.Status, "HOAT_DONG", "NGUNG_HOAT_DONG");
        var x = await db.Set<DotKhuyenMai>().SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy đợt khuyến mãi.");
        x.TrangThai = r.Status; x.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Bật / tắt riêng một hình thức trong đợt (vd voucher hết lượt thì tắt voucher, ưu đãi vẫn chạy).</summary>
    [HttpPatch("offers/{id:long}/status")]
    public async Task<IActionResult> SetOfferStatus(long id, StatusRequest r, CancellationToken ct)
    {
        Input.OneOf(r.Status, "HOAT_DONG", "NGUNG_HOAT_DONG");
        var x = await db.ChinhSachGias.SingleOrDefaultAsync(p => p.Id == id && p.DotKhuyenMaiId != null, ct) ?? throw new ResourceNotFoundException("Không tìm thấy hình thức khuyến mãi.");
        x.TrangThai = r.Status;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // =====================================================================
    // Voucher tặng
    // =====================================================================

    /// <summary>Voucher đã tặng. status: CHUA_DUNG / DA_DUNG / HET_HAN / DA_THU_HOI.</summary>
    [HttpGet("gift-vouchers")]
    public async Task<IActionResult> GiftVouchers(string? status, string? q, CancellationToken ct)
    {
        var rows = await GiftViewsAsync(db.Set<VoucherTang>().AsNoTracking(), ct);
        if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Status == status).ToList();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            // 05/12/2026: không dấu / "đ" = "d"; số điện thoại có dấu cách / +84; tìm cả mã đợt và booking đã dùng.
            rows = rows.Where(x => SearchText.Matches(x.Code, term) || SearchText.Matches(x.CustomerName, term)
                || SearchText.PhoneMatches(x.CustomerPhone, term) || SearchText.Matches(x.CampaignName, term) || SearchText.Matches(x.CampaignCode, term)
                || SearchText.Matches(x.SourceBookingCode, term) || SearchText.Matches(x.UsedBookingCode, term)).ToList();
        }
        return Ok(rows);
    }

    /// <summary>Tặng voucher tay (vd bồi thường dịch vụ chưa tốt): sinh mã riêng, gửi thông báo + email cho khách.</summary>
    [HttpPost("gift-vouchers")]
    public async Task<IActionResult> GiveVoucher(GiftVoucherRequest r, CancellationToken ct)
    {
        Input.Text(r.Reason, 500, "reason");
        var policy = await PromotionRules.LoadPolicyQuery(db).SingleOrDefaultAsync(x => x.Id == r.OfferId && x.LoaiKhuyenMai == PromotionRules.Voucher, ct)
            ?? throw new ResourceNotFoundException("Không tìm thấy hình thức Voucher của đợt khuyến mãi.");
        long? customerId = r.CustomerId;
        if (r.BookingId is { } bookingId)
            customerId = await db.DatPhongs.Where(x => x.Id == bookingId).Select(x => (long?)x.KhachHangId).SingleOrDefaultAsync(ct)
                ?? throw new ResourceNotFoundException("Không tìm thấy booking.");
        if (customerId is null) throw new InvalidArgumentException("Chọn khách hàng hoặc booking để tặng voucher.");
        if (!await db.KhachHangs.AnyAsync(x => x.Id == customerId, ct)) throw new ResourceNotFoundException("Không tìm thấy khách hàng.");
        var gift = await PromotionRules.NewGiftAsync(db, policy, customerId, r.BookingId, "THU_CONG", r.Reason, actor.AccountId,
            r.ValidDays ?? policy.HanVoucherTangNgay ?? 90, ct, string.IsNullOrWhiteSpace(r.DiscountType) ? null : r.DiscountType, r.DiscountValue,
            r.Transferable);
        await db.SaveChangesAsync(ct);
        await mailer.NotifyGiftAsync(db, notifications, gift, actor.AccountId, ct);
        return Created($"/v1/promotions/gift-vouchers/{gift.Id}", new { gift.Id, Code = gift.MaVoucher, ExpiresOn = gift.HanDung, Transferable = gift.ChoPhepChuyenNhuong });
    }

    /// <summary>Thu hồi voucher tặng chưa dùng (tặng nhầm...).</summary>
    [HttpPost("gift-vouchers/{id:long}/revoke")]
    public async Task<IActionResult> RevokeVoucher(long id, CancellationToken ct)
    {
        var gift = await db.Set<VoucherTang>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy voucher.");
        if (gift.DatPhongSuDungId is { } used && await db.DatPhongs.AnyAsync(x => x.Id == used && !PromotionRules.ReleasedBookingStatuses.Contains(x.TrangThai), ct))
            throw new InvalidArgumentException("Voucher đã được dùng cho một booking, không thu hồi được.");
        gift.TrangThai = "DA_THU_HOI";
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // =====================================================================
    // Lịch sử sử dụng
    // =====================================================================

    /// <summary>
    /// Mỗi dòng là một booking đã chọn khuyến mãi. Counted = false khi booking đã hủy / hết hạn / no-show (không tính lượt).
    /// from/to lọc theo ngày đặt (giờ VN).
    /// </summary>
    [HttpGet("usages")]
    public async Task<IActionResult> Usages(long? campaignId, DateOnly? from, DateOnly? to, string? q, CancellationToken ct)
    {
        var bookings = await (
            from b in db.DatPhongs
            join c in db.KhachHangs on b.KhachHangId equals c.Id
            join p in db.ChinhSachGias on b.KhuyenMaiId equals (long?)p.Id
            where campaignId == null || p.DotKhuyenMaiId == campaignId
            select new
            {
                b.Id, b.MaDatPhong, b.NgayDat, b.DuKienNhan, b.DuKienTra, b.TrangThai, b.KenhDat, b.TongTienDuKien, b.TongTienPhongGoc, b.VoucherTangId,
                CustomerName = c.HoTen, CustomerPhone = c.SoDienThoai,
                PolicyId = p.Id, p.LoaiKhuyenMai, p.MaVoucher, p.DotKhuyenMaiId
            }).AsNoTracking().ToListAsync(ct);
        var bookingIds = bookings.Select(x => x.Id).ToList();
        var nights = await (
            from n in db.GiaDemDatPhongs
            join d in db.ChiTietDatPhongs on n.ChiTietDatPhongId equals d.Id
            where bookingIds.Contains(d.DatPhongId) && n.ChinhSachGiaId != null
            select new { d.DatPhongId, DetailId = d.Id, n.ChinhSachGiaId, n.TienDieuChinh }).AsNoTracking().ToListAsync(ct);
        var rooms = await db.ChiTietDatPhongs.AsNoTracking().Where(x => bookingIds.Contains(x.DatPhongId))
            .GroupBy(x => x.DatPhongId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var giftIds = bookings.Where(x => x.VoucherTangId != null).Select(x => x.VoucherTangId!.Value).ToList();
        var giftCodes = await db.Set<VoucherTang>().AsNoTracking().Where(x => giftIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.MaVoucher, ct);
        var campaignIds = bookings.Where(x => x.DotKhuyenMaiId != null).Select(x => x.DotKhuyenMaiId!.Value).Distinct().ToList();
        var campaigns = await db.Set<DotKhuyenMai>().AsNoTracking().Where(x => campaignIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var freeServices = await db.Set<SuDungDichVu>().AsNoTracking()
            .Where(x => bookingIds.Contains(x.DatPhongId) && x.TienMienPhi > 0 && x.TrangThai != "DA_HUY")
            .GroupBy(x => x.DatPhongId).Select(g => new { g.Key, Amount = g.Sum(x => x.TienMienPhi) }).ToDictionaryAsync(x => x.Key, x => x.Amount, ct);

        var rows = bookings.Select(b =>
        {
            var own = nights.Where(n => n.DatPhongId == b.Id && n.ChinhSachGiaId == b.PolicyId).ToList();
            var campaign = b.DotKhuyenMaiId is { } cid ? campaigns.GetValueOrDefault(cid) : null;
            return new
            {
                UsageKey = $"{b.Id}-{b.PolicyId}",
                PromotionId = b.PolicyId,
                CampaignId = b.DotKhuyenMaiId,
                CampaignCode = campaign?.MaDot ?? "",
                CampaignName = campaign?.TenDot ?? PromotionRules.TypeName(b.LoaiKhuyenMai),
                PromotionName = (campaign?.TenDot ?? "") + " · " + PromotionRules.TypeName(b.LoaiKhuyenMai),
                Type = b.LoaiKhuyenMai,
                VoucherCode = b.VoucherTangId is { } g ? giftCodes.GetValueOrDefault(g) : b.LoaiKhuyenMai == PromotionRules.Voucher ? b.MaVoucher : null,
                GiftVoucher = b.VoucherTangId != null,
                BookingId = b.Id, BookingCode = b.MaDatPhong, b.CustomerName, b.CustomerPhone, Channel = b.KenhDat,
                BookedAt = DateTime.SpecifyKind(b.NgayDat, DateTimeKind.Utc), CheckIn = DateTime.SpecifyKind(b.DuKienNhan, DateTimeKind.Utc),
                CheckOut = DateTime.SpecifyKind(b.DuKienTra, DateTimeKind.Utc),
                Rooms = rooms.GetValueOrDefault(b.Id), Nights = own.Count,
                Discount = Math.Max(0, -own.Sum(n => n.TienDieuChinh)),
                FreeServices = freeServices.GetValueOrDefault(b.Id),
                BookingTotal = b.TongTienDuKien, BookingStatus = b.TrangThai,
                Counted = !PromotionRules.ReleasedBookingStatuses.Contains(b.TrangThai)
            };
        });
        if (from is { } f) rows = rows.Where(x => HotelTime.StayDate(x.BookedAt) >= f);
        if (to is { } t) rows = rows.Where(x => HotelTime.StayDate(x.BookedAt) <= t);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            // 05/12/2026: không dấu / "đ" = "d"; số điện thoại có dấu cách / +84.
            rows = rows.Where(x => SearchText.Matches(x.BookingCode, term) || SearchText.Matches(x.CustomerName, term)
                || SearchText.PhoneMatches(x.CustomerPhone, term) || SearchText.Matches(x.CampaignCode, term)
                || SearchText.Matches(x.CampaignName, term) || SearchText.Matches(x.VoucherCode, term));
        }
        return Ok(rows.OrderByDescending(x => x.BookedAt).ToList());
    }

    /// <summary>Chi tiết một lượt dùng: các đêm được giảm và quà tặng đã dùng / còn lại.</summary>
    [HttpGet("usages/{bookingId:long}")]
    public async Task<IActionResult> UsageDetail(long bookingId, CancellationToken ct)
    {
        var booking = await db.DatPhongs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == bookingId, ct) ?? throw new ResourceNotFoundException("Không tìm thấy booking.");
        var policyId = booking.KhuyenMaiId ?? 0;
        var nights = await (
            from night in db.GiaDemDatPhongs
            join detail in db.ChiTietDatPhongs on night.ChiTietDatPhongId equals detail.Id
            join room in db.Phongs on detail.PhongId equals room.Id
            join type in db.LoaiPhongs on room.LoaiPhongId equals type.Id
            where detail.DatPhongId == bookingId && night.ChinhSachGiaId == policyId
            orderby night.NgayLuuTru, room.SoPhong
            select new
            {
                Date = night.NgayLuuTru, RoomNumber = room.SoPhong, RoomType = type.TenLoaiPhong,
                BasePrice = night.GiaCoBan + night.PhuThuPhong, Discount = -night.TienDieuChinh, FinalPrice = night.GiaSauDieuChinh
            }).AsNoTracking().ToListAsync(ct);
        return Ok(new { Nights = nights, Gifts = await PromotionGifts.StatusAsync(db, bookingId, ct) });
    }

    // =====================================================================
    private async Task<long> SaveCampaignAsync(long? id, CampaignRequest r, CancellationToken ct)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (!CodePattern.IsMatch(code)) throw new InvalidArgumentException("Mã đợt 2–40 ký tự, chỉ gồm chữ không dấu, số, dấu - hoặc _.");
        Input.Text(r.Name, 150, "name"); Input.Optional(r.Description, 1000, "description"); Input.OneOf(r.Status, "HOAT_DONG", "NGUNG_HOAT_DONG");
        if (r.To < r.From) throw new InvalidArgumentException("Ngày kết thúc đợt phải sau ngày bắt đầu.");
        if (r.Priority is < 0 or > 1000) throw new InvalidArgumentException("Mức ưu tiên phải từ 0 đến 1000.");
        if (r.Weekdays.Any(x => x is < 1 or > 7) || r.Weekdays.Distinct().Count() != r.Weekdays.Count) throw new InvalidArgumentException("Thứ áp dụng không hợp lệ.");
        if (await db.Set<DotKhuyenMai>().AnyAsync(x => x.MaDot == code && x.Id != id, ct)) throw new AlreadyExistsException($"Mã đợt {code} đã tồn tại.");
        Input.OneOf(r.Scope, PromotionRules.Scopes);
        // Đợt dành riêng cho một khách hàng (hợp đồng tour) luôn là nội bộ: không hiện trên web.
        var scope = r.CustomerId.HasValue ? PromotionRules.InternalScope : r.Scope;
        if (r.CustomerId is { } partner && !await db.KhachHangs.AnyAsync(x => x.Id == partner, ct))
            throw new ResourceNotFoundException("Không tìm thấy khách hàng (đối tác) của đợt.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        DotKhuyenMai campaign;
        if (id.HasValue)
            campaign = await db.Set<DotKhuyenMai>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy đợt khuyến mãi.");
        else
        {
            campaign = new DotKhuyenMai { CreatedAt = DateTime.UtcNow };
            db.Add(campaign);
        }
        campaign.MaDot = code; campaign.TenDot = r.Name.Trim(); campaign.TuNgay = r.From; campaign.DenNgay = r.To;
        campaign.ThuApDung = string.Join(",", r.Weekdays.Order()); campaign.MucUuTien = r.Priority;
        campaign.MoTa = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim(); campaign.TrangThai = r.Status; campaign.UpdatedAt = DateTime.UtcNow;
        campaign.PhamVi = scope; campaign.KhachHangId = r.CustomerId;
        await db.SaveChangesAsync(ct);

        var existing = await db.ChinhSachGias.Include(x => x.ChiTiet).Include(x => x.CacThuApDung).Include(x => x.QuaTang)
            .Where(x => x.DotKhuyenMaiId == campaign.Id).ToListAsync(ct);
        var any = false;
        foreach (var (type, suffix) in Kinds)
        {
            var req = type switch { PromotionRules.Offer => r.Offer, PromotionRules.Voucher => r.Voucher, _ => r.Group };
            var offer = existing.SingleOrDefault(x => x.LoaiKhuyenMai == type);
            if (req is null || (!req.Enabled && offer is null))
            {
                if (offer is not null) any = true;
                continue;
            }
            any = true;
            await ValidateOfferAsync(type, req, offer?.Id, scope == PromotionRules.InternalScope, ct);
            if (offer is null)
            {
                offer = new ChinhSachGia { LoaiKhuyenMai = type, DotKhuyenMaiId = campaign.Id };
                db.Add(offer);
            }
            else
            {
                // 05/12 (KM-07): KHÔNG xóa – tạo lại quà tặng (id mới làm mất liên kết với các lần khách đã dùng quà);
                // quà được cập nhật tại chỗ theo dịch vụ ở bên dưới.
                db.RemoveRange(offer.ChiTiet); db.RemoveRange(offer.CacThuApDung);
                await db.SaveChangesAsync(ct);
            }
            var offerCode = $"{code}_{suffix}";
            if (offerCode.Length > 40) offerCode = $"{code[..(40 - suffix.Length - 1)]}_{suffix}";
            if (await db.ChinhSachGias.AnyAsync(x => x.MaChinhSach == offerCode && x.Id != offer.Id, ct))
                throw new AlreadyExistsException($"Mã {offerCode} đã được dùng cho chính sách giá khác; hãy đổi mã đợt.");
            offer.MaChinhSach = offerCode;
            offer.TenChinhSach = $"{campaign.TenDot} · {PromotionRules.TypeName(type)}";
            if (offer.TenChinhSach.Length > 150) offer.TenChinhSach = offer.TenChinhSach[..150];
            offer.TuNgay = campaign.TuNgay; offer.DenNgay = campaign.DenNgay; offer.MucUuTien = campaign.MucUuTien; offer.MoTa = campaign.MoTa;
            offer.TrangThai = req.Enabled ? "HOAT_DONG" : "NGUNG_HOAT_DONG";
            offer.SoLuotToiDa = req.MaxUses is > 0 ? req.MaxUses : null;
            offer.MaVoucher = type == PromotionRules.Voucher && !string.IsNullOrWhiteSpace(req.VoucherCode) ? PromotionRules.NormalizeVoucher(req.VoucherCode) : null;
            offer.VoucherTangKhiOTuDem = type == PromotionRules.Voucher && req.GiftAfterNights is > 0 ? req.GiftAfterNights : null;
            offer.HanVoucherTangNgay = type == PromotionRules.Voucher ? req.GiftValidDays ?? 90 : null;
            offer.SoPhongToiThieu = type == PromotionRules.Group ? req.MinRooms : null;
            offer.ChiTiet = req.Lines.Select(l => new ChiTietChinhSachGia { LoaiPhongId = l.RoomTypeId, KieuDieuChinh = l.AdjustmentType, GiaTri = l.Value }).ToList();
            offer.CacThuApDung = r.Weekdays.Select(d => new ChinhSachGiaThu { Thu = d }).ToList();
            // Quà tặng: cập nhật theo dịch vụ (giữ nguyên id dòng quà còn dùng), thêm dòng mới, chỉ xóa dòng bị bỏ.
            var wantedGifts = type == PromotionRules.Voucher ? [] : (req.Gifts ?? []);
            foreach (var current in offer.QuaTang.ToList())
            {
                var keep = wantedGifts.FirstOrDefault(g => g.ServiceId == current.DichVuId);
                if (keep is null) { offer.QuaTang.Remove(current); db.Remove(current); continue; }
                current.CachTinh = keep.Unit; current.SoLuong = keep.Quantity; current.ToiDaMoiLan = keep.MaxPerUse is > 0 ? keep.MaxPerUse : null;
            }
            foreach (var g in wantedGifts.Where(g => offer.QuaTang.All(x => x.DichVuId != g.ServiceId)))
                offer.QuaTang.Add(new QuaTangKhuyenMai
                {
                    DichVuId = g.ServiceId, CachTinh = g.Unit, SoLuong = g.Quantity, ToiDaMoiLan = g.MaxPerUse is > 0 ? g.MaxPerUse : null
                });
            await db.SaveChangesAsync(ct);
        }
        if (!any) throw new InvalidArgumentException("Đợt khuyến mãi cần ít nhất một hình thức (ưu đãi, voucher hoặc đơn nhóm).");
        // Hình thức không gửi lên (giữ nguyên) vẫn phải theo ngày / thứ / ưu tiên mới của đợt.
        foreach (var offer in existing.Where(x => db.Entry(x).State != EntityState.Detached))
        {
            offer.TuNgay = campaign.TuNgay; offer.DenNgay = campaign.DenNgay; offer.MucUuTien = campaign.MucUuTien; offer.MoTa = campaign.MoTa;
            var days = r.Weekdays.Order().ToList();
            if (!offer.CacThuApDung.Select(x => (byte)x.Thu).Order().SequenceEqual(days))
            {
                db.RemoveRange(offer.CacThuApDung);
                await db.SaveChangesAsync(ct);
                offer.CacThuApDung = days.Select(d => new ChinhSachGiaThu { Thu = d }).ToList();
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return campaign.Id;
    }

    /// <param name="internalScope">Đợt nội bộ: hình thức Voucher được phép không có mã chung (chỉ dùng để tặng voucher riêng).</param>
    private async Task ValidateOfferAsync(string type, CampaignOfferRequest req, long? offerId, bool internalScope, CancellationToken ct)
    {
        var name = PromotionRules.TypeName(type);
        if (req.Lines is null || req.Lines.Count == 0) throw new InvalidArgumentException($"{name}: thêm ít nhất một loại phòng áp dụng.");
        if (req.Lines.Select(x => x.RoomTypeId).Distinct().Count() != req.Lines.Count) throw new InvalidArgumentException($"{name}: mỗi loại phòng chỉ một dòng.");
        foreach (var line in req.Lines)
        {
            Input.OneOf(line.AdjustmentType, PromotionRules.DiscountAdjustments); Input.Money(line.Value, "value");
            if (line.Value <= 0) throw new InvalidArgumentException($"{name}: mức giảm phải lớn hơn 0.");
            if (line.AdjustmentType == "GIAM_%" && line.Value > 100) throw new InvalidArgumentException($"{name}: giảm theo % tối đa 100.");
        }
        var typeIds = req.Lines.Select(x => x.RoomTypeId).ToArray();
        if (await db.LoaiPhongs.CountAsync(x => typeIds.Contains(x.Id), ct) != typeIds.Length) throw new InvalidArgumentException("Loại phòng không tồn tại.");
        if (req.MaxUses is < 0) throw new InvalidArgumentException($"{name}: số lượt tối đa không hợp lệ (0 = không giới hạn).");
        if (type == PromotionRules.Voucher)
        {
            var voucher = PromotionRules.NormalizeVoucher(req.VoucherCode ?? "");
            if (voucher.Length == 0 && !internalScope)
                throw new InvalidArgumentException("Voucher của đợt công khai cần mã chung (đợt nội bộ có thể để trống, chỉ dùng để tặng voucher riêng).");
            if (voucher.Length > 0 && !VoucherPattern.IsMatch(voucher)) throw new InvalidArgumentException("Mã voucher 3–40 ký tự, chỉ gồm chữ không dấu, số, dấu - hoặc _.");
            if (voucher.Length > 0 && (await db.ChinhSachGias.AnyAsync(x => x.MaVoucher == voucher && x.Id != offerId, ct) || await db.Set<VoucherTang>().AnyAsync(x => x.MaVoucher == voucher, ct)))
                throw new AlreadyExistsException($"Mã voucher {voucher} đã được dùng.");
            if (req.GiftAfterNights is < 0 or > 365) throw new InvalidArgumentException("Số đêm để tự tặng voucher từ 1 đến 365 (0 = không tặng).");
            if (req.GiftValidDays is < 1 or > 3650) throw new InvalidArgumentException("Hạn voucher tặng từ 1 đến 3650 ngày.");
        }
        if (type == PromotionRules.Group && (req.MinRooms is not { } min || min < 2 || min > 100))
            throw new InvalidArgumentException("Đơn nhóm cần số phòng tối thiểu từ 2 đến 100.");
        if (type != PromotionRules.Voucher && req.Gifts is { Count: > 0 } gifts)
        {
            if (gifts.Select(x => x.ServiceId).Distinct().Count() != gifts.Count) throw new InvalidArgumentException($"{name}: mỗi dịch vụ tặng chỉ một dòng.");
            foreach (var g in gifts)
            {
                Input.OneOf(g.Unit, PromotionRules.GiftUnits);
                if (g.Quantity <= 0 || g.Quantity > 1000) throw new InvalidArgumentException($"{name}: số lượng quà tặng từ 0,01 đến 1000.");
                if (g.MaxPerUse is < 0) throw new InvalidArgumentException($"{name}: tối đa mỗi lần không hợp lệ.");
            }
            var serviceIds = gifts.Select(x => x.ServiceId).ToArray();
            if (await db.Set<DichVu>().CountAsync(x => serviceIds.Contains(x.Id), ct) != serviceIds.Length) throw new InvalidArgumentException("Dịch vụ tặng không tồn tại.");
        }
    }

    private async Task<List<object>> CampaignViewsAsync(IReadOnlyList<DotKhuyenMai> campaigns, CancellationToken ct)
    {
        var ids = campaigns.Select(x => x.Id).ToList();
        var offers = await db.ChinhSachGias.AsNoTracking().Include(x => x.ChiTiet).Include(x => x.QuaTang)
            .Where(x => x.DotKhuyenMaiId != null && ids.Contains(x.DotKhuyenMaiId.Value)).ToListAsync(ct);
        var offerIds = offers.Select(x => x.Id).ToList();
        var used = await PromotionRules.UsageCountsAsync(db, offerIds, ct);
        var usedPublic = await PromotionRules.UsageCountsAsync(db, offerIds, ct, excludeGiftVouchers: true);
        var discounts = (await (
            from night in db.GiaDemDatPhongs
            join detail in db.ChiTietDatPhongs on night.ChiTietDatPhongId equals detail.Id
            join booking in db.DatPhongs on detail.DatPhongId equals booking.Id
            where night.ChinhSachGiaId != null && offerIds.Contains(night.ChinhSachGiaId.Value) && booking.KhuyenMaiId == night.ChinhSachGiaId
                  && !PromotionRules.ReleasedBookingStatuses.Contains(booking.TrangThai)
            select new { Id = night.ChinhSachGiaId!.Value, night.TienDieuChinh }).ToListAsync(ct))
            .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => -g.Sum(x => x.TienDieuChinh));
        var giftsIssued = await db.Set<VoucherTang>().AsNoTracking().Where(x => offerIds.Contains(x.ChinhSachGiaId))
            .GroupBy(x => x.ChinhSachGiaId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var types = await db.LoaiPhongs.AsNoTracking().Select(x => new { x.Id, x.TenLoaiPhong }).ToDictionaryAsync(x => x.Id, x => x.TenLoaiPhong, ct);
        var services = await db.Set<DichVu>().AsNoTracking().Select(x => new { x.Id, x.TenDichVu, x.DonViTinh }).ToDictionaryAsync(x => x.Id, ct);
        var partnerIds = campaigns.Where(x => x.KhachHangId != null).Select(x => x.KhachHangId!.Value).Distinct().ToList();
        var partners = await db.KhachHangs.AsNoTracking().Where(x => partnerIds.Contains(x.Id))
            .Select(x => new { x.Id, x.HoTen, x.SoDienThoai }).ToDictionaryAsync(x => x.Id, ct);
        var today = HotelTime.Today;
        return campaigns.Select(c =>
        {
            var own = offers.Where(o => o.DotKhuyenMaiId == c.Id).OrderBy(o => Array.IndexOf(PromotionRules.Types, o.LoaiKhuyenMai)).ToList();
            var inDates = c.TuNgay <= today && c.DenNgay >= today;
            return (object)new
            {
                c.Id, Code = c.MaDot, Name = c.TenDot, From = c.TuNgay, To = c.DenNgay, Priority = c.MucUuTien, Description = c.MoTa, Status = c.TrangThai,
                // CONG_KHAI / NOI_BO; CustomerId: đợt dành riêng cho khách hàng (đối tác, công ty tour)
                Scope = c.PhamVi, ScopeName = c.PhamVi == PromotionRules.InternalScope ? "Nội bộ (chỉ tại quầy)" : "Công khai (web + quầy)",
                CustomerId = c.KhachHangId,
                CustomerName = c.KhachHangId is { } pid && partners.TryGetValue(pid, out var partner) ? partner.HoTen : null,
                CustomerPhone = c.KhachHangId is { } pid2 && partners.TryGetValue(pid2, out var partner2) ? partner2.SoDienThoai : null,
                Weekdays = c.ThuApDung.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(),
                // Tình trạng hôm nay: CHUA_BAT_DAU / DANG_CHAY / DA_KET_THUC / NGUNG_HOAT_DONG
                Phase = c.TrangThai != "HOAT_DONG" ? "NGUNG_HOAT_DONG" : c.TuNgay > today ? "CHUA_BAT_DAU" : c.DenNgay < today ? "DA_KET_THUC" : "DANG_CHAY",
                Types = own.Select(o => o.LoaiKhuyenMai).ToList(),
                UsedCount = own.Sum(o => used.GetValueOrDefault(o.Id)),
                DiscountTotal = Math.Max(0, own.Sum(o => discounts.GetValueOrDefault(o.Id))),
                Offers = own.Select(o => new
                {
                    o.Id, Type = o.LoaiKhuyenMai, TypeName = PromotionRules.TypeName(o.LoaiKhuyenMai), Status = o.TrangThai,
                    Running = o.TrangThai == "HOAT_DONG" && c.TrangThai == "HOAT_DONG" && inDates
                              && (o.SoLuotToiDa is null || usedPublic.GetValueOrDefault(o.Id) < o.SoLuotToiDa),
                    VoucherCode = o.MaVoucher, MinRooms = o.SoPhongToiThieu, MaxUses = o.SoLuotToiDa,
                    UsedCount = used.GetValueOrDefault(o.Id), UsedPublic = usedPublic.GetValueOrDefault(o.Id),
                    DiscountTotal = Math.Max(0, discounts.GetValueOrDefault(o.Id)),
                    GiftAfterNights = o.VoucherTangKhiOTuDem, GiftValidDays = o.HanVoucherTangNgay, GiftsIssued = giftsIssued.GetValueOrDefault(o.Id),
                    Lines = o.ChiTiet.OrderBy(d => types.GetValueOrDefault(d.LoaiPhongId)).Select(d => new
                    {
                        RoomTypeId = d.LoaiPhongId, RoomTypeName = types.GetValueOrDefault(d.LoaiPhongId) ?? $"#{d.LoaiPhongId}",
                        AdjustmentType = d.KieuDieuChinh, Value = d.GiaTri
                    }).ToList(),
                    Gifts = o.QuaTang.Select(g => new
                    {
                        g.Id, ServiceId = g.DichVuId, ServiceName = services.TryGetValue(g.DichVuId, out var s) ? s.TenDichVu : $"#{g.DichVuId}",
                        Unit = g.CachTinh, UnitName = PromotionRules.UnitName(g.CachTinh), Quantity = g.SoLuong, MaxPerUse = g.ToiDaMoiLan,
                        Text = PromotionGifts.RuleText(g, services.TryGetValue(g.DichVuId, out var s2) ? s2.DonViTinh : null)
                    }).ToList()
                }).ToList()
            };
        }).ToList();
    }

    private sealed record GiftView(long Id, string Code, long OfferId, long? CampaignId, string CampaignCode, string CampaignName, string Discount,
        long? CustomerId, string? CustomerName, string? CustomerPhone, long? SourceBookingId, string? SourceBookingCode, string Method, string? Reason,
        DateTime IssuedAt, DateOnly ExpiresOn, string? IssuedBy, long? UsedBookingId, string? UsedBookingCode, string Status, bool Transferable);

    private async Task<List<GiftView>> GiftViewsAsync(IQueryable<VoucherTang> query, CancellationToken ct)
    {
        var gifts = await query.OrderByDescending(x => x.Id).ToListAsync(ct);
        var policyIds = gifts.Select(x => x.ChinhSachGiaId).Distinct().ToList();
        var policies = await PromotionRules.LoadPolicyQuery(db).Where(x => policyIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var customerIds = gifts.Where(x => x.KhachHangId != null).Select(x => x.KhachHangId!.Value).Distinct().ToList();
        var customers = await db.KhachHangs.AsNoTracking().Where(x => customerIds.Contains(x.Id)).Select(x => new { x.Id, x.HoTen, x.SoDienThoai }).ToDictionaryAsync(x => x.Id, ct);
        var bookingIds = gifts.SelectMany(x => new[] { x.DatPhongNguonId, x.DatPhongSuDungId }).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var bookings = await db.DatPhongs.AsNoTracking().Where(x => bookingIds.Contains(x.Id)).Select(x => new { x.Id, x.MaDatPhong, x.TrangThai }).ToDictionaryAsync(x => x.Id, ct);
        var accountIds = gifts.Where(x => x.TaiKhoanTangId != null).Select(x => x.TaiKhoanTangId!.Value).Distinct().ToList();
        var accounts = await db.TaiKhoans.AsNoTracking().Where(x => accountIds.Contains(x.Id))
            .Select(x => new { x.Id, Name = x.NhanVien != null ? x.NhanVien.HoTen : (x.Email ?? x.SoDienThoai) }).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var today = HotelTime.Today;
        return gifts.Select(g =>
        {
            var p = policies.GetValueOrDefault(g.ChinhSachGiaId);
            var usedBooking = g.DatPhongSuDungId is { } ub ? bookings.GetValueOrDefault(ub) : null;
            var inUse = usedBooking is not null && !PromotionRules.ReleasedBookingStatuses.Contains(usedBooking.TrangThai);
            var status = g.TrangThai == "DA_THU_HOI" ? "DA_THU_HOI" : inUse ? "DA_DUNG" : g.HanDung < today ? "HET_HAN" : "CHUA_DUNG";
            var customer = g.KhachHangId is { } cid ? customers.GetValueOrDefault(cid) : null;
            return new GiftView(g.Id, g.MaVoucher, g.ChinhSachGiaId, p?.DotKhuyenMaiId, p?.DotKhuyenMai?.MaDot ?? "", p?.DotKhuyenMai?.TenDot ?? p?.TenChinhSach ?? "",
                p is null ? "" : PromotionMailer.DiscountText(p, g), g.KhachHangId, customer?.HoTen, customer?.SoDienThoai,
                g.DatPhongNguonId, g.DatPhongNguonId is { } sb ? bookings.GetValueOrDefault(sb)?.MaDatPhong : null, g.CachTang, g.LyDo,
                DateTime.SpecifyKind(g.NgayTang, DateTimeKind.Utc), g.HanDung, g.TaiKhoanTangId is { } a ? accounts.GetValueOrDefault(a) : null,
                inUse ? g.DatPhongSuDungId : null, inUse ? usedBooking!.MaDatPhong : null, status, g.ChoPhepChuyenNhuong);
        }).ToList();
    }
}
