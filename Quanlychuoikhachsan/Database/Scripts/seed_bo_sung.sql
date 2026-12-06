-- ============================================================
-- DỮ LIỆU DEMO BỔ SUNG (C1 kế hoạch fix bug) – chạy SAU seed_demo / seed_operations_demo / seed_kho_demo / seed_thong_ke.
-- Chạy lại được (mọi bản ghi kiểm tra NOT EXISTS theo mã "BS-..."). Thời điểm tính theo ngày chạy script
-- nên màn hình luôn có dữ liệu "gần đây":
--   1. Trang Thông tin & chính sách (web) + chính sách giá đang áp dụng (ưu đãi giữa tuần, phụ thu cuối tuần, Tết)
--   2. Sự cố & hư hỏng (mới ghi nhận / đang xử lý / đã xử lý / do khách gây ra)
--   3. Yêu cầu dịch vụ + hóa đơn dịch vụ trong tháng hiện tại và 5 tháng trước (báo cáo Dịch vụ, HĐ theo thời gian)
--   4. Ca thu ngân: 1 ca ĐÃ ĐÓNG có đối soát (hôm qua) + 1 ca ĐANG MỞ (hôm nay) của lễ tân, có khoản thu gắn ca
--   5. Phiếu hoàn tiền: 1 đã hoàn (THANH_CONG) + 1 chờ xử lý, kèm booking đã hủy và yêu cầu hủy đã duyệt
--   6. Đánh giá của khách (web: trang Đánh giá + trang chủ)
-- Giờ lưu UTC (giờ VN = UTC+7).
-- ============================================================
SET NAMES utf8mb4;
SET time_zone = '+00:00';
START TRANSACTION;

SET @bs_admin  = (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV001');
SET @bs_letan  = (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV002');
SET @bs_ql     = (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV003');
SET @bs_bp     = (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV004');
SET @bs_dv     = (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV005');
SET @bs_cash   = (SELECT id FROM phuong_thuc_thanh_toan WHERE ma_phuong_thuc = 'TIEN_MAT');
SET @bs_card   = (SELECT id FROM phuong_thuc_thanh_toan WHERE ma_phuong_thuc = 'THE');
SET @bs_bank   = (SELECT id FROM phuong_thuc_thanh_toan WHERE ma_phuong_thuc = 'CHUYEN_KHOAN');
-- 00:00 giờ VN hôm nay theo UTC
SET @bs_today  = TIMESTAMP(DATE(DATE_ADD(UTC_TIMESTAMP(), INTERVAL 7 HOUR))) - INTERVAL 7 HOUR;
-- Ca hôm qua 07:00–15:00 giờ VN; ca hôm nay mở lúc 07:00 (chạy script trước 07:00 thì mở từ 1 giờ trước).
SET @bs_shift_y = @bs_today - INTERVAL 1 DAY + INTERVAL 7 HOUR;
SET @bs_shift_t = LEAST(@bs_today + INTERVAL 7 HOUR, UTC_TIMESTAMP() - INTERVAL 1 HOUR);

-- ------------------------------------------------------------
-- 1. Trang Thông tin & chính sách + chính sách giá
-- ------------------------------------------------------------
SET SQL_SAFE_UPDATES = 0;
UPDATE khach_san
SET ten_khach_san = 'Grand Saigon Hotel',
    dia_chi = '123 Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh',
    so_dien_thoai = '1900 1234',
    email = 'booking@grandsaigon.vn',
    mo_ta = 'Nghỉ dưỡng đẳng cấp giữa lòng thành phố.'
WHERE ten_khach_san = 'Khách sạn Demo';
SET SQL_SAFE_UPDATES = 1;

INSERT INTO noi_dung_web (loai, tieu_de, noi_dung, thu_tu)
SELECT 'CHINH_SACH', 'Đổi ngày / đổi phòng',
       'Khách chỉ được sửa thông tin liên hệ trên web. Việc đổi ngày hoặc đổi phòng cần gửi yêu cầu để nhân viên xử lý.', 10
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM noi_dung_web WHERE loai = 'CHINH_SACH' AND tieu_de = 'Đổi ngày / đổi phòng');

INSERT INTO noi_dung_web (loai, tieu_de, noi_dung, thu_tu)
SELECT 'CHINH_SACH', 'Giấy tờ khi nhận phòng',
       'Khách xuất trình CCCD hoặc hộ chiếu còn hiệu lực khi nhận phòng để khai báo lưu trú theo quy định.', 20
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM noi_dung_web WHERE loai = 'CHINH_SACH' AND tieu_de = 'Giấy tờ khi nhận phòng');

INSERT INTO noi_dung_web (loai, tieu_de, noi_dung, thu_tu)
SELECT 'CHINH_SACH', 'Khách không đến nhận phòng (No-show)',
       'Booking đã đặt cọc mà khách không đến nhận phòng và không báo hủy: khách sạn giữ toàn bộ tiền cọc, phòng được giải phóng cho khách khác.', 30
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM noi_dung_web WHERE loai = 'CHINH_SACH' AND tieu_de = 'Khách không đến nhận phòng (No-show)');

INSERT INTO noi_dung_web (loai, nhan, tieu_de, noi_dung, thoi_gian_hien_thi, thu_tu)
SELECT 'UU_DAI', 'THÀNH VIÊN', 'Khách hàng thân thiết',
       'Đăng ký tài khoản để theo dõi lịch sử đặt phòng và nhận thông báo ưu đãi cho lần đặt tiếp theo.',
       'Dành cho tài khoản đã đăng ký', 10
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM noi_dung_web WHERE loai = 'UU_DAI' AND tieu_de = 'Khách hàng thân thiết');

INSERT INTO noi_dung_web (loai, nhan, tieu_de, noi_dung, thoi_gian_hien_thi, thu_tu)
SELECT 'UU_DAI', 'GIỮA TUẦN', 'Giảm 10% đêm thứ Hai – thứ Năm',
       'Phòng Standard và Deluxe giảm 10% cho các đêm từ thứ Hai đến thứ Năm. Giá sau giảm hiện ngay khi chọn ngày.',
       'Áp dụng 60 ngày tới', 20
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM noi_dung_web WHERE loai = 'UU_DAI' AND tieu_de = 'Giảm 10% đêm thứ Hai – thứ Năm');

