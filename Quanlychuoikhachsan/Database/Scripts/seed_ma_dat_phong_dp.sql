-- ============================================================
-- ĐỒNG BỘ MÃ ĐẶT PHÒNG + MÃ HÓA ĐƠN (07/12/2026) + MÃ KHÁCH HÀNG (08/12/2026) – chạy SAU CÙNG, sau mọi seed demo (kể cả seed_chuan_hoa.sql).
-- Mọi booking dùng chung một quy tắc mã: DP-<id> (ít nhất 4 chữ số, vd DP-0170, DP-8359) – trùng quy tắc API dùng
-- khi tạo booking mới (BookingService: "DP-" + Id.ToString("D4")), nên booking tạo sau này tiếp nối đúng dãy số.
-- Các seed demo vẫn dùng mã riêng (DEMO-, DPDEMO, LS-, BS-HUY-) để nhận diện bản ghi lúc nạp; bước này đổi chúng
-- sang DP-. Vì vậy KHÔNG chạy lại các seed demo trên database đã qua bước này (chỉ dùng cho database mới).
-- Đổi kèm phần chữ nhắc tới mã booking: tiêu đề / nội dung thông báo và nội dung chuyển khoản cọc VietQR.
-- Mã hóa đơn cũng đồng bộ theo cách API sinh cho hóa đơn mới: hóa đơn phòng HD-<id>, hóa đơn dịch vụ HDV-<id>
-- (kèm nội dung chuyển khoản VietQR "TT HD-…"). Mã khách hàng: KH-<id> (vd KH-0203) như API gán khi đăng ký web /
-- thêm khách tại quầy. Mã phiếu cọc, lần thanh toán… và nhật ký hệ thống giữ nguyên.
-- ============================================================
SET @dp_safe_updates = @@SQL_SAFE_UPDATES;
SET SQL_SAFE_UPDATES = 0;
DROP TEMPORARY TABLE IF EXISTS _ma_dp;
CREATE TEMPORARY TABLE _ma_dp (id BIGINT PRIMARY KEY, ma_cu VARCHAR(50) NOT NULL, ma_moi VARCHAR(50) NOT NULL)
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _ma_dp (id, ma_cu, ma_moi)
SELECT id, ma_dat_phong, CONCAT('DP-', LPAD(CAST(id AS CHAR), GREATEST(4, CHAR_LENGTH(CAST(id AS CHAR))), '0'))
FROM dat_phong;
DELETE FROM _ma_dp WHERE ma_cu = ma_moi;

-- Mã tạm trước (tránh trùng khóa unique nếu một mã cũ tình cờ trùng mã mới của booking khác), rồi gán mã DP-.
UPDATE dat_phong d JOIN _ma_dp m ON m.id = d.id SET d.ma_dat_phong = CONCAT('TMP-DP-', d.id);
UPDATE dat_phong d JOIN _ma_dp m ON m.id = d.id SET d.ma_dat_phong = m.ma_moi;

UPDATE thong_bao t JOIN _ma_dp m ON m.id = t.dat_phong_id
SET t.tieu_de = REPLACE(t.tieu_de, m.ma_cu, m.ma_moi), t.noi_dung = REPLACE(t.noi_dung, m.ma_cu, m.ma_moi)
WHERE t.tieu_de LIKE CONCAT('%', m.ma_cu, '%') OR t.noi_dung LIKE CONCAT('%', m.ma_cu, '%');
UPDATE vietqr_deposit_order v JOIN _ma_dp m ON m.id = v.booking_id
SET v.description = REPLACE(v.description, m.ma_cu, m.ma_moi)
WHERE v.description LIKE CONCAT('%', m.ma_cu, '%');

DROP TEMPORARY TABLE _ma_dp;

-- Hóa đơn phòng / dịch vụ: HD-<id>, HDV-<id> (ít nhất 4 chữ số).
DROP TEMPORARY TABLE IF EXISTS _ma_hd;
CREATE TEMPORARY TABLE _ma_hd (id BIGINT PRIMARY KEY, ma_cu VARCHAR(50) NOT NULL, ma_moi VARCHAR(50) NOT NULL)
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _ma_hd (id, ma_cu, ma_moi)
SELECT id, ma_hoa_don, CONCAT('HD-', LPAD(CAST(id AS CHAR), GREATEST(4, CHAR_LENGTH(CAST(id AS CHAR))), '0')) FROM hoa_don_phong;
DELETE FROM _ma_hd WHERE ma_cu = ma_moi;
UPDATE hoa_don_phong h JOIN _ma_hd m ON m.id = h.id SET h.ma_hoa_don = CONCAT('TMP-HD-', h.id);
UPDATE hoa_don_phong h JOIN _ma_hd m ON m.id = h.id SET h.ma_hoa_don = m.ma_moi;
UPDATE vietqr_payment_order v JOIN _ma_hd m ON m.id = v.hoa_don_phong_id
SET v.noi_dung = REPLACE(v.noi_dung, m.ma_cu, m.ma_moi)
WHERE v.noi_dung LIKE CONCAT('%', m.ma_cu, '%');
DROP TEMPORARY TABLE _ma_hd;

DROP TEMPORARY TABLE IF EXISTS _ma_hdv;
CREATE TEMPORARY TABLE _ma_hdv (id BIGINT PRIMARY KEY, ma_moi VARCHAR(50) NOT NULL) ENGINE = InnoDB;
INSERT INTO _ma_hdv (id, ma_moi)
SELECT id, CONCAT('HDV-', LPAD(CAST(id AS CHAR), GREATEST(4, CHAR_LENGTH(CAST(id AS CHAR))), '0')) FROM hoa_don_dich_vu;
UPDATE hoa_don_dich_vu h JOIN _ma_hdv m ON m.id = h.id SET h.ma_hoa_don = CONCAT('TMP-HDV-', h.id);
UPDATE hoa_don_dich_vu h JOIN _ma_hdv m ON m.id = h.id SET h.ma_hoa_don = m.ma_moi;
DROP TEMPORARY TABLE _ma_hdv;
-- Khách hàng: KH-<id> (ít nhất 4 chữ số).
DROP TEMPORARY TABLE IF EXISTS _ma_kh;
CREATE TEMPORARY TABLE _ma_kh (id BIGINT PRIMARY KEY, ma_moi VARCHAR(30) NOT NULL) ENGINE = InnoDB;
INSERT INTO _ma_kh (id, ma_moi)
SELECT id, CONCAT('KH-', LPAD(CAST(id AS CHAR), GREATEST(4, CHAR_LENGTH(CAST(id AS CHAR))), '0')) FROM khach_hang;
UPDATE khach_hang k JOIN _ma_kh m ON m.id = k.id SET k.ma_khach_hang = CONCAT('TMP-KH-', k.id);
UPDATE khach_hang k JOIN _ma_kh m ON m.id = k.id SET k.ma_khach_hang = m.ma_moi;
DROP TEMPORARY TABLE _ma_kh;

SET SQL_SAFE_UPDATES = @dp_safe_updates;
