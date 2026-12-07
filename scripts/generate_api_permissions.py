"""Sinh Database/Scripts/seed_api_permissions.sql từ các RequirePermission("...") trong Api/Controllers.

Chạy: python scripts/generate_api_permissions.py   (sau đó python scripts/build_database.py)
"""
from pathlib import Path
import re
root = Path(__file__).resolve().parents[1]
codes=set()
for p in (root/'Quanlychuoikhachsan/Api/Controllers').glob('*.cs'):
    codes.update(re.findall(r'RequirePermission\("([A-Z_]+)"\)',p.read_text(encoding='utf-8-sig')))
# Tên hiển thị tiếng Việt (màn hình Nhân viên → Vai trò & quyền). Mã quyền mới chưa có tên thì dùng chính mã.
NAMES = {
 'ACCOUNT_MANAGE': 'Quản lý tài khoản đăng nhập',
 'ASSET_WRITE': 'Quản lý tài sản',
 'AUDIT_READ': 'Xem nhật ký thao tác',
 'BILLING_PAYMENT_WRITE': 'Thu tiền hóa đơn',
 'BILLING_READ': 'Xem hóa đơn, cọc, thanh toán',
 'BILLING_WRITE': 'Lập / sửa hóa đơn',
 'BOOKING_READ': 'Xem đặt phòng',
 'BOOKING_WRITE': 'Tạo / sửa đặt phòng, nhận - trả phòng',
 'CANCELLATION_APPROVE': 'Duyệt yêu cầu hủy',
 'CUSTOMER_READ': 'Xem khách hàng',
 'CUSTOMER_WRITE': 'Thêm / sửa khách hàng',
 'HOTEL_WRITE': 'Cập nhật thông tin khách sạn, nội dung web',
 'HOUSEKEEPING_ASSIGN': 'Phân công buồng phòng',
 'HOUSEKEEPING_READ': 'Xem công việc buồng phòng',
 'HOUSEKEEPING_WRITE': 'Cập nhật công việc buồng phòng, sự cố',
 'INVENTORY_READ': 'Xem kho, tồn kho',
 'INVENTORY_WRITE': 'Quản lý kho, hàng hóa, nhà cung cấp',
 'NOTIFICATION_WRITE': 'Gửi thông báo',
 'PRICING_WRITE': 'Quản lý giá phòng, khuyến mãi',
 'PURCHASE_CONFIRM': 'Xác nhận phiếu nhập',
 'PURCHASE_WRITE': 'Lập phiếu nhập',
 'REFUND_CONFIRM': 'Xác nhận đã hoàn tiền',
 'REFUND_WRITE': 'Lập phiếu hoàn tiền',
 'REPORT_READ': 'Xem báo cáo',
 'REVIEW_MANAGE': 'Phản hồi / ẩn đánh giá',
 'ROLE_READ': 'Xem vai trò, quyền',
 'ROLE_WRITE': 'Phân quyền vai trò',
 'ROOM_READ': 'Xem phòng',
 'ROOM_TYPE_READ': 'Xem loại phòng',
 'ROOM_TYPE_WRITE': 'Quản lý loại phòng',
 'ROOM_WRITE': 'Quản lý phòng',
 'SERVICE_CATALOG_WRITE': 'Quản lý danh mục dịch vụ',
 'SERVICE_READ': 'Xem dịch vụ',
 'SERVICE_WRITE': 'Ghi nhận sử dụng dịch vụ',
 'STAFF_READ': 'Xem nhân viên',
 'STAFF_WRITE': 'Thêm / sửa nhân viên',
 'STOCK_ADJUST': 'Điều chỉnh tồn kho',
 'STOCK_ISSUE_CONFIRM': 'Xác nhận phiếu xuất',
 'STOCK_ISSUE_WRITE': 'Lập phiếu xuất',
 'VIETQR_PAYMENT_NOTE_WRITE': 'Cập nhật ghi chú VietQR',
 'VIETQR_PAYMENT_READ': 'Xem yêu cầu thanh toán VietQR',
 'VIETQR_PAYMENT_STATUS_WRITE': 'Cập nhật trạng thái VietQR',
}
roles={
 'MANAGER': sorted(codes - {'ACCOUNT_MANAGE','ROLE_WRITE','STAFF_WRITE','VIETQR_PAYMENT_STATUS_WRITE'}),
 'RECEPTIONIST': ['BOOKING_READ','BOOKING_WRITE','CUSTOMER_READ','CUSTOMER_WRITE','ROOM_READ','ROOM_TYPE_READ','BILLING_READ','BILLING_WRITE','BILLING_PAYMENT_WRITE','HOUSEKEEPING_READ','HOUSEKEEPING_WRITE','SERVICE_READ','SERVICE_WRITE'],
 'HOUSEKEEPING': ['ROOM_READ','HOUSEKEEPING_READ','HOUSEKEEPING_WRITE','INVENTORY_READ'],
 'SERVICE': ['SERVICE_READ','SERVICE_WRITE','BILLING_READ','BILLING_PAYMENT_WRITE'],
 'WAREHOUSE': ['INVENTORY_READ','INVENTORY_WRITE','PURCHASE_WRITE','PURCHASE_CONFIRM','STOCK_ISSUE_WRITE','STOCK_ISSUE_CONFIRM','STOCK_ADJUST','ASSET_WRITE'],
}
lines=['-- Chạy trên database hotel_management sau schema chính. Có thể chạy lại.', '-- Sinh bởi scripts/generate_api_permissions.py – sửa script rồi sinh lại, không sửa tay.', '-- Không tạo tài khoản hoặc mật khẩu mặc định. Gán tài khoản đầu tiên vào ADMIN bằng quy trình quản trị hiện có.', 'START TRANSACTION;', 'INSERT INTO quyen (ma_quyen, ten_quyen, nhom_quyen) VALUES']
lines += ["  ('%s', '%s', '%s')%s"%(c,NAMES.get(c,c),c.split('_')[0],',' if i<len(codes)-1 else '') for i,c in enumerate(sorted(codes))]
lines += ['ON DUPLICATE KEY UPDATE ten_quyen = VALUES(ten_quyen), nhom_quyen = VALUES(nhom_quyen);', '', 'INSERT IGNORE INTO vai_tro (ma_vai_tro, ten_vai_tro, trang_thai) VALUES']
allroles=['ADMIN']+list(roles)
lines += ["  ('%s', '%s', 'HOAT_DONG')%s"%(r,r,',' if i<len(allroles)-1 else ';') for i,r in enumerate(allroles)]
grants = {'ADMIN': sorted(codes), **roles}
for role,perms in grants.items():
    lines += ['', 'INSERT IGNORE INTO vai_tro_quyen (vai_tro_id, quyen_id)', 'SELECT r.id, p.id FROM vai_tro r JOIN quyen p ON p.ma_quyen IN (', '  '+', '.join("'%s'"%c for c in perms)+')', "WHERE r.ma_vai_tro = '%s';"%role]
lines += ['COMMIT;', '']
(root/'Quanlychuoikhachsan/Database/Scripts/seed_api_permissions.sql').write_text('\n'.join(lines),encoding='utf-8')
print(f'{len(codes)} permissions, {len(allroles)} roles')
