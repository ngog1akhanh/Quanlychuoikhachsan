using Quanlychuoikhachsan.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Quanlychuoikhachsan.Application.Reports;

namespace Quanlychuoikhachsan.Api.Controllers;

/// <summary>
/// Lớp giao diện (API) của báo cáo tổng quan: dashboard, doanh thu, công suất phòng theo khoảng ngày (tính cả hai đầu).
/// Chỉ kiểm tra tham số rồi gọi lớp nghiệp vụ <see cref="IReportService"/>.
/// </summary>
[ApiController]
[Authorize]
[Route("v1/reports")]
public sealed class ReportsController(IReportService reports) : ApiControllerBase
{
    /// <summary>[TQ-API] Số liệu trang Tổng quan.</summary>
    [HttpGet("dashboard")]
    [RequirePermission("REPORT_READ")]
    public async Task<ActionResult<DashboardResponse>> Dashboard([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct)
        => OkResponse(await reports.DashboardAsync(Validate(from, to), ct));

    /// <summary>[DTN-API] Doanh thu theo hóa đơn đã lập.</summary>
    [HttpGet("revenue")]
    [RequirePermission("REPORT_READ")]
    public async Task<ActionResult<RevenueReportResponse>> Revenue([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct)
        => OkResponse(await reports.RevenueAsync(Validate(from, to), ct));

    /// <summary>[CS-API] Công suất phòng, ADR, RevPAR.</summary>
    [HttpGet("occupancy")]
    [RequirePermission("REPORT_READ")]
    public async Task<ActionResult<OccupancyReportResponse>> Occupancy([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct)
        => OkResponse(await reports.OccupancyAsync(Validate(from, to), ct));

    /// <summary>Kiểm tra khoảng ngày (đúng thứ tự, tối đa 10 năm).</summary>
    private static ReportRange Validate(DateOnly from, DateOnly to)
    {
        Application.Common.Input.ReportRange(from, to);
        return new ReportRange(from, to);
    }
}
