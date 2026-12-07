# Bước 1 – Báo cáo phía API: tách 3 lớp rõ ràng + khuôn 5 bước + mã vị trí

**Chép trên bản đã có gói "lần 2" (S-01 → S-14).**
Bước này giữ nguyên mọi chức năng, mọi con số, mọi tên dữ liệu trả về, nên App và Web không phải sửa.
Không đổi database.

## Cách chép
1. Tắt API.
2. Chép thư mục `ban_sua_bao_cao_buoc1_API` vào thư mục gốc đồ án, chọn Replace.
   Gói có 4 file mới trong `Infrastructure/Persistence/Reports/` và 18 file sửa.
   Hoặc dùng git: `git apply bao_cao_buoc1_API.patch`.
3. Build lại, chạy `dotnet test`. Các test báo cáo cũ phải vẫn xanh, vì số liệu không đổi.
4. Mở App và xem lại vài tab báo cáo, so với trước khi chép: số phải giống hệt.

---

## 1. Ba lớp của phần báo cáo

```
GUI (giao diện)                         BLL (nghiệp vụ)                                DAL (dữ liệu)
App WinForms: Pages/Reports/*.cs        Application/Reports/                            Infrastructure/Persistence/
API Controller: chỉ nhận tham số  ───►    Overview/ReportService.cs            ───►       Reports/OverviewReportRepository.cs
  ReportsController                        InvoiceStats/InvoiceStatsService.*.cs ───►     Reports/InvoiceStatsRepository.cs
  InvoiceStatsController                   Operational/OperationalReportService.* ───►    Reports/OperationalReportRepository.cs
  OperationalReportsController             (chia kỳ, nhóm, cộng, tính %)                   (CHỈ truy vấn database)
                                                                                         HotelDbContext + bảng MySQL
```

| Câu cô có thể hỏi | Trả lời |
|---|---|
| Dòng nào đọc database? | Chỉ trong 3 file `...Repository.cs` (thư mục `Infrastructure/Persistence/Reports`). Service **không còn** dòng `db.` nào. |
| Service lấy dữ liệu thế nào? | Qua biến `data` (vd `await data.LoadPurchasesAsync(...)`). Biến này được tạo ở đầu mỗi service: `private readonly XxxRepository data = new(db);` |
| Controller làm gì? | Chỉ nhận tham số, gọi service, trả kết quả. Không tính toán, không truy vấn. |
| Dữ liệu DAL trả về là gì? | Các "dòng thô" trong `ReportRows.cs` (vd `MoneyRow(Time, Amount)`, `InvoiceRow(NgayLap, TongTien, NhanVienLapId)`). Thời gian vẫn là giờ UTC như trong database. BLL mới đổi sang giờ Việt Nam. |

## 2. Khuôn 5 bước – mọi hàm thống kê đều viết theo thứ tự này

| Bước | Làm gì | Ví dụ trong `InvoiceStatsService.Revenue.cs` |
|---|---|---|
| **B1** | Xác định kỳ / khoảng ngày | `var scope = ReportPeriods.Resolve(...)` |
| **B2** | Đọc dữ liệu **qua DAL** | `await data.LoadPurchasesAsync(scope.Start, scope.End, ct)` |
| **B3** | Lọc / nhóm theo kỳ | `purchases.ToLookup(x => Key(x.Local), x => x.Amount)` |
| **B4** | Tính toán | `var revenue = room + service + kept;` |
| **B5** | Trả kết quả (DTO) | `return new RevenueStats(...)` |

Hàm nào không cần một bước thì vẫn có dòng ghi chú, vd `// [TQ-B3] (không cần nhóm)`, để mọi hàm đều đủ 5 mốc.

## 3. Mã vị trí – Ctrl+F (Ctrl+Shift+F để tìm cả solution) là ra dòng code

Cú pháp: `[MÃ-BƯỚC]`. Ví dụ `[DT-B4]` = báo cáo Doanh thu, bước 4 (tính toán).
`[DT-API]` = hàm controller của báo cáo đó. Hàm DAL ghi mã bước B2 mà nó phục vụ.

