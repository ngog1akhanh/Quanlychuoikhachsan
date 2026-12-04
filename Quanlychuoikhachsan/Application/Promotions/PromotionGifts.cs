using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Promotions;

/// <summary>Tình trạng một quà tặng của booking (hạn mức, đã dùng cả kỳ / hôm nay).</summary>
/// <param name="Unit">"lần" khi quà tính theo lần (có tối đa mỗi lần), ngược lại là đơn vị của dịch vụ (suất, kg...).</param>
public sealed record GiftStatus(long GiftId, long ServiceId, string ServiceName, string Rule, string Unit,
    decimal PerDay, decimal Total, decimal UsedTotal, decimal UsedToday, bool Daily, decimal? MaxPerUse);

/// <summary>
/// Quà tặng dịch vụ của khuyến mãi (phương án A): lễ tân ghi nhận dịch vụ như bình thường, hệ thống tự tính 0đ phần
/// còn trong hạn mức được tặng, phần vượt tính giá thường.
/// Hạn mức: MOI_BOOKING / MOI_PHONG / MOI_KHACH = cả kỳ ở; MOI_DEM / MOI_PHONG_MOI_DEM / MOI_KHACH_MOI_DEM = mỗi ngày
/// (không cộng dồn sang hôm sau, tổng cả kỳ tối đa = hạn mức ngày × số đêm).
/// Quà có "tối đa mỗi lần" (vd giặt ủi 3 kg): hạn mức tính theo lần, mỗi lần miễn phí tối đa chừng đó đơn vị.
/// </summary>
public static class PromotionGifts
{
    private sealed record Ctx(DatPhong Booking, List<QuaTangKhuyenMai> Gifts, int Rooms, int Guests, int Nights);

