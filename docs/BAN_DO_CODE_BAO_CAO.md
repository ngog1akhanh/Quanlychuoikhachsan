# Bản đồ code – Báo cáo, Doanh thu, Thống kê

Tài liệu này giải thích phần **báo cáo – doanh thu – thống kê** của đồ án: file nào nằm ở lớp nào, tên tiếng Anh nghĩa là gì, công thức tính ra sao, và nếu bị xóa thì viết lại theo thứ tự nào.

> Cập nhật 07/12/2026: tách lớp DAL riêng (`Infrastructure/Persistence/Reports/*Repository.cs`), mỗi đoạn code có mã `[XX-Bn]` / `[XX-Gn]` / `[XX-Vn]` (mục 6), thêm công cụ luyện `tools/LuyenTap` (mục 7).

> Tên class / hàm / thuộc tính giữ nguyên tiếng Anh như code (App và Web đọc dữ liệu theo đúng các tên này). Bảng dưới chỉ là **bản dịch để đọc hiểu**.

---

## 1. Mô hình 3 lớp của phần báo cáo

```
 LỚP GIAO DIỆN (GUI)                    LỚP NGHIỆP VỤ (BLL)                         LỚP DỮ LIỆU (DAL)
 ───────────────────                    ───────────────────                         ─────────────────
 App WinForms                           Quanlychuoikhachsan/Application/Reports     Infrastructure/Persistence/Reports
  Pages/Reports/ReportsPage.*.cs  ──┐    ├─ Overview/ReportService           ──►   ├─ OverviewReportRepository
  Pages/Dashboard/DashboardPage.* ──┤    ├─ InvoiceStats/InvoiceStatsService ──►   ├─ InvoiceStatsRepository
        │ gọi HTTP (ApiClient)      │    └─ Operational/OperationalReportService ► ├─ OperationalReportRepository
        ▼                           │                 ▲                            └─ ReportRows (record 1 dòng dữ liệu)
 API Controllers (nhận request)  ◄──┘                 │ gọi qua interface                      │
  Api/Controllers/ReportsController ──────────────────┤ IReportService                         ▼
  Api/Controllers/InvoiceStatsController ─────────────┤ IInvoiceStatsService          HotelDbContext (EF Core)
  Api/Controllers/OperationalReportsController ───────┘ IOperationalReportService     → bảng MySQL
```

- **Controller** chỉ nhận tham số rồi gọi service, **không truy vấn database**.
- **Service** (BLL) làm toàn bộ việc lọc, nhóm, cộng, tính phần trăm; đọc dữ liệu **chỉ qua biến `data`** (repository), ví dụ `private readonly InvoiceStatsRepository data = new(db);`.
- **Repository** (DAL) chỉ chạy truy vấn LINQ (bảng nào → lọc gì → lấy cột nào), **không cộng, không nhóm theo kỳ**.
- **DTO** (các `record` trong file `...Dtos.cs`) là dữ liệu trả về, đi từ BLL lên GUI.

---

## 2. Danh sách file và vai trò

### 2.1. API – Lớp nghiệp vụ (`Quanlychuoikhachsan/Application/Reports/`)