| Mã | Báo cáo | Tab App | BLL (file) | API |
|---|---|---|---|---|
| **TQ** | Trang Tổng quan | Tổng quan | Overview/ReportService.cs – `DashboardAsync` | GET v1/reports/dashboard |
| **DTN** | Doanh thu theo khoảng ngày | (Tổng quan) | ReportService.cs – `RevenueAsync` | GET v1/reports/revenue |
| **CS** | Công suất phòng, ADR, RevPAR | (Tổng quan, Đặt phòng) | ReportService.cs – `OccupancyAsync` | GET v1/reports/occupancy |
| **HD** | Hóa đơn theo thời gian | HĐ theo thời gian | InvoiceStatsService.ByPeriod.cs | GET …/invoice-stats/periods |
| **NV** | Hóa đơn theo nhân viên | HĐ theo nhân viên | InvoiceStatsService.ByStaff.cs | GET …/invoice-stats/staff |
| **KH** | Hóa đơn theo khách hàng | HĐ theo khách hàng | InvoiceStatsService.ByCustomer.cs | GET …/invoice-stats/customers |
| **SP** | Doanh thu theo sản phẩm | Sản phẩm | InvoiceStatsService.ByProduct.cs | GET …/invoice-stats/products |
| **DT** | Doanh thu – chi | Doanh thu | InvoiceStatsService.Revenue.cs | GET …/invoice-stats/revenue |
| **DP** | Đặt phòng, hủy, cọc, hoàn | Đặt phòng & công suất | OperationalReportService.Bookings.cs | GET v1/reports/bookings |
| **CSK** | Công suất theo kỳ | Đặt phòng & công suất | OperationalReportService.Occupancy.cs | GET v1/reports/occupancy-periods |
| **DV** | Doanh thu từng dịch vụ | (07/12/2026: tab đã gộp vào "Sản phẩm"; API vẫn giữ) | OperationalReportService.Services.cs | GET v1/reports/services |
| **KH** | Khách hàng | Khách hàng | OperationalReportService.Customers.cs | GET v1/reports/customers |
| **KHO** | Nhập – xuất – tồn | Kho | OperationalReportService.Inventory.cs – `InventoryAsync` | GET v1/reports/inventory |
| **KHOCT** | Chi tiết một mặt hàng | Kho (khung phải) | OperationalReportService.Inventory.cs – `InventoryItemAsync` | GET v1/reports/inventory/item |
| **NH** | Chi phí nhập hàng | Kho | OperationalReportService.Purchases.cs | GET v1/reports/purchases |
| **CC** | Cơ cấu doanh thu | Doanh thu (biểu đồ) | OperationalReportService.RevenueBreakdown.cs | GET v1/reports/revenue-breakdown |
| **VH** | Vận hành trong ngày | Vận hành | OperationalReportService.Operations.cs | GET v1/reports/operations |
| **CHUNG** | Hàm dùng chung | – | `LoadInvoicesAsync`, `InScope`, `UtcRange`, `Utc` | – |

> "…/invoice-stats/…" = `v1/reports/invoice-stats/…` (InvoiceStatsController). Các báo cáo vận hành dùng `v1/reports/…` (OperationalReportsController).

## 4. Công thức cần thuộc

- **Doanh thu [DT]** = hóa đơn phòng + hóa đơn dịch vụ + phí hủy / cọc giữ
- **Tổng chi [DT]** = tiền nhập hàng (phiếu nhập đã xác nhận). Hoàn tiền cho khách **không** phải chi.
- **Thu – chi [DT]** = Doanh thu − Tổng chi
- **Tiền đã thu [DT]** = thanh toán + cọc nhận − tiền đã hoàn
- **Cọc giữ [DT]** = cọc của booking Đã hủy / Không đến − tiền đã hoàn
- **Công suất [CS]** = đêm có khách × 100 ÷ (số phòng × số ngày)
- **ADR [CS]** = doanh thu phòng ÷ đêm có khách
- **RevPAR [CS]** = doanh thu phòng ÷ (số phòng × số ngày)
- **Tồn cuối [KHO]** = tồn đầu + nhập − xuất
- **Công nợ [TQ]** = Σ max(0, tổng hóa đơn − cọc đã trừ − đã thanh toán)

Bước 2 (giao diện App + biểu đồ) và bước 3 (sổ tay + bài luyện tự chấm) mình gửi tiếp sau.