INSERT INTO noi_dung_web (loai, tieu_de, noi_dung, ngay_su_kien, thu_tu)
SELECT 'SU_KIEN', 'Đêm Giáng sinh tại sảnh chính',
       'Âm nhạc sống, tiệc nhẹ và không gian trang trí mùa lễ hội dành cho khách lưu trú.', '2026-12-24', 10
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM noi_dung_web WHERE loai = 'SU_KIEN' AND tieu_de = 'Đêm Giáng sinh tại sảnh chính');

INSERT INTO noi_dung_web (loai, tieu_de, noi_dung, ngay_su_kien, thu_tu)
SELECT 'SU_KIEN', 'Countdown chào năm mới',
       'Cùng đón giao thừa trên sân thượng với tầm nhìn toàn cảnh thành phố.', '2026-12-31', 20
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM noi_dung_web WHERE loai = 'SU_KIEN' AND tieu_de = 'Countdown chào năm mới');

-- Ưu đãi giữa tuần: giảm 10% Standard/Deluxe đêm T2–T5 trong 60 ngày (thu: 1 = thứ Hai … 7 = Chủ nhật)
INSERT INTO chinh_sach_gia (ma_chinh_sach, ten_chinh_sach, tu_ngay, den_ngay, muc_uu_tien, mo_ta, trang_thai)
SELECT 'UD_GIUA_TUAN', 'Ưu đãi giữa tuần', UTC_DATE(), DATE_ADD(UTC_DATE(), INTERVAL 60 DAY), 10,
       'Giảm 10% giá phòng các đêm thứ Hai đến thứ Năm.', 'HOAT_DONG'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM chinh_sach_gia WHERE ma_chinh_sach = 'UD_GIUA_TUAN');

INSERT IGNORE INTO chinh_sach_gia_thu (chinh_sach_gia_id, thu)
SELECT c.id, t.thu FROM chinh_sach_gia c
JOIN (SELECT 1 AS thu UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4) t
WHERE c.ma_chinh_sach = 'UD_GIUA_TUAN';

INSERT INTO chi_tiet_chinh_sach_gia (chinh_sach_gia_id, loai_phong_id, kieu_dieu_chinh, gia_tri)
SELECT c.id, l.id, 'GIAM_%', 10 FROM chinh_sach_gia c JOIN loai_phong l ON l.ma_loai_phong IN ('STD', 'DLX')
WHERE c.ma_chinh_sach = 'UD_GIUA_TUAN'
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_chinh_sach_gia d WHERE d.chinh_sach_gia_id = c.id AND d.loai_phong_id = l.id);

-- Phụ thu cuối tuần: tăng 15% đêm thứ Sáu, thứ Bảy cho mọi loại phòng (90 ngày)
INSERT INTO chinh_sach_gia (ma_chinh_sach, ten_chinh_sach, tu_ngay, den_ngay, muc_uu_tien, mo_ta, trang_thai)
SELECT 'BS_CUOI_TUAN', 'Giá cuối tuần', UTC_DATE(), DATE_ADD(UTC_DATE(), INTERVAL 90 DAY), 5,
       'Tăng 15% giá phòng các đêm thứ Sáu và thứ Bảy.', 'HOAT_DONG'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM chinh_sach_gia WHERE ma_chinh_sach = 'BS_CUOI_TUAN');

INSERT IGNORE INTO chinh_sach_gia_thu (chinh_sach_gia_id, thu)
SELECT c.id, t.thu FROM chinh_sach_gia c JOIN (SELECT 5 AS thu UNION ALL SELECT 6) t
WHERE c.ma_chinh_sach = 'BS_CUOI_TUAN';

INSERT INTO chi_tiet_chinh_sach_gia (chinh_sach_gia_id, loai_phong_id, kieu_dieu_chinh, gia_tri)
SELECT c.id, l.id, 'TANG_%', 15 FROM chinh_sach_gia c JOIN loai_phong l ON l.trang_thai = 'HOAT_DONG'
WHERE c.ma_chinh_sach = 'BS_CUOI_TUAN'
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_chinh_sach_gia d WHERE d.chinh_sach_gia_id = c.id AND d.loai_phong_id = l.id);