| Thư mục / File | Nghĩa | Nội dung |
|---|---|---|
| `Common/ReportStatus.cs` | Trạng thái dùng trong báo cáo | Hằng số mã trạng thái (`"DA_HUY"`, `"THANH_CONG"`…) |
| `Common/ReportPeriods.cs` | Chia kỳ thống kê | Chia thời gian thành tháng / quý / năm; `ReportScope`, `PeriodOptions` |
| `Overview/IReportService.cs` | Giao diện dịch vụ báo cáo tổng quan | Khai báo 3 hàm: Dashboard, Revenue, Occupancy |
| `Overview/ReportService.cs` | Dịch vụ báo cáo tổng quan | Doanh thu, công suất phòng, công nợ |
| `Overview/ReportDtos.cs` | Dữ liệu báo cáo tổng quan | `DashboardResponse`, `RevenueReportResponse`, `OccupancyReportResponse` |
| `InvoiceStats/IInvoiceStatsService.cs` | Giao diện dịch vụ thống kê hóa đơn | Khai báo 4 hàm thống kê |
| `InvoiceStats/InvoiceStatsService.cs` | Dịch vụ thống kê hóa đơn – phần chung | Đọc hóa đơn, phiếu nhập, phiếu hoàn |
| `InvoiceStats/InvoiceStatsService.ByPeriod.cs` | … theo kỳ | Thống kê 1: hóa đơn theo tháng/quý/năm |
| `InvoiceStats/InvoiceStatsService.ByStaff.cs` | … theo nhân viên | Thống kê 2: hóa đơn theo nhân viên lập |
| `InvoiceStats/InvoiceStatsService.ByProduct.cs` | … theo sản phẩm | Thống kê 3: doanh thu theo dịch vụ / loại phòng |
| `InvoiceStats/InvoiceStatsService.Revenue.cs` | … doanh thu – chi | Thống kê 4: thu, chi, lợi nhuận |
| `InvoiceStats/InvoiceStatsDtos.cs` | Dữ liệu thống kê hóa đơn | Các record kết quả của 4 thống kê |
| `Operational/IOperationalReportService.cs` | Giao diện dịch vụ báo cáo vận hành | Khai báo 9 hàm báo cáo |
| `Operational/OperationalReportService.cs` | Dịch vụ báo cáo vận hành – phần chung | Hàm đổi khoảng ngày sang UTC |
| `Operational/OperationalReportService.Bookings.cs` | … đặt phòng | Đặt phòng theo trạng thái, hủy, cọc, hoàn |
| `Operational/OperationalReportService.Services.cs` | … dịch vụ | Doanh thu từng dịch vụ |
| `Operational/OperationalReportService.Customers.cs` | … khách hàng | Khách quay lại, đánh giá, top chi tiêu |
| `Operational/OperationalReportService.Inventory.cs` | … kho | Nhập – xuất – tồn, chi tiết mặt hàng |
| `Operational/OperationalReportService.Occupancy.cs` | … công suất theo kỳ | Công suất phòng theo ngày/tháng/quý/năm |
| `Operational/OperationalReportService.Purchases.cs` | … chi phí nhập hàng | Chi phí nhập theo nhà cung cấp |
| `Operational/OperationalReportService.RevenueBreakdown.cs` | … cơ cấu doanh thu | Doanh thu theo ngày / phương thức TT / loại phòng |
| `Operational/OperationalReportService.Operations.cs` | … vận hành trong ngày | Phòng theo trạng thái, khách đến/đi |
| `Operational/OperationalReportDtos.cs` | Dữ liệu báo cáo vận hành | Các record kết quả của 9 báo cáo |

> Các file có dấu chấm giữa tên (vd `InvoiceStatsService.ByStaff.cs`) là **partial class**: cùng một class, chỉ chia ra nhiều file cho dễ đọc. Tất cả dùng chung namespace `Quanlychuoikhachsan.Application.Reports`.

### 2.1b. API – Lớp dữ liệu (`Quanlychuoikhachsan/Infrastructure/Persistence/Reports/`)

| File | Nghĩa | Dùng cho service | Hàm (mỗi hàm = 1 truy vấn) |
|---|---|---|---|
| `InvoiceStatsRepository.cs` | Truy vấn thống kê hóa đơn | `InvoiceStatsService` | `LoadRoomInvoicesAsync`, `LoadServiceInvoicesAsync`, `LoadStaffNamesAsync`, `LoadRoomChargeByTypeAsync`, `LoadServiceLinesAsync`, `LoadRoomLinesAsync`, `LoadPurchasesAsync`, `LoadRefundsAsync`, `LoadRoomPaymentsAsync`, `LoadServicePaymentsAsync`, `LoadDepositsReceivedAsync`, `LoadClosedBookingsAsync`, `LoadPaidDepositsAsync`, `LoadRefundedByDepositAsync`, `LoadClosedAtAsync` |
| `OverviewReportRepository.cs` | Truy vấn báo cáo tổng quan | `ReportService` | `CountBookingsAsync`, `LoadInvoiceDuesAsync`, `LoadRoomInvoicesAsync`, `SumServiceInvoicesAsync`, `CountActiveRoomsAsync`, `LoadSoldNightPricesAsync` |
| `OperationalReportRepository.cs` | Truy vấn báo cáo vận hành | `OperationalReportService` | các hàm `Load…` / `Count…` của DP, DV, KH, KHO, CSK, NH, CC, VH |
| `ReportRows.cs` | Record chứa 1 dòng dữ liệu đọc từ DB | cả 3 | `MoneyRow(Time, Amount)`, `InvoiceRow(NgayLap, TongTien, NhanVienLapId)`, `StaffNameRow`, `ServiceLineRow`, `RoomLineRow`… |

