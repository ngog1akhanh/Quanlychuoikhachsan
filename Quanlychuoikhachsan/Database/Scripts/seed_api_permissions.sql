-- Chạy trên database hotel_management sau schema chính. Có thể chạy lại.
-- Sinh bởi scripts/generate_api_permissions.py – sửa script rồi sinh lại, không sửa tay.
-- Không tạo tài khoản hoặc mật khẩu mặc định. Gán tài khoản đầu tiên vào ADMIN bằng quy trình quản trị hiện có.
START TRANSACTION;
INSERT INTO quyen (ma_quyen, ten_quyen, nhom_quyen) VALUES
  ('ACCOUNT_MANAGE', 'Quản lý tài khoản đăng nhập', 'ACCOUNT'),
  ('ASSET_WRITE', 'Quản lý tài sản', 'ASSET'),
  ('AUDIT_READ', 'Xem nhật ký thao tác', 'AUDIT'),
  ('BILLING_PAYMENT_WRITE', 'Thu tiền hóa đơn', 'BILLING'),
  ('BILLING_READ', 'Xem hóa đơn, cọc, thanh toán', 'BILLING'),
  ('BILLING_WRITE', 'Lập / sửa hóa đơn', 'BILLING'),
  ('BOOKING_READ', 'Xem đặt phòng', 'BOOKING'),
  ('BOOKING_WRITE', 'Tạo / sửa đặt phòng, nhận - trả phòng', 'BOOKING'),
  ('CANCELLATION_APPROVE', 'Duyệt yêu cầu hủy', 'CANCELLATION'),
  ('CUSTOMER_READ', 'Xem khách hàng', 'CUSTOMER'),
  ('CUSTOMER_WRITE', 'Thêm / sửa khách hàng', 'CUSTOMER'),
  ('HOTEL_WRITE', 'Cập nhật thông tin khách sạn, nội dung web', 'HOTEL'),
  ('HOUSEKEEPING_ASSIGN', 'Phân công buồng phòng', 'HOUSEKEEPING'),
  ('HOUSEKEEPING_READ', 'Xem công việc buồng phòng', 'HOUSEKEEPING'),
  ('HOUSEKEEPING_WRITE', 'Cập nhật công việc buồng phòng, sự cố', 'HOUSEKEEPING'),
  ('INVENTORY_READ', 'Xem kho, tồn kho', 'INVENTORY'),
  ('INVENTORY_WRITE', 'Quản lý kho, hàng hóa, nhà cung cấp', 'INVENTORY'),
  ('NOTIFICATION_WRITE', 'Gửi thông báo', 'NOTIFICATION'),
  ('PRICING_WRITE', 'Quản lý giá phòng, khuyến mãi', 'PRICING'),
  ('PURCHASE_CONFIRM', 'Xác nhận phiếu nhập', 'PURCHASE'),
  ('PURCHASE_WRITE', 'Lập phiếu nhập', 'PURCHASE'),
  ('REFUND_CONFIRM', 'Xác nhận đã hoàn tiền', 'REFUND'),
  ('REFUND_WRITE', 'Lập phiếu hoàn tiền', 'REFUND'),
  ('REPORT_READ', 'Xem báo cáo', 'REPORT'),
  ('REVIEW_MANAGE', 'Phản hồi / ẩn đánh giá', 'REVIEW'),
  ('ROLE_READ', 'Xem vai trò, quyền', 'ROLE'),
  ('ROLE_WRITE', 'Phân quyền vai trò', 'ROLE'),
  ('ROOM_READ', 'Xem phòng', 'ROOM'),
  ('ROOM_TYPE_READ', 'Xem loại phòng', 'ROOM'),
  ('ROOM_TYPE_WRITE', 'Quản lý loại phòng', 'ROOM'),
  ('ROOM_WRITE', 'Quản lý phòng', 'ROOM'),
  ('SERVICE_CATALOG_WRITE', 'Quản lý danh mục dịch vụ', 'SERVICE'),
  ('SERVICE_READ', 'Xem dịch vụ', 'SERVICE'),
  ('SERVICE_WRITE', 'Ghi nhận sử dụng dịch vụ', 'SERVICE'),
  ('STAFF_READ', 'Xem nhân viên', 'STAFF'),
  ('STAFF_WRITE', 'Thêm / sửa nhân viên', 'STAFF'),
  ('STOCK_ADJUST', 'Điều chỉnh tồn kho', 'STOCK'),
  ('STOCK_ISSUE_CONFIRM', 'Xác nhận phiếu xuất', 'STOCK'),
  ('STOCK_ISSUE_WRITE', 'Lập phiếu xuất', 'STOCK'),
  ('VIETQR_PAYMENT_NOTE_WRITE', 'Cập nhật ghi chú VietQR', 'VIETQR'),
  ('VIETQR_PAYMENT_READ', 'Xem yêu cầu thanh toán VietQR', 'VIETQR'),
  ('VIETQR_PAYMENT_STATUS_WRITE', 'Cập nhật trạng thái VietQR', 'VIETQR')
ON DUPLICATE KEY UPDATE ten_quyen = VALUES(ten_quyen), nhom_quyen = VALUES(nhom_quyen);

INSERT IGNORE INTO vai_tro (ma_vai_tro, ten_vai_tro, trang_thai) VALUES
  ('ADMIN', 'ADMIN', 'HOAT_DONG'),
  ('MANAGER', 'MANAGER', 'HOAT_DONG'),
  ('RECEPTIONIST', 'RECEPTIONIST', 'HOAT_DONG'),
  ('HOUSEKEEPING', 'HOUSEKEEPING', 'HOAT_DONG'),
  ('SERVICE', 'SERVICE', 'HOAT_DONG'),
  ('WAREHOUSE', 'WAREHOUSE', 'HOAT_DONG');