-- Tết Nguyên đán 2027: tăng 30% mọi đêm (ưu tiên cao nhất)
INSERT INTO chinh_sach_gia (ma_chinh_sach, ten_chinh_sach, tu_ngay, den_ngay, muc_uu_tien, mo_ta, trang_thai)
SELECT 'BS_TET_2027', 'Cao điểm Tết Nguyên đán 2027', '2027-02-04', '2027-02-12', 20,
       'Tăng 30% giá phòng mọi đêm trong dịp Tết.', 'HOAT_DONG'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM chinh_sach_gia WHERE ma_chinh_sach = 'BS_TET_2027');

INSERT INTO chi_tiet_chinh_sach_gia (chinh_sach_gia_id, loai_phong_id, kieu_dieu_chinh, gia_tri)
SELECT c.id, l.id, 'TANG_%', 30 FROM chinh_sach_gia c JOIN loai_phong l ON l.trang_thai = 'HOAT_DONG'
WHERE c.ma_chinh_sach = 'BS_TET_2027'
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_chinh_sach_gia d WHERE d.chinh_sach_gia_id = c.id AND d.loai_phong_id = l.id);

-- 05/12/2026 (Q-04): Tết áp dụng MỌI đêm – trước đây thiếu thứ áp dụng nên chính sách không bao giờ được tính.
INSERT IGNORE INTO chinh_sach_gia_thu (chinh_sach_gia_id, thu)
SELECT c.id, t.thu FROM chinh_sach_gia c
JOIN (SELECT 1 AS thu UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7) t
WHERE c.ma_chinh_sach = 'BS_TET_2027';

-- ------------------------------------------------------------
-- 2. Sự cố & hư hỏng (mô tả dùng làm khóa chống trùng khi chạy lại)
-- ------------------------------------------------------------
-- 2a. Phòng có khách đang ở: vòi sen rò nước – mới ghi nhận
INSERT INTO tinh_trang_phong (phong_id, dat_phong_id, nhan_vien_ghi_nhan_id, loai_tinh_trang, muc_do, mo_ta, chi_phi_du_kien, chi_phi_thuc_te, do_khach_gay_ra, trang_thai_xu_ly, ghi_nhan_luc)
SELECT c.phong_id, d.id, @bs_bp, 'HONG_THIET_BI', 'TRUNG_BINH', 'Vòi sen phòng tắm rò nước, cần thay gioăng', 300000, 0, 0, 'MOI_GHI_NHAN', UTC_TIMESTAMP() - INTERVAL 3 HOUR
FROM dat_phong d JOIN chi_tiet_dat_phong c ON c.dat_phong_id = d.id
WHERE d.ma_dat_phong = 'DEMO-0004'
  AND NOT EXISTS (SELECT 1 FROM tinh_trang_phong t WHERE t.mo_ta = 'Vòi sen phòng tắm rò nước, cần thay gioăng')
LIMIT 1;

-- 2b. Khách gây ra: làm vỡ ly minibar – đã xử lý, chi phí tính vào hóa đơn khi trả phòng
INSERT INTO tinh_trang_phong (phong_id, dat_phong_id, nhan_vien_ghi_nhan_id, loai_tinh_trang, muc_do, mo_ta, chi_phi_du_kien, chi_phi_thuc_te, do_khach_gay_ra, trang_thai_xu_ly, ghi_nhan_luc, xu_ly_xong_luc)
SELECT c.phong_id, d.id, @bs_bp, 'HU_HONG_NOI_THAT', 'NHE', 'Khách làm vỡ 2 ly thủy tinh minibar', 80000, 80000, 1, 'DA_XU_LY', UTC_TIMESTAMP() - INTERVAL 1 DAY, UTC_TIMESTAMP() - INTERVAL 20 HOUR
FROM dat_phong d JOIN chi_tiet_dat_phong c ON c.dat_phong_id = d.id
WHERE d.ma_dat_phong = 'DEMO-0005'
  AND NOT EXISTS (SELECT 1 FROM tinh_trang_phong t WHERE t.mo_ta = 'Khách làm vỡ 2 ly thủy tinh minibar')
LIMIT 1;

-- 2c. Phòng đang bảo trì (phòng BAO_TRI đầu tiên của seed_demo): điều hòa không lạnh – đang xử lý, nghiêm trọng
INSERT INTO tinh_trang_phong (phong_id, nhan_vien_ghi_nhan_id, loai_tinh_trang, muc_do, mo_ta, chi_phi_du_kien, chi_phi_thuc_te, do_khach_gay_ra, trang_thai_xu_ly, ghi_nhan_luc)
SELECT p.id, @bs_bp, 'HONG_THIET_BI', 'NGHIEM_TRONG', 'Điều hòa không lạnh, đã gọi thợ kiểm tra gas', 1500000, 0, 0, 'DANG_XU_LY', UTC_TIMESTAMP() - INTERVAL 2 DAY
FROM phong p WHERE p.trang_thai = 'BAO_TRI'
  AND NOT EXISTS (SELECT 1 FROM tinh_trang_phong t WHERE t.mo_ta = 'Điều hòa không lạnh, đã gọi thợ kiểm tra gas')
ORDER BY p.so_phong LIMIT 1;