Mỗi hàm DAL có ghi chú cho biết báo cáo nào dùng, ví dụ `/// <summary>[HD-B2] [NV-B2] [DT-B2] Hóa đơn phòng đã lập …</summary>`.

### 2.2. API – Lớp giao diện (`Quanlychuoikhachsan/Api/Controllers/`)

| File | Nghĩa | Đường dẫn API |
|---|---|---|
| `ReportsController.cs` | Bộ điều khiển báo cáo tổng quan | `v1/reports/dashboard`, `/revenue`, `/occupancy` |
| `InvoiceStatsController.cs` | Bộ điều khiển thống kê hóa đơn | `v1/reports/invoice-stats/periods`, `/staff`, `/products`, `/revenue` |
| `OperationalReportsController.cs` | Bộ điều khiển báo cáo vận hành | `v1/reports/bookings`, `/services`, `/customers`, `/inventory`, `/inventory/item`, `/occupancy-periods`, `/purchases`, `/revenue-breakdown`, `/operations` |

Đăng ký service: `Program.cs`, các dòng `AddScoped<IReportService, ReportService>`, `AddScoped<IInvoiceStatsService, InvoiceStatsService>`, `AddScoped<IOperationalReportService, OperationalReportService>`.

### 2.3. App WinForms – Lớp giao diện (`HotelAdmin.WinForms/`)

| File | Nghĩa | Tab / nội dung | API gọi |
|---|---|---|---|
| `Pages/Reports/ReportsPage.cs` | Trang báo cáo – khung | Danh sách tab, hàm gọi API chung | — |
| `Pages/Reports/ReportsPage.PeriodFilter.cs` | Bộ lọc kỳ | Hàng "Xem · Từ năm · đến năm · Gộp theo", nút Xem / Xuất Excel | — |
| `Pages/Reports/ReportsPage.Revenue.cs` | Tab doanh thu | "Doanh thu" | `invoice-stats/revenue` |
| `Pages/Reports/ReportsPage.InvoicesByPeriod.cs` | Tab hóa đơn theo thời gian | "HĐ theo thời gian" | `invoice-stats/periods` |
| `Pages/Reports/ReportsPage.InvoicesByStaff.cs` | Tab hóa đơn theo nhân viên (xếp hạng) | "HĐ theo nhân viên" | `invoice-stats/staff` |
| `Pages/Reports/ReportsPage.InvoicesByCustomer.cs` | Tab hóa đơn theo khách hàng (xếp hạng) – 07/12/2026 | "HĐ theo khách hàng" | `invoice-stats/customers` |
| `Pages/Reports/ReportsPage.ProductsByYear.cs` | Tab sản phẩm (xếp hạng, đã gộp tab Dịch vụ) | "Sản phẩm" | `invoice-stats/products` |
| `Pages/Reports/ReportsPage.Ranking.cs` | Bố cục xếp hạng dùng chung 3 tab trên | Ô "Hiển thị Top 5 / Top 10 / Tất cả", biểu đồ top 5 (trái), bảng PivotGrid (phải) | — |
| `Pages/Reports/ReportsPage.Bookings.cs` | Tab đặt phòng | "Đặt phòng & công suất" | `bookings`, `occupancy`, `occupancy-periods` |
| `Pages/Reports/ReportsPage.Customers.cs` | Tab khách hàng | "Khách hàng" | `customers` |
| `Pages/Reports/ReportsPage.Inventory.cs` | Tab kho | "Nhập – xuất – tồn" | `inventory`, `inventory/item`, `purchases` |
| `Pages/Reports/ReportsPage.Operations.cs` | Tab vận hành | "Vận hành hôm nay" | `operations` |
| `Pages/Reports/ReportsPage.Export.cs` | Xuất file | Nút "Xuất Excel" (.xlsx / .csv) | — |
| `Pages/Reports/ReportView.cs` | Khung một tab báo cáo | Hàng KPI + lưới thẻ biểu đồ / bảng | — |
| `Pages/Dashboard/DashboardPage.cs` | Trang tổng quan – khung | Khai báo thẻ, biểu đồ | — |
| `Pages/Dashboard/DashboardPage.Layout.cs` | … bố cục | Sắp xếp thẻ, biểu đồ | — |
| `Pages/Dashboard/DashboardPage.Data.cs` | … nạp dữ liệu | Gọi API, đổ số liệu | `dashboard`, `revenue`, `occupancy` |
| `Pages/Dashboard/DashboardPage.Grid.cs` | … lưới booking | Danh sách booking, lọc | (API đặt phòng) |
| `Forms/Dialogs/ReportDetailDialogs.cs` | Hộp thoại chi tiết báo cáo | Bấm thẻ "Nhân viên dẫn đầu" (`StaffLeaderDialog`), "Sản phẩm dẫn đầu" / "Loại phòng doanh thu cao nhất" (`ProductLeaderDialog`) | `v1/staff/{id}` (chức vụ, nếu có quyền) |
| `Controls/StatCard.cs` | Thẻ chỉ số (KPI) | Ở màn Báo cáo (`WrapText`): tiêu đề / ghi chú 2 dòng, giá trị tự thu nhỏ, rê chuột hiện số tiền đầy đủ, thẻ dẫn đầu bấm được (con trỏ bàn tay) | — |
| `Controls/Charts/ChartBase.cs` | Lớp nền biểu đồ | Vẽ bằng GDI+, tooltip | — |
| `Controls/Charts/AreaChart.cs` | Biểu đồ vùng | Doanh thu theo tháng (trang Tổng quan) | — |
| `Controls/Charts/BarChart.cs` | Biểu đồ cột | Cột theo kỳ, nhiều chuỗi (`BarSeries`) | — |
| `Controls/Charts/HBarChart.cs` | Biểu đồ cột ngang | Top dịch vụ, top khách | — |
| `Controls/Charts/DonutChart.cs` | Biểu đồ tròn rỗng | Tỷ lệ theo trạng thái (`ChartSegment`) | — |
| `Controls/Charts/SegmentBar.cs` | Thanh phân đoạn | Tình trạng phòng | — |
| `Services/SimpleXlsx.cs` | Tạo file Excel | Ghi .xlsx không cần thư viện ngoài | — |

