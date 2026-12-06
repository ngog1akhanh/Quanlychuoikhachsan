using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Promotions;

/// <summary>Khuyến mãi khách đã chọn cho booking: một hình thức (id chinh_sach_gia), kèm voucher tặng nếu dùng mã riêng.</summary>
/// <param name="GiftUntil">Voucher tặng: các đêm đến hết ngày này được giảm (không phụ thuộc ngày của đợt).</param>
/// <param name="GiftAdjustType">Mức giảm riêng của voucher tặng (GIAM_% / GIAM_TIEN mỗi đêm); null = theo mức của hình thức.</param>
public sealed record PromotionChoice(long PolicyId, long? GiftVoucherId = null, DateOnly? GiftUntil = null,
    string? GiftAdjustType = null, decimal? GiftAdjustValue = null);

/// <summary>
/// Quy tắc mục Khuyến mãi theo đợt (03/12/2026).
///  - Đợt khuyến mãi (dot_khuyen_mai) có tối đa 3 hình thức (chinh_sach_gia.loai_khuyen_mai):
///      UU_DAI   : khách chọn khi đặt; có thể kèm quà tặng dịch vụ.
///      VOUCHER  : khách nhập mã (mã chung của đợt hoặc mã voucher tặng riêng); chỉ giảm giá.
///      DON_NHOM : khách chọn khi booking có từ SoPhongToiThieu phòng; có thể kèm quà tặng dịch vụ.
///  - Mỗi booking tối đa MỘT hình thức (dat_phong.khuyen_mai_id). Không có hình thức nào tự áp dụng.
///  - Hình thức áp dụng được khi: hình thức bật, đợt bật, trong ngày/thứ của đợt, còn lượt.
///  - Một lượt = một booking chọn hình thức, trừ booking đã hủy / hết hạn giữ chỗ / no-show.
///  - Phạm vi đợt: CONG_KHAI (web + quầy) hoặc NOI_BO (chỉ tại quầy, không hiện trên web). Đợt gắn khách hàng
///    (hợp đồng công ty tour) chỉ áp dụng cho booking của khách đó. Voucher tặng riêng dùng được ở mọi kênh.
///  - Voucher tặng (05/12/2026): mặc định nằm trong "ví" của khách được tặng – chỉ booking của đúng khách đó dùng được
///    (web: đăng nhập đúng tài khoản; quầy: chọn đúng khách). Voucher đánh dấu "cho phép chuyển nhượng" thì ai có mã cũng dùng.
///    Giới hạn lượt của voucher chỉ tính mã chung (voucher tặng có hạn dùng riêng, mỗi mã 1 lần).
/// Chính sách có loai_khuyen_mai = null là giá theo mùa / ngày lễ (tab Giá phòng), luôn tự áp dụng.
/// </summary>
public static class PromotionRules
{
    public const string Offer = "UU_DAI";
    public const string Voucher = "VOUCHER";
    public const string Group = "DON_NHOM";
    public static readonly string[] Types = [Offer, Voucher, Group];
    public static readonly string[] DiscountAdjustments = ["GIAM_%", "GIAM_TIEN"];
    public static readonly string[] GiftUnits = ["MOI_BOOKING", "MOI_PHONG", "MOI_KHACH", "MOI_DEM", "MOI_PHONG_MOI_DEM", "MOI_KHACH_MOI_DEM"];
    /// <summary>Booking ở các trạng thái này không tính là đã dùng khuyến mãi (trả lại lượt / voucher tặng dùng lại được).</summary>
    public static readonly string[] ReleasedBookingStatuses = ["DA_HUY", "HET_HAN", "NO_SHOW"];

    /// <summary>
    /// Trạng thái HIỂN THỊ của voucher tặng: DA_THU_HOI / DA_DUNG / HET_HAN / CHUA_DUNG.
    /// Cột voucher_tang.trang_thai chỉ lưu trạng thái quản lý (HOAT_DONG / DA_THU_HOI); "đã dùng" và "hết hạn" luôn tính lại
    /// từ booking đang dùng voucher và hạn dùng, nên booking bị hủy / hết hạn giữ chỗ / không đến thì voucher tự rảnh lại.
    /// </summary>
    public static string GiftDisplayStatus(string giftStatus, DateOnly expiresOn, string? usedBookingStatus, DateOnly today)
    {
        if (giftStatus == "DA_THU_HOI") return "DA_THU_HOI";
        if (usedBookingStatus is not null && !ReleasedBookingStatuses.Contains(usedBookingStatus)) return "DA_DUNG";
        return expiresOn < today ? "HET_HAN" : "CHUA_DUNG";
    }

