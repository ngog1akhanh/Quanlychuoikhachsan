-- Đợt khuyến mãi (03/12/2026). Chạy sau add_promotions.sql; chạy lại nhiều lần vẫn an toàn.
-- Mô hình:
--   dot_khuyen_mai              = một chiến dịch (ngày, thứ áp dụng, mức ưu tiên, bật/tắt chung).
--   chinh_sach_gia (loai_khuyen_mai UU_DAI / VOUCHER / DON_NHOM, dot_khuyen_mai_id)
--                               = các HÌNH THỨC trong đợt, tối đa 1 hình thức mỗi loại; mỗi hình thức có mức giảm
--                                 theo loại phòng, giới hạn lượt và bật/tắt riêng. Bộ tính giá từng đêm giữ nguyên.
--   qua_tang_khuyen_mai         = dịch vụ tặng kèm của hình thức Ưu đãi / Đơn nhóm (ăn sáng, spa, giặt ủi, đưa đón...).
--   voucher_tang                = mã voucher riêng tặng khách (tự động khi trả phòng hoặc quản lý tặng tay).
--   dat_phong.khuyen_mai_id     = hình thức khách CHỌN cho booking (mỗi booking tối đa 1); voucher_tang_id nếu dùng voucher tặng.
--   su_dung_dich_vu.*_mien_phi  = phần dịch vụ được tính 0đ nhờ quà tặng.

CREATE TABLE IF NOT EXISTS dot_khuyen_mai (
  id BIGINT PRIMARY KEY AUTO_INCREMENT,
  ma_dot VARCHAR(40) NOT NULL,
  ten_dot VARCHAR(150) NOT NULL,
  tu_ngay DATE NOT NULL,
  den_ngay DATE NOT NULL,
  thu_ap_dung VARCHAR(20) NOT NULL DEFAULT '1,2,3,4,5,6,7',
  muc_uu_tien INT NOT NULL DEFAULT 10,
  mo_ta VARCHAR(1000) NULL,
  trang_thai VARCHAR(20) NOT NULL DEFAULT 'HOAT_DONG',
  created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  updated_at DATETIME NULL,
  UNIQUE KEY uq_dkm_ma (ma_dot),
  CONSTRAINT ck_dkm_ngay CHECK (den_ngay >= tu_ngay),
  CONSTRAINT ck_dkm_trang_thai CHECK (trang_thai IN ('HOAT_DONG', 'NGUNG_HOAT_DONG'))
) ENGINE=InnoDB;

-- Cột mới của chinh_sach_gia (hình thức trong đợt)
SET @kmc_need = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'chinh_sach_gia' AND COLUMN_NAME = 'dot_khuyen_mai_id');
SET @kmc_sql = IF(@kmc_need,
  'ALTER TABLE chinh_sach_gia
     ADD COLUMN dot_khuyen_mai_id BIGINT NULL AFTER so_luot_toi_da,
     ADD COLUMN voucher_tang_khi_o_tu_dem INT NULL AFTER dot_khuyen_mai_id,
     ADD COLUMN han_voucher_tang_ngay INT NULL AFTER voucher_tang_khi_o_tu_dem,
     ADD CONSTRAINT fk_csg_dot FOREIGN KEY (dot_khuyen_mai_id) REFERENCES dot_khuyen_mai(id) ON DELETE SET NULL,
     ADD UNIQUE KEY uq_csg_dot_loai (dot_khuyen_mai_id, loai_khuyen_mai),
     ADD CONSTRAINT ck_csg_voucher_tang CHECK ((voucher_tang_khi_o_tu_dem IS NULL OR voucher_tang_khi_o_tu_dem >= 1)
                                               AND (han_voucher_tang_ngay IS NULL OR han_voucher_tang_ngay BETWEEN 1 AND 3650))',
  'SELECT 1');
PREPARE kmc_stmt FROM @kmc_sql; EXECUTE kmc_stmt; DEALLOCATE PREPARE kmc_stmt;