---

## 3. Bảng dịch tên

### 3.1. Class, interface, record

| Tên trong code | Nghĩa tiếng Việt |
|---|---|
| `IReportService` / `ReportService` | Giao diện / dịch vụ báo cáo tổng quan |
| `IInvoiceStatsService` / `InvoiceStatsService` | Giao diện / dịch vụ thống kê hóa đơn |
| `IOperationalReportService` / `OperationalReportService` | Giao diện / dịch vụ báo cáo vận hành |
| `ReportsController` | Bộ điều khiển báo cáo |
| `InvoiceStatsController` | Bộ điều khiển thống kê hóa đơn |
| `OperationalReportsController` | Bộ điều khiển báo cáo vận hành |
| `ReportStatus` | Mã trạng thái dùng trong báo cáo |
| `ReportPeriods` | Bộ chia kỳ báo cáo |
| `ReportScope` | Phạm vi (khoảng) thống kê |
| `PeriodOptions` | Tùy chọn kỳ |
| `ReportRange` | Khoảng ngày báo cáo |
| `DashboardResponse` | Số liệu trang tổng quan |
| `RevenueReportResponse` | Kết quả báo cáo doanh thu |
| `OccupancyReportResponse` | Kết quả báo cáo công suất phòng |
| `InvoicePeriodRow` / `InvoicePeriodStats` | Dòng / kết quả thống kê hóa đơn theo kỳ |
| `StaffPeriodRow` / `StaffTotalRow` / `StaffStats` | Dòng nhân viên theo kỳ / tổng của nhân viên / kết quả thống kê nhân viên |
| `ProductYearRow` / `ProductStats` | Dòng sản phẩm theo kỳ / kết quả thống kê sản phẩm |
| `RevenuePeriodRow` / `RevenueStats` | Dòng doanh thu – chi theo kỳ / kết quả doanh thu – chi |
| `InvoiceItem` | Một hóa đơn (đã đổi sang giờ VN) – dùng nội bộ |
| `BookingReport`, `BookingStatusRow`, `CancellationStatusRow` | Báo cáo đặt phòng, dòng theo trạng thái, dòng yêu cầu hủy |
| `ServiceUsageRow` | Dòng sử dụng dịch vụ |
| `CustomerReport`, `TopSpenderRow` | Báo cáo khách hàng, dòng khách chi tiêu nhiều |
| `InventoryReportRow` | Dòng nhập – xuất – tồn |
| `InventoryItemReport`, `ItemSupplierRow`, `ItemTransactionRow`, `ItemLotRow` | Chi tiết mặt hàng, nhà cung cấp, giao dịch kho, lô hàng |
| `OccupancyPeriodReport`, `OccupancyPeriodRow` | Báo cáo / dòng công suất theo kỳ |
| `PurchaseReport`, `SupplierPurchaseRow` | Báo cáo chi phí nhập hàng / dòng theo nhà cung cấp |
| `RevenueBreakdownReport`, `DailyRevenueRow`, `PaymentMethodRow`, `RoomTypeRevenueRow` | Cơ cấu doanh thu / theo ngày / theo phương thức TT / theo loại phòng |
| `OperationsReport`, `RoomStatusCount` | Báo cáo vận hành / số phòng theo trạng thái |
| `ReportsPage` | Trang Báo cáo (App) |
| `ReportView` | Khung hiển thị một tab báo cáo |
| `PeriodFilter` | Bộ lọc kỳ |
| `DashboardPage` | Trang Tổng quan |
| `StatCard` | Thẻ chỉ số (KPI) |
| `ModernGrid` | Bảng dữ liệu |
| `StaffLeaderDialog` / `ProductLeaderDialog` | Hộp thoại nhân viên dẫn đầu / sản phẩm dẫn đầu |
| `StaffTotal` / `ProductTotal` | Tổng của một nhân viên / một sản phẩm trong kỳ (dữ liệu cho hộp thoại) |
| `WrapText`, `Detail`, `DetailRequested` | (của StatCard) cho xuống dòng / dòng chú thích khi rê chuột / sự kiện bấm thẻ |
| `SimpleXlsx` | Bộ ghi file Excel đơn giản |

