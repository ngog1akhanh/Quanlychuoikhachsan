-- Phạm vi đợt khuyến mãi + mức giảm riêng của voucher tặng (03/12/2026). Chạy sau add_promotion_campaigns.sql; chạy lại nhiều lần vẫn an toàn.
--   dot_khuyen_mai.pham_vi       CONG_KHAI = hiện trên web, khách tự chọn / nhập mã (như trước)
--                                NOI_BO    = không hiện trên web, chỉ lễ tân / quản lý áp dụng tại quầy
--                                            (vd đợt "Bồi thường" chỉ để tặng voucher riêng, hợp đồng giá với công ty tour)
--   dot_khuyen_mai.khach_hang_id có giá trị: đợt chỉ áp dụng cho booking của đúng khách hàng này (công ty tour / đối tác)
--   voucher_tang.kieu_giam / gia_tri_giam: mức giảm riêng của từng voucher tặng (GIAM_% hoặc GIAM_TIEN mỗi đêm);
--                                NULL = theo mức của hình thức Voucher trong đợt
SET NAMES utf8mb4;
SET SQL_SAFE_UPDATES = 0;

SET @kms_need = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'dot_khuyen_mai' AND COLUMN_NAME = 'pham_vi');
SET @kms_sql = IF(@kms_need,
  'ALTER TABLE dot_khuyen_mai
     ADD COLUMN pham_vi VARCHAR(20) NOT NULL DEFAULT ''CONG_KHAI'' AFTER trang_thai,
     ADD COLUMN khach_hang_id BIGINT NULL AFTER pham_vi,
     ADD CONSTRAINT fk_dkm_khach_hang FOREIGN KEY (khach_hang_id) REFERENCES khach_hang(id) ON DELETE SET NULL,
     ADD CONSTRAINT ck_dkm_pham_vi CHECK (pham_vi IN (''CONG_KHAI'', ''NOI_BO''))',
  'SELECT 1');
PREPARE kms_stmt FROM @kms_sql; EXECUTE kms_stmt; DEALLOCATE PREPARE kms_stmt;

SET @kms_need_vt = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'voucher_tang' AND COLUMN_NAME = 'kieu_giam');
SET @kms_sql = IF(@kms_need_vt,
  'ALTER TABLE voucher_tang
     ADD COLUMN kieu_giam VARCHAR(20) NULL AFTER han_dung,
     ADD COLUMN gia_tri_giam DECIMAL(15,2) NULL AFTER kieu_giam,
     ADD CONSTRAINT ck_vt_kieu_giam CHECK ((kieu_giam IS NULL AND gia_tri_giam IS NULL)
                                          OR (kieu_giam = ''GIAM_%'' AND gia_tri_giam > 0 AND gia_tri_giam <= 100)
                                          OR (kieu_giam = ''GIAM_TIEN'' AND gia_tri_giam > 0))',
  'SELECT 1');
PREPARE kms_stmt FROM @kms_sql; EXECUTE kms_stmt; DEALLOCATE PREPARE kms_stmt;

-- Đợt nội bộ cố định "Bồi thường / chăm sóc khách hàng": chỉ có hình thức Voucher, KHÔNG có mã chung,
-- dùng để quản lý tặng voucher riêng (mức giảm mặc định 15%, có thể nhập mức riêng khi tặng).
INSERT INTO dot_khuyen_mai (ma_dot, ten_dot, tu_ngay, den_ngay, thu_ap_dung, muc_uu_tien, mo_ta, trang_thai, pham_vi)
SELECT 'BOI_THUONG', 'Bồi thường / chăm sóc khách hàng', DATE_SUB(CURDATE(), INTERVAL 37 MONTH), '2099-12-31', '1,2,3,4,5,6,7', 50,
       'Voucher riêng tặng khách khi dịch vụ chưa tốt hoặc để chăm sóc khách thân thiết. Không có mã chung, không hiện trên web.',
       'HOAT_DONG', 'NOI_BO'
WHERE NOT EXISTS (SELECT 1 FROM dot_khuyen_mai WHERE ma_dot = 'BOI_THUONG');
INSERT INTO chinh_sach_gia (ma_chinh_sach, ten_chinh_sach, tu_ngay, den_ngay, muc_uu_tien, mo_ta, trang_thai, loai_khuyen_mai, ma_voucher,
                            so_luot_toi_da, dot_khuyen_mai_id, voucher_tang_khi_o_tu_dem, han_voucher_tang_ngay)
SELECT 'BOI_THUONG_VC', 'Bồi thường / chăm sóc khách hàng · Voucher', d.tu_ngay, d.den_ngay, d.muc_uu_tien, d.mo_ta, 'HOAT_DONG', 'VOUCHER', NULL,
       NULL, d.id, NULL, 90
FROM dot_khuyen_mai d
WHERE d.ma_dot = 'BOI_THUONG' AND NOT EXISTS (SELECT 1 FROM chinh_sach_gia c WHERE c.ma_chinh_sach = 'BOI_THUONG_VC');
INSERT IGNORE INTO chinh_sach_gia_thu (chinh_sach_gia_id, thu)
SELECT c.id, t.thu FROM chinh_sach_gia c
JOIN (SELECT 1 AS thu UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7) t
WHERE c.ma_chinh_sach = 'BOI_THUONG_VC';
INSERT INTO chi_tiet_chinh_sach_gia (chinh_sach_gia_id, loai_phong_id, kieu_dieu_chinh, gia_tri)
SELECT c.id, l.id, 'GIAM_%', 15 FROM chinh_sach_gia c JOIN loai_phong l
WHERE c.ma_chinh_sach = 'BOI_THUONG_VC'
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_chinh_sach_gia x WHERE x.chinh_sach_gia_id = c.id AND x.loai_phong_id = l.id);
SET SQL_SAFE_UPDATES = 1;