-- 2d. Sự cố cũ đã xử lý xong
INSERT INTO tinh_trang_phong (phong_id, nhan_vien_ghi_nhan_id, loai_tinh_trang, muc_do, mo_ta, chi_phi_du_kien, chi_phi_thuc_te, do_khach_gay_ra, trang_thai_xu_ly, ghi_nhan_luc, xu_ly_xong_luc)
SELECT p.id, @bs_bp, 'HONG_THIET_BI', 'NHE', 'Bóng đèn đầu giường bị cháy', 50000, 45000, 0, 'DA_XU_LY', UTC_TIMESTAMP() - INTERVAL 6 DAY, UTC_TIMESTAMP() - INTERVAL 6 DAY + INTERVAL 2 HOUR
FROM phong p WHERE p.so_phong = '201'
  AND NOT EXISTS (SELECT 1 FROM tinh_trang_phong t WHERE t.mo_ta = 'Bóng đèn đầu giường bị cháy');

-- ------------------------------------------------------------
-- 4a. Ca thu ngân của lễ tân: hôm qua 07:00–15:00 giờ VN (đã đóng) và hôm nay từ 07:00 (đang mở). Tạo trước để khoản thu gắn ca.
-- ------------------------------------------------------------
INSERT INTO ca_lam_viec (nhan_vien_id, bat_dau_luc, ket_thuc_luc, tien_dau_ca, trang_thai)
SELECT @bs_letan, @bs_shift_y, @bs_shift_y + INTERVAL 8 HOUR, 2000000, 'DA_DONG'
FROM DUAL WHERE @bs_letan IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM ca_lam_viec WHERE nhan_vien_id = @bs_letan AND bat_dau_luc = @bs_shift_y);
SET @bs_shift_closed = (SELECT id FROM ca_lam_viec WHERE nhan_vien_id = @bs_letan AND bat_dau_luc = @bs_shift_y);

INSERT INTO ca_lam_viec (nhan_vien_id, bat_dau_luc, tien_dau_ca, trang_thai)
SELECT @bs_letan, @bs_shift_t, 2000000, 'DANG_MO'
FROM DUAL WHERE @bs_letan IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM ca_lam_viec WHERE nhan_vien_id = @bs_letan AND trang_thai = 'DANG_MO');
SET @bs_shift_open = (SELECT id FROM ca_lam_viec WHERE nhan_vien_id = @bs_letan AND trang_thai = 'DANG_MO' ORDER BY bat_dau_luc DESC LIMIT 1);

-- ------------------------------------------------------------
-- 3. Dịch vụ
-- 3a. Khách đang ở: các yêu cầu hôm qua / hôm nay đã phục vụ + 1 yêu cầu đang chờ (chưa lập hóa đơn)
-- ------------------------------------------------------------
DROP TEMPORARY TABLE IF EXISTS bs_dv_now;
CREATE TEMPORARY TABLE bs_dv_now (ma VARCHAR(40), booking VARCHAR(40), dich_vu VARCHAR(40), so_luong DECIMAL(12,2), luc DATETIME(6), trang_thai VARCHAR(30), ca VARCHAR(10), pt VARCHAR(30));
INSERT INTO bs_dv_now VALUES
 ('BS-SD-01', 'DEMO-0004', 'AN_SANG',      2, @bs_shift_y + INTERVAL 30 MINUTE, 'HOAN_THANH', 'CLOSED', 'TIEN_MAT'),
 ('BS-SD-02', 'DEMO-0005', 'GIAT_UI',      3, @bs_shift_y + INTERVAL 2 HOUR,    'HOAN_THANH', 'CLOSED', 'THE'),
 ('BS-SD-03', 'DEMO-0006', 'SPA_60',       1, @bs_shift_y + INTERVAL 4 HOUR,    'HOAN_THANH', 'CLOSED', 'CHUYEN_KHOAN'),
 ('BS-SD-04', 'DEMO-0004', 'ROOM_SERVICE', 2, @bs_shift_t,                      'HOAN_THANH', 'OPEN',   'TIEN_MAT'),
 ('BS-SD-05', 'DEMO-0005', 'DUA_DON',      1, @bs_shift_t + INTERVAL 5 MINUTE,  'HOAN_THANH', 'OPEN',   'THE'),
 ('BS-SD-06', 'DEMO-0006', 'AN_SANG',      2, @bs_shift_t + INTERVAL 10 MINUTE, 'CHO_XU_LY',  NULL,     NULL);

INSERT INTO su_dung_dich_vu (ma_su_dung, dat_phong_id, phong_id, dich_vu_id, thoi_gian_yeu_cau, thoi_gian_phuc_vu, so_luong, don_gia, thanh_tien, trang_thai, ghi_chu)
SELECT x.ma, d.id, c.phong_id, dv.id, x.luc, IF(x.trang_thai = 'HOAN_THANH', x.luc + INTERVAL 15 MINUTE, NULL),
       x.so_luong, dv.don_gia, dv.don_gia * x.so_luong, x.trang_thai, IF(x.trang_thai = 'CHO_XU_LY', 'Khách gọi lễ tân lúc sáng', NULL)
FROM bs_dv_now x
JOIN dat_phong d ON d.ma_dat_phong = x.booking COLLATE utf8mb4_unicode_ci
JOIN chi_tiet_dat_phong c ON c.dat_phong_id = d.id
JOIN dich_vu dv ON dv.ma_dich_vu = x.dich_vu COLLATE utf8mb4_unicode_ci
WHERE NOT EXISTS (SELECT 1 FROM su_dung_dich_vu u WHERE u.ma_su_dung = x.ma COLLATE utf8mb4_unicode_ci);

