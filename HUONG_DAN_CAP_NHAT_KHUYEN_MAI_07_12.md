# Cập nhật Khuyến mãi (App) + Chính sách & Ưu đãi (Web) – 07/12/2026

## 1. Cách cài
1. Giải nén, chép toàn bộ nội dung bên trong thư mục `CapNhatKhuyenMai_07_12` đè lên thư mục gốc của repo (thư mục có `HeThongQuanLyKhachSan.sln`).
2. Database đang chạy: mở `Quanlychuoikhachsan/Database/Install/CAP_NHAT_KHUYEN_MAI_07_12.sql` trong MySQL Workbench → Execute (chỉ 1 lệnh DELETE, chạy lại vẫn an toàn).
   Cài database mới từ `hotel_management_full.sql` thì không cần bước này.
3. Rebuild Solution, chạy lại API (5005), Web (5100) và App.
   - Dùng git: có thể thay bước 1 bằng `git apply cap_nhat_khuyen_mai_07_12.patch`.

## 2. App – mục Khuyến mãi › Đợt khuyến mãi (`HotelAdmin.WinForms/Pages/PromotionsPage.cs`)
Khung chi tiết bên phải đổi sang kiểu tab + bảng:
- Trên: thông tin chung của đợt (ngày + thứ, phạm vi + ưu tiên, đối tác, tình trạng + số booking đã dùng, tổng tiền đã giảm, mô tả).
- 3 tab **Ưu đãi (n) / Voucher (n) / Đơn nhóm (n)** – n = số loại phòng áp dụng. Tab đang mở được giữ khi chọn đợt khác.
- Dải tóm tắt của tab: bật/tắt, điều kiện, lượt đã dùng, tiền đã giảm, quà tặng hoặc voucher tặng; nút **Tắt / Bật** ngay bên phải.
- Bảng: mỗi dòng một loại phòng (tab Voucher có thêm cột Mã voucher). Chân bảng: "Hiển thị n loại phòng… • Nhấp đúp dòng để sửa, phím Delete để bỏ loại phòng".
  - **Nhấp đúp** dòng → hộp thoại Sửa đợt khuyến mãi.
  - **Delete** → hỏi xác nhận rồi bỏ loại phòng đó khỏi hình thức (gửi lại đúng hình thức đó, các hình thức khác giữ nguyên). Không bỏ được loại phòng cuối cùng – khi đó dùng nút Tắt.
- Tab chưa có hình thức: lời nhắn + nút "Thêm …" (mở hộp thoại sửa đợt).

Thêm: hộp thoại "Nội dung web" (`PricingPage.cs`) ghi rõ loại "Ưu đãi" chỉ là THÔNG BÁO, muốn giảm giá thật phải tạo đợt ở mục Khuyến mãi.

## 3. Web – sửa chỗ lệch với App
| # | Lỗi | Sửa |
|---|---|---|
| 0 | **Trang "Thông tin & chính sách" và mục chính sách ở trang chủ đọc chữ viết sẵn trong code** (vd "Ở dài ngày giảm 10% từ 3 đêm", "Đặt sớm nhận quà", "cọc 30%") – không lấy gì từ database | `ThongTinChinhSach.razor`, `Home.razor` gọi `HotelInfoService.GetAsync()` → `GET /v1/public/hotel-info`. Bỏ danh sách ưu đãi / sự kiện viết sẵn trong `RoomModels.cs` |
| 1 | Có mô tả đợt thì web bỏ mất mức giảm thật | Mỗi hình thức luôn in mức giảm thật theo loại phòng; mô tả đợt chỉ là dòng giới thiệu |
| 2 | Một đợt tách thành nhiều thẻ trùng tên, voucher không có dòng riêng, đợt chỉ có voucher (vd "Chào mừng khách mới") không hiện | Mỗi đợt **một thẻ**, liệt kê Ưu đãi / Voucher / Đơn nhóm như 3 tab của App (không công khai mã voucher, có số lượt còn lại) |
| 3 | Thẻ viết tay "Giảm 10% đêm thứ Hai – thứ Năm" trùng đợt thật và vẫn hiện khi đợt tắt | Xóa thẻ này (SQL). Nội dung web loại "Ưu đãi" còn lại (vd "Khách hàng thân thiết") hiện ở khung riêng **"Thông báo khác"** |
| 4 | "Có voucher" vẫn hiện khi voucher đã hết lượt | API chỉ trả voucher còn lượt (đếm lượt mã chung như cột "Đã dùng" của App) |
| 5 | Tiền cọc tạm tính ở trang chi tiết phòng luôn 30% | Tính theo chính sách cọc áp dụng cho **ngày nhận phòng** (giống API lúc giữ phòng): %, đêm đầu, hoặc số tiền cố định |

File: `QuanLyKhachSan.Web/Services/HotelInfoService.cs`, `Models/Room/HotelInfoModels.cs`, `Models/Room/RoomModels.cs`, `Pages/ThongTinChinhSach.razor`, `Pages/Home.razor`, `Pages/Rooms/RoomDetail.razor`, `wwwroot/css/app.css`.

## 4. API (`Quanlychuoikhachsan/Api/Controllers/WebContentController.cs`)
`GET /v1/public/hotel-info` thêm 2 trường (trường cũ giữ nguyên, web / app cũ vẫn chạy):
- `deposit_policies`: các chính sách cọc đang bật kèm thời gian hiệu lực.
- `vouchers`: voucher mã chung của đợt công khai còn hiệu lực và còn lượt (không gửi mã).

## 5. Database
- `Database/Scripts/seed_bo_sung.sql` và `Database/Install/hotel_management_full.sql` (build lại bằng `scripts/build_database.py`): bỏ thẻ "Giảm 10% đêm thứ Hai – thứ Năm".
- `Database/Install/CAP_NHAT_KHUYEN_MAI_07_12.sql`: lệnh xóa cho database đang chạy.