    private static async Task<Ctx?> LoadAsync(HotelDbContext db, long bookingId, CancellationToken ct)
    {
        var booking = await db.DatPhongs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == bookingId, ct);
        if (booking?.KhuyenMaiId is not { } policyId) return null;
        var gifts = await db.Set<QuaTangKhuyenMai>().AsNoTracking().Where(x => x.ChinhSachGiaId == policyId).ToListAsync(ct);
        if (gifts.Count == 0) return null;
        var details = await db.ChiTietDatPhongs.AsNoTracking().Where(x => x.DatPhongId == bookingId && x.TrangThai != "DA_HUY").ToListAsync(ct);
        var detailIds = details.Select(x => x.Id).ToList();
        var nights = await db.GiaDemDatPhongs.AsNoTracking().Where(x => detailIds.Contains(x.ChiTietDatPhongId)).Select(x => x.NgayLuuTru).Distinct().CountAsync(ct);
        var guests = details.Sum(x => x.SoNguoiLon + x.SoTreEm);
        if (guests == 0) guests = booking.SoNguoiLon + booking.SoTreEm;
        return new Ctx(booking, gifts, Math.Max(1, details.Count), Math.Max(1, guests), Math.Max(1, nights));
    }

    /// <summary>Quà tính theo phòng (mỗi phòng / mỗi phòng mỗi ngày).</summary>
    private static bool IsPerRoom(QuaTangKhuyenMai g) => g.CachTinh is "MOI_PHONG" or "MOI_PHONG_MOI_DEM";

    /// <param name="singleRoom">Tính hạn mức cho MỘT phòng (quà theo phòng của booking nhiều phòng, khi ghi nhận cho từng phòng).</param>
    private static (decimal PerDay, decimal Total, bool Daily) Limits(QuaTangKhuyenMai g, Ctx c, bool singleRoom = false)
    {
        var multiplier = g.CachTinh switch
        {
            "MOI_PHONG" or "MOI_PHONG_MOI_DEM" => singleRoom ? 1 : c.Rooms,
            "MOI_KHACH" or "MOI_KHACH_MOI_DEM" => c.Guests,
            _ => 1
        };
        var daily = g.CachTinh is "MOI_DEM" or "MOI_PHONG_MOI_DEM" or "MOI_KHACH_MOI_DEM";
        var perDay = g.SoLuong * multiplier;
        return (perDay, daily ? perDay * c.Nights : perDay, daily);
    }

    /// <summary>
    /// Đã dùng (tổng / trong ngày). Tính theo lần nếu quà có tối đa mỗi lần, ngược lại theo số lượng miễn phí.
    /// 05/12 (KM-07): đếm theo DỊCH VỤ của quà trong booking (các lần đã được miễn phí), không theo id dòng quà tặng –
    /// sửa đợt khuyến mãi không còn làm mất số quà khách đã dùng.
    /// roomId: chỉ đếm các lần của một phòng (quà tính theo phòng).
    /// </summary>
    private static async Task<(decimal Total, decimal Today)> UsedAsync(HotelDbContext db, QuaTangKhuyenMai g, long bookingId, DateOnly day,
        long? exceptUsageId, CancellationToken ct, long? roomId = null)
    {
        var rows = await db.Set<SuDungDichVu>().AsNoTracking()
            .Where(x => x.DatPhongId == bookingId && x.DichVuId == g.DichVuId && x.TrangThai != "DA_HUY" && x.SoLuongMienPhi > 0
                        && (exceptUsageId == null || x.Id != exceptUsageId) && (roomId == null || x.PhongId == roomId))
            .Select(x => new { x.ThoiGianYeuCau, x.SoLuongMienPhi }).ToListAsync(ct);
        decimal Measure(decimal free) => g.ToiDaMoiLan.HasValue ? 1 : free;
        return (rows.Sum(x => Measure(x.SoLuongMienPhi)),
                rows.Where(x => HotelTime.StayDate(x.ThoiGianYeuCau) == day).Sum(x => Measure(x.SoLuongMienPhi)));
    }

    /// <summary>Danh sách quà tặng của booking và mức đã dùng (khung chi tiết booking ở quầy, lịch sử khuyến mãi).</summary>
    public static async Task<IReadOnlyList<GiftStatus>> StatusAsync(HotelDbContext db, long bookingId, CancellationToken ct)
    {
        if (await LoadAsync(db, bookingId, ct) is not { } c) return [];
        var serviceIds = c.Gifts.Select(x => x.DichVuId).ToList();
        var services = await db.Set<DichVu>().AsNoTracking().Where(x => serviceIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var today = HotelTime.Today;
        var result = new List<GiftStatus>();
        foreach (var g in c.Gifts)
        {
            var (perDay, total, daily) = Limits(g, c);
            var (usedTotal, usedToday) = await UsedAsync(db, g, bookingId, today, null, ct);
            var service = services.GetValueOrDefault(g.DichVuId);
            result.Add(new GiftStatus(g.Id, g.DichVuId, service?.TenDichVu ?? $"Dịch vụ #{g.DichVuId}", RuleText(g, service?.DonViTinh),
                g.ToiDaMoiLan.HasValue ? "lần" : service?.DonViTinh ?? "", perDay, total, usedTotal, usedToday, daily, g.ToiDaMoiLan));
        }
        return result;
    }

    public static string RuleText(QuaTangKhuyenMai g, string? serviceUnit)
    {
        var unit = g.ToiDaMoiLan.HasValue ? "lần" : string.IsNullOrWhiteSpace(serviceUnit) ? "" : serviceUnit;
        var text = $"{g.SoLuong:0.##} {unit} / {PromotionRules.UnitName(g.CachTinh)}".Replace("  ", " ");
        return g.ToiDaMoiLan is { } max ? $"{text}, tối đa {max:0.##} {serviceUnit} mỗi lần" : text;
    }

    /// <summary>
    /// Tính phần miễn phí cho một lần dùng dịch vụ (row chưa lưu hoặc đang sửa): đặt QuaTangKhuyenMaiId, SoLuongMienPhi,
    /// TienMienPhi và trừ vào ThanhTien. Không có quà phù hợp thì giữ nguyên giá thường.
    /// </summary>
    public static async Task ApplyAsync(HotelDbContext db, SuDungDichVu row, CancellationToken ct)
    {
        row.QuaTangKhuyenMaiId = null; row.SoLuongMienPhi = 0; row.TienMienPhi = 0;
        row.ThanhTien = Input.Round(row.SoLuong * row.DonGia);
        if (await LoadAsync(db, row.DatPhongId, ct) is not { } c) return;
        var g = c.Gifts.FirstOrDefault(x => x.DichVuId == row.DichVuId);
        if (g is null) return;
        // 05/12 (Q-06): quà tính theo phòng của booking nhiều phòng → hạn mức riêng từng phòng, phải chọn phòng khi ghi nhận.
        var perRoom = IsPerRoom(g) && c.Rooms > 1;
        if (perRoom && row.PhongId is null)
            throw new InvalidArgumentException("Booking có nhiều phòng và quà tặng tính theo từng phòng: hãy chọn phòng sử dụng dịch vụ.");
        var (perDay, total, daily) = Limits(g, c, perRoom);
        var day = HotelTime.StayDate(row.ThoiGianYeuCau);
        var (usedTotal, usedToday) = await UsedAsync(db, g, row.DatPhongId, day, row.Id == 0 ? null : row.Id, ct, perRoom ? row.PhongId : null);
        var remaining = total - usedTotal;
        if (daily) remaining = Math.Min(remaining, perDay - usedToday);
        if (remaining <= 0) return;
        var free = g.ToiDaMoiLan is { } max
            ? (remaining >= 1 ? Math.Min(row.SoLuong, max) : 0)
            : Math.Min(row.SoLuong, Math.Floor(remaining * 100) / 100);
        if (free <= 0) return;
        row.QuaTangKhuyenMaiId = g.Id;
        row.SoLuongMienPhi = free;
        row.TienMienPhi = Math.Min(row.ThanhTien, Input.Round(free * row.DonGia));
        row.ThanhTien -= row.TienMienPhi;
    }
}