CREATE TABLE IF NOT EXISTS qua_tang_khuyen_mai (
  id BIGINT PRIMARY KEY AUTO_INCREMENT,
  chinh_sach_gia_id BIGINT NOT NULL,
  dich_vu_id BIGINT NOT NULL,
  -- MOI_BOOKING / MOI_PHONG / MOI_KHACH: tổng cả kỳ ở; MOI_DEM / MOI_PHONG_MOI_DEM / MOI_KHACH_MOI_DEM: hạn mức mỗi ngày.
  cach_tinh VARCHAR(30) NOT NULL,
  so_luong DECIMAL(12,2) NOT NULL DEFAULT 1,
  -- Có giá trị (vd 3 kg giặt ủi): hạn mức tính theo LẦN, mỗi lần miễn phí tối đa chừng này đơn vị; phần vượt tính giá thường.
  toi_da_moi_lan DECIMAL(12,2) NULL,
  FOREIGN KEY (chinh_sach_gia_id) REFERENCES chinh_sach_gia(id) ON DELETE CASCADE,
  FOREIGN KEY (dich_vu_id) REFERENCES dich_vu(id) ON DELETE RESTRICT,
  UNIQUE KEY uq_qtkm_dv (chinh_sach_gia_id, dich_vu_id),
  CONSTRAINT ck_qtkm_cach_tinh CHECK (cach_tinh IN ('MOI_BOOKING', 'MOI_PHONG', 'MOI_KHACH', 'MOI_DEM', 'MOI_PHONG_MOI_DEM', 'MOI_KHACH_MOI_DEM')),
  CONSTRAINT ck_qtkm_so_luong CHECK (so_luong > 0 AND (toi_da_moi_lan IS NULL OR toi_da_moi_lan > 0))
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS voucher_tang (
  id BIGINT PRIMARY KEY AUTO_INCREMENT,
  ma_voucher VARCHAR(60) NOT NULL,
  chinh_sach_gia_id BIGINT NOT NULL,
  khach_hang_id BIGINT NULL,
  dat_phong_nguon_id BIGINT NULL,
  cach_tang VARCHAR(20) NOT NULL,
  ly_do VARCHAR(500) NULL,
  ngay_tang DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  han_dung DATE NOT NULL,
  tai_khoan_tang_id BIGINT NULL,
  dat_phong_su_dung_id BIGINT NULL,
  -- Trạng thái QUẢN LÝ: HOAT_DONG / DA_THU_HOI (nhân viên thu hồi). Trạng thái hiển thị Chưa dùng / Đã dùng / Hết hạn
  -- KHÔNG lưu ở đây mà tính khi đọc (PromotionRules.GiftDisplayStatus) từ han_dung và booking đang dùng
  -- (booking bị hủy / hết hạn giữ chỗ / không đến thì voucher tự rảnh lại, không cần cập nhật cột này).
  trang_thai VARCHAR(20) NOT NULL DEFAULT 'HOAT_DONG',
  UNIQUE KEY uq_vt_ma (ma_voucher),
  FOREIGN KEY (chinh_sach_gia_id) REFERENCES chinh_sach_gia(id) ON DELETE RESTRICT,
  FOREIGN KEY (khach_hang_id) REFERENCES khach_hang(id) ON DELETE SET NULL,
  FOREIGN KEY (dat_phong_nguon_id) REFERENCES dat_phong(id) ON DELETE SET NULL,
  FOREIGN KEY (tai_khoan_tang_id) REFERENCES tai_khoan(id) ON DELETE SET NULL,
  FOREIGN KEY (dat_phong_su_dung_id) REFERENCES dat_phong(id) ON DELETE SET NULL,
  INDEX idx_vt_khach (khach_hang_id),
  CONSTRAINT ck_vt_cach_tang CHECK (cach_tang IN ('TU_DONG', 'THU_CONG')),
  CONSTRAINT ck_vt_trang_thai CHECK (trang_thai IN ('HOAT_DONG', 'DA_THU_HOI'))
) ENGINE=InnoDB;

-- Khuyến mãi khách chọn cho booking
SET @kmc_need_dp = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'dat_phong' AND COLUMN_NAME = 'khuyen_mai_id');
SET @kmc_sql = IF(@kmc_need_dp,
  'ALTER TABLE dat_phong
     ADD COLUMN khuyen_mai_id BIGINT NULL AFTER tong_tien_du_kien,
     ADD COLUMN voucher_tang_id BIGINT NULL AFTER khuyen_mai_id,
     ADD CONSTRAINT fk_dp_khuyen_mai FOREIGN KEY (khuyen_mai_id) REFERENCES chinh_sach_gia(id) ON DELETE SET NULL,
     ADD CONSTRAINT fk_dp_voucher_tang FOREIGN KEY (voucher_tang_id) REFERENCES voucher_tang(id) ON DELETE SET NULL,
     ADD INDEX idx_dp_khuyen_mai (khuyen_mai_id)',
  'SELECT 1');
