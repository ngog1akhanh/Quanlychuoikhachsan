# Bước 2 – Ghi chú mã trên giao diện WinForms và biểu đồ

Gói này chỉ THÊM DÒNG GHI CHÚ (`// [..]`), không đổi một dòng code nào.
Chép vào chỉ để tra mã G1–G5 (tab báo cáo) và V1–V7 (biểu đồ) cho khớp với sổ tay; chức năng giữ nguyên.

## Cách chép
Giải nén, chép thư mục `HotelAdmin.WinForms` đè lên thư mục cùng tên trong đồ án (22 file, đường dẫn giữ nguyên).
Sau đó Build lại WinForms (Ctrl+Shift+B).

## 22 file
### Tab báo cáo – `HotelAdmin.WinForms/Pages/Reports/`
| File | Mã |
| --- | --- |
| ReportsPage.Revenue.cs | DT-G1 … DT-G5.4 |
| ReportsPage.InvoicesByPeriod.cs | HD-G1 … HD-G5.4 |
| ReportsPage.InvoicesByStaff.cs | NV-G1 … NV-G5.4 |
| ReportsPage.ProductsByYear.cs | SP-G1 … SP-G5.4 |
| ReportsPage.Bookings.cs | DP-G1 … DP-G5.4 |
| ReportsPage.Services.cs | DV-G1 … DV-G5.4 |
| ReportsPage.Customers.cs | KH-G1 … KH-G5.4 |
| ReportsPage.Inventory.cs | KHO-G1, G2, G4, G5.x |
| ReportsPage.Operations.cs | VH-G2 … VH-G5.x |
| ReportView.cs | CHUNG-GUI |
| ReportsPage.Export.cs | XL-CSV |
| ReportsPage.PeriodFilter.cs | CHUNG-G1 |

### Trang tổng quan – `HotelAdmin.WinForms/Pages/Dashboard/`
DashboardPage.cs, DashboardPage.Data.cs, DashboardPage.Grid.cs, DashboardPage.Layout.cs – mã TQ-G1 … TQ-G5.4

### Biểu đồ – `HotelAdmin.WinForms/Controls/Charts/`
| File | Tiền tố | Mã |
| --- | --- | --- |
| BarChart.cs (cột) | BDC | V1 … V7 |
| DonutChart.cs (tròn) | BDT | V1 … V7 |
| HBarChart.cs (thanh ngang) | BDN | V1 … |
| AreaChart.cs (vùng) | BDV | V1 … |
| SegmentBar.cs (thanh phân đoạn) | BDP | V1 … |
| ChartBase.cs | BD-CHUNG | NiceMax, PaintEmpty, DrawTooltip |

Ý nghĩa G và V: xem mục 4.3, 4.4 trong sổ tay.