INSERT INTO hoa_don_dich_vu (ma_hoa_don, dat_phong_id, nhan_vien_lap_id, ngay_lap, tong_tien, trang_thai)
SELECT CONCAT('HDV-', u.ma_su_dung), u.dat_phong_id, @bs_letan, u.thoi_gian_phuc_vu, u.thanh_tien, 'DA_THANH_TOAN'
FROM su_dung_dich_vu u JOIN bs_dv_now x ON x.ma COLLATE utf8mb4_unicode_ci = u.ma_su_dung
WHERE x.trang_thai = 'HOAN_THANH'
  AND NOT EXISTS (SELECT 1 FROM hoa_don_dich_vu h WHERE h.ma_hoa_don = CONCAT('HDV-', u.ma_su_dung));

INSERT INTO chi_tiet_hoa_don_dich_vu (hoa_don_dich_vu_id, su_dung_dich_vu_id, thanh_tien)
SELECT h.id, u.id, u.thanh_tien
FROM su_dung_dich_vu u JOIN hoa_don_dich_vu h ON h.ma_hoa_don = CONCAT('HDV-', u.ma_su_dung)
WHERE u.ma_su_dung LIKE 'BS-SD-%'
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_hoa_don_dich_vu x WHERE x.hoa_don_dich_vu_id = h.id);

INSERT INTO thanh_toan_dich_vu (ma_thanh_toan, hoa_don_dich_vu_id, nhan_vien_thu_id, phuong_thuc_id, ca_lam_viec_id, so_tien, thoi_gian_thanh_toan, ma_giao_dich, trang_thai)
SELECT CONCAT('TT-', h.ma_hoa_don), h.id, @bs_letan,
       (SELECT id FROM phuong_thuc_thanh_toan WHERE ma_phuong_thuc = x.pt COLLATE utf8mb4_unicode_ci),
       IF(x.ca = 'CLOSED', @bs_shift_closed, @bs_shift_open), h.tong_tien, h.ngay_lap + INTERVAL 5 MINUTE, CONCAT('TT-', h.ma_hoa_don), 'THANH_CONG'
FROM hoa_don_dich_vu h
JOIN su_dung_dich_vu u ON h.ma_hoa_don = CONCAT('HDV-', u.ma_su_dung)
JOIN bs_dv_now x ON x.ma COLLATE utf8mb4_unicode_ci = u.ma_su_dung
WHERE NOT EXISTS (SELECT 1 FROM thanh_toan_dich_vu t WHERE t.ma_thanh_toan = CONCAT('TT-', h.ma_hoa_don));
DROP TEMPORARY TABLE IF EXISTS bs_dv_now;

-- 3b. 5 tháng gần đây: cứ 2 booking đã trả phòng thì 1 booking dùng dịch vụ (đã thanh toán lúc trả phòng)
DROP TEMPORARY TABLE IF EXISTS bs_dv_old;
CREATE TEMPORARY TABLE bs_dv_old AS
SELECT d.id, d.du_kien_nhan, d.du_kien_tra, ROW_NUMBER() OVER (ORDER BY d.id) AS n
FROM dat_phong d
WHERE d.trang_thai = 'DA_TRA' AND d.ma_dat_phong LIKE 'DEMO-%'
  AND d.du_kien_tra >= UTC_TIMESTAMP() - INTERVAL 5 MONTH AND d.du_kien_tra < @bs_today;

INSERT INTO su_dung_dich_vu (ma_su_dung, dat_phong_id, phong_id, dich_vu_id, thoi_gian_yeu_cau, thoi_gian_phuc_vu, so_luong, don_gia, thanh_tien, trang_thai)
SELECT CONCAT('BS-SDC-', b.id), b.id, MIN(c.phong_id), dv.id, b.du_kien_nhan + INTERVAL 18 HOUR, b.du_kien_nhan + INTERVAL 19 HOUR,
       1 + b.n % 3, dv.don_gia, dv.don_gia * (1 + b.n % 3), 'HOAN_THANH'
FROM bs_dv_old b
JOIN chi_tiet_dat_phong c ON c.dat_phong_id = b.id
JOIN dich_vu dv ON dv.ma_dich_vu = ELT(1 + (b.n DIV 2) % 5, 'AN_SANG', 'GIAT_UI', 'SPA_60', 'DUA_DON', 'ROOM_SERVICE')
WHERE b.n % 2 = 0
  AND NOT EXISTS (SELECT 1 FROM su_dung_dich_vu u WHERE u.ma_su_dung = CONCAT('BS-SDC-', b.id))
GROUP BY b.id, b.du_kien_nhan, b.n, dv.id, dv.don_gia;

INSERT INTO hoa_don_dich_vu (ma_hoa_don, dat_phong_id, nhan_vien_lap_id, ngay_lap, tong_tien, trang_thai)
SELECT CONCAT('HDV-', u.ma_su_dung), u.dat_phong_id, IF(u.id % 2 = 0, @bs_letan, @bs_dv), d.du_kien_tra - INTERVAL 30 MINUTE, u.thanh_tien, 'DA_THANH_TOAN'
FROM su_dung_dich_vu u JOIN dat_phong d ON d.id = u.dat_phong_id
WHERE u.ma_su_dung LIKE 'BS-SDC-%'
  AND NOT EXISTS (SELECT 1 FROM hoa_don_dich_vu h WHERE h.ma_hoa_don = CONCAT('HDV-', u.ma_su_dung));