### 3.2. Hàm (method)

| Tên hàm | Nghĩa |
|---|---|
| `DashboardAsync` | Lấy số liệu tổng quan |
| `RevenueAsync` | Tính doanh thu |
| `OccupancyAsync` | Tính công suất phòng |
| `ByPeriodAsync` | Thống kê theo kỳ |
| `ByStaffAsync` | Thống kê theo nhân viên |
| `ByProductAsync` | Thống kê theo sản phẩm |
| `LoadInvoicesAsync` | (BLL, dùng chung) Đọc hóa đơn phòng + dịch vụ qua DAL, đổi giờ VN |
| `InScope` | (BLL) Đổi khoản tiền sang giờ VN, giữ ngày thuộc kỳ |
| `LoadRetainedDepositsAsync` | (BLL) Tính phí hủy / cọc giữ |
| `LoadPurchasesAsync` | (DAL) Đọc phiếu nhập hàng |
| `LoadRefundsAsync` | (DAL) Đọc phiếu hoàn tiền |
| `LoadRoomPaymentsAsync` / `LoadServicePaymentsAsync` | (DAL) Đọc thanh toán hóa đơn phòng / dịch vụ |
| `LoadDepositsReceivedAsync` | (DAL) Đọc cọc đã nhận |
| `LoadInvoiceDuesAsync` | (DAL) Số còn nợ của từng hóa đơn phòng chưa thanh toán xong |
| `BookingsAsync` | Báo cáo đặt phòng |
| `ServicesAsync` | Báo cáo dịch vụ |
| `CustomersAsync` | Báo cáo khách hàng (gồm top 5 khách chi tiêu) |
| `InventoryAsync` / `InventoryItemAsync` | Báo cáo tồn kho / chi tiết mặt hàng |
| `OccupancyPeriodsAsync` | Công suất theo kỳ |
| `PurchasesAsync` | Chi phí nhập hàng |
| `RevenueBreakdownAsync` | Cơ cấu doanh thu |
| `OperationsAsync` | Vận hành trong ngày |
| `Resolve` | Chuẩn hóa yêu cầu thành phạm vi thống kê |
| `PeriodStart` / `NextPeriod` | Ngày đầu kỳ / ngày đầu kỳ kế tiếp |
| `Describe` | Tạo khóa + nhãn của kỳ |
| `Key` | Khóa kỳ chứa một ngày (vd `2026-03`) |
| `YearRange` | Khoảng thời gian từ năm … đến năm … |
| `NormalizeGroupBy` | Kiểm tra cách gộp kỳ hợp lệ |
| `AllPeriods` | Liệt kê mọi kỳ trong khoảng |
| `UtcRange` | Đổi khoảng ngày sang giờ UTC |
| `Keep` | Có tính thời điểm này vào thống kê không |
| `ExportCsv`, `BuildXlsx`, `BuildCsv` | Xuất file, tạo file Excel, tạo file CSV |

