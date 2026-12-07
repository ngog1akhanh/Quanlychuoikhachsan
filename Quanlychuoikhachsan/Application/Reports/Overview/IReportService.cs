namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>Báo cáo tổng quan: dashboard, doanh thu và công suất phòng theo khoảng ngày (tính cả hai đầu).</summary>
public interface IReportService
{
    /// <summary>Số liệu trang Tổng quan: doanh thu + công suất + công nợ + số đặt phòng.</summary>
    Task<DashboardResponse> DashboardAsync(ReportRange range, CancellationToken ct);

    /// <summary>Doanh thu theo hóa đơn đã lập: tiền phòng, dịch vụ, bồi thường, VAT.</summary>
    Task<RevenueReportResponse> RevenueAsync(ReportRange range, CancellationToken ct);

    /// <summary>Công suất phòng, ADR và RevPAR.</summary>
    Task<OccupancyReportResponse> OccupancyAsync(ReportRange range, CancellationToken ct);
}