INSERT INTO chi_tiet_hoa_don_dich_vu (hoa_don_dich_vu_id, su_dung_dich_vu_id, thanh_tien)
SELECT h.id, u.id, u.thanh_tien
FROM su_dung_dich_vu u JOIN hoa_don_dich_vu h ON h.ma_hoa_don = CONCAT('HDV-', u.ma_su_dung)
WHERE u.ma_su_dung LIKE 'BS-SDC-%'
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_hoa_don_dich_vu x WHERE x.hoa_don_dich_vu_id = h.id);

INSERT INTO thanh_toan_dich_vu (ma_thanh_toan, hoa_don_dich_vu_id, nhan_vien_thu_id, phuong_thuc_id, so_tien, thoi_gian_thanh_toan, ma_giao_dich, trang_thai)
SELECT CONCAT('TT-', h.ma_hoa_don), h.id, h.nhan_vien_lap_id, IF(h.id % 2 = 0, @bs_cash, @bs_card),
       h.tong_tien, h.ngay_lap, CONCAT('TT-', h.ma_hoa_don), 'THANH_CONG'
FROM hoa_don_dich_vu h
WHERE h.ma_hoa_don LIKE 'HDV-BS-SDC-%'
  AND NOT EXISTS (SELECT 1 FROM thanh_toan_dich_vu t WHERE t.ma_thanh_toan = CONCAT('TT-', h.ma_hoa_don));
DROP TEMPORARY TABLE IF EXISTS bs_dv_old;

-- ------------------------------------------------------------
-- 4b. Đối soát ca đã đóng: tiền mặt khớp, thẻ khớp, chuyển khoản thiếu 50.000 đ (có ghi chú)
-- ------------------------------------------------------------
INSERT INTO doi_soat_ca (ca_lam_viec_id, phuong_thuc_id, tong_he_thong, tong_thuc_te, chenh_lech, ghi_chu, doi_soat_luc)
SELECT @bs_shift_closed, m.id, COALESCE(t.tong, 0),
       COALESCE(t.tong, 0) - IF(m.ma_phuong_thuc = 'CHUYEN_KHOAN', 50000, 0),
       -IF(m.ma_phuong_thuc = 'CHUYEN_KHOAN', 50000, 0),
       IF(m.ma_phuong_thuc = 'CHUYEN_KHOAN', 'Khách chuyển thiếu phí ngân hàng, đã báo quản lý', NULL),
       @bs_shift_y + INTERVAL 8 HOUR
FROM phuong_thuc_thanh_toan m
LEFT JOIN (SELECT phuong_thuc_id, SUM(so_tien) tong FROM thanh_toan_dich_vu WHERE ca_lam_viec_id = @bs_shift_closed AND trang_thai = 'THANH_CONG' GROUP BY phuong_thuc_id) t
       ON t.phuong_thuc_id = m.id
WHERE @bs_shift_closed IS NOT NULL AND m.ma_phuong_thuc IN ('TIEN_MAT', 'THE', 'CHUYEN_KHOAN')
  AND NOT EXISTS (SELECT 1 FROM doi_soat_ca s WHERE s.ca_lam_viec_id = @bs_shift_closed);

-- ------------------------------------------------------------
-- 5. Phiếu hoàn tiền: 2 booking đã hủy có cọc (hủy sớm → hoàn 100%) – 1 đã hoàn, 1 chờ thu ngân chi tiền.
--    Người chi là quản lý (không có ca) để không làm lệch đối soát ca demo của lễ tân.
-- ------------------------------------------------------------
DROP TEMPORARY TABLE IF EXISTS bs_huy;
CREATE TEMPORARY TABLE bs_huy (ma VARCHAR(40), so_phong VARCHAR(20), nhan_sau INT, coc DECIMAL(15,2), hoan_xong TINYINT);
INSERT INTO bs_huy VALUES ('BS-HUY-01', '202', 20, 900000, 1), ('BS-HUY-02', '301', 25, 1200000, 0);

INSERT INTO dat_phong (ma_dat_phong, khach_hang_id, ngay_dat, du_kien_nhan, du_kien_tra, so_nguoi_lon, so_tre_em, kenh_dat, trang_thai,
                       tong_tien_phong_goc, tong_tien_du_kien, chinh_sach_huy_id)
SELECT h.ma, (SELECT id FROM khach_hang ORDER BY id LIMIT 1 OFFSET 2), UTC_TIMESTAMP() - INTERVAL 5 DAY,
       TIMESTAMP(DATE(UTC_TIMESTAMP() + INTERVAL h.nhan_sau DAY), '07:00:00'), TIMESTAMP(DATE(UTC_TIMESTAMP() + INTERVAL h.nhan_sau + 2 DAY), '05:00:00'),
       2, 0, 'WEB', 'DA_HUY', l.gia_co_ban_dem * 2, l.gia_co_ban_dem * 2,
       (SELECT id FROM chinh_sach_huy WHERE trang_thai = 'HOAT_DONG' ORDER BY id LIMIT 1)