### 3.3. Thuộc tính hay gặp trong dữ liệu trả về

| Tên | Nghĩa | Tên | Nghĩa |
|---|---|---|---|
| `From` / `To` | Từ ngày / đến ngày | `GroupBy` | Gộp theo (tháng/quý/năm) |
| `Period` / `Label` | Khóa kỳ / nhãn kỳ | `Months` | Số tháng gần nhất |
| `RoomRevenue` / `RoomTotal` | Doanh thu tiền phòng | `ServiceRevenue` / `ServiceTotal` | Doanh thu dịch vụ |
| `Revenue` / `TotalRevenue` / `Total` | Tổng doanh thu / tổng tiền | `Compensation` | Tiền bồi thường |
| `Vat` / `Tax` | Thuế | `Collected` | Tiền thực thu |
| `Expense` / `ExpenseTotal` | Tổng chi | `PurchaseExpense` | Chi nhập hàng |
| `RefundExpense` | Chi hoàn tiền | `Profit` | Lợi nhuận |
| `InvoiceCount` | Số hóa đơn | `OutstandingInvoices` | Công nợ |
| `Occupancy` | Công suất phòng (%) | `Adr` | Giá phòng bình quân |
| `RevPar` | Doanh thu / phòng sẵn có | `OccupiedRoomNights` | Phòng-đêm có khách |
| `AvailableRoomNights` | Phòng-đêm sẵn có | `Bookings` | Số đặt phòng |
| `EmployeeCode` / `EmployeeName` | Mã / tên nhân viên | `Kind` | Loại sản phẩm |
| `Quantity` / `Amount` | Số lượng / thành tiền | `Requests` | Số lượt yêu cầu |
| `Guests` / `Returning` / `FirstTime` | Khách / khách quay lại / khách lần đầu | `NewProfiles` | Hồ sơ khách mới |
| `Reviews` / `AverageRating` | Số đánh giá / điểm TB | `TopSpenders` | Khách chi tiêu nhiều |
| `Opening` / `Received` / `Issued` / `Closing` | Tồn đầu / nhập / xuất / tồn cuối | `Minimum` / `BelowMinimum` | Mức tối thiểu / dưới mức |
| `PurchaseValue` | Giá trị nhập | `NeedToOrder` | Cần nhập thêm |
| `Goods` / `Discount` | Tiền hàng / chiết khấu | `Orders` | Số phiếu nhập |
| `Arrivals` / `Departures` | Khách đến / khách đi | `PendingCancellations` | Yêu cầu hủy chờ duyệt |
| `Partial` / `Current` | Kỳ chưa trọn / kỳ hiện tại | `Deposits` / `Refunds` | Tiền cọc / tiền hoàn |

### 3.4. Mã trạng thái (`ReportStatus`)

| Hằng số | Giá trị trong DB | Nghĩa |
|---|---|---|
| `InvoiceDraft` | `NHAP` | Hóa đơn nháp – không tính |
| `InvoiceCancelled` | `DA_HUY` | Hóa đơn đã hủy – không tính |
| `InvoicePaid` | `DA_THANH_TOAN` | Hóa đơn đã thanh toán |
| `PaymentSuccess` | `THANH_CONG` | Thanh toán / hoàn tiền thành công |
| `DepositPaid` | `DA_THANH_TOAN` | Cọc đã thanh toán |
| `BookingBooked` | `BOOKED` | Đã đặt, chưa đến |
| `StayInHouse` | `DANG_O` | Đang ở |
| `StayCheckedOut` | `DA_TRA` | Đã trả phòng |
| `CancellationPending` | `CHO_DUYET` | Yêu cầu hủy chờ duyệt |
| `RoomOutOfService` | `NGUNG_SU_DUNG` | Phòng ngừng sử dụng |
| `ServiceDone` | `HOAN_THANH` | Dịch vụ đã phục vụ xong |
| `PurchaseConfirmed` | `DA_XAC_NHAN` | Phiếu nhập đã xác nhận |
| `LineRoomCharge` | `TIEN_PHONG` | Dòng tiền phòng (1 dòng = 1 đêm) |
| `ProductService` / `ProductRoomType` | `DICH_VU` / `LOAI_PHONG` | Loại sản phẩm |
| `CompensationCampaign` | `BOI_THUONG` | Đợt tặng voucher bồi thường |

---

## 4. Công thức tính

