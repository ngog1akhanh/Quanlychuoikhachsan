-- ============================================================
-- 05/12/2026 – Voucher tặng: "ví voucher" của khách
--   voucher_tang.cho_phep_chuyen_nhuong
--     0 (mặc định) = chỉ khách được tặng dùng (bồi thường, cảm ơn khi ở đủ đêm); thông báo / email không ghi mã,
--                    khách chọn voucher trong ví khi đặt trên web, lễ tân chọn đúng khách khi đặt tại quầy.
--     1            = voucher trao tay / in giấy: ai có mã cũng dùng được.
-- Chạy lại nhiều lần không lỗi (kiểm tra cột trước khi thêm).
-- ============================================================
SET @vt_sql = IF(
  NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'voucher_tang' AND COLUMN_NAME = 'cho_phep_chuyen_nhuong'),
  'ALTER TABLE voucher_tang ADD COLUMN cho_phep_chuyen_nhuong TINYINT(1) NOT NULL DEFAULT 0 AFTER trang_thai',
  'SELECT 1');
PREPARE vt_stmt FROM @vt_sql; EXECUTE vt_stmt; DEALLOCATE PREPARE vt_stmt;
