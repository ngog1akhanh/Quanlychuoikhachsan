using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// 3. Doanh thu theo sản phẩm: từng dịch vụ và từng loại phòng, theo năm (hoặc quý / tháng).
    /// Loại phòng tính từ dòng TIEN_PHONG của hóa đơn phòng (1 dòng = 1 đêm, đơn vị "đêm").
    /// </summary>
    public async Task<ProductStats> ByProductAsync(int fromYear, int toYear, CancellationToken ct, string groupBy = "year", int months = 0, PeriodOptions? options = null)
    {
        // B1. Chuẩn hóa khoảng thống kê (mặc định gộp theo năm)
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "year", "quarter", "month");
        DateTime start = scope.Start, end = scope.End;
        var labels = scope.Periods.ToDictionary(x => x.Key, x => x.Label);
        var order = scope.Periods.Select((p, i) => (p.Key, i)).ToDictionary(x => x.Key, x => x.i);

        // B2. Dịch vụ: dòng hóa đơn dịch vụ -> lần sử dụng -> danh mục dịch vụ
        var serviceLines = await (
            from line in db.Set<ChiTietHoaDonDichVu>()
            join inv in db.Set<HoaDonDichVu>() on line.HoaDonDichVuId equals inv.Id
            join use in db.Set<SuDungDichVu>() on line.SuDungDichVuId equals use.Id
            join svc in db.Set<DichVu>() on use.DichVuId equals svc.Id
            where inv.TrangThai != ReportStatus.InvoiceDraft && inv.TrangThai != ReportStatus.InvoiceCancelled
                && inv.NgayLap >= start && inv.NgayLap < end
            select new { inv.NgayLap, svc.Id, svc.TenDichVu, svc.DonViTinh, use.SoLuong, line.ThanhTien })
            .AsNoTracking()
            .ToListAsync(ct);

        // B3. Loại phòng: dòng TIEN_PHONG -> chi tiết đặt phòng -> phòng -> loại phòng
        var roomLines = await (
            from line in db.ChiTietHoaDonPhongs
            join inv in db.HoaDonPhongs on line.HoaDonPhongId equals inv.Id
            join detail in db.ChiTietDatPhongs on line.ChiTietDatPhongId equals (long?)detail.Id
            join room in db.Phongs on detail.PhongId equals room.Id
            join type in db.LoaiPhongs on room.LoaiPhongId equals type.Id
            where line.LoaiDong == ReportStatus.LineRoomCharge
                && inv.TrangThai != ReportStatus.InvoiceDraft && inv.TrangThai != ReportStatus.InvoiceCancelled
                && inv.NgayLap >= start && inv.NgayLap < end
            select new { inv.NgayLap, type.Id, type.TenLoaiPhong, line.SoLuong, line.ThanhTien })
            .AsNoTracking()
            .ToListAsync(ct);

        // B4. Gộp dịch vụ theo (kỳ, dịch vụ)
        var services = serviceLines
            .Select(x => new { Local = HotelTime.Local(x.NgayLap), x.Id, x.TenDichVu, x.DonViTinh, x.SoLuong, x.ThanhTien })
            .Where(x => scope.Keep(x.Local))
            .GroupBy(x => (Period: ReportPeriods.Key(x.Local, scope.GroupBy), Year: x.Local.Year, x.Id, x.TenDichVu, x.DonViTinh))
            .Select(g => (g.Key.Period, Row: new ProductYearRow(
                g.Key.Year, ReportStatus.ProductService, g.Key.Id, g.Key.TenDichVu, g.Key.DonViTinh,
                g.Sum(x => x.SoLuong), g.Sum(x => x.ThanhTien))));

        // B5. Gộp loại phòng theo (kỳ, loại phòng)
        var rooms = roomLines
            .Select(x => new { Local = HotelTime.Local(x.NgayLap), x.Id, x.TenLoaiPhong, x.SoLuong, x.ThanhTien })
            .Where(x => scope.Keep(x.Local))
            .GroupBy(x => (Period: ReportPeriods.Key(x.Local, scope.GroupBy), Year: x.Local.Year, x.Id, x.TenLoaiPhong))
            .Select(g => (g.Key.Period, Row: new ProductYearRow(
                g.Key.Year, ReportStatus.ProductRoomType, g.Key.Id, g.Key.TenLoaiPhong, "đêm",
                g.Sum(x => x.SoLuong), g.Sum(x => x.ThanhTien))));

        // B6. Ghép 2 danh sách, gắn nhãn kỳ, sắp xếp: kỳ mới trước -> loại -> tiền giảm dần
        var rows = services.Concat(rooms)
            .Where(x => labels.ContainsKey(x.Period))
            .Select(x => x.Row with { Period = x.Period, Label = labels[x.Period] })
            .OrderByDescending(x => order[x.Period])
            .ThenBy(x => x.Kind)
            .ThenByDescending(x => x.Amount)
            .ToList();

        // B7. Trả kết quả
        var years = Enumerable.Range(scope.FromYear, scope.ToYear - scope.FromYear + 1).ToList();
        var serviceTotal = rows.Where(x => x.Kind == ReportStatus.ProductService).Sum(x => x.Amount);
        var roomTotal = rows.Where(x => x.Kind == ReportStatus.ProductRoomType).Sum(x => x.Amount);
        var periodLabels = scope.Periods.Select(x => x.Label).ToList();
        return new ProductStats(scope.FromYear, scope.ToYear, years, serviceTotal, roomTotal, rows,
            scope.GroupBy, periodLabels, scope.Months);
    }
}