    public const string PublicScope = "CONG_KHAI";
    public const string InternalScope = "NOI_BO";
    public static readonly string[] Scopes = [PublicScope, InternalScope];

    public static string NormalizeVoucher(string code) => code.Trim().ToUpperInvariant();

    /// <summary>Hình thức khách tự chọn được trên web: không thuộc đợt, hoặc đợt công khai và không dành riêng cho khách nào.</summary>
    public static bool IsPublic(ChinhSachGia policy)
        => policy.DotKhuyenMai is null || (policy.DotKhuyenMai.PhamVi == PublicScope && policy.DotKhuyenMai.KhachHangId is null);

    /// <summary>
    /// Kiểm tra phạm vi đợt: đợt nội bộ chỉ áp dụng tại quầy; đợt gắn khách hàng chỉ cho đúng khách đó.
    /// customerId null (báo giá khi chưa chọn khách) với đợt gắn khách hàng: báo cần chọn khách.
    /// </summary>
    public static void EnsureScope(ChinhSachGia policy, long? customerId, bool internalAllowed)
    {
        var campaign = policy.DotKhuyenMai;
        if (campaign is null) return;
        if (campaign.PhamVi == InternalScope && !internalAllowed)
            throw new InvalidArgumentException("Khuyến mãi không tồn tại.");
        if (campaign.KhachHangId is { } only && only != customerId)
            throw new InvalidArgumentException(customerId is null
                ? $"\"{campaign.TenDot}\" là giá hợp đồng riêng: hãy chọn khách hàng (đối tác) trước."
                : $"\"{campaign.TenDot}\" là giá hợp đồng của khách hàng khác, không áp dụng cho khách này.");
    }

    /// <summary>Kiểm tra mức giảm riêng của voucher tặng (cả hai null = theo mức của đợt).</summary>
    public static void ValidateGiftDiscount(string? type, decimal? value)
    {
        if (type is null && value is null) return;
        if (type is null || value is null) throw new InvalidArgumentException("Nhập đủ kiểu giảm và mức giảm riêng của voucher (hoặc để trống cả hai).");
        Input.OneOf(type, DiscountAdjustments);
        if (value <= 0) throw new InvalidArgumentException("Mức giảm riêng phải lớn hơn 0.");
        if (type == "GIAM_%" && value > 100) throw new InvalidArgumentException("Giảm theo % tối đa 100.");
        if (type == "GIAM_TIEN" && value > 100_000_000) throw new InvalidArgumentException("Mức giảm tiền quá lớn.");
    }

    public static string TypeName(string? type) => type switch { Offer => "Ưu đãi", Voucher => "Voucher", Group => "Đơn nhóm", _ => "Khuyến mãi" };

    public static string UnitName(string unit) => unit switch
    {
        "MOI_BOOKING" => "mỗi booking",
        "MOI_PHONG" => "mỗi phòng",
        "MOI_KHACH" => "mỗi khách",
        "MOI_DEM" => "mỗi ngày",
        "MOI_PHONG_MOI_DEM" => "mỗi phòng mỗi ngày",
        "MOI_KHACH_MOI_DEM" => "mỗi khách mỗi ngày",
        _ => unit
    };

    /// <summary>Hình thức đang mở: hình thức bật và đợt (nếu có) bật.</summary>
    public static bool IsOpen(ChinhSachGia policy)
        => policy.TrangThai == "HOAT_DONG" && (policy.DotKhuyenMai is null || policy.DotKhuyenMai.TrangThai == "HOAT_DONG");

    /// <summary>Số booking đã chọn từng hình thức. excludeGiftVouchers: không tính booking dùng voucher tặng (cho giới hạn lượt mã chung).</summary>
    public static async Task<Dictionary<long, int>> UsageCountsAsync(HotelDbContext db, IReadOnlyCollection<long>? policyIds, CancellationToken ct,
        bool excludeGiftVouchers = false)
    {
        var query = db.DatPhongs.AsNoTracking().Where(x => x.KhuyenMaiId != null && !ReleasedBookingStatuses.Contains(x.TrangThai));
        if (excludeGiftVouchers) query = query.Where(x => x.VoucherTangId == null);
        if (policyIds is not null)
        {
            var ids = policyIds.ToList();
            query = query.Where(x => ids.Contains(x.KhuyenMaiId!.Value));
        }
        var rows = await query.GroupBy(x => x.KhuyenMaiId!.Value).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync(ct);
        return rows.ToDictionary(x => x.Id, x => x.Count);
    }

