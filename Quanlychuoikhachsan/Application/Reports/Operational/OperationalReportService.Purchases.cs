using Microsoft.EntityFrameworkCore;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// Chi phí nhập hàng trong kỳ theo nhà cung cấp: chỉ phiếu nhập đã xác nhận (theo ngày xác nhận); bỏ phiếu nháp / đã hủy.
    /// Đây là tiền khách sạn CHI RA – tách riêng, không gộp vào doanh thu và không liên quan ca thu ngân.
    /// Thành tiền phiếu (Total) = tiền hàng (Goods) − chiết khấu (Discount) + thuế (Tax).
    /// </summary>
    /// <param name="warehouseId">null = mọi kho.</param>
    public async Task<PurchaseReport> PurchasesAsync(DateOnly from, DateOnly to, long? warehouseId, CancellationToken ct)
    {
        var (start, end) = UtcRange(from, to);

        // B1. Cộng phiếu nhập theo nhà cung cấp
        var rows = await db.PhieuNhaps.AsNoTracking()
            .Where(x => x.TrangThai == ReportStatus.PurchaseConfirmed && x.XacNhanLuc >= start && x.XacNhanLuc < end)
            .Where(x => !warehouseId.HasValue || x.KhoId == warehouseId)
            .GroupBy(x => x.NhaCungCapId)
            .Select(g => new
            {
                SupplierId = g.Key,
                Orders = g.Count(),
                Goods = g.Sum(x => x.TongTienHang),
                Discount = g.Sum(x => x.ChietKhau),
                Tax = g.Sum(x => x.TienThue),
                Total = g.Sum(x => x.TongThanhToan)
            })
            .ToListAsync(ct);

        // B2. Tên nhà cung cấp
        var ids = rows.Select(x => x.SupplierId).ToList();
        var names = await db.NhaCungCaps.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.TenNhaCungCap, ct);

        // B3. Danh sách nhà cung cấp, chi nhiều nhất trước
        var suppliers = rows
            .OrderByDescending(x => x.Total)
            .Select(x => new SupplierPurchaseRow(
                x.SupplierId, names.GetValueOrDefault(x.SupplierId, $"NCC #{x.SupplierId}"),
                x.Orders, x.Goods, x.Discount, x.Tax, x.Total))
            .ToList();

        // B4. Tổng cả kỳ
        return new PurchaseReport(from, to, warehouseId,
            Orders: rows.Sum(x => x.Orders),
            Goods: rows.Sum(x => x.Goods),
            Discount: rows.Sum(x => x.Discount),
            Tax: rows.Sum(x => x.Tax),
            Total: rows.Sum(x => x.Total),
            Suppliers: suppliers);
    }
}
