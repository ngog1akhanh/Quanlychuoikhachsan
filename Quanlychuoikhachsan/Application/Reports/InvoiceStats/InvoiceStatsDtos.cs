namespace Quanlychuoikhachsan.Application.Reports;

// =====================================================================
// Dữ liệu trả về của 4 thống kê hóa đơn (API v1/reports/invoice-stats/...).
// LƯU Ý: App WinForms đọc JSON theo TÊN THUỘC TÍNH – không đổi tên các thuộc tính dưới đây.
// =====================================================================

// ---- 1. Tổng tiền hóa đơn theo kỳ (GET invoice-stats/periods) ----

/// <summary>Một kỳ (tháng / quý / năm) trong thống kê hóa đơn theo kỳ.</summary>
public sealed record InvoicePeriodRow(
    string Period, string Label, int Year,
    int InvoiceCount, decimal RoomTotal, decimal ServiceTotal, decimal Total);

/// <summary>Kết quả thống kê hóa đơn theo kỳ.</summary>
/// <param name="ExpenseTotal">Tổng tiền CHI = phiếu nhập hàng đã xác nhận (khớp tab Doanh thu; tiền hoàn cho khách không phải chi phí).</param>
/// <param name="TopRoomType">Loại phòng có doanh thu cao nhất trong cùng khoảng thời gian.</param>
public sealed record InvoicePeriodStats(
    string GroupBy, int FromYear, int ToYear,
    int InvoiceCount, decimal RoomTotal, decimal ServiceTotal, decimal Total,
    IReadOnlyList<InvoicePeriodRow> Periods,
    decimal ExpenseTotal = 0, string? TopRoomType = null, decimal TopRoomTypeRevenue = 0, int Months = 0);

// ---- 2. Tổng tiền hóa đơn theo nhân viên lập (GET invoice-stats/staff) ----

/// <summary>Một nhân viên trong một kỳ.</summary>
public sealed record StaffPeriodRow(
    long? EmployeeId, string EmployeeCode, string EmployeeName,
    string Period, string Label,
    int InvoiceCount, decimal RoomTotal, decimal ServiceTotal, decimal Total);

/// <summary>Tổng cả khoảng thời gian của một nhân viên.</summary>
public sealed record StaffTotalRow(
    long? EmployeeId, string EmployeeCode, string EmployeeName,
    int InvoiceCount, decimal Total,
    decimal RoomTotal = 0, decimal ServiceTotal = 0);

/// <summary>Kết quả thống kê theo nhân viên.</summary>
public sealed record StaffStats(
    string GroupBy, int FromYear, int ToYear,
    IReadOnlyList<string> Periods, IReadOnlyList<StaffTotalRow> Staff, IReadOnlyList<StaffPeriodRow> Rows,
    int Months = 0);

// ---- 2b. Tổng tiền hóa đơn theo khách hàng (GET invoice-stats/customers) ----

/// <summary>Một khách hàng trong một kỳ.</summary>
public sealed record CustomerPeriodRow(
    long CustomerId, string CustomerCode, string CustomerName,
    string Period, string Label,
    int InvoiceCount, decimal RoomTotal, decimal ServiceTotal, decimal Total);

/// <summary>Tổng cả khoảng thời gian của một khách hàng.</summary>
public sealed record CustomerTotalRow(
    long CustomerId, string CustomerCode, string CustomerName,
    int InvoiceCount, decimal Total, decimal RoomTotal, decimal ServiceTotal);

/// <summary>Kết quả thống kê theo khách hàng.</summary>
public sealed record CustomerStats(
    string GroupBy, int FromYear, int ToYear,
    IReadOnlyList<string> Periods, IReadOnlyList<CustomerTotalRow> Customers, IReadOnlyList<CustomerPeriodRow> Rows,
    int Months = 0);

// ---- 3. Doanh thu theo sản phẩm (GET invoice-stats/products) ----

/// <summary>Một sản phẩm (dịch vụ hoặc loại phòng) trong một kỳ. Kind = "DICH_VU" hoặc "LOAI_PHONG".</summary>
/// <param name="Period">Khóa kỳ gộp. Mặc định gộp theo năm nên Period = Label = năm.</param>
public sealed record ProductYearRow(
    int Year, string Kind, long ProductId, string Name, string Unit,
    decimal Quantity, decimal Amount,
    string Period = "", string Label = "");

/// <summary>Kết quả thống kê theo sản phẩm.</summary>
public sealed record ProductStats(
    int FromYear, int ToYear, IReadOnlyList<int> Years,
    decimal ServiceTotal, decimal RoomTotal, IReadOnlyList<ProductYearRow> Rows,
    string GroupBy = "year", IReadOnlyList<string>? Periods = null, int Months = 0);

// ---- 4. Doanh thu – chi theo kỳ (GET invoice-stats/revenue, tab "Doanh thu") ----
//  - Thu: tổng tiền hóa đơn phòng + hóa đơn dịch vụ đã lập (giống "HĐ theo thời gian").
//  - Chi: phiếu nhập hàng đã xác nhận (theo ngày xác nhận) + phiếu hoàn tiền đã chi cho khách (THANH_CONG, theo thời gian hoàn).

/// <summary>
/// Doanh thu – chi của một kỳ. Revenue = phòng + dịch vụ + RetainedDeposit (phí hủy / cọc giữ); Expense = PurchaseExpense;
/// Profit = Revenue − Expense; Collected = thanh toán + DepositsReceived − RefundExpense (RefundExpense: tiền hoàn cho khách, chỉ tham khảo).
/// </summary>
public sealed record RevenuePeriodRow(
    string Period, string Label, int Year,
    decimal RoomRevenue, decimal ServiceRevenue, decimal Revenue, decimal Collected,
    decimal PurchaseExpense, decimal RefundExpense, decimal Expense, decimal Profit,
    decimal RetainedDeposit = 0, decimal DepositsReceived = 0);

/// <summary>Kết quả thống kê doanh thu – chi.</summary>
public sealed record RevenueStats(
    string GroupBy, int FromYear, int ToYear, int Months,
    decimal RoomRevenue, decimal ServiceRevenue, decimal Revenue, decimal Collected,
    decimal PurchaseExpense, int PurchaseCount, decimal RefundExpense, int RefundCount, decimal Expense, decimal Profit,
    IReadOnlyList<RevenuePeriodRow> Periods, decimal RetainedDeposit = 0, decimal DepositsReceived = 0);
