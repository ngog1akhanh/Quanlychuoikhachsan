# Bản sửa lỗi 05/12/2026 – hướng dẫn thay vào đồ án

Bản sửa dựa trên file rà soát test case đợt pull 04/12/2026 (commit `6a3b48c`).
Thư mục `Hethongquanlykhachsan/` trong gói này có **đúng cấu trúc thư mục của đồ án**, chỉ chứa các file đã sửa hoặc thêm mới.

## 1. Cách thay vào đồ án

1. Sao lưu đồ án hiện tại (hoặc commit trước trên git).
2. Chép **toàn bộ** thư mục `Hethongquanlykhachsan/` trong gói này đè lên thư mục đồ án và chọn *Replace* khi được hỏi.
3. Cập nhật database (chọn MỘT trong hai cách):
   - **Database đang dùng:** chạy `Quanlychuoikhachsan/Database/Scripts/update_05_12_2026.sql` trong MySQL Workbench (Execute all). File chạy lại nhiều lần không lỗi.
   - **Cài mới:** xóa schema `hotel_management` cũ rồi chạy lại `Database/Install/hotel_management_full.sql` (file này đã được sinh lại).
4. Build lại solution trong Visual Studio (`HeThongQuanLyKhachSan.sln`), chạy API → Web → App như bình thường.
5. Chạy `dotnet test` (bộ test có thêm `ReviewFixes0512Tests.cs`).

## 2. Ba thay đổi nghiệp vụ đã chốt

| # | Nội dung | Kết quả |
|---|---|---|
| A | **Tính giá 2 lớp** | Lớp 1 là giá mùa / ngày lễ (phụ thu cuối tuần, Tết), lớp 2 là khuyến mãi giảm trên giá lớp 1. Ví dụ Deluxe thứ Bảy: 1.200.000 + 15% = 1.380.000, ưu đãi 10% còn **1.242.000**. Riêng giá hợp đồng cố định (GIA_CO_DINH) vẫn thay hẳn giá. |
| B | **Ví voucher** | Mỗi voucher tặng có thêm cờ *Cho phép chuyển nhượng* (mặc định tắt). **Voucher không chuyển nhượng:** chỉ đúng khách được tặng dùng; thông báo và email **không ghi mã**. Trên web, khách đăng nhập rồi chọn voucher trong mục *Voucher của bạn*. Tại quầy, lễ tân chọn khách thì ô *Voucher trong ví của khách* hiện sẵn. Nếu người khác nhập mã thì bị chặn ở API. **Voucher trao tay / in giấy** (tích ô khi tặng): ai có mã cũng dùng được. Ô nhập mã vẫn giữ nguyên. |
| C | **Hủy booking chưa cọc** | Booking chưa cọc được hủy ngay, không cần quản lý duyệt; phòng, voucher và lượt khuyến mãi được trả lại ngay. Booking đã cọc vẫn chờ duyệt như cũ. Trường hợp có VietQR thật mà đơn QR đang chờ thanh toán cũng phải chờ duyệt. |

## 3. Các lỗi khác đã sửa

| Test case | Lỗi | Cách sửa |
|---|---|---|
| KM-07 | Lưu đợt khuyến mãi làm mất số quà đã dùng, khách được miễn phí lại | Quà tặng được cập nhật tại chỗ theo dịch vụ (không xóa rồi tạo lại). Số quà đã dùng đếm theo dịch vụ. File SQL nâng cấp vá các dòng đã bị mất liên kết. |
| Q-04 | Giá Tết 2027 không bao giờ được tính | Bổ sung thứ áp dụng 1–7 cho `BS_TET_2027` (seed và file nâng cấp). |
| Q-06 | Quà "mỗi phòng mỗi ngày" tính chung cả booking | Booking nhiều phòng: hạn mức tính riêng từng phòng, ghi nhận dịch vụ bắt buộc chọn phòng. |
| W-08 | Trang Voucher của tôi lộ mã booking của khách khác | Chỉ hiện mã booking của chính khách. Voucher chuyển nhượng do người khác dùng thì ghi "người được bạn tặng mã đã dùng". |
| W-10 | Web không cho chọn đơn nhóm khi trộn loại phòng | Web tính **tổng** số phòng trong đơn (cả loại khác đã chọn) và báo giá cho tất cả các phòng, khớp với API. |
| H-03 | Không miễn được bồi thường | Sự cố đã xử lý xong với chi phí thực tế 0 thì miễn bồi thường (hóa đơn không có dòng bồi thường). Công thức gom về `CompensationRules`. |
| R-02 | "Tổng tiền chi" khác nhau giữa 2 tab | Tab HĐ theo thời gian cũng tính phiếu nhập + phiếu hoàn (khớp tab Doanh thu). |
| R-03 | Thẻ "Loại phòng doanh thu cao nhất" không áp dụng "cùng kỳ" | Đã lọc theo cùng kỳ. |
| Rà soát #8 | Hai booking đặt cùng lúc có thể vượt giới hạn lượt | Khóa dòng khuyến mãi / voucher (`FOR UPDATE`) rồi kiểm tra lại lượt trong giao dịch tạo booking. |
| B-02, B-04 | Tiền hiện "276,000 đ" | Dùng `Money.Vnd()` nên luôn hiện "276.000 đ" trên mọi máy chủ. |
| KM-10 | Lỗi tiếng Anh "One or more validation errors…" | Lỗi kiểm tra dữ liệu trả câu tiếng Việt (vd "Vui lòng nhập Lý do."). Các thông báo lỗi tiếng Anh khác trong đặt phòng / đổi ngày / đổi phòng / hủy / thanh toán / dịch vụ cũng đã dịch sang tiếng Việt. |
| B-09 | 2 người lớn, 2 phòng thì phòng sau 0 người | Chia khách đều cho các phòng. |
| W-07 | Câu "Hạn dùng (ngày nhận phòng)" sai | Đổi thành "Áp dụng cho các đêm lưu trú đến hết …". |
| DB-02 | Cột thời gian DATETIME khác DATETIME(6) | File nâng cấp đổi về DATETIME(6). |
| Test tự động | SchemaMappingTests, MySqlDatabaseTests lỗi thời | Đọc thêm `ALTER TABLE … ADD COLUMN`; đếm 71 bảng. |