| Chỉ số | Công thức | Ở đâu |
|---|---|---|
| Doanh thu phòng | Σ (tiền phòng + phụ thu) của hóa đơn phòng đã lập (bỏ `NHAP`, `DA_HUY`) | `ReportService.RevenueAsync` |
| Tổng doanh thu (báo cáo tổng quan) | tiền phòng + dịch vụ + bồi thường + VAT | `ReportService.RevenueAsync` |
| Công nợ | Σ max(0, tổng hóa đơn − cọc đã áp dụng − đã thanh toán) của hóa đơn chưa thanh toán xong | `ReportService.DashboardAsync` `[TQ-B4]` + DAL `LoadInvoiceDuesAsync` |
| Phòng-đêm sẵn có | số phòng hoạt động × số ngày | `ReportService.OccupancyAsync` |
| Công suất phòng (%) | phòng-đêm có khách × 100 ÷ phòng-đêm sẵn có | `OccupancyAsync`, `OccupancyPeriodsAsync` |
| ADR | doanh thu phòng ÷ phòng-đêm có khách | `OccupancyAsync` |
| RevPAR | doanh thu phòng ÷ phòng-đêm sẵn có | `OccupancyAsync` |
| Tổng tiền hóa đơn (thống kê) | Σ tổng tiền hóa đơn phòng + hóa đơn dịch vụ đã lập | `InvoiceStatsService.LoadInvoicesAsync` |
| Phí hủy / cọc giữ | Σ max(0, cọc đã trả − đã hoàn) của booking Đã hủy / Không đến, ghi vào lúc hủy | `LoadRetainedDepositsAsync` |
| Doanh thu (tab Doanh thu) | tiền phòng + tiền dịch vụ + phí hủy / cọc giữ | `InvoiceStatsService.RevenueAsync` `[DT-B4]` |
| Tiền đã thu | thanh toán thành công + cọc đã nhận − tiền đã hoàn | `[DT-B4]` |
| Tổng chi | phiếu nhập hàng đã xác nhận (tiền hoàn cho khách **không** phải chi phí) | `[DT-B4]`, `[HD-B4]` |
| Thu – chi | doanh thu − tổng chi | `[DT-B4]` |
| Quý của một tháng | (tháng − 1) ÷ 3 + 1 (chia lấy phần nguyên) | `ReportPeriods.Key` |
| Top 5 khách | nhóm theo khách → cộng tiền → sắp giảm dần → lấy 5 | `[KH-B3]` |
| Tồn cuối | tồn đầu + nhập − xuất (= Σ mọi giao dịch kho đến hết kỳ) | `OperationalReportService.InventoryAsync` |
| Cần nhập thêm | max(0, mức tối thiểu − tồn cuối) | `InventoryItemAsync` |
| Thành tiền phiếu nhập | tiền hàng − chiết khấu + thuế | `PurchasesAsync` |
| Khách lần đầu | số khách có lượt ở − khách quay lại | `CustomersAsync` |

Quy ước thời gian: database lưu giờ **UTC**; báo cáo nhóm theo **giờ Việt Nam** (`HotelTime.Local`). Khoảng ngày `from`–`to` tính **cả hai đầu**.

---

## 5. Nếu thầy xóa một class – viết lại theo thứ tự nào?

1. **Build lại solution.** Lỗi build chỉ đúng chỗ thiếu:
   - Xóa **service** (vd `ReportService.cs`) → lỗi ở `Program.cs` (đăng ký) và controller. Interface + DTO vẫn còn, nên biết ngay hàm nào cần viết, nhận gì, trả gì.
   - Xóa **một file partial** (vd `InvoiceStatsService.ByStaff.cs`) → lỗi *"does not implement interface member ByStaffAsync"*: chỉ cần viết lại đúng hàm đó.
   - Xóa **controller** → App gọi API sẽ báo 404; xem bảng 2.2 để biết đường dẫn.
   - Xóa **DTO** → lỗi ở service và controller; viết lại record theo bảng 3.3 (tên thuộc tính phải giữ nguyên).
2. **Viết lại theo thứ tự từ dưới lên:** DTO → interface → service → đăng ký trong `Program.cs` → controller → giao diện.
   Có lớp DAL: DTO → **repository (DAL)** → interface → service → controller → giao diện.
