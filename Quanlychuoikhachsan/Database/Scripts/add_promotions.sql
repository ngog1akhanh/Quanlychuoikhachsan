-- Mục Khuyến mãi (02/12/2026). Chạy sau add_operational_api_support.sql; chạy lại nhiều lần vẫn an toàn.
-- Khuyến mãi dùng chung bảng chinh_sach_gia để bộ tính giá từng đêm giữ nguyên:
--   loai_khuyen_mai NULL      = giá theo mùa / ngày lễ (tăng giá, giá cố định...) – tự động áp dụng (tab Giá phòng)
--   loai_khuyen_mai UU_DAI    = ưu đãi khách tự chọn khi đặt phòng (web)
--   loai_khuyen_mai VOUCHER   = chỉ áp dụng khi nhập đúng ma_voucher (web hoặc tại quầy); giới hạn so_luot_toi_da lượt
--   loai_khuyen_mai DON_NHOM  = tự áp dụng khi booking có từ so_phong_toi_thieu phòng trở lên
-- Lượt sử dụng = các booking có giá đêm (gia_dem_dat_phong.chinh_sach_gia_id) gắn khuyến mãi, trừ booking đã hủy / hết hạn / no-show.

SET @csg_need_promo = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
                       WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'chinh_sach_gia' AND COLUMN_NAME = 'loai_khuyen_mai');
SET @csg_sql = IF(@csg_need_promo,
  'ALTER TABLE chinh_sach_gia
     ADD COLUMN loai_khuyen_mai VARCHAR(20) NULL AFTER trang_thai,
     ADD COLUMN ma_voucher VARCHAR(40) NULL AFTER loai_khuyen_mai,
     ADD COLUMN so_phong_toi_thieu INT NULL AFTER ma_voucher,
     ADD COLUMN so_luot_toi_da INT NULL AFTER so_phong_toi_thieu,
     ADD UNIQUE KEY uq_csg_voucher (ma_voucher),
     ADD CONSTRAINT ck_csg_promo_type CHECK (loai_khuyen_mai IS NULL OR loai_khuyen_mai IN (''UU_DAI'', ''VOUCHER'', ''DON_NHOM'')),
     ADD CONSTRAINT ck_csg_promo_limits CHECK ((so_phong_toi_thieu IS NULL OR so_phong_toi_thieu >= 2) AND (so_luot_toi_da IS NULL OR so_luot_toi_da >= 1))',
  'SELECT 1');
PREPARE csg_stmt FROM @csg_sql;
EXECUTE csg_stmt;
DEALLOCATE PREPARE csg_stmt;

-- Nâng cấp CSDL cũ: chính sách có dòng GIẢM giá trước đây là "ưu đãi khách chọn" -> loại UU_DAI (chỉ chạy lần đầu thêm cột).
UPDATE chinh_sach_gia c SET c.loai_khuyen_mai = 'UU_DAI'
WHERE c.id > 0 AND @csg_need_promo = 1 AND c.loai_khuyen_mai IS NULL
  AND EXISTS (SELECT 1 FROM chi_tiet_chinh_sach_gia d WHERE d.chinh_sach_gia_id = c.id AND d.kieu_dieu_chinh IN ('GIAM_%', 'GIAM_TIEN'));
