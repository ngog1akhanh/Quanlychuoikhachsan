using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Quanlychuoikhachsan.Application.Reports;
using Quanlychuoikhachsan.Infrastructure.Authentication;

namespace Quanlychuoikhachsan.Api.Controllers;

/// <summary>
/// Lớp giao diện (API) của 4 thống kê hóa đơn (tab thống kê trong màn Báo cáo của App).
/// Chỉ nhận tham số và gọi lớp nghiệp vụ <see cref="IInvoiceStatsService"/>.
/// Tham số chung:
///  - fromYear, toYear, groupBy (month / quarter / year): từ năm … đến năm …, gộp theo kỳ.
///  - months &gt; 0: N tháng gần nhất (bỏ qua fromYear/toYear).
///  - fromDate + toDate: khoảng ngày tự chọn.
///  - includeCurrent = false: bỏ kỳ đang chạy.  sameSpan = true: so sánh cùng kỳ khi gộp theo năm.
/// </summary>
[ApiController, Authorize, RequirePermission("REPORT_READ"), Route("v1/reports/invoice-stats")]
public sealed class InvoiceStatsController(IInvoiceStatsService stats) : ControllerBase
{
    /// <summary>[HD-API] 1. Tổng tiền hóa đơn theo tháng / quý / năm.</summary>
    [HttpGet("periods")]
    public async Task<IActionResult> Periods(int fromYear, int toYear, string groupBy = "month", int months = 0,
        DateOnly? fromDate = null, DateOnly? toDate = null, bool includeCurrent = true, bool sameSpan = false, CancellationToken ct = default)
        => Ok(await stats.ByPeriodAsync(fromYear, toYear, groupBy, ct, months, Options(fromDate, toDate, includeCurrent, sameSpan)));

    /// <summary>[NV-API] 2. Tổng tiền hóa đơn theo nhân viên lập.</summary>
    [HttpGet("staff")]
    public async Task<IActionResult> Staff(int fromYear, int toYear, string groupBy = "quarter", int months = 0,
        DateOnly? fromDate = null, DateOnly? toDate = null, bool includeCurrent = true, bool sameSpan = false, CancellationToken ct = default)
        => Ok(await stats.ByStaffAsync(fromYear, toYear, groupBy, ct, months, Options(fromDate, toDate, includeCurrent, sameSpan)));

    /// <summary>[KH-API] 2b. Tổng tiền hóa đơn theo khách hàng (khách của booking).</summary>
    [HttpGet("customers")]
    public async Task<IActionResult> Customers(int fromYear, int toYear, string groupBy = "quarter", int months = 0,
        DateOnly? fromDate = null, DateOnly? toDate = null, bool includeCurrent = true, bool sameSpan = false, CancellationToken ct = default)
        => Ok(await stats.ByCustomerAsync(fromYear, toYear, groupBy, ct, months, Options(fromDate, toDate, includeCurrent, sameSpan)));

    /// <summary>[SP-API] 3. Doanh thu theo sản phẩm (dịch vụ, loại phòng).</summary>
    [HttpGet("products")]
    public async Task<IActionResult> Products(int fromYear, int toYear, string groupBy = "year", int months = 0,
        DateOnly? fromDate = null, DateOnly? toDate = null, bool includeCurrent = true, bool sameSpan = false, CancellationToken ct = default)
        => Ok(await stats.ByProductAsync(fromYear, toYear, ct, groupBy, months, Options(fromDate, toDate, includeCurrent, sameSpan)));

    /// <summary>[DT-API] 4. Doanh thu – chi theo kỳ.</summary>
    [HttpGet("revenue")]
    public async Task<IActionResult> Revenue(int fromYear, int toYear, string groupBy = "month", int months = 0,
        DateOnly? fromDate = null, DateOnly? toDate = null, bool includeCurrent = true, bool sameSpan = false, CancellationToken ct = default)
        => Ok(await stats.RevenueAsync(fromYear, toYear, groupBy, ct, months, Options(fromDate, toDate, includeCurrent, sameSpan)));

    /// <summary>Gom tham số kỳ. Khoảng ngày chỉ dùng khi có ĐỦ cả fromDate và toDate.</summary>
    private static PeriodOptions Options(DateOnly? fromDate, DateOnly? toDate, bool includeCurrent, bool sameSpan)
    {
        var hasDateRange = fromDate.HasValue && toDate.HasValue;
        return new PeriodOptions(hasDateRange ? fromDate : null, hasDateRange ? toDate : null, includeCurrent, sameSpan);
    }
}