    /// <summary>Báo lỗi khi hình thức đã hết lượt (SoLuotToiDa). Voucher: chỉ tính lượt dùng mã chung.</summary>
    public static async Task EnsureQuotaAsync(HotelDbContext db, ChinhSachGia policy, CancellationToken ct)
    {
        if (policy.SoLuotToiDa is not { } limit) return;
        var used = (await UsageCountsAsync(db, [policy.Id], ct, excludeGiftVouchers: policy.LoaiKhuyenMai == Voucher)).GetValueOrDefault(policy.Id);
        if (used >= limit) throw new InvalidArgumentException($"Khuyến mãi \"{policy.TenChinhSach}\" đã hết lượt sử dụng ({used}/{limit}).");
    }

    /// <summary>Voucher tặng còn dùng được: chưa thu hồi, còn hạn, chưa gắn với booking nào đang hiệu lực (trừ booking đang xét).</summary>
    public static async Task<string?> GiftProblemAsync(HotelDbContext db, VoucherTang gift, CancellationToken ct, long? exceptBookingId = null)
    {
        if (gift.TrangThai != "HOAT_DONG") return $"Voucher {gift.MaVoucher} đã bị thu hồi.";
        if (gift.HanDung < HotelTime.Today) return $"Voucher {gift.MaVoucher} đã hết hạn ngày {gift.HanDung:dd/MM/yyyy}.";
        if (gift.DatPhongSuDungId is { } used && used != exceptBookingId
            && await db.DatPhongs.AnyAsync(x => x.Id == used && !ReleasedBookingStatuses.Contains(x.TrangThai), ct))
            return $"Voucher {gift.MaVoucher} đã được dùng cho một booking khác.";
        return null;
    }

    /// <summary>
    /// Tìm voucher theo mã (không phân biệt hoa thường): mã chung của hình thức Voucher, hoặc mã voucher tặng riêng.
    /// Trả về hình thức Voucher (kèm đợt, thứ, mức giảm) và voucher tặng nếu là mã riêng.
    /// </summary>
    /// <param name="internalAllowed">Đặt tại quầy: được dùng cả mã chung của đợt nội bộ.</param>
    public static async Task<(ChinhSachGia Policy, VoucherTang? Gift)> FindVoucherAsync(HotelDbContext db, string code, CancellationToken ct,
        bool internalAllowed = true, long? customerId = null)
    {
        var normalized = NormalizeVoucher(code);
        if (normalized.Length == 0 || normalized.Length > 60) throw new InvalidArgumentException("Mã voucher không hợp lệ.");
        var policy = await LoadPolicyQuery(db).SingleOrDefaultAsync(x => x.MaVoucher == normalized && x.LoaiKhuyenMai == Voucher, ct);
        if (policy is not null && (internalAllowed || IsPublic(policy)))
        {
            if (!IsOpen(policy)) throw new InvalidArgumentException($"Mã voucher \"{normalized}\" đã ngừng áp dụng.");
            EnsureScope(policy, customerId, internalAllowed);
            return (policy, null);
        }
        if (policy is not null) throw new InvalidArgumentException($"Mã voucher \"{normalized}\" không tồn tại.");
        var gift = await db.Set<VoucherTang>().AsNoTracking().SingleOrDefaultAsync(x => x.MaVoucher == normalized, ct)
            ?? throw new InvalidArgumentException($"Mã voucher \"{normalized}\" không tồn tại.");
        if (await GiftProblemAsync(db, gift, ct) is { } problem) throw new InvalidArgumentException(problem);
        EnsureGiftOwner(gift, customerId);
        policy = await LoadPolicyQuery(db).SingleAsync(x => x.Id == gift.ChinhSachGiaId, ct);
        return (policy, gift);
    }

    /// <summary>
    /// Voucher không cho chuyển nhượng chỉ dùng cho booking của đúng khách được tặng.
    /// customerId null = báo giá trên web khi chưa đăng nhập.
    /// </summary>
    public static void EnsureGiftOwner(VoucherTang gift, long? customerId)
    {
        if (gift.ChoPhepChuyenNhuong || gift.KhachHangId is not { } owner || owner == customerId) return;
        throw new InvalidArgumentException(customerId is null
            ? $"Voucher {gift.MaVoucher} chỉ dành cho khách được tặng: hãy đăng nhập bằng tài khoản đã nhận voucher (hoặc chọn đúng khách khi đặt tại quầy)."
            : $"Voucher {gift.MaVoucher} chỉ dành cho khách được tặng, không dùng được cho khách này.");
    }