## 4. Danh sách file

**Sửa (34 file):**

- **API:** `Program.cs`, `Domain/Entities/PromotionEntities.cs`, `Application/Bookings/BookingService.cs`, `BookingCheckoutPreview.cs`, `BookingOperations.cs`, `Application/Services/ServiceOperations.cs`, `Application/FrontDesk/FrontDeskActions.cs`, `Application/Housekeeping/IHousekeepingService.cs`, `Application/Promotions/PromotionGifts.cs`, `PromotionMailer.cs`, `PromotionRules.cs`, `Application/Reports/InvoiceStatsService.cs`, `Api/Controllers/DeskPromotionsController.cs`, `HotelCatalogController.cs`, `HousekeepingOperationsController.cs`, `MyAccountController.cs`, `PromotionsController.cs`
- **Database:** `Install/hotel_management_full.sql` (sinh lại bằng `scripts/build_database.py`), `Scripts/seed_bo_sung.sql`, `Scripts/seed_khuyen_mai.sql`, `scripts/build_database.py`
- **Web:** `Models/Customer/CustomerModels.cs`, `Pages/Account/Vouchers.razor`, `Pages/Booking/Cancellation.razor`, `Pages/Rooms/RoomDetail.razor`, `State/BookingState.cs`
- **App WinForms:** `Forms/Dialogs/DlgCreateBooking.cs`, `Pages/HousekeepingPage.cs`, `Pages/PromotionsPage.cs`, `Pages/ReportsPage.InvoiceStats.cs`
- **Test:** `MySqlDatabaseTests.cs`, `SchemaMappingTests.cs`, `WorkflowTests.cs`
- **Tài liệu:** `docs/API_ENDPOINTS.md` (thêm `GET /v1/front-desk/promotions/vouchers?customerId=`)

**Thêm mới (6 file):** `Application/Common/Money.cs`, `Application/Common/ValidationText.cs`, `Application/Housekeeping/CompensationRules.cs`, `Database/Scripts/add_voucher_transfer.sql`, `Database/Scripts/update_05_12_2026.sql`, `Quanlychuoikhachsan.Api.Tests/ReviewFixes0512Tests.cs`

File `thay_doi_05_12_2026.patch` chứa toàn bộ thay đổi dạng git diff. Có thể áp bằng `git apply thay_doi_05_12_2026.patch` thay cho bước chép file.

## 5. Đã kiểm tra và chưa kiểm tra được

**Đã kiểm tra:**

- **Web:** build thành công, 0 lỗi.
- **API:** kiểm tra biên dịch bằng trình biên dịch C#, không phát sinh lỗi mới so với code gốc.
- **SQL:** chạy thử trên MariaDB 10.11:
  - Cài mới `hotel_management_full.sql`: đủ 71 bảng, Tết có đủ 7 thứ, DEMO3 là voucher chuyển nhượng.
  - Chạy `update_05_12_2026.sql` 2 lần trên database bản cũ: không lỗi.
  - Giả lập lỗi KM-07 (804 dòng quà mất liên kết): file nâng cấp gắn lại đủ 804 dòng.

**Chưa kiểm tra được (máy kiểm tra là Linux, không tải được gói NuGet):**

- API chưa build đầy đủ.
- `dotnet test` chưa chạy.
- App WinForms chưa build và chưa mở giao diện.

Hãy build cả solution và chạy `dotnet test` trên máy Windows trước khi nộp. Gặp lỗi build nào thì gửi lại thông báo lỗi để sửa tiếp.

## 6. Dữ liệu demo sau khi cập nhật

| Voucher | Khách | Loại |
|---|---|---|
| BOI_THUONG-DEMO1 (giảm 30%) | KH-0001 (trước là KHDEMO01) – an.nguyen | Chỉ khách này dùng |
| BOI_THUONG-DEMO2 (giảm 200.000đ/đêm) | KH-0002 (trước là KHDEMO02) | Chỉ khách này dùng |
| BOI_THUONG-DEMO3 (theo mức đợt 15%) | KH-0003 (trước là KHDEMO03) | Cho phép chuyển nhượng (ai có mã cũng dùng) |
