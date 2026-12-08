# Cập nhật theo barem chấm – 07/12/2026

Bản cập nhật bổ sung các mục còn thiếu của barem 10 mục. **Không đổi database**: không cần chạy thêm file SQL nào.

## 1. Cách cài

1. Giải nén file zip, rồi **chép toàn bộ nội dung bên trong thư mục `CapNhatBarem_07_12`** (các thư mục `HotelAdmin.WinForms`, `Quanlychuoikhachsan`, `docs` và các file .md) **đè lên thư mục gốc của repo** (thư mục có `HeThongQuanLyKhachSan.sln`), chọn "Replace" khi được hỏi.
2. **Xóa file** `HotelAdmin.WinForms/Pages/Reports/ReportsPage.Services.cs` (ghi trong `FILE_CAN_XOA.txt`) (tab "Dịch vụ" đã gộp vào tab "Sản phẩm"). Nếu không xóa, project vẫn build nhưng file đó thừa.
3. Mở `HeThongQuanLyKhachSan.sln` → **Rebuild Solution**. Chạy lại API (cổng 5005) và App WinForms.
   - Dùng git: có thể thay bước 1–2 bằng `git apply cap_nhat_barem_07_12.patch`.

## 2. Danh sách thay đổi

### API (3 lớp) – thêm thống kê theo khách hàng
| Lớp | File | Nội dung |
|---|---|---|
| API | `Api/Controllers/InvoiceStatsController.cs` | `GET /v1/reports/invoice-stats/customers` |
| BLL | `Application/Reports/InvoiceStats/InvoiceStatsService.ByCustomer.cs` (mới) | `[KH]` tổng tiền hóa đơn theo khách, theo tháng / quý / năm |
| BLL | `IInvoiceStatsService.cs`, `InvoiceStatsDtos.cs`, `InvoiceStatsService.cs` | khai báo hàm + DTO `CustomerStats` |
| DAL | `Infrastructure/Persistence/Reports/InvoiceStatsRepository.cs`, `ReportRows.cs` | đọc hóa đơn phòng + dịch vụ kèm khách của booking |

### App WinForms
| Mục barem | File | Nội dung |
|---|---|---|
| 1. Main–sub | `Pages/InventoryPage.cs` | Tab **Phiếu nhập**, **Phiếu xuất**: trái danh sách phiếu, phải chi tiết + bảng dòng hàng (giống Hóa đơn, Khuyến mãi) |
| 3. Tìm kiếm nâng cao | `Pages/AdvancedSearchPage.cs` (mới), `Forms/Dialogs/FrmLookup.cs` (mới), `Navigation/Modules.cs`, `Forms/FrmMain.cs` | Menu **Tìm kiếm nâng cao** (nhóm KHÁCH HÀNG): khách hàng, hóa đơn phòng, hóa đơn dịch vụ, mặt hàng, nhà cung cấp – nhiều điều kiện cùng lúc (từ khóa, họ tên, SĐT, CCCD, loại khách, khoảng tiền, khoảng ngày…), không phân biệt dấu |
| 7. Thống kê | `Pages/Reports/ReportsPage.Ranking.cs` (mới), `Controls/PivotGrid.cs` (mới), `ReportsPage.ProductsByYear.cs`, `ReportsPage.InvoicesByStaff.cs`, `ReportsPage.InvoicesByCustomer.cs` (mới), `ReportsPage.cs`, `ReportsPage.PeriodFilter.cs`, `ReportView.cs`, `Controls/Charts/BarChart.cs` | 3 tab **Sản phẩm** (đổi tên từ "Sản phẩm theo năm", gộp tab Dịch vụ), **HĐ theo nhân viên**, **HĐ theo khách hàng** (mới): ô **Hiển thị Top 5 / Top 10 / Tất cả**; trái biểu đồ top 5, phải bảng mỗi dòng một đối tượng – mỗi cột một kỳ – tiêu đề 2 tầng "Năm 2026 / Q1..Q4", dòng tổng, nút "Xem thêm · Top N"; bấm "Xem biểu đồ" ở một dòng để làm nổi trên biểu đồ. Bỏ 2 ô "Gồm kỳ hiện tại" / "So sánh cùng kỳ" ở 3 tab này, bỏ thẻ "Loại phòng doanh thu cao nhất". Xuất Excel giữ tiêu đề 2 tầng |
| 8. Đọc / ghi Excel | `Services/SimpleXlsx.Read.cs` (mới), `Services/SimpleXlsx.cs`, `Forms/Dialogs/ExcelImportDialog.cs` (mới), `Pages/InventoryPage.cs` | **Đọc** file .xlsx (tự viết, không cần NuGet): tab Mặt hàng có nút **Nhập từ Excel** và **Tải file mẫu**; hộp thoại Lập phiếu nhập có nút **Nhập dòng từ Excel…**. Có màn xem trước, dòng lỗi tô đỏ kèm lý do |
| 9. In ấn | `Services/ReportPrinter.cs` (mới), `Pages/BillingPage.cs`, `ReportsPage.Export.cs`, `ReportsPage.PeriodFilter.cs` | **In hóa đơn** phòng / dịch vụ (xem trước → máy in hoặc "Microsoft Print to PDF"), có thông tin khách, bảng dòng, tổng tiền, chữ ký; nút **In** ở mọi tab Báo cáo in bảng số liệu đang xem. Nút "Bản HTML" cũ vẫn giữ |
| 10. Nút "…" | `Forms/Dialogs/FrmLookup.cs`, `Forms/Dialogs/DlgCreateBooking.cs`, `Pages/InventoryPage.cs` | Nút **"…"** cạnh ô Tìm khách (Tạo booking tại quầy): tra cứu nâng cao → chọn → tự điền khách + dòng tóm tắt SĐT/email/CCCD. Hộp thoại phiếu nhập / xuất: **"… Tra cứu nhà cung cấp"** (tự chọn combo), **"… Tra cứu mặt hàng"** (thêm dòng, tự điền đơn giá vốn) |