    /// <summary>Voucher trong ví của khách còn dùng được (chưa dùng, còn hạn, chưa thu hồi) – để khách / lễ tân chọn khi đặt phòng.</summary>
    public static async Task<List<VoucherTang>> WalletAsync(HotelDbContext db, long customerId, CancellationToken ct)
    {
        var today = HotelTime.Today;
        var gifts = await db.Set<VoucherTang>().AsNoTracking()
            .Where(x => x.KhachHangId == customerId && x.TrangThai == "HOAT_DONG" && x.HanDung >= today)
            .OrderBy(x => x.HanDung).ToListAsync(ct);
        var usedIds = gifts.Where(x => x.DatPhongSuDungId != null).Select(x => x.DatPhongSuDungId!.Value).ToList();
        var busy = await db.DatPhongs.AsNoTracking().Where(x => usedIds.Contains(x.Id) && !ReleasedBookingStatuses.Contains(x.TrangThai))
            .Select(x => x.Id).ToListAsync(ct);
        return gifts.Where(x => x.DatPhongSuDungId is not { } b || !busy.Contains(b)).ToList();
    }

    public static IQueryable<ChinhSachGia> LoadPolicyQuery(HotelDbContext db)
        => db.ChinhSachGias.AsNoTracking().Include(x => x.CacThuApDung).Include(x => x.ChiTiet).Include(x => x.DotKhuyenMai);

    /// <summary>Sinh mã voucher tặng duy nhất dạng TIENTO-XXXXX (bỏ chữ dễ nhầm O/0, I/1).</summary>
    public static async Task<string> NewGiftCodeAsync(HotelDbContext db, string prefix, CancellationToken ct)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var head = new string(NormalizeVoucher(prefix).Where(c => char.IsAsciiLetterOrDigit(c) || c == '_').Take(20).ToArray());
        if (head.Length == 0) head = "VC";
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var tail = new string(Enumerable.Range(0, 5).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray());
            var code = $"{head}-{tail}";
            if (!await db.Set<VoucherTang>().AnyAsync(x => x.MaVoucher == code, ct) && !await db.ChinhSachGias.AnyAsync(x => x.MaVoucher == code, ct))
                return code;
        }
        throw new InvalidOperationException("Không sinh được mã voucher duy nhất.");
    }

    /// <summary>Tạo một voucher tặng (chưa SaveChanges). days: hạn dùng tính từ hôm nay.</summary>
    /// <param name="adjustType">Mức giảm riêng của voucher (GIAM_% / GIAM_TIEN mỗi đêm); null = theo mức của hình thức Voucher.</param>
    /// <param name="transferable">true = voucher trao tay, ai có mã cũng dùng được; false = chỉ khách được tặng dùng (mặc định).</param>
    public static async Task<VoucherTang> NewGiftAsync(HotelDbContext db, ChinhSachGia voucherPolicy, long? customerId, long? sourceBookingId,
        string method, string? reason, long? accountId, int days, CancellationToken ct, string? adjustType = null, decimal? adjustValue = null,
        bool transferable = false)
    {
        if (voucherPolicy.LoaiKhuyenMai != Voucher) throw new InvalidArgumentException("Chỉ tặng được hình thức Voucher của đợt khuyến mãi.");
        if (days is < 1 or > 3650) throw new InvalidArgumentException("Hạn dùng voucher từ 1 đến 3650 ngày.");
        ValidateGiftDiscount(adjustType, adjustValue);
        var prefix = voucherPolicy.MaVoucher ?? voucherPolicy.DotKhuyenMai?.MaDot ?? voucherPolicy.MaChinhSach;
        var gift = new VoucherTang
        {
            MaVoucher = await NewGiftCodeAsync(db, prefix, ct),
            ChinhSachGiaId = voucherPolicy.Id,
            KhachHangId = customerId,
            DatPhongNguonId = sourceBookingId,
            CachTang = method,
            LyDo = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            NgayTang = DateTime.UtcNow,
            HanDung = HotelTime.Today.AddDays(days),
            KieuGiam = adjustType,
            GiaTriGiam = adjustValue,
            TaiKhoanTangId = accountId,
            TrangThai = "HOAT_DONG",
            // Không gắn khách thì bắt buộc là voucher dùng chung (ai có mã cũng dùng được).
            ChoPhepChuyenNhuong = transferable || customerId is null
        };
        db.Add(gift);
        return gift;
    }
}