INSERT IGNORE INTO vai_tro_quyen (vai_tro_id, quyen_id)
SELECT r.id, p.id FROM vai_tro r JOIN quyen p ON p.ma_quyen IN (
  'ACCOUNT_MANAGE', 'ASSET_WRITE', 'AUDIT_READ', 'BILLING_PAYMENT_WRITE', 'BILLING_READ', 'BILLING_WRITE', 'BOOKING_READ', 'BOOKING_WRITE', 'CANCELLATION_APPROVE', 'CUSTOMER_READ', 'CUSTOMER_WRITE', 'HOTEL_WRITE', 'HOUSEKEEPING_ASSIGN', 'HOUSEKEEPING_READ', 'HOUSEKEEPING_WRITE', 'INVENTORY_READ', 'INVENTORY_WRITE', 'NOTIFICATION_WRITE', 'PRICING_WRITE', 'PURCHASE_CONFIRM', 'PURCHASE_WRITE', 'REFUND_CONFIRM', 'REFUND_WRITE', 'REPORT_READ', 'REVIEW_MANAGE', 'ROLE_READ', 'ROLE_WRITE', 'ROOM_READ', 'ROOM_TYPE_READ', 'ROOM_TYPE_WRITE', 'ROOM_WRITE', 'SERVICE_CATALOG_WRITE', 'SERVICE_READ', 'SERVICE_WRITE', 'STAFF_READ', 'STAFF_WRITE', 'STOCK_ADJUST', 'STOCK_ISSUE_CONFIRM', 'STOCK_ISSUE_WRITE', 'VIETQR_PAYMENT_NOTE_WRITE', 'VIETQR_PAYMENT_READ', 'VIETQR_PAYMENT_STATUS_WRITE')
WHERE r.ma_vai_tro = 'ADMIN';

INSERT IGNORE INTO vai_tro_quyen (vai_tro_id, quyen_id)
SELECT r.id, p.id FROM vai_tro r JOIN quyen p ON p.ma_quyen IN (
  'ASSET_WRITE', 'AUDIT_READ', 'BILLING_PAYMENT_WRITE', 'BILLING_READ', 'BILLING_WRITE', 'BOOKING_READ', 'BOOKING_WRITE', 'CANCELLATION_APPROVE', 'CUSTOMER_READ', 'CUSTOMER_WRITE', 'HOTEL_WRITE', 'HOUSEKEEPING_ASSIGN', 'HOUSEKEEPING_READ', 'HOUSEKEEPING_WRITE', 'INVENTORY_READ', 'INVENTORY_WRITE', 'NOTIFICATION_WRITE', 'PRICING_WRITE', 'PURCHASE_CONFIRM', 'PURCHASE_WRITE', 'REFUND_CONFIRM', 'REFUND_WRITE', 'REPORT_READ', 'REVIEW_MANAGE', 'ROLE_READ', 'ROOM_READ', 'ROOM_TYPE_READ', 'ROOM_TYPE_WRITE', 'ROOM_WRITE', 'SERVICE_CATALOG_WRITE', 'SERVICE_READ', 'SERVICE_WRITE', 'STAFF_READ', 'STOCK_ADJUST', 'STOCK_ISSUE_CONFIRM', 'STOCK_ISSUE_WRITE', 'VIETQR_PAYMENT_NOTE_WRITE', 'VIETQR_PAYMENT_READ')
WHERE r.ma_vai_tro = 'MANAGER';

INSERT IGNORE INTO vai_tro_quyen (vai_tro_id, quyen_id)
SELECT r.id, p.id FROM vai_tro r JOIN quyen p ON p.ma_quyen IN (
  'BOOKING_READ', 'BOOKING_WRITE', 'CUSTOMER_READ', 'CUSTOMER_WRITE', 'ROOM_READ', 'ROOM_TYPE_READ', 'BILLING_READ', 'BILLING_WRITE', 'BILLING_PAYMENT_WRITE', 'HOUSEKEEPING_READ', 'HOUSEKEEPING_WRITE', 'SERVICE_READ', 'SERVICE_WRITE')
WHERE r.ma_vai_tro = 'RECEPTIONIST';

INSERT IGNORE INTO vai_tro_quyen (vai_tro_id, quyen_id)
SELECT r.id, p.id FROM vai_tro r JOIN quyen p ON p.ma_quyen IN (
  'ROOM_READ', 'HOUSEKEEPING_READ', 'HOUSEKEEPING_WRITE', 'INVENTORY_READ')
WHERE r.ma_vai_tro = 'HOUSEKEEPING';

INSERT IGNORE INTO vai_tro_quyen (vai_tro_id, quyen_id)
SELECT r.id, p.id FROM vai_tro r JOIN quyen p ON p.ma_quyen IN (
  'SERVICE_READ', 'SERVICE_WRITE', 'BILLING_READ', 'BILLING_PAYMENT_WRITE')
WHERE r.ma_vai_tro = 'SERVICE';

INSERT IGNORE INTO vai_tro_quyen (vai_tro_id, quyen_id)
SELECT r.id, p.id FROM vai_tro r JOIN quyen p ON p.ma_quyen IN (
  'INVENTORY_READ', 'INVENTORY_WRITE', 'PURCHASE_WRITE', 'PURCHASE_CONFIRM', 'STOCK_ISSUE_WRITE', 'STOCK_ISSUE_CONFIRM', 'STOCK_ADJUST', 'ASSET_WRITE')
WHERE r.ma_vai_tro = 'WAREHOUSE';
COMMIT;
