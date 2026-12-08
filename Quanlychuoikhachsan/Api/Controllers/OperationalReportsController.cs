using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Quanlychuoikhachsan.Application.Reports;
using Quanlychuoikhachsan.Infrastructure.Authentication;

namespace Quanlychuoikhachsan.Api.Controllers;

/// <summary>
/// Lớp giao diện (API) của các báo cáo vận hành: chỉ nhận tham số và gọi lớp nghiệp vụ <see cref="IOperationalReportService"/>.
/// Mọi truy vấn và tính toán nằm trong Application/Reports/Operational.
/// </summary>
[ApiController, Authorize, RequirePermission("REPORT_READ"), Route("v1/reports")]
public sealed class OperationalReportsController(IOperationalReportService reports) : ControllerBase
{
    /// <summary>[DP-API] Đặt phòng theo trạng thái, yêu cầu hủy, tiền cọc, tiền hoàn.</summary>
    [HttpGet("bookings")]
    public async Task<IActionResult> Bookings(DateOnly from, DateOnly to, CancellationToken ct)
        => Ok(await reports.BookingsAsync(from, to, ct));

    /// <summary>[DV-API] Doanh thu từng dịch vụ.</summary>
    [HttpGet("services")]
    public async Task<IActionResult> Services(DateOnly from, DateOnly to, CancellationToken ct)
        => Ok(await reports.ServicesAsync(from, to, ct));

    /// <summary>[KH-API] Thống kê khách hàng.</summary>
    [HttpGet("customers")]
    public async Task<IActionResult> Customers(DateOnly from, DateOnly to, CancellationToken ct)
        => Ok(await reports.CustomersAsync(from, to, ct));

    /// <summary>[KHO-API] Nhập – xuất – tồn của một kho.</summary>
    [HttpGet("inventory")]
    public async Task<IActionResult> Inventory(DateOnly from, DateOnly to, long warehouseId, CancellationToken ct)
        => Ok(await reports.InventoryAsync(from, to, warehouseId, ct));

    /// <summary>[KHOCT-API] Chi tiết một mặt hàng trong kho.</summary>
    [HttpGet("inventory/item")]
    public async Task<IActionResult> InventoryItem(DateOnly from, DateOnly to, long warehouseId, long itemId, CancellationToken ct)
        => Ok(await reports.InventoryItemAsync(from, to, warehouseId, itemId, ct));

    /// <summary>[CSK-API] Công suất phòng theo ngày / tháng / quý / năm.</summary>
    [HttpGet("occupancy-periods")]
    public async Task<IActionResult> OccupancyPeriods(DateOnly from, DateOnly to, string groupBy = "month", CancellationToken ct = default)
        => Ok(await reports.OccupancyPeriodsAsync(from, to, groupBy, ct));

    /// <summary>[NH-API] Chi phí nhập hàng theo nhà cung cấp.</summary>
    [HttpGet("purchases")]
    public async Task<IActionResult> Purchases(DateOnly from, DateOnly to, long? warehouseId, CancellationToken ct)
        => Ok(await reports.PurchasesAsync(from, to, warehouseId, ct));

    /// <summary>[CC-API] Cơ cấu doanh thu theo ngày, phương thức thanh toán, loại phòng.</summary>
    [HttpGet("revenue-breakdown")]
    public async Task<IActionResult> Revenue(DateOnly from, DateOnly to, CancellationToken ct)
        => Ok(await reports.RevenueBreakdownAsync(from, to, ct));

    /// <summary>[VH-API] Tình hình vận hành trong một ngày.</summary>
    [HttpGet("operations")]
    public async Task<IActionResult> Operations(DateOnly date, CancellationToken ct)
        => Ok(await reports.OperationsAsync(date, ct));
}
