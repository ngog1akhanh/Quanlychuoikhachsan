using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// [CC] Cơ cấu doanh thu trong kỳ:
    ///  - Daily: tiền hóa đơn phòng và hóa đơn dịch vụ từng ngày (theo ngày lập, giờ Việt Nam).
    ///  - PaymentMethods: tiền thực thu theo phương thức thanh toán.
    ///  - RoomTypes: tiền phòng (dòng TIEN_PHONG) theo loại phòng.
    /// </summary>
    public async Task<RevenueBreakdownReport> RevenueBreakdownAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        // [CC-B1] Khoảng ngày -> UTC
        var (start, end) = UtcRange(from, to);

        // [CC-B2] Đọc dữ liệu (DAL): hóa đơn phòng / dịch vụ, thanh toán thành công, tiền phòng theo loại phòng
        var roomInvoices = await data.LoadRoomInvoiceTotalsAsync(start, end, ct);
        var serviceInvoices = await data.LoadServiceInvoiceTotalsAsync(start, end, ct);
        var payments = (await data.LoadRoomPaymentsByMethodAsync(start, end, ct))
            .Concat(await data.LoadServicePaymentsByMethodAsync(start, end, ct));
        var byType = await data.LoadRoomRevenueByTypeAsync(start, end, ct);

        // [CC-B3] Nhóm: hóa đơn theo ngày lập (giờ VN); thanh toán theo phương thức
        var roomByDay = roomInvoices.ToLookup(x => HotelTime.StayDate(x.Time), x => x.Amount);
        var serviceByDay = serviceInvoices.ToLookup(x => HotelTime.StayDate(x.Time), x => x.Amount);
        var byMethod = payments.GroupBy(x => x.PaymentMethodId);

        // [CC-B4] Tính: doanh thu từng ngày trong khoảng (ngày không có hóa đơn = 0); thực thu từng phương thức
        var daily = new List<DailyRevenueRow>();
        for (var d = from; d <= to; d = d.AddDays(1))
            daily.Add(new DailyRevenueRow(d, roomByDay[d].Sum(), serviceByDay[d].Sum()));
        var paymentMethods = byMethod.Select(g => new PaymentMethodRow(g.Key, g.Sum(x => x.Amount))).ToList();

        // [CC-B5] Trả kết quả
        var roomTypes = byType.Select(x => new RoomTypeRevenueRow(x.RoomTypeId, x.Revenue)).ToList();
        return new RevenueBreakdownReport(daily, paymentMethods, roomTypes);
    }
}
