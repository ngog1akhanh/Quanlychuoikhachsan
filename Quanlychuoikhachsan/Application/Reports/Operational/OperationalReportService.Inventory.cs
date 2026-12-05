using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// Nhập – xuất – tồn của mọi mặt hàng trong một kho:
    ///  Tồn đầu = Σ giao dịch trước kỳ; Nhập = Σ giao dịch dương trong kỳ; Xuất = Σ |giao dịch âm| trong kỳ;
    ///  Tồn cuối = Σ mọi giao dịch đến hết kỳ = Tồn đầu + Nhập − Xuất.
    /// </summary>
    public async Task<IReadOnlyList<InventoryReportRow>> InventoryAsync(DateOnly from, DateOnly to, long warehouseId, CancellationToken ct)
    {
        Input.ReportRange(from, to);
        if (!await db.Khos.AnyAsync(x => x.Id == warehouseId, ct)) throw new ResourceNotFoundException("Warehouse was not found.");
        var (start, end) = UtcRange(from, to);

        // B1. Cộng giao dịch kho theo mặt hàng
        var totals = await db.GiaoDichKhos
            .Where(x => x.KhoId == warehouseId && x.ThoiGian < end)
            .GroupBy(x => x.DanhMucHangHoaId)
            .Select(g => new
            {
                ItemId = g.Key,
                Opening = g.Sum(x => x.ThoiGian < start ? x.SoLuongThayDoi : 0),
                Received = g.Sum(x => x.ThoiGian >= start && x.SoLuongThayDoi > 0 ? x.SoLuongThayDoi : 0),
                Issued = g.Sum(x => x.ThoiGian >= start && x.SoLuongThayDoi < 0 ? -x.SoLuongThayDoi : 0),
                Closing = g.Sum(x => x.SoLuongThayDoi)
            })
            .ToListAsync(ct);

        // B2. Giá trị nhập = Σ thành tiền (SL × đơn giá) của phiếu nhập ĐÃ XÁC NHẬN trong kỳ, theo ngày xác nhận.
        //     Chưa trừ chiết khấu / cộng thuế vì hai khoản này ghi chung cho cả phiếu (xem PurchasesAsync).
        var purchaseValues = await (
            from line in db.Set<ChiTietPhieuNhap>()
            join order in db.PhieuNhaps on line.PhieuNhapId equals order.Id
            where order.KhoId == warehouseId && order.TrangThai == ReportStatus.PurchaseConfirmed
                && order.XacNhanLuc >= start && order.XacNhanLuc < end
            group line by line.DanhMucHangHoaId into g
            select new { ItemId = g.Key, Value = g.Sum(x => x.ThanhTien) })
            .ToListAsync(ct);

        // B3. Ghép với danh mục hàng hóa (mặt hàng không có giao dịch vẫn hiện, số liệu = 0)
        var items = await db.DanhMucHangHoas.AsNoTracking().ToListAsync(ct);
        var result = new List<InventoryReportRow>();
        foreach (var item in items)
        {
            var t = totals.SingleOrDefault(t => t.ItemId == item.Id);
            var closing = t?.Closing ?? 0;
            var purchaseValue = purchaseValues.Where(v => v.ItemId == item.Id).Sum(v => v.Value);
            result.Add(new InventoryReportRow(
                item.Id, item.MaHang, item.TenHang,
                Opening: t?.Opening ?? 0, Received: t?.Received ?? 0, Issued: t?.Issued ?? 0, Closing: closing,
                Minimum: item.MucTonToiThieu, BelowMinimum: closing < item.MucTonToiThieu,
                PurchaseValue: purchaseValue));
        }
        return result;
    }

    /// <summary>
    /// Chi tiết một mặt hàng cho khung bên phải tab "Nhập – xuất – tồn":
    /// tồn đầu/cuối, nhập/xuất trong kỳ, giá trị nhập, nhà cung cấp, giao dịch trong kỳ và các lô còn tồn.
    /// </summary>
    public async Task<InventoryItemReport> InventoryItemAsync(DateOnly from, DateOnly to, long warehouseId, long itemId, CancellationToken ct)
    {
        Input.ReportRange(from, to);

        // B1. Kho, mặt hàng, đơn vị tính
        var warehouse = await db.Khos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == warehouseId, ct)
            ?? throw new ResourceNotFoundException("Warehouse was not found.");
        var item = await db.DanhMucHangHoas.AsNoTracking().SingleOrDefaultAsync(x => x.Id == itemId, ct)
            ?? throw new ResourceNotFoundException("Item was not found.");
        var unit = await db.DonViTinhs.AsNoTracking()
            .Where(x => x.Id == item.DonViTinhId)
            .Select(x => x.TenDonVi)
            .SingleOrDefaultAsync(ct);
        var (start, end) = UtcRange(from, to);

        // B2. Mọi giao dịch của mặt hàng trong kho đến hết kỳ
        var moves = await db.GiaoDichKhos.AsNoTracking()
            .Where(x => x.KhoId == warehouseId && x.DanhMucHangHoaId == itemId && x.ThoiGian < end)
            .Select(x => new { x.MaGiaoDich, x.LoaiGiaoDich, x.SoLuongThayDoi, x.ThoiGian, x.ThamChieu, x.GhiChu, x.LoHangId })
            .ToListAsync(ct);
        var inPeriod = moves.Where(x => x.ThoiGian >= start).ToList();

        // B3. Các lần nhập trong kỳ kèm nhà cung cấp
        var purchases = await (
            from line in db.ChiTietPhieuNhaps
            join order in db.PhieuNhaps on line.PhieuNhapId equals order.Id
            join supplier in db.NhaCungCaps on order.NhaCungCapId equals supplier.Id
            where line.DanhMucHangHoaId == itemId && order.KhoId == warehouseId && order.TrangThai == ReportStatus.PurchaseConfirmed
                && order.XacNhanLuc >= start && order.XacNhanLuc < end
            select new { supplier.TenNhaCungCap, line.SoLuong, line.ThanhTien })
            .ToListAsync(ct);

        // B4. Lô còn tồn = Σ giao dịch theo lô (tính đến cuối kỳ) > 0
        var lotBalance = moves
            .Where(x => x.LoHangId.HasValue)
            .GroupBy(x => x.LoHangId!.Value)
            .Select(g => new { LotId = g.Key, Remaining = g.Sum(x => x.SoLuongThayDoi) })
            .Where(x => x.Remaining > 0)
            .ToList();
        var lotIds = lotBalance.Select(x => x.LotId).ToList();
        var lots = await db.LoHangs.AsNoTracking().Where(x => lotIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);

        // B5. Tính các số tổng
        var opening = moves.Where(x => x.ThoiGian < start).Sum(x => x.SoLuongThayDoi);
        var received = inPeriod.Where(x => x.SoLuongThayDoi > 0).Sum(x => x.SoLuongThayDoi);
        var issued = -inPeriod.Where(x => x.SoLuongThayDoi < 0).Sum(x => x.SoLuongThayDoi);
        var closing = moves.Sum(x => x.SoLuongThayDoi);

        // B6. Danh sách nhà cung cấp, 50 giao dịch mới nhất, các lô (hạn dùng gần nhất trước)
        var suppliers = purchases
            .GroupBy(x => x.TenNhaCungCap)
            .Select(g => new ItemSupplierRow(g.Key, g.Sum(x => x.SoLuong), g.Sum(x => x.ThanhTien)))
            .OrderByDescending(x => x.Amount)
            .ToList();
        var transactions = inPeriod
            .OrderByDescending(x => x.ThoiGian)
            .Take(50)
            .Select(x => new ItemTransactionRow(x.MaGiaoDich, x.LoaiGiaoDich, x.SoLuongThayDoi, x.ThoiGian, x.ThamChieu, x.GhiChu))
            .ToList();
        var lotRows = lotBalance
            .Select(x =>
            {
                lots.TryGetValue(x.LotId, out var lot);
                return new ItemLotRow(lot?.MaLo ?? $"LO #{x.LotId}", lot?.HanSuDung, x.Remaining, lot?.DonGiaNhap ?? 0);
            })
            .OrderBy(x => x.Expiry ?? DateOnly.MaxValue)
            .ToList();

        return new InventoryItemReport(
            item.Id, item.MaHang, item.TenHang, unit ?? "", warehouse.TenKho,
            opening, received, issued, closing,
            Minimum: item.MucTonToiThieu,
            NeedToOrder: Math.Max(0, item.MucTonToiThieu - closing),
            PurchaseValue: purchases.Sum(x => x.ThanhTien),
            Suppliers: suppliers,
            TransactionCount: inPeriod.Count,
            Transactions: transactions,
            Lots: lotRows);
    }
}
