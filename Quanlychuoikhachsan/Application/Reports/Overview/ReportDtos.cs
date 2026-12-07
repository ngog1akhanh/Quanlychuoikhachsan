namespace Quanlychuoikhachsan.Application.Reports;

// =====================================================================
// Dữ liệu của báo cáo tổng quan (API v1/reports/dashboard, revenue, occupancy).
// LƯU Ý: App WinForms (Models/ApiModels.cs) đọc JSON theo TÊN THUỘC TÍNH – không đổi tên.
// =====================================================================

/// <summary>Khoảng ngày báo cáo, tính cả hai đầu (From và To).</summary>
public sealed record ReportRange(DateOnly From, DateOnly To);

/// <summary>Số liệu trang Tổng quan (Dashboard).</summary>
/// <param name="RoomRevenue">Tiền phòng + phụ thu của hóa đơn phòng đã lập.</param>
/// <param name="ServiceRevenue">Tổng hóa đơn dịch vụ đã lập.</param>
/// <param name="Compensation">Tiền bồi thường thu từ khách.</param>
/// <param name="OutstandingInvoices">Công nợ: số tiền hóa đơn phòng còn phải thu.</param>
/// <param name="Bookings">Số đặt phòng được tạo trong kỳ.</param>
/// <param name="OccupiedRoomNights">Số phòng-đêm có khách.</param>
/// <param name="AvailableRoomNights">Số phòng-đêm sẵn có = số phòng hoạt động × số ngày.</param>
/// <param name="Occupancy">Công suất phòng (%).</param>
/// <param name="Adr">ADR – giá phòng bình quân mỗi đêm có khách.</param>
/// <param name="RevPar">RevPAR – doanh thu phòng trên mỗi phòng-đêm sẵn có.</param>
public sealed record DashboardResponse(
    DateOnly From, DateOnly To,
    decimal RoomRevenue, decimal ServiceRevenue, decimal Compensation, decimal OutstandingInvoices,
    int Bookings, int OccupiedRoomNights, int AvailableRoomNights,
    decimal Occupancy, decimal Adr, decimal RevPar);

/// <summary>Báo cáo doanh thu: TotalRevenue = RoomRevenue + ServiceRevenue + Compensation + Vat.</summary>
public sealed record RevenueReportResponse(
    DateOnly From, DateOnly To,
    decimal RoomRevenue, decimal ServiceRevenue, decimal Compensation, decimal Vat, decimal TotalRevenue);

/// <summary>Báo cáo công suất phòng (xem công thức ở <see cref="ReportService.OccupancyAsync"/>).</summary>
public sealed record OccupancyReportResponse(
    DateOnly From, DateOnly To,
    int AvailableRoomNights, int OccupiedRoomNights,
    decimal Occupancy, decimal Adr, decimal RevPar);