3. **Trong service, viết theo các bước `// [XX-B1]…[XX-B5]`** đã ghi trong code: kỳ → đọc dữ liệu (DAL) → nhóm → tính → trả record.
4. **Kiểm tra lại:** chạy `dotnet test` (các test `LmtRegressionTests`, `PurchaseCostAndAuditTests`, `LmtLatestDatabaseTests` có kiểm báo cáo), rồi mở App xem các tab Báo cáo.

**Lưu ý:** API `v1/reports/revenue-breakdown` hiện chưa có tab nào trong App hiển thị (chỉ được liệt kê trong `Navigation/Modules.cs` và được test gọi).

---

## 6. Mã đoạn code – tra nhanh bằng Ctrl+Shift+F

Mã = **báo cáo** + **bước**. Ví dụ `[DT-B4]` = báo cáo Doanh thu, bước 4 (tính).

| Mã báo cáo | Báo cáo | Mã báo cáo | Báo cáo |
|---|---|---|---|
| `DT` | Doanh thu – chi | `DP` | Đặt phòng, hủy, cọc, hoàn |
| `HD` | Hóa đơn theo tháng/quý/năm | `DV` | Doanh thu từng dịch vụ |
| `NV` | Hóa đơn theo nhân viên | `KH` | Khách hàng (top 5) |
| `SP` | Doanh thu theo sản phẩm | `KHO` / `KHOCT` | Nhập – xuất – tồn / chi tiết mặt hàng |
| `TQ` | Trang Tổng quan | `NH` | Chi phí nhập hàng theo NCC |
| `DTN` | Doanh thu theo khoảng ngày | `CC` | Cơ cấu doanh thu |
| `CS` | Công suất, ADR, RevPAR | `VH` | Vận hành hôm nay |
| `CSK` | Công suất theo kỳ | `CHUNG` | Phần dùng chung |

| Bước | Lớp | Nghĩa |
|---|---|---|
| `-API` | Controller | Hàm nhận request của báo cáo |
| `-B1` … `-B5` | BLL (service) | B1 kỳ / khoảng ngày → B2 đọc dữ liệu qua DAL → B3 nhóm → B4 tính → B5 trả kết quả |
| `[..-B2]` trên `/// <summary>` | DAL (repository) | Hàm truy vấn mà bước B2 của báo cáo đó gọi |
| `-G1` … `-G5.4` | GUI (tab WinForms) | G1 bộ lọc → G2 thẻ số → G3 biểu đồ → G4 bảng → G5 bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 vẽ biểu đồ → G5.4 đổ bảng |
| `BDC/BDT/BDN/BDV/BDP-V1` … `-V7` | Biểu đồ | V1 nền / chưa có dữ liệu → V2 khung + max trục Y → V3 lưới + nhãn Y → V4 vẽ cột/lát/đường → V5 nhãn X → V6 chú thích → V7 tooltip |

Tiền tố biểu đồ: `BDC` cột (`BarChart`), `BDT` tròn (`DonutChart`), `BDN` thanh ngang (`HBarChart`), `BDV` vùng (`AreaChart`), `BDP` thanh phân đoạn (`SegmentBar`); `BD-CHUNG` = `NiceMax`, `PaintEmpty`, `DrawTooltip` trong `ChartBase`.

---

## 7. Luyện viết lại: `tools/LuyenTap`

Công cụ dòng lệnh riêng để ôn, **không nằm trong solution**, không ảnh hưởng chức năng. Chạy ở thư mục gốc đồ án:

| Lệnh | Việc |
|---|---|
| `dotnet run --project tools/LuyenTap -- ds` | Liệt kê mọi đoạn có mã (thêm mã để lọc: `ds DT`, `ds DAL`) |
| `dotnet run --project tools/LuyenTap -- xoa` | Xóa ngẫu nhiên một đoạn (`xoa DT`, `xoa DT-B4`, `xoa DAL` để chọn) |
| `dotnet run --project tools/LuyenTap -- kiemtra` | Chấm % giống bản gốc theo từng câu lệnh (bỏ qua khoảng trắng, xuống dòng, ghi chú) |
| `dotnet run --project tools/LuyenTap -- dapan` | Xem code gốc |
| `dotnet run --project tools/LuyenTap -- khoiphuc` | Trả lại code gốc – **luôn chạy khi luyện xong** |

Viết code giữa 2 dòng đánh dấu `// >>> VIẾT LẠI ĐOẠN [..]` và `// <<< HẾT ĐOẠN [..]`. Viết khác mà đúng logic vẫn được: build và mở App xem số có giống không.
