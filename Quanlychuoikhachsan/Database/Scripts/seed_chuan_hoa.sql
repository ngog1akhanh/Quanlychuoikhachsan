-- ============================================================
-- CHUẨN HÓA DỮ LIỆU DEMO (06/12/2026) – chạy CUỐI CÙNG, sau mọi seed khác. Chạy lại được.
-- Sửa các chỗ dữ liệu mẫu lệch nhau do được sinh từ nhiều file seed khác nhau:
--   1. Trạng thái lô hàng theo hạn dùng tại ngày cài đặt.
--   2. Ngày tạo hồ sơ khách không được muộn hơn lần đặt phòng đầu tiên của khách.
--   3. Phòng Cần dọn / Đang dọn phải có công việc buồng phòng đang mở.
-- ============================================================
SET @ch_today = DATE(UTC_TIMESTAMP() + INTERVAL 7 HOUR);

-- 1. Lô hàng: hết hạn / sắp hết hạn (≤ 7 ngày, giống view vw_hang_sap_het_han) / còn hạn.
--    Lô đã ngừng dùng thủ công (trạng thái khác 3 giá trị này) giữ nguyên.
UPDATE lo_hang
SET trang_thai = CASE WHEN han_su_dung < @ch_today THEN 'HET_HAN'
                      WHEN han_su_dung <= DATE_ADD(@ch_today, INTERVAL 7 DAY) THEN 'SAP_HET_HAN'
                      ELSE 'CON_HAN' END
WHERE id > 0 AND han_su_dung IS NOT NULL AND trang_thai IN ('CON_HAN', 'SAP_HET_HAN', 'HET_HAN');

-- 2. Hồ sơ khách tạo trước lần đặt phòng đầu tiên (báo cáo Khách hàng: khách mới / quay lại).
UPDATE khach_hang kh
JOIN (SELECT khach_hang_id, MIN(ngay_dat) AS dat_dau FROM dat_phong GROUP BY khach_hang_id) d ON d.khach_hang_id = kh.id
SET kh.created_at = DATE_SUB(d.dat_dau, INTERVAL 10 MINUTE)
WHERE kh.id > 0 AND kh.created_at > d.dat_dau;

-- 3. Phòng Cần dọn chưa có việc: tạo việc dọn Chờ xử lý (chưa giao). Phòng Đang dọn: việc Đang thực hiện.
INSERT IGNORE INTO cong_viec_buong_phong (ma_cong_viec, phong_id, dat_phong_id, loai_cong_viec, nhan_vien_duoc_giao_id, nhan_vien_phan_cong_id,
                                          muc_do_uu_tien, bat_dau_du_kien, bat_dau_thuc_te, hoan_thanh_luc, trang_thai, ghi_chu)
SELECT CONCAT('CH-DON-', p.so_phong), p.id, NULL, 'DON_CHECKOUT',
       IF(p.trang_thai = 'DANG_DON', (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV004'), NULL),
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV003'),
       'BINH_THUONG', UTC_TIMESTAMP() - INTERVAL 40 MINUTE,
       IF(p.trang_thai = 'DANG_DON', UTC_TIMESTAMP() - INTERVAL 20 MINUTE, NULL), NULL,
       IF(p.trang_thai = 'DANG_DON', 'DANG_THUC_HIEN', 'CHO_XU_LY'), 'Dọn phòng sau khi khách trả phòng'
FROM phong p
WHERE p.trang_thai IN ('CAN_DON', 'DANG_DON')
  AND NOT EXISTS (SELECT 1 FROM cong_viec_buong_phong c WHERE c.phong_id = p.id AND c.loai_cong_viec <> 'KIEM_TRA'
                                                         AND c.trang_thai NOT IN ('HOAN_THANH', 'DA_HUY'));

-- 4. Cọc VietQR của khách web demo (DPDEMO) chưa có đơn cọc VietQR tương ứng: tạo đơn đã thanh toán.
INSERT IGNORE INTO vietqr_deposit_order (order_id, booking_id, account_id, amount, description, qr_code, qr_data_url, status, transaction_id, created_at, paid_at)
SELECT CONCAT('VQR-COC-', c.id), d.id, d.tai_khoan_tao_id, c.so_tien, CONCAT('Coc ', d.ma_dat_phong),
       CONCAT('00020101021238570010A000000727012700069704360113DEMO', c.id), '', 'PAID', c.ma_giao_dich, c.thoi_gian_coc - INTERVAL 3 MINUTE, c.thoi_gian_coc
FROM phieu_coc c JOIN dat_phong d ON d.id = c.dat_phong_id
WHERE c.cong_thanh_toan = 'VietQR' AND c.trang_thai = 'DA_THANH_TOAN' AND d.tai_khoan_tao_id IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM vietqr_deposit_order o WHERE o.booking_id = d.id);
