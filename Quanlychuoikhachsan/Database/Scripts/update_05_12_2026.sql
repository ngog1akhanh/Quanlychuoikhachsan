-- ============================================================
-- NÂNG CẤP DATABASE ĐANG DÙNG – đợt sửa lỗi 05/12/2026
-- Chạy trên database hotel_management đã có (sau các file add_promotions / add_promotion_campaigns /
-- add_promotion_scope / seed_khuyen_mai). Chạy lại nhiều lần không lỗi, không tạo trùng dữ liệu.
-- Database cài MỚI bằng Install/hotel_management_full.sql đã có sẵn các thay đổi này, KHÔNG cần chạy file này.
-- ============================================================
USE hotel_management;
SET NAMES utf8mb4;
SET SQL_SAFE_UPDATES = 0;

-- 1. Voucher tặng: cột "cho phép chuyển nhượng" (0 = chỉ khách được tặng dùng, 1 = ai có mã cũng dùng)
SET @vt_sql = IF(
  NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'voucher_tang' AND COLUMN_NAME = 'cho_phep_chuyen_nhuong'),
  'ALTER TABLE voucher_tang ADD COLUMN cho_phep_chuyen_nhuong TINYINT(1) NOT NULL DEFAULT 0 AFTER trang_thai',
  'SELECT 1');
PREPARE vt_stmt FROM @vt_sql; EXECUTE vt_stmt; DEALLOCATE PREPARE vt_stmt;

-- Voucher không gắn khách nào thì phải là voucher dùng chung; DEMO3 dùng để demo voucher trao tay.
UPDATE voucher_tang SET cho_phep_chuyen_nhuong = 1 WHERE khach_hang_id IS NULL OR ma_voucher = 'BOI_THUONG-DEMO3';

-- 2. Tết 2027 (+30%) thiếu thứ áp dụng nên không bao giờ được tính (Q-04)
INSERT IGNORE INTO chinh_sach_gia_thu (chinh_sach_gia_id, thu)
SELECT c.id, t.thu FROM chinh_sach_gia c
JOIN (SELECT 1 AS thu UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7) t
WHERE c.ma_chinh_sach = 'BS_TET_2027';

-- 3. Vá dữ liệu quà tặng bị mất liên kết (KM-07): các lần dùng dịch vụ đã được miễn phí mà id quà tặng bị NULL
--    (do bản cũ xóa – tạo lại quà khi lưu đợt) → gắn lại vào quà tặng cùng dịch vụ của khuyến mãi booking đang dùng.
UPDATE su_dung_dich_vu s
JOIN dat_phong d ON d.id = s.dat_phong_id
JOIN qua_tang_khuyen_mai q ON q.chinh_sach_gia_id = d.khuyen_mai_id AND q.dich_vu_id = s.dich_vu_id
SET s.qua_tang_khuyen_mai_id = q.id
WHERE s.qua_tang_khuyen_mai_id IS NULL AND s.so_luong_mien_phi > 0;

-- 4. Đồng bộ kiểu cột thời gian với database cài mới (DB-02): DATETIME → DATETIME(6)
SET @dt_sql = IF(
  EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'dot_khuyen_mai'
          AND COLUMN_NAME = 'created_at' AND DATETIME_PRECISION = 0),
  'ALTER TABLE dot_khuyen_mai
     MODIFY created_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
     MODIFY updated_at DATETIME(6) NULL',
  'SELECT 1');
PREPARE dt_stmt FROM @dt_sql; EXECUTE dt_stmt; DEALLOCATE PREPARE dt_stmt;
SET @dt_sql = IF(
  EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'voucher_tang'
          AND COLUMN_NAME = 'ngay_tang' AND DATETIME_PRECISION = 0),
  'ALTER TABLE voucher_tang MODIFY ngay_tang DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6)',
  'SELECT 1');
PREPARE dt_stmt FROM @dt_sql; EXECUTE dt_stmt; DEALLOCATE PREPARE dt_stmt;

SET SQL_SAFE_UPDATES = 1;
SELECT 'UPDATE_05_12_2026_DONE' AS status;
