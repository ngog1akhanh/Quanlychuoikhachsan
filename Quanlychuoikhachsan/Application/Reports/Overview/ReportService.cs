using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Infrastructure.Persistence;
using Quanlychuoikhachsan.Infrastructure.Persistence.Reports;

namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>
/// LỚP NGHIỆP VỤ (BLL) báo cáo tổng quan: [TQ] trang Tổng quan, [DTN] doanh thu theo khoảng ngày, [CS] công suất phòng.
/// Khuôn 5 bước: B1 khoảng ngày → B2 đọc dữ liệu (DAL) → B3 lọc / nhóm → B4 tính → B5 trả kết quả.
/// Đọc database: chỉ qua <see cref="OverviewReportRepository"/> (lớp DAL), biến <c>data</c>.
/// </summary>
public sealed class ReportService(HotelDbContext db) : IReportService
{
    /// <summary>Lớp dữ liệu (DAL) của báo cáo tổng quan.</summary>
    private readonly OverviewReportRepository data = new(db);

    /// <summary>[TQ] Số liệu trang Tổng quan: doanh thu + công suất + công nợ + số đặt phòng.</summary>
    public async Task<DashboardResponse> DashboardAsync(ReportRange range, CancellationToken ct)
    {
        // [TQ-B1] Khoảng ngày -> khoảng thời gian UTC [start, end)
        var (start, end) = Utc(range);

        // [TQ-B2] Đọc dữ liệu: doanh thu + công suất (dùng lại 2 hàm bên dưới), số đặt phòng, nợ từng hóa đơn
        var revenue = await RevenueAsync(range, ct);
        var occupancy = await OccupancyAsync(range, ct);
        var bookings = await data.CountBookingsAsync(start, end, ct);
        var dues = await data.LoadInvoiceDuesAsync(ct);

        // [TQ-B3] (không cần nhóm)

        // [TQ-B4] Công nợ = Σ số còn nợ; hóa đơn trả dư (số âm) không làm giảm nợ của hóa đơn khác
        var outstanding = dues.Sum(x => Math.Max(0, x));

        // [TQ-B5] Trả kết quả
        return new DashboardResponse(range.From, range.To,
            revenue.RoomRevenue, revenue.ServiceRevenue, revenue.Compensation, outstanding,
            bookings, occupancy.OccupiedRoomNights, occupancy.AvailableRoomNights,
            occupancy.Occupancy, occupancy.Adr, occupancy.RevPar);
    }

    /// <summary>[DTN] Doanh thu theo hóa đơn đã lập trong khoảng ngày: tiền phòng, dịch vụ, bồi thường, VAT.</summary>
    public async Task<RevenueReportResponse> RevenueAsync(ReportRange range, CancellationToken ct)
    {
        // [DTN-B1] Khoảng ngày -> khoảng thời gian UTC
        var (start, end) = Utc(range);

        // [DTN-B2] Đọc dữ liệu: hóa đơn phòng, tổng hóa đơn dịch vụ
        var invoices = await data.LoadRoomInvoicesAsync(start, end, ct);
        var service = await data.SumServiceInvoicesAsync(start, end, ct);

        // [DTN-B3] (không cần nhóm)

        // [DTN-B4] Tách các khoản của hóa đơn phòng, cộng tổng
        var room = invoices.Sum(x => x.TienPhong + x.TienPhuThu);
        var compensation = invoices.Sum(x => x.TienBoiThuong);
        var vat = invoices.Sum(x => x.TienThue);
        var total = room + service + compensation + vat;

        // [DTN-B5] Trả kết quả
        return new RevenueReportResponse(range.From, range.To, room, service, compensation, vat, total);
    }

    /// <summary>
    /// [CS] Công suất phòng:
    ///  - Phòng-đêm sẵn có (Available) = số phòng đang hoạt động × số ngày trong kỳ.
    ///  - Phòng-đêm có khách (Occupied) = số đêm lưu trú của khách đang ở / đã trả trong kỳ.
    ///  - Công suất (%) = Occupied × 100 ÷ Available.
    ///  - ADR = doanh thu phòng ÷ Occupied (giá bình quân mỗi đêm bán được).
    ///  - RevPAR = doanh thu phòng ÷ Available.
    /// </summary>
    public async Task<OccupancyReportResponse> OccupancyAsync(ReportRange range, CancellationToken ct)
    {
        // [CS-B1] Số ngày của khoảng
        var days = Math.Max(1, range.To.DayNumber - range.From.DayNumber + 1);

        // [CS-B2] Đọc dữ liệu: số phòng hoạt động, giá các đêm đã bán
        var rooms = await data.CountActiveRoomsAsync(ct);
        var sold = await data.LoadSoldNightPricesAsync(range.From, range.To, ct);

        // [CS-B3] (không cần nhóm)

        // [CS-B4] Tính các chỉ số (làm tròn 2 chữ số, tránh chia cho 0)
        var available = rooms * days;
        var occupied = sold.Count;
        var roomRevenue = sold.Sum();
        var occupancy = available == 0 ? 0 : decimal.Round(occupied * 100m / available, 2);
        var adr = occupied == 0 ? 0 : decimal.Round(roomRevenue / occupied, 2);
        var revPar = available == 0 ? 0 : decimal.Round(roomRevenue / available, 2);

        // [CS-B5] Trả kết quả
        return new OccupancyReportResponse(range.From, range.To, available, occupied, occupancy, adr, revPar);
    }

    /// <summary>[CHUNG] Khoảng ngày (tính cả 2 đầu, giờ VN) -> khoảng UTC [00:00 ngày from, 00:00 ngày sau ngày to).</summary>
    private static (DateTime Start, DateTime End) Utc(ReportRange range)
        => (HotelTime.StartOfDayUtc(range.From), HotelTime.StartOfDayUtc(range.To.AddDays(1)));
}