Tài liệu: `docs/API_ENDPOINTS.md`, `docs/BAN_DO_CODE_BAO_CAO.md`, `HUONG_DAN_BUOC1_API_3_LOP.md` đã thêm các file / endpoint mới.

## 3. Kịch bản demo theo barem

| # | Mục | Thao tác demo |
|---|---|---|
| 1 | Main–sub | Hóa đơn & thanh toán → Hóa đơn phòng (trái/phải). Khuyến mãi → Đợt khuyến mãi (Ưu đãi, Voucher, Đơn nhóm từ N phòng). Kho & tài sản → Phiếu nhập: chọn phiếu, bên phải hiện dòng hàng |
| 2 | Cập nhật SL | Kho → Phiếu nhập → Xác nhận nhập kho → tab Mặt hàng & tồn: cột Tồn tăng; Phiếu xuất → Xác nhận → tồn giảm (FEFO) |
| 3 | Tìm kiếm nâng cao | Menu Tìm kiếm nâng cao → Khách hàng: nhập "nguyen" + Loại khách "Đã từng ở" + Tổng chi tiêu từ 5.000.000 → Tìm |
| 4 | Tiện dụng KH | Website (cổng 5100): đặt phòng, VietQR, ví voucher, đánh giá |
| 5 | 3 lớp | Mở `InvoiceStatsController` → `InvoiceStatsService.ByCustomer` → `InvoiceStatsRepository.LoadInvoicesWithCustomerAsync` |
| 6 | Hóa đơn | Hóa đơn phòng / dịch vụ, thu tiền, hoàn tiền, ca thu ngân |
| 7 | Thống kê | Báo cáo → Doanh thu (Từ năm hiện tại−2 → thu/chi 3 năm); Sản phẩm (gộp theo Quý/Tháng, Hiển thị Top 5 → Top 10 → Tất cả); HĐ theo nhân viên; HĐ theo khách hàng; Xuất Excel |
| 8 | Đọc/ghi Excel | Kho → Mặt hàng & tồn → Tải file mẫu → sửa → Nhập từ Excel. Báo cáo → Xuất Excel |
| 9 | In ấn | Hóa đơn phòng → chọn hóa đơn → **In hóa đơn**; Báo cáo → nút **In** |
| 10 | Nút "…" | Đặt phòng → Tạo booking → nút "…" cạnh ô tìm khách; Kho → Phiếu nhập → Lập phiếu nhập → "… Tra cứu mặt hàng" |

## 4. Ghi chú
- Không đổi database. Dữ liệu demo đã có 14 sản phẩm có doanh thu (4 loại phòng + 10 dịch vụ, gồm cả Gym, Minibar, Ăn tối, Tour từ dữ liệu lịch sử 3 năm) nên Top 5 / Top 10 / Tất cả ra kết quả khác nhau.
- Mục "In bảng lương" của barem **không làm** (theo yêu cầu: hệ thống không tính lương).
- Khuyến mãi "theo mức hóa đơn" **không làm**: đồ án dùng hình thức **Đơn nhóm** (từ N phòng giảm giá) thay thế.
- Nhập mặt hàng từ Excel gọi đúng API "Thêm mặt hàng" cho từng dòng (cùng kiểm tra nghiệp vụ); dòng bị API từ chối được liệt kê sau khi nhập.
