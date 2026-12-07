# Hướng dẫn cập nhật – lần 2 tối 06/12/2026: làm lại S-01 → S-14

Gói này làm lại các sửa S-01 → S-14 ghi trong sheet "Lỗi & tồn đọng". Bản zip trước của bạn chưa có các sửa này.
Gói được làm **trên đúng bản bạn gửi lúc 17:06** (đã chép gói 06/12 tối lần 1).
Không đổi database, nên **không cần cài lại DB**.

## Cách chép

1. Tắt cửa sổ API, App, Web.
2. Chép **toàn bộ** thư mục `ban_sua_06_12_toi_lan2` vào thư mục gốc đồ án (cùng chỗ với `HeThongQuanLyKhachSan.sln`), chọn **Replace**.
   Gói có 51 file code + 1 file mới (`CustomerCode.cs`) + test case mới.
   Hoặc dùng git: `git apply sua_06_12_toi_lan2.patch` (đã kiểm áp được lên bản 17:06).
3. Nếu chưa xóa thì xóa `Quanlychuoikhachsan/Database/Scripts/seed_thong_ke.sql` (file thừa từ lần trước).
4. Build cả solution → `dotnet test` (thêm 4 test mới trong `ReviewFixes0612Tests`).
5. Web: bấm Ctrl+F5 một lần để trình duyệt tải CSS mới (`theme.css?v=20261206-1`).
6. Mở `docs/TestCase_He_thong_quan_ly_khach_san_06-12-2026_toi_2.xlsx`, lọc cột O "Cần test lại" = Có (44 test case) và chạy lại.
   DB-01 và DB-09 đã ghi Pass theo kết quả bạn báo.

## Danh sách sửa và vị trí