PREPARE kmc_stmt FROM @kmc_sql; EXECUTE kmc_stmt; DEALLOCATE PREPARE kmc_stmt;

-- Phần dịch vụ miễn phí nhờ quà tặng
SET @kmc_need_dv = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'su_dung_dich_vu' AND COLUMN_NAME = 'qua_tang_khuyen_mai_id');
SET @kmc_sql = IF(@kmc_need_dv,
  'ALTER TABLE su_dung_dich_vu
     ADD COLUMN qua_tang_khuyen_mai_id BIGINT NULL AFTER ghi_chu,
     ADD COLUMN so_luong_mien_phi DECIMAL(12,2) NOT NULL DEFAULT 0 AFTER qua_tang_khuyen_mai_id,
     ADD COLUMN tien_mien_phi DECIMAL(15,2) NOT NULL DEFAULT 0 AFTER so_luong_mien_phi,
     ADD CONSTRAINT fk_sddv_qua_tang FOREIGN KEY (qua_tang_khuyen_mai_id) REFERENCES qua_tang_khuyen_mai(id) ON DELETE SET NULL',
  'SELECT 1');
PREPARE kmc_stmt FROM @kmc_sql; EXECUTE kmc_stmt; DEALLOCATE PREPARE kmc_stmt;

-- Chuyển dữ liệu cũ: mỗi khuyến mãi chưa thuộc đợt nào thành một đợt riêng (cùng mã, tên, ngày, thứ, ưu tiên, trạng thái).
INSERT INTO dot_khuyen_mai (ma_dot, ten_dot, tu_ngay, den_ngay, thu_ap_dung, muc_uu_tien, mo_ta, trang_thai)
SELECT c.ma_chinh_sach, c.ten_chinh_sach, c.tu_ngay, c.den_ngay,
       COALESCE((SELECT GROUP_CONCAT(t.thu ORDER BY t.thu SEPARATOR ',') FROM chinh_sach_gia_thu t WHERE t.chinh_sach_gia_id = c.id), '1,2,3,4,5,6,7'),
       c.muc_uu_tien, c.mo_ta, c.trang_thai
FROM chinh_sach_gia c
WHERE c.loai_khuyen_mai IS NOT NULL AND c.dot_khuyen_mai_id IS NULL
  AND NOT EXISTS (SELECT 1 FROM dot_khuyen_mai d WHERE d.ma_dot = c.ma_chinh_sach);

UPDATE chinh_sach_gia c
SET c.dot_khuyen_mai_id = (SELECT d.id FROM dot_khuyen_mai d WHERE d.ma_dot = c.ma_chinh_sach)
WHERE c.id > 0 AND c.loai_khuyen_mai IS NOT NULL AND c.dot_khuyen_mai_id IS NULL
  AND EXISTS (SELECT 1 FROM dot_khuyen_mai d WHERE d.ma_dot = c.ma_chinh_sach);

-- Booking cũ đã có đêm giá gắn khuyến mãi: ghi lại khuyến mãi đã chọn.
UPDATE dat_phong dp
SET dp.khuyen_mai_id = (SELECT MIN(g.chinh_sach_gia_id)
                        FROM gia_dem_dat_phong g
                        JOIN chi_tiet_dat_phong ct ON ct.id = g.chi_tiet_dat_phong_id
                        JOIN chinh_sach_gia c ON c.id = g.chinh_sach_gia_id
                        WHERE ct.dat_phong_id = dp.id AND c.loai_khuyen_mai IS NOT NULL)
WHERE dp.id > 0 AND dp.khuyen_mai_id IS NULL;
