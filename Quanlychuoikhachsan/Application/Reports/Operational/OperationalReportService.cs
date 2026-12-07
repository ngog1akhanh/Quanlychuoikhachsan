using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>
/// Lớp nghiệp vụ (BLL) của các báo cáo vận hành. Class chia thành nhiều file (partial), mỗi file một báo cáo:
///  - OperationalReportService.Bookings.cs         : đặt phòng, hủy, cọc, hoàn tiền
///  - OperationalReportService.Services.cs         : doanh thu từng dịch vụ
///  - OperationalReportService.Customers.cs        : khách hàng
///  - OperationalReportService.Inventory.cs        : nhập – xuất – tồn + chi tiết mặt hàng
///  - OperationalReportService.Occupancy.cs        : công suất phòng theo kỳ
///  - OperationalReportService.Purchases.cs        : chi phí nhập hàng
///  - OperationalReportService.RevenueBreakdown.cs : cơ cấu doanh thu
///  - OperationalReportService.Operations.cs       : vận hành trong ngày
/// </summary>
public sealed partial class OperationalReportService(HotelDbContext db) : IOperationalReportService
{
    /// <summary>
    /// Kiểm tra khoảng ngày và đổi sang khoảng thời gian UTC [Start, End):
    /// Start = 00:00 ngày from (giờ VN), End = 00:00 ngày sau ngày to (giờ VN).
    /// </summary>
    private static (DateTime Start, DateTime End) UtcRange(DateOnly from, DateOnly to)
    {
        Input.ReportRange(from, to);
        return (HotelTime.StartOfDayUtc(from), HotelTime.StartOfDayUtc(to.AddDays(1)));
    }
}
