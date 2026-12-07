namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>
/// Thống kê hóa đơn (tab thống kê trong màn Báo cáo của App):
///  1. Tổng tiền hóa đơn theo tháng / quý / năm / các năm  → ByPeriodAsync
///  2. Tổng tiền hóa đơn theo nhân viên lập                 → ByStaffAsync
///  2b. Tổng tiền hóa đơn theo khách hàng                   → ByCustomerAsync
///  3. Doanh thu theo sản phẩm (dịch vụ + loại phòng)       → ByProductAsync
///  4. Doanh thu – chi theo kỳ                              → RevenueAsync
/// Cả 4 dùng chung bộ chọn kỳ (xem <see cref="ReportPeriods.Resolve"/>).
/// </summary>
public interface IInvoiceStatsService
{
    /// <param name="months">&gt; 0: chỉ xem N tháng gần nhất (tính đến tháng hiện tại), bỏ qua fromYear/toYear.</param>
    Task<InvoicePeriodStats> ByPeriodAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null);

    Task<StaffStats> ByStaffAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null);

    Task<CustomerStats> ByCustomerAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null);

    Task<ProductStats> ByProductAsync(int fromYear, int toYear, CancellationToken ct, string groupBy = "year", int months = 0, PeriodOptions? options = null);

    Task<RevenueStats> RevenueAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null);
}
