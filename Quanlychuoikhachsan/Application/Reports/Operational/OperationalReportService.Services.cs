using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// Doanh thu từng dịch vụ: các lượt sử dụng đã phục vụ xong trong kỳ, sắp xếp theo thành tiền giảm dần.
    /// Bỏ lượt dùng thuộc hóa đơn dịch vụ đã hủy – khớp với báo cáo doanh thu (cũng loại hóa đơn DA_HUY).
    /// </summary>
    public async Task<IReadOnlyList<ServiceUsageRow>> ServicesAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (start, end) = UtcRange(from, to);

        var rows = await (
            from usage in db.Set<SuDungDichVu>()
            join service in db.Set<DichVu>() on usage.DichVuId equals service.Id
            where usage.TrangThai == ReportStatus.ServiceDone
                && usage.ThoiGianPhucVu >= start && usage.ThoiGianPhucVu < end
                // Lượt dùng KHÔNG nằm trong hóa đơn dịch vụ đã hủy
                && !db.Set<ChiTietHoaDonDichVu>().Any(l => l.SuDungDichVuId == usage.Id
                    && db.Set<HoaDonDichVu>().Any(i => i.Id == l.HoaDonDichVuId && i.TrangThai == ReportStatus.InvoiceCancelled))
            group usage by new { service.Id, service.TenDichVu } into g
            orderby g.Sum(x => x.ThanhTien) descending
            select new { g.Key.Id, Name = g.Key.TenDichVu, Requests = g.Count(), Quantity = g.Sum(x => x.SoLuong), Amount = g.Sum(x => x.ThanhTien) })
            .ToListAsync(ct);

        return rows.Select(x => new ServiceUsageRow(x.Id, x.Name, x.Requests, x.Quantity, x.Amount)).ToList();
    }
}
