using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Promotions;

/// <summary>Khuyến mãi khách đã chọn cho booking: một hình thức (id chinh_sach_gia), kèm voucher tặng nếu dùng mã riêng.</summary>
/// <param name="GiftUntil">Voucher tặng: các đêm đến hết ngày này được giảm (không phụ thuộc ngày của đợt).</param>
public sealed record PromotionChoice(long PolicyId, long? GiftVoucherId = null, DateOnly? GiftUntil = null);

/// <summary>
/// Quy tắc mục Khuyến mãi theo đợt (03/12/2026).
///  - Đợt khuyến mãi (dot_khuyen_mai) có tối đa 3 hình thức (chinh_sach_gia.loai_khuyen_mai):
///      UU_DAI   : khách chọn khi đặt; có thể kèm quà tặng dịch vụ.
///      VOUCHER  : khách nhập mã (mã chung của đợt hoặc mã voucher tặng riêng); chỉ giảm giá.
///      DON_NHOM : khách chọn khi booking có từ SoPhongToiThieu phòng; có thể kèm quà tặng dịch vụ.
///  - Mỗi booking tối đa MỘT hình thức (dat_phong.khuyen_mai_id). Không có hình thức nào tự áp dụng.
///  - Hình thức áp dụng được khi: hình thức bật, đợt bật, trong ngày/thứ của đợt, còn lượt.
///  - Một lượt = một booking chọn hình thức, trừ booking đã hủy / hết hạn giữ chỗ / no-show.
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

    public static string NormalizeVoucher(string code) => code.Trim().ToUpperInvariant();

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
    public static async Task<(ChinhSachGia Policy, VoucherTang? Gift)> FindVoucherAsync(HotelDbContext db, string code, CancellationToken ct)
    {
        var normalized = NormalizeVoucher(code);
        if (normalized.Length == 0 || normalized.Length > 60) throw new InvalidArgumentException("Mã voucher không hợp lệ.");
        var policy = await LoadPolicyQuery(db).SingleOrDefaultAsync(x => x.MaVoucher == normalized && x.LoaiKhuyenMai == Voucher, ct);
        if (policy is not null)
        {
            if (!IsOpen(policy)) throw new InvalidArgumentException($"Mã voucher \"{normalized}\" đã ngừng áp dụng.");
            return (policy, null);
        }
        var gift = await db.Set<VoucherTang>().AsNoTracking().SingleOrDefaultAsync(x => x.MaVoucher == normalized, ct)
            ?? throw new InvalidArgumentException($"Mã voucher \"{normalized}\" không tồn tại.");
        if (await GiftProblemAsync(db, gift, ct) is { } problem) throw new InvalidArgumentException(problem);
        policy = await LoadPolicyQuery(db).SingleAsync(x => x.Id == gift.ChinhSachGiaId, ct);
        return (policy, gift);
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
    public static async Task<VoucherTang> NewGiftAsync(HotelDbContext db, ChinhSachGia voucherPolicy, long? customerId, long? sourceBookingId,
        string method, string? reason, long? accountId, int days, CancellationToken ct)
    {
        if (voucherPolicy.LoaiKhuyenMai != Voucher) throw new InvalidArgumentException("Chỉ tặng được hình thức Voucher của đợt khuyến mãi.");
        if (days is < 1 or > 3650) throw new InvalidArgumentException("Hạn dùng voucher từ 1 đến 3650 ngày.");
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
            TaiKhoanTangId = accountId,
            TrangThai = "HOAT_DONG"
        };
        db.Add(gift);
        return gift;
    }
}