FROM bs_huy h JOIN phong p ON p.so_phong = h.so_phong COLLATE utf8mb4_unicode_ci JOIN loai_phong l ON l.id = p.loai_phong_id
WHERE NOT EXISTS (SELECT 1 FROM dat_phong d WHERE d.ma_dat_phong = h.ma COLLATE utf8mb4_unicode_ci);

INSERT INTO chi_tiet_dat_phong (dat_phong_id, phong_id, so_nguoi_lon, so_tre_em, tien_phong_du_kien, trang_thai)
SELECT d.id, p.id, 2, 0, d.tong_tien_du_kien, 'DA_HUY'
FROM bs_huy h JOIN dat_phong d ON d.ma_dat_phong = h.ma COLLATE utf8mb4_unicode_ci JOIN phong p ON p.so_phong = h.so_phong COLLATE utf8mb4_unicode_ci
WHERE NOT EXISTS (SELECT 1 FROM chi_tiet_dat_phong c WHERE c.dat_phong_id = d.id);
-- Giá từng đêm (giá cơ bản loại phòng) + lịch sử trạng thái Đặt → Hủy, để màn hình chi tiết booking có đủ dữ liệu.
INSERT INTO gia_dem_dat_phong (chi_tiet_dat_phong_id, ngay_luu_tru, gia_co_ban, phu_thu_phong, tien_dieu_chinh, gia_sau_dieu_chinh)
SELECT c.id, DATE_ADD(DATE(d.du_kien_nhan), INTERVAL n.n DAY), l.gia_co_ban_dem, 0, 0, l.gia_co_ban_dem
FROM bs_huy h JOIN dat_phong d ON d.ma_dat_phong = h.ma COLLATE utf8mb4_unicode_ci
JOIN chi_tiet_dat_phong c ON c.dat_phong_id = d.id JOIN phong p ON p.id = c.phong_id JOIN loai_phong l ON l.id = p.loai_phong_id
JOIN (SELECT 0 AS n UNION ALL SELECT 1) n
WHERE NOT EXISTS (SELECT 1 FROM gia_dem_dat_phong g WHERE g.chi_tiet_dat_phong_id = c.id);
INSERT INTO lich_su_trang_thai_dat_phong (dat_phong_id, trang_thai_cu, trang_thai_moi, ly_do, created_at)
SELECT d.id, x.cu, x.moi, x.ly_do, IF(x.moi = 'BOOKED', d.ngay_dat, d.ngay_dat + INTERVAL 2 DAY + INTERVAL 1 HOUR)
FROM bs_huy h JOIN dat_phong d ON d.ma_dat_phong = h.ma COLLATE utf8mb4_unicode_ci
JOIN (SELECT NULL AS cu, 'BOOKED' AS moi, 'Tạo đặt phòng' AS ly_do UNION ALL SELECT 'BOOKED', 'DA_HUY', 'Duyệt yêu cầu hủy của khách') x
WHERE NOT EXISTS (SELECT 1 FROM lich_su_trang_thai_dat_phong t WHERE t.dat_phong_id = d.id AND t.trang_thai_moi = x.moi COLLATE utf8mb4_unicode_ci);

INSERT INTO phieu_coc (ma_phieu_coc, dat_phong_id, nhan_vien_xac_nhan_id, phuong_thuc_id, so_tien, cong_thanh_toan, ma_giao_dich, thoi_gian_coc, trang_thai)
SELECT CONCAT('PC-', h.ma), d.id, @bs_letan, @bs_bank, h.coc, 'MANUAL', CONCAT('PC-', h.ma), d.ngay_dat + INTERVAL 1 HOUR, 'DA_THANH_TOAN'
FROM bs_huy h JOIN dat_phong d ON d.ma_dat_phong = h.ma COLLATE utf8mb4_unicode_ci
WHERE NOT EXISTS (SELECT 1 FROM phieu_coc c WHERE c.ma_phieu_coc = CONCAT('PC-', h.ma) COLLATE utf8mb4_unicode_ci);

INSERT INTO yeu_cau_huy_dat_phong (ma_yeu_cau, dat_phong_id, khach_hang_id, ly_do, thoi_gian_yeu_cau, so_tien_hoan_du_kien, trang_thai, nhan_vien_xu_ly_id, thoi_gian_xu_ly, so_tien_hoan_duyet, ghi_chu_xu_ly)
SELECT CONCAT('YC-', h.ma), d.id, d.khach_hang_id, 'Khách đổi kế hoạch du lịch', d.ngay_dat + INTERVAL 2 DAY, h.coc, 'DA_DUYET',
       @bs_ql, d.ngay_dat + INTERVAL 2 DAY + INTERVAL 1 HOUR, h.coc, 'Hủy trước hơn 48 giờ: hoàn 100% theo chính sách'
FROM bs_huy h JOIN dat_phong d ON d.ma_dat_phong = h.ma COLLATE utf8mb4_unicode_ci
WHERE NOT EXISTS (SELECT 1 FROM yeu_cau_huy_dat_phong y WHERE y.ma_yeu_cau = CONCAT('YC-', h.ma) COLLATE utf8mb4_unicode_ci);

