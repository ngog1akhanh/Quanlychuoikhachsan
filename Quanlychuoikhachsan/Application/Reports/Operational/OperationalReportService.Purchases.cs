namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// [NH] Chi phí nhập hàng trong kỳ theo nhà cung cấp: chỉ phiếu nhập đã xác nhận (theo ngày xác nhận); bỏ phiếu nháp / đã hủy.
    /// Đây là tiền khách sạn CHI RA – tách riêng, không gộp vào doanh thu và không liên quan ca thu ngân.
    /// Thành tiền phiếu (Total) = tiền hàng (Goods) − chiết khấu (Discount) + thuế (Tax).
    /// </summary>
    /// <param name="warehouseId">null = mọi kho.</param>
    public async Task<PurchaseReport> PurchasesAsync(DateOnly from, DateOnly to, long? warehouseId, CancellationToken ct)
    {
        // [NH-B1] Khoảng ngày -> UTC
        var (start, end) = UtcRange(from, to);

        // [NH-B2] Đọc dữ liệu (DAL): phiếu nhập cộng theo nhà cung cấp + tên nhà cung cấp
        var rows = await data.LoadPurchasesBySupplierAsync(start, end, warehouseId, ct);
        var names = await data.LoadSupplierNamesAsync(rows.Select(x => x.SupplierId).ToList(), ct);

        // [NH-B3] Sắp xếp: nhà cung cấp chi nhiều nhất trước
        var suppliers = rows
            .OrderByDescending(x => x.Total)
            .Select(x => new SupplierPurchaseRow(
                x.SupplierId, names.GetValueOrDefault(x.SupplierId, $"NCC #{x.SupplierId}"),
                x.Orders, x.Goods, x.Discount, x.Tax, x.Total))
            .ToList();

        // [NH-B4] + [NH-B5] Cộng tổng cả kỳ, trả kết quả
        return new PurchaseReport(from, to, warehouseId,
            Orders: rows.Sum(x => x.Orders),
            Goods: rows.Sum(x => x.Goods),
            Discount: rows.Sum(x => x.Discount),
            Tax: rows.Sum(x => x.Tax),
            Total: rows.Sum(x => x.Total),
            Suppliers: suppliers);
    }
}
