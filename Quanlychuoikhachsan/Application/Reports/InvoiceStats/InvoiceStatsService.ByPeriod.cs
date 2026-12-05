using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// 1. Tổng tiền hóa đơn theo tháng / quý / năm (tab "HĐ theo thời gian").
    /// Kèm tổng tiền chi và loại phòng có doanh thu cao nhất trong cùng khoảng.
    /// </summary>
    public async Task<InvoicePeriodStats> ByPeriodAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        // B1. Chuẩn hóa khoảng thống kê
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "month", "quarter", "year");

        // B2. Lấy hóa đơn trong khoảng, nhóm theo kỳ
        var invoices = (await LoadInvoicesAsync(scope.Start, scope.End, ct))
            .Where(x => scope.Keep(x.Local))
            .ToList();
        var invoicesByPeriod = invoices.ToLookup(x => ReportPeriods.Key(x.Local, scope.GroupBy));

        // B3. Tính từng kỳ: tiền phòng, tiền dịch vụ, tổng
        var periods = new List<InvoicePeriodRow>();
        foreach (var p in scope.Periods)
        {
            var inPeriod = invoicesByPeriod[p.Key].ToList();
            var room = inPeriod.Where(x => x.IsRoom).Sum(x => x.Total);
            var service = inPeriod.Where(x => !x.IsRoom).Sum(x => x.Total);
            periods.Add(new InvoicePeriodRow(p.Key, p.Label, p.Year, inPeriod.Count, room, service, room + service));
        }

        // B4. Tổng tiền chi = phiếu nhập hàng + phiếu hoàn tiền (cùng cách tính với tab Doanh thu – R-02)
        var purchases = await LoadPurchasesAsync(scope, ct);
        var refunds = await LoadRefundsAsync(scope, ct);
        var expense = purchases.Sum(x => x.Amount) + refunds.Sum(x => x.Amount);

        // B5. Loại phòng có doanh thu cao nhất (cũng áp dụng "so sánh cùng kỳ" – R-03)
        var best = await TopRoomTypeAsync(scope, ct);

        // B6. Trả kết quả
        return new InvoicePeriodStats(
            scope.GroupBy, scope.FromYear, scope.ToYear, invoices.Count,
            periods.Sum(x => x.RoomTotal), periods.Sum(x => x.ServiceTotal), periods.Sum(x => x.Total), periods,
            expense, best?.Name, best?.Amount ?? 0, scope.Months);
    }

    /// <summary>Loại phòng có tổng tiền phòng (dòng TIEN_PHONG) cao nhất trong khoảng; null nếu không có.</summary>
    private async Task<(string Name, decimal Amount)?> TopRoomTypeAsync(ReportScope scope, CancellationToken ct)
    {
        DateTime start = scope.Start, end = scope.End;

        // Dòng tiền phòng -> hóa đơn -> chi tiết đặt phòng -> phòng -> loại phòng
        var roomLines = await (
            from line in db.ChiTietHoaDonPhongs
            join inv in db.HoaDonPhongs on line.HoaDonPhongId equals inv.Id
            join detail in db.ChiTietDatPhongs on line.ChiTietDatPhongId equals (long?)detail.Id
            join room in db.Phongs on detail.PhongId equals room.Id
            join type in db.LoaiPhongs on room.LoaiPhongId equals type.Id
            where line.LoaiDong == ReportStatus.LineRoomCharge
                && inv.TrangThai != ReportStatus.InvoiceDraft && inv.TrangThai != ReportStatus.InvoiceCancelled
                && inv.NgayLap >= start && inv.NgayLap < end
            group line by new { type.TenLoaiPhong, inv.NgayLap } into g
            select new { Name = g.Key.TenLoaiPhong, g.Key.NgayLap, Amount = g.Sum(x => x.ThanhTien) })
            .AsNoTracking()
            .ToListAsync(ct);

        var best = roomLines
            .Where(x => scope.Keep(HotelTime.Local(x.NgayLap)))
            .GroupBy(x => x.Name)
            .Select(g => new { Name = g.Key, Amount = g.Sum(x => x.Amount) })
            .OrderByDescending(x => x.Amount)
            .FirstOrDefault();
        return best is null ? null : (best.Name, best.Amount);
    }
}
