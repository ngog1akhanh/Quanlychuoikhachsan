using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Infrastructure.Persistence;
using Quanlychuoikhachsan.Infrastructure.Persistence.Reports;

namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>
/// LỚP NGHIỆP VỤ (BLL) của các báo cáo vận hành. Class chia nhiều file (partial), mỗi file một báo cáo:
///  - OperationalReportService.Bookings.cs         : [DP]  đặt phòng, hủy, cọc, hoàn tiền
///  - OperationalReportService.Services.cs         : [DV]  doanh thu từng dịch vụ
///  - OperationalReportService.Customers.cs        : [KH]  khách hàng
///  - OperationalReportService.Inventory.cs        : [KHO] nhập – xuất – tồn, [KHOCT] chi tiết mặt hàng
///  - OperationalReportService.Occupancy.cs        : [CSK] công suất phòng theo kỳ
///  - OperationalReportService.Purchases.cs        : [NH]  chi phí nhập hàng
///  - OperationalReportService.RevenueBreakdown.cs : [CC]  cơ cấu doanh thu
///  - OperationalReportService.Operations.cs       : [VH]  vận hành trong ngày
/// Mọi hàm viết theo KHUÔN 5 BƯỚC: B1 khoảng ngày → B2 đọc dữ liệu (DAL) → B3 lọc / nhóm → B4 tính → B5 trả kết quả.
/// Đọc database: chỉ qua <see cref="OperationalReportRepository"/> (lớp DAL), biến <c>data</c>.
/// </summary>
public sealed partial class OperationalReportService(HotelDbContext db) : IOperationalReportService
{
    /// <summary>Lớp dữ liệu (DAL) của báo cáo vận hành.</summary>
    private readonly OperationalReportRepository data = new(db);

    /// <summary>
    /// [CHUNG-B1] Kiểm tra khoảng ngày và đổi sang khoảng thời gian UTC [Start, End):
    /// Start = 00:00 ngày from (giờ VN), End = 00:00 ngày sau ngày to (giờ VN).
    /// </summary>
    private static (DateTime Start, DateTime End) UtcRange(DateOnly from, DateOnly to)
    {
        Input.ReportRange(from, to);
        return (HotelTime.StartOfDayUtc(from), HotelTime.StartOfDayUtc(to.AddDays(1)));
    }
}
