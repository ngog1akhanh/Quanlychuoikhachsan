namespace Quanlychuoikhachsan.Application.Reports;

// =====================================================================
// Dữ liệu các báo cáo vận hành (API v1/reports/bookings, services, customers, inventory, ...).
// LƯU Ý: App WinForms đọc JSON theo TÊN THUỘC TÍNH – không đổi tên các thuộc tính dưới đây.
// =====================================================================

// ---- Đặt phòng (GET v1/reports/bookings) ----

/// <summary>Số đặt phòng và tổng tiền dự kiến theo trạng thái.</summary>
public sealed record BookingStatusRow(string Status, int Count, decimal Total);

/// <summary>Số yêu cầu hủy và tiền hoàn đã duyệt theo trạng thái.</summary>
public sealed record CancellationStatusRow(string Status, int Count, decimal ApprovedRefund);

/// <summary>Báo cáo đặt phòng: theo trạng thái, yêu cầu hủy, tiền cọc đã thu và tiền đã hoàn.</summary>
public sealed record BookingReport(
    DateOnly From, DateOnly To,
    IReadOnlyList<BookingStatusRow> Bookings,
    IReadOnlyList<CancellationStatusRow> Cancellations,
    decimal Deposits, decimal Refunds);

// ---- Dịch vụ (GET v1/reports/services) ----

/// <summary>Một dịch vụ: số lượt yêu cầu, tổng số lượng, thành tiền.</summary>
public sealed record ServiceUsageRow(long Id, string Name, int Requests, decimal Quantity, decimal Amount);

// ---- Khách hàng (GET v1/reports/customers) ----

/// <summary>Khách chi tiêu nhiều nhất.</summary>
public sealed record TopSpenderRow(long CustomerId, string Code, string Name, int Bookings, decimal Amount);

/// <summary>Báo cáo khách hàng trong kỳ.</summary>
/// <param name="Guests">Số khách có lượt ở (đang ở / đã trả) trong kỳ.</param>
/// <param name="Returning">Khách quay lại (đã từng trả phòng trước kỳ).</param>
/// <param name="FirstTime">Khách lần đầu = Guests − Returning.</param>
/// <param name="NewProfiles">Hồ sơ khách tạo mới trong kỳ.</param>
/// <param name="Foreign">Khách có người lưu trú quốc tịch khác Việt Nam.</param>
/// <param name="LowRatings">Số đánh giá từ 3 điểm trở xuống.</param>
/// <param name="CompensationVouchers">Số voucher bồi thường đã tặng.</param>
public sealed record CustomerReport(
    int Guests, int Returning, int FirstTime, int NewProfiles,
    int Reviews, double AverageRating,
    int Foreign, int LowRatings, int CompensationVouchers,
    IReadOnlyList<TopSpenderRow> TopSpenders);

// ---- Kho: nhập – xuất – tồn (GET v1/reports/inventory) ----

/// <summary>Một mặt hàng: tồn đầu + nhập − xuất = tồn cuối.</summary>
public sealed record InventoryReportRow(
    long ItemId, string MaHang, string TenHang,
    decimal Opening, decimal Received, decimal Issued, decimal Closing,
    decimal Minimum, bool BelowMinimum, decimal PurchaseValue);

// ---- Kho: chi tiết một mặt hàng (GET v1/reports/inventory/item) ----

/// <summary>Nhà cung cấp đã nhập mặt hàng trong kỳ.</summary>
public sealed record ItemSupplierRow(string Name, decimal Quantity, decimal Amount);

/// <summary>Một giao dịch kho của mặt hàng.</summary>
public sealed record ItemTransactionRow(string Code, string Type, decimal Quantity, DateTime Time, string? Reference, string? Note);

/// <summary>Một lô hàng còn tồn.</summary>
public sealed record ItemLotRow(string Code, DateOnly? Expiry, decimal Remaining, decimal UnitPrice);

/// <summary>Chi tiết mặt hàng cho khung bên phải tab "Nhập – xuất – tồn".</summary>
public sealed record InventoryItemReport(
    long ItemId, string MaHang, string TenHang, string Unit, string WarehouseName,
    decimal Opening, decimal Received, decimal Issued, decimal Closing,
    decimal Minimum, decimal NeedToOrder, decimal PurchaseValue,
    IReadOnlyList<ItemSupplierRow> Suppliers,
    int TransactionCount,
    IReadOnlyList<ItemTransactionRow> Transactions,
    IReadOnlyList<ItemLotRow> Lots);

// ---- Công suất theo kỳ (GET v1/reports/occupancy-periods) ----

/// <summary>Công suất phòng của một kỳ.</summary>
/// <param name="Partial">Kỳ chưa trọn (khoảng chọn cắt ngang kỳ hoặc kỳ chưa kết thúc).</param>
/// <param name="Current">Kỳ chứa ngày hôm nay.</param>
public sealed record OccupancyPeriodRow(
    DateOnly Key, string Label, int Year, int Month, int Days,
    int Available, int Occupied, decimal Occupancy, decimal Revenue,
    bool Partial, bool Current);

/// <summary>Báo cáo công suất theo kỳ cho biểu đồ tab "Đặt phòng &amp; công suất".</summary>
public sealed record OccupancyPeriodReport(
    DateOnly From, DateOnly To, string GroupBy, int Rooms,
    IReadOnlyList<OccupancyPeriodRow> Periods);

// ---- Chi phí nhập hàng (GET v1/reports/purchases) ----

/// <summary>Chi phí nhập hàng của một nhà cung cấp.</summary>
public sealed record SupplierPurchaseRow(
    long SupplierId, string SupplierName,
    int Orders, decimal Goods, decimal Discount, decimal Tax, decimal Total);

/// <summary>Chi phí nhập hàng trong kỳ (tiền khách sạn CHI RA).</summary>
public sealed record PurchaseReport(
    DateOnly From, DateOnly To, long? WarehouseId,
    int Orders, decimal Goods, decimal Discount, decimal Tax, decimal Total,
    IReadOnlyList<SupplierPurchaseRow> Suppliers);

// ---- Cơ cấu doanh thu (GET v1/reports/revenue-breakdown) ----

/// <summary>Doanh thu một ngày: tiền phòng và tiền dịch vụ (theo ngày lập hóa đơn).</summary>
public sealed record DailyRevenueRow(DateOnly Date, decimal Rooms, decimal Services);

/// <summary>Tiền thực thu theo phương thức thanh toán.</summary>
public sealed record PaymentMethodRow(long PaymentMethodId, decimal Collected);

/// <summary>Doanh thu tiền phòng theo loại phòng.</summary>
public sealed record RoomTypeRevenueRow(long RoomTypeId, decimal Revenue);

/// <summary>Cơ cấu doanh thu: theo ngày, theo phương thức thanh toán, theo loại phòng.</summary>
public sealed record RevenueBreakdownReport(
    IReadOnlyList<DailyRevenueRow> Daily,
    IReadOnlyList<PaymentMethodRow> PaymentMethods,
    IReadOnlyList<RoomTypeRevenueRow> RoomTypes);

// ---- Vận hành trong ngày (GET v1/reports/operations) ----

/// <summary>Số phòng theo trạng thái.</summary>
public sealed record RoomStatusCount(string Status, int Count);

/// <summary>Tình hình vận hành một ngày.</summary>
public sealed record OperationsReport(
    IReadOnlyList<RoomStatusCount> Rooms,
    int Arrivals, int Departures, int PendingCancellations);