| Mã | Sửa gì | File – vị trí | Test case |
|---|---|---|---|
| S-01 | Tài khoản bị khóa mà nhập **đúng** mật khẩu → "Tài khoản đã bị khóa. Vui lòng liên hệ khách sạn…". Sai mật khẩu vẫn chỉ báo "Email / số điện thoại hoặc mật khẩu không đúng." | `Application/Accounts/AccountService.cs` – `LoginAsync` | AUTH-04, AUTH-11 |
| S-02 | Khoảng **265 câu lỗi tiếng Anh** đổi sang tiếng Việt: lỗi 401/403, lỗi CSDL (trùng dữ liệu, xung đột, ràng buộc), "không tìm thấy…", kho, hóa đơn, VietQR, phiên đăng nhập. Chỉ đổi nội dung chữ, không đổi mã lỗi / status code. Giữ tiếng Anh cho lỗi cấu hình máy chủ (`Jwt:SigningKey…`, `ConnectionStrings…`) vì test đang dùng. | 32 file trong `Api/Controllers`, `Application/*`, `Infrastructure/Middleware/GlobalExceptionMiddleware.cs`, `Infrastructure/Authentication/SessionValidation.cs`, `Infrastructure/Payments/VietQrGateway.cs`, `Program.cs` (3 câu 401/403/dữ liệu sai) | UI-02, AUTH-08, PAY-09, KHO-01, CI-03 |
| S-03 | Giờ "Đang giữ chỗ chờ cọc đến …" không còn cộng 7 giờ (API đã trả giờ VN, bỏ `ToLocalTime()`) | `HotelAdmin.WinForms/Controls/BookingDetailView.cs` ~dòng 79 | WEB-07, Q-02 |
| S-04 | App luôn hiện số kiểu Việt Nam (560.000 đ) dù Windows để English. **CSV vẫn theo vùng Windows.** Ô nhập số dạng "1.5" vẫn hiểu là 1,5. Thông báo hoàn cọc ghi "360.000 đ". | `HotelAdmin.WinForms/Program.cs` (đầu `Main`); `ReportsPage.Export.cs` (`BuildCsv` dùng `Program.WindowsCulture`); `Controls/LinesEditor.cs` (`ParseNumber`); `Api/Controllers/BillingManagementController.cs` (thông báo "Đã hoàn tiền cọc") | UI-01, KM-14, PAY-08 |
| S-05 | Ghi chú trả phòng không lộ mã voucher tặng: "Khách được tặng 1 voucher (xem mục Voucher của tôi)." | `Application/Bookings/BookingService.cs` – `CheckOutAsync` | VC-22 |
| S-06 | Lọc "Chỉ dịch vụ" thì thẻ Tiền phòng = 0 và ghi "Đang lọc chỉ dịch vụ"; lọc "Chỉ loại phòng" thì tương tự với thẻ Dịch vụ | `ReportsPage.ProductsByYear.cs` (trong `r.Loader`) | RPT-17, RPT-12 |
| S-07 | Bỏ kỳ đang chạy cả khi nó là kỳ đầu (vd chỉ chọn năm nay, gộp theo năm). Ghi chú phạm vi theo kỳ thật (vd "01/2024 – 11/2026"). Ô năm chờ gõ xong 450 ms mới tải. | `Application/Reports/Common/ReportPeriods.cs` (`currentIndex >= 0`); `ReportsPage.PeriodFilter.cs` (`YearScope`, timer) | RPT-04, RPT-01, XL-01, XL-11 |
| S-08 | Excel: cột Kỳ / Năm / Tháng / Quý / Ngày / Mã… giữ dạng chữ (năm 2024 không thành 2.024). Bật "Fit to page" để in vừa khổ ngang. | `ReportsPage.Export.cs` (`TextColumn`); `Services/SimpleXlsx.cs` (`sheetPr fitToPage`) | XL-04, XL-06, XL-11 |
| S-09 | Tổng quan đọc **hết** booking (trước dừng ở 2.000). `/v1/bookings` trả giờ nhận / trả theo giờ VN (14:00 / 12:00). | `Services/ApiClient.cs` (`GetAllBookingsAsync`); `Api/Controllers/PagedResourcesController.cs` | RPT-08, RPT-22 |
| S-10 | Web chặn đặt khi trống họ tên / SĐT / email người đặt (kể cả chỉ gõ dấu cách) | `Components/Booking/GuestInformationForm.razor`; `Pages/Booking/Checkout.razor` (`CreateHoldAsync`) | WEB-06, WEB-21 |
| S-11 + L-04 | Khách mới tại quầy phải có SĐT hoặc email. Mã khách ngắn `KH` + 8 ký tự (vd KH3F9A0C1B), tự sinh lại nếu trùng. Áp cho cả đăng ký web và thêm khách trong App. | `Application/Common/CustomerCode.cs` (**mới**); `FrontDeskService.cs` (`ResolveCustomerAsync`); `AccountService.cs`; `AdministrationController.cs` | Q-03 |
| S-12 | Đã có trong gói lần 1 (cách tính Tiền đã thu = thanh toán + cọc − hoàn) | – | RPT-02 |
| S-13 | Đổi khách ở quầy làm mất voucher ví của khách cũ → tự tính lại giá và tiền cọc | `Forms/Dialogs/DlgCreateBooking.cs` – `ReloadPromotionsAsync` | VC-18 |
| S-14 | Gợi ý "Từ 14:00 / Trước 12:00" không còn đè nhãn ô bên dưới ở màn hẹp | `wwwroot/css/theme.css` (cuối file); `App.razor` (đổi `?v=` của theme.css) | WEB-20 |

## Lưu ý

- Mã khách cũ dạng `KH` + 28 ký tự vẫn giữ nguyên. Chỉ khách tạo mới dùng mã ngắn.
- Từ bản này App đặt định dạng vi-VN cho cả chương trình.
  Bạn thử thêm vài màn nhập số (phiếu nhập kho có số lẻ, mức giảm %, tiền cọc) xem nhập và hiển thị có đúng không.
- Mình đã kiểm như sau:
  - API: build đủ, không thêm lỗi biên dịch nào.
  - Web: build thành công.
  - Test mới: biên dịch được.
  - WinForms: chỉ kiểm được cú pháp (máy kiểm không chạy được Windows), nên bạn build lại trên Visual Studio.
  - `dotnet test` và chạy thật: bạn chạy trên máy.
