namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>
/// Các báo cáo vận hành trong màn Báo cáo của App (mỗi hàm = một API trong OperationalReportsController).
/// Khoảng ngày from–to tính cả hai đầu, tối đa 10 năm.
/// </summary>
public interface IOperationalReportService
{
    /// <summary>Đặt phòng theo trạng thái, yêu cầu hủy, tiền cọc, tiền hoàn.</summary>
    Task<BookingReport> BookingsAsync(DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Doanh thu từng dịch vụ (lượt đã phục vụ xong).</summary>
    Task<IReadOnlyList<ServiceUsageRow>> ServicesAsync(DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Thống kê khách hàng + top 5 khách chi tiêu.</summary>
    Task<CustomerReport> CustomersAsync(DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Nhập – xuất – tồn của mọi mặt hàng trong một kho.</summary>
    Task<IReadOnlyList<InventoryReportRow>> InventoryAsync(DateOnly from, DateOnly to, long warehouseId, CancellationToken ct);

    /// <summary>Chi tiết một mặt hàng trong kho.</summary>
    Task<InventoryItemReport> InventoryItemAsync(DateOnly from, DateOnly to, long warehouseId, long itemId, CancellationToken ct);

    /// <summary>Công suất phòng theo ngày / tháng / quý / năm.</summary>
    Task<OccupancyPeriodReport> OccupancyPeriodsAsync(DateOnly from, DateOnly to, string groupBy, CancellationToken ct);

    /// <summary>Chi phí nhập hàng theo nhà cung cấp.</summary>
    Task<PurchaseReport> PurchasesAsync(DateOnly from, DateOnly to, long? warehouseId, CancellationToken ct);

    /// <summary>Cơ cấu doanh thu theo ngày, phương thức thanh toán, loại phòng.</summary>
    Task<RevenueBreakdownReport> RevenueBreakdownAsync(DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Tình hình vận hành trong một ngày.</summary>
    Task<OperationsReport> OperationsAsync(DateOnly date, CancellationToken ct);
}
