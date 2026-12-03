using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Quanlychuoikhachsan.Application.Reports;
using Quanlychuoikhachsan.Infrastructure.Authentication;

namespace Quanlychuoikhachsan.Api.Controllers;

/// <summary>Thống kê hóa đơn theo kỳ, theo nhân viên và theo sản phẩm (tab "Thống kê hóa đơn" trong App).</summary>
[ApiController, Authorize, RequirePermission("REPORT_READ"), Route("v1/reports/invoice-stats")]
public sealed class InvoiceStatsController(IInvoiceStatsService stats) : ControllerBase
{
    /// <summary>Tổng tiền hóa đơn theo tháng / quý / năm. "Các năm" = groupBy=year với nhiều năm.</summary>
    [HttpGet("periods")]
    public async Task<IActionResult> Periods(int fromYear, int toYear, string groupBy = "month", int months = 0, DateOnly? fromDate = null, DateOnly? toDate = null, bool includeCurrent = true, bool sameSpan = false, CancellationToken ct = default)
        => Ok(await stats.ByPeriodAsync(fromYear, toYear, groupBy, ct, months, Opt(fromDate, toDate, includeCurrent, sameSpan)));

    /// <summary>Tổng tiền hóa đơn theo nhân viên lập, theo tháng / quý / năm.</summary>
    [HttpGet("staff")]
    public async Task<IActionResult> Staff(int fromYear, int toYear, string groupBy = "quarter", int months = 0, DateOnly? fromDate = null, DateOnly? toDate = null, bool includeCurrent = true, bool sameSpan = false, CancellationToken ct = default)
        => Ok(await stats.ByStaffAsync(fromYear, toYear, groupBy, ct, months, Opt(fromDate, toDate, includeCurrent, sameSpan)));

    /// <summary>Doanh thu theo sản phẩm (dịch vụ, loại phòng) theo năm (hoặc quý / tháng).</summary>
    [HttpGet("products")]
    public async Task<IActionResult> Products(int fromYear, int toYear, string groupBy = "year", int months = 0, DateOnly? fromDate = null, DateOnly? toDate = null, bool includeCurrent = true, bool sameSpan = false, CancellationToken ct = default)
        => Ok(await stats.ByProductAsync(fromYear, toYear, ct, groupBy, months, Opt(fromDate, toDate, includeCurrent, sameSpan)));

    /// <summary>Doanh thu (hóa đơn phòng + dịch vụ) và tổng tiền chi (phiếu nhập hàng + phiếu hoàn tiền) theo tháng / quý / năm.</summary>
    [HttpGet("revenue")]
    public async Task<IActionResult> Revenue(int fromYear, int toYear, string groupBy = "month", int months = 0, DateOnly? fromDate = null, DateOnly? toDate = null, bool includeCurrent = true, bool sameSpan = false, CancellationToken ct = default)
        => Ok(await stats.RevenueAsync(fromYear, toYear, groupBy, ct, months, Opt(fromDate, toDate, includeCurrent, sameSpan)));

    // fromDate + toDate: khoảng ngày tự chọn; includeCurrent=false: bỏ kỳ đang chạy; sameSpan: so sánh cùng kỳ khi gộp theo năm.
    private static PeriodOptions Opt(DateOnly? fromDate, DateOnly? toDate, bool includeCurrent, bool sameSpan)
        => new(fromDate.HasValue && toDate.HasValue ? fromDate : null, fromDate.HasValue && toDate.HasValue ? toDate : null, includeCurrent, sameSpan);
}