INSERT INTO phieu_hoan_tien (ma_phieu_hoan, phieu_coc_id, yeu_cau_huy_id, nhan_vien_id, phuong_thuc_id, so_tien, ly_do, thoi_gian_hoan, ma_giao_dich, trang_thai)
SELECT CONCAT('HT-', h.ma), c.id, y.id, @bs_ql, @bs_bank, h.coc, 'Hoàn cọc do hủy đặt phòng',
       IF(h.hoan_xong = 1, y.thoi_gian_xu_ly + INTERVAL 1 DAY, y.thoi_gian_xu_ly),
       IF(h.hoan_xong = 1, CONCAT('CK-HOAN-', h.ma), NULL), IF(h.hoan_xong = 1, 'THANH_CONG', 'CHO_XU_LY')
FROM bs_huy h
JOIN dat_phong d ON d.ma_dat_phong = h.ma COLLATE utf8mb4_unicode_ci
JOIN phieu_coc c ON c.dat_phong_id = d.id
JOIN yeu_cau_huy_dat_phong y ON y.dat_phong_id = d.id
WHERE NOT EXISTS (SELECT 1 FROM phieu_hoan_tien t WHERE t.ma_phieu_hoan = CONCAT('HT-', h.ma) COLLATE utf8mb4_unicode_ci);
DROP TEMPORARY TABLE IF EXISTS bs_huy;

-- ------------------------------------------------------------
-- 6. Đánh giá của khách (hiện ở trang Đánh giá + trang chủ web): 6 booking đã trả phòng gần nhất chưa có đánh giá
-- ------------------------------------------------------------
DROP TEMPORARY TABLE IF EXISTS bs_dg;
CREATE TEMPORARY TABLE bs_dg AS
SELECT d.id, d.khach_hang_id, d.du_kien_tra, ROW_NUMBER() OVER (ORDER BY d.du_kien_tra DESC, d.id) AS n
FROM dat_phong d
WHERE d.trang_thai = 'DA_TRA' AND d.ma_dat_phong LIKE 'DEMO-%' AND d.du_kien_tra < UTC_TIMESTAMP()
  AND NOT EXISTS (SELECT 1 FROM danh_gia g WHERE g.dat_phong_id = d.id)
  AND NOT EXISTS (SELECT 1 FROM danh_gia g WHERE g.ma_danh_gia LIKE 'BS-DG-%')   -- chạy lại không thêm lô mới
ORDER BY d.du_kien_tra DESC, d.id
LIMIT 6;

INSERT INTO danh_gia (ma_danh_gia, dat_phong_id, khach_hang_id, diem_tong, diem_phong, diem_dich_vu, noi_dung, ngay_danh_gia, trang_thai, phan_hoi_khach_san, nhan_vien_phan_hoi_id, ngay_phan_hoi)
SELECT CONCAT('BS-DG-', b.id), b.id, b.khach_hang_id,
       ELT(b.n, 5, 4, 5, 3, 4, 5), ELT(b.n, 5, 4, 5, 3, 4, 5), ELT(b.n, 5, 5, 4, 3, 4, 5),
       ELT(b.n, 'Vị trí trung tâm, đi bộ ra phố đi bộ Nguyễn Huệ rất tiện. Phòng rộng và sạch.',
                'Buffet sáng đa dạng, nhân viên lễ tân nhiệt tình hỗ trợ đổi giờ trả phòng.',
                'Phòng view thành phố đẹp, giường êm. Sẽ quay lại vào dịp Tết.',
                'Phòng ổn nhưng điều hòa hơi ồn vào ban đêm.',
                'Dịch vụ đưa đón sân bay đúng giờ, tài xế thân thiện.',
                'Kỳ nghỉ tuyệt vời cùng gia đình, bé rất thích hồ bơi.'),
       b.du_kien_tra + INTERVAL 1 DAY, 'HIEN_THI',
       IF(b.n = 4, 'Cảm ơn góp ý của anh/chị. Khách sạn đã bảo dưỡng lại điều hòa phòng này.', IF(b.n = 1, 'Cảm ơn anh/chị đã lựa chọn khách sạn!', NULL)),
       IF(b.n IN (1, 4), @bs_ql, NULL), IF(b.n IN (1, 4), b.du_kien_tra + INTERVAL 2 DAY, NULL)
FROM bs_dg b
WHERE NOT EXISTS (SELECT 1 FROM danh_gia g WHERE g.ma_danh_gia = CONCAT('BS-DG-', b.id));
DROP TEMPORARY TABLE IF EXISTS bs_dg;

COMMIT;

-- Kiểm tra nhanh
SELECT (SELECT COUNT(*) FROM tinh_trang_phong) AS su_co,
       (SELECT COUNT(*) FROM hoa_don_dich_vu WHERE ma_hoa_don LIKE 'HDV-BS-%') AS hd_dich_vu_bo_sung,
       (SELECT COUNT(*) FROM ca_lam_viec) AS ca_thu_ngan,
       (SELECT COUNT(*) FROM phieu_hoan_tien) AS phieu_hoan,
       (SELECT COUNT(*) FROM chinh_sach_gia WHERE trang_thai = 'HOAT_DONG') AS chinh_sach_gia,
       (SELECT COUNT(*) FROM danh_gia WHERE trang_thai = 'HIEN_THI') AS danh_gia;
