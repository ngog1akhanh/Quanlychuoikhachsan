using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// [KHO] Nhập – xuất – tồn của mọi mặt hàng trong một kho:
    ///  Tồn đầu = Σ giao dịch trước kỳ; Nhập = Σ giao dịch dương trong kỳ; Xuất = Σ |giao dịch âm| trong kỳ;
    ///  Tồn cuối = Σ mọi giao dịch đến hết kỳ = Tồn đầu + Nhập − Xuất.
    /// </summary>
    public async Task<IReadOnlyList<InventoryReportRow>> InventoryAsync(DateOnly from, DateOnly to, long warehouseId, CancellationToken ct)
    {
        // [KHO-B1] Kiểm tra khoảng ngày + kho, đổi sang UTC
        Input.ReportRange(from, to);
        if (!await data.WarehouseExistsAsync(warehouseId, ct)) throw new ResourceNotFoundException("Không tìm thấy kho.");
        var (start, end) = UtcRange(from, to);

        // [KHO-B2] Đọc dữ liệu (DAL): giao dịch kho cộng theo mặt hàng, giá trị nhập theo mặt hàng, danh mục hàng hóa
        var totals = await data.LoadStockTotalsAsync(warehouseId, start, end, ct);
        // Giá trị nhập = Σ thành tiền (SL × đơn giá) của phiếu nhập ĐÃ XÁC NHẬN trong kỳ, theo ngày xác nhận.
        // Chưa trừ chiết khấu / cộng thuế vì hai khoản này ghi chung cho cả phiếu (xem [NH]).
        var purchaseValues = await data.LoadPurchaseValuesAsync(warehouseId, start, end, ct);
        var items = await data.LoadItemsAsync(ct);

        // [KHO-B3] Tra nhanh theo mặt hàng
        var totalByItem = totals.ToDictionary(x => x.ItemId);
        var valueByItem = purchaseValues.ToLookup(x => x.ItemId, x => x.Value);

        // [KHO-B4] Ghép với danh mục: mặt hàng không có giao dịch vẫn hiện (số liệu = 0); cảnh báo dưới mức tối thiểu
        var result = new List<InventoryReportRow>();
        foreach (var item in items)
        {
            var t = totalByItem.GetValueOrDefault(item.Id);
            var closing = t?.Closing ?? 0;
            result.Add(new InventoryReportRow(
                item.Id, item.MaHang, item.TenHang,
                Opening: t?.Opening ?? 0, Received: t?.Received ?? 0, Issued: t?.Issued ?? 0, Closing: closing,
                Minimum: item.MucTonToiThieu, BelowMinimum: closing < item.MucTonToiThieu,
                PurchaseValue: valueByItem[item.Id].Sum()));
        }

        // [KHO-B5] Trả kết quả
        return result;
    }

    /// <summary>
    /// [KHOCT] Chi tiết một mặt hàng cho khung bên phải tab "Nhập – xuất – tồn":
    /// tồn đầu/cuối, nhập/xuất trong kỳ, giá trị nhập, nhà cung cấp, giao dịch trong kỳ và các lô còn tồn.
    /// </summary>
    public async Task<InventoryItemReport> InventoryItemAsync(DateOnly from, DateOnly to, long warehouseId, long itemId, CancellationToken ct)
    {
        // [KHOCT-B1] Kiểm tra khoảng ngày, đổi sang UTC
        Input.ReportRange(from, to);

        // [KHOCT-B2] Đọc dữ liệu (DAL): kho, mặt hàng, đơn vị tính, giao dịch, các lần nhập, lô hàng
        var warehouse = await data.FindWarehouseAsync(warehouseId, ct) ?? throw new ResourceNotFoundException("Không tìm thấy kho.");
        var item = await data.FindItemAsync(itemId, ct) ?? throw new ResourceNotFoundException("Không tìm thấy mặt hàng.");
        var unit = await data.FindUnitNameAsync(item.DonViTinhId, ct);
        var (start, end) = UtcRange(from, to);
        var moves = await data.LoadStockMovesAsync(warehouseId, itemId, end, ct);              // mọi giao dịch đến hết kỳ
        var purchases = await data.LoadItemPurchasesAsync(warehouseId, itemId, start, end, ct); // các lần nhập trong kỳ

        // [KHOCT-B3] Lọc / nhóm: giao dịch trong kỳ; tồn theo lô (lô còn tồn = Σ giao dịch theo lô > 0)
        var inPeriod = moves.Where(x => x.Time >= start).ToList();
        var lotBalance = moves
            .Where(x => x.LotId.HasValue)
            .GroupBy(x => x.LotId!.Value)
            .Select(g => new { LotId = g.Key, Remaining = g.Sum(x => x.Quantity) })
            .Where(x => x.Remaining > 0)
            .ToList();
        var lots = await data.LoadLotsAsync(lotBalance.Select(x => x.LotId).ToList(), ct);

        // [KHOCT-B4] Tính các số tổng; nhà cung cấp, 50 giao dịch mới nhất, các lô (hạn dùng gần nhất trước)
        var opening = moves.Where(x => x.Time < start).Sum(x => x.Quantity);
        var received = inPeriod.Where(x => x.Quantity > 0).Sum(x => x.Quantity);
        var issued = -inPeriod.Where(x => x.Quantity < 0).Sum(x => x.Quantity);
        var closing = moves.Sum(x => x.Quantity);
        var suppliers = purchases
            .GroupBy(x => x.SupplierName)
            .Select(g => new ItemSupplierRow(g.Key, g.Sum(x => x.Quantity), g.Sum(x => x.Amount)))
            .OrderByDescending(x => x.Amount)
            .ToList();
        var transactions = inPeriod
            .OrderByDescending(x => x.Time)
            .Take(50)
            .Select(x => new ItemTransactionRow(x.Code, x.Type, x.Quantity, x.Time, x.Reference, x.Note))
            .ToList();
        var lotRows = lotBalance
            .Select(x =>
            {
                lots.TryGetValue(x.LotId, out var lot);
                return new ItemLotRow(lot?.MaLo ?? $"LO #{x.LotId}", lot?.HanSuDung, x.Remaining, lot?.DonGiaNhap ?? 0);
            })
            .OrderBy(x => x.Expiry ?? DateOnly.MaxValue)
            .ToList();

        // [KHOCT-B5] Trả kết quả
        return new InventoryItemReport(
            item.Id, item.MaHang, item.TenHang, unit ?? "", warehouse.TenKho,
            opening, received, issued, closing,
            Minimum: item.MucTonToiThieu,
            NeedToOrder: Math.Max(0, item.MucTonToiThieu - closing),
            PurchaseValue: purchases.Sum(x => x.Amount),
            Suppliers: suppliers,
            TransactionCount: inPeriod.Count,
            Transactions: transactions,
            Lots: lotRows);
    }
}
