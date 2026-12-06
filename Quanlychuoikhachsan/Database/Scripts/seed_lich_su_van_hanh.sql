-- ============================================================
-- DỮ LIỆU VẬN HÀNH ~3 NĂM – chạy NGAY SAU seed_lich_su_3_nam.sql (dùng các booking LS-xxxxx của file đó).
-- Mật khẩu mọi tài khoản nhân viên mới: 12345 (giống tài khoản demo).
--
--  1. Nhân viên + tài khoản: 14 nhân viên mới (lễ tân, buồng phòng, dịch vụ, kho, quản lý), có người nghỉ việc / mới vào.
--  2. Ca làm việc 3 ca/ngày (06–14, 14–22, 22–06) xoay vòng lễ tân; hóa đơn, thanh toán, cọc được gán đúng ca và
--     người thu; đối soát cuối ca theo phương thức thanh toán (có ca lệch tiền mặt).
--  3. Người thực hiện lịch sử trạng thái booking, người duyệt hủy / hoàn tiền / phản hồi đánh giá.
--  4. Buồng phòng: dọn phòng sau trả phòng, kiểm tra định kỳ, bảo trì.
--  5. Khách lưu trú (khách đại diện + người đi cùng, CCCD / hộ chiếu), lịch sử đổi phòng, yêu cầu đổi ngày / gia hạn / đổi phòng.
--  6. Kho: thêm kho bếp, kho lạnh, nhà cung cấp, hàng hóa; nhập hàng theo tuần / tháng theo lượng khách thực tế
--     (có lô, hạn dùng), xuất cho bếp / buồng phòng / minibar, hủy hàng hỏng, kiểm kê, tài sản mua mỗi năm lắp vào phòng.
--     Tồn kho = tổng giao dịch nên tồn hiện tại hợp lý (còn hàng của tháng gần nhất, vài mặt hàng dưới mức tối thiểu).
--  7. Thông báo 120 ngày gần nhất, cài đặt thông báo, nhật ký hệ thống (đăng nhập, tạo / cập nhật booking, hóa đơn, phiếu nhập).
-- Chạy lại nhiều lần không nhân đôi dữ liệu (mã LS-..., INSERT IGNORE / NOT EXISTS).
-- ============================================================
SET NAMES utf8mb4 COLLATE utf8mb4_unicode_ci;
SET time_zone = '+00:00';
SET SQL_SAFE_UPDATES = 0;
SET SQL_BIG_SELECTS = 1;
SET @ls_today = DATE(UTC_TIMESTAMP() + INTERVAL 7 HOUR);
SET @ls_base = DATE_SUB(DATE_FORMAT(@ls_today, '%Y-%m-01'), INTERVAL 36 MONTH);
SET @nv_hash = (SELECT tk.mat_khau_hash FROM tai_khoan tk JOIN nhan_vien nv ON nv.tai_khoan_id = tk.id WHERE nv.ma_nhan_vien = 'NV002');

DROP TABLE IF EXISTS _vh_digit, _vh_num, _vh_nv, _vh_slot, _vh_ca, _vh_hk_slot, _vh_ten, _vh_item, _vh_th, _vh_line, _vh_asset, _vh_ts;
CREATE TABLE _vh_digit (d INT PRIMARY KEY) ENGINE = InnoDB;
INSERT INTO _vh_digit VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9);
CREATE TABLE _vh_num (n INT PRIMARY KEY) ENGINE = InnoDB;
INSERT INTO _vh_num SELECT a.d + 10 * b.d + 100 * c.d + 1000 * e.d FROM _vh_digit a, _vh_digit b, _vh_digit c, _vh_digit e WHERE a.d + 10 * b.d + 100 * c.d + 1000 * e.d < 1300;

-- 1. NHÂN VIÊN -------------------------------------------------------------------------------------------------
CREATE TABLE _vh_nv (ma VARCHAR(30) PRIMARY KEY, ho_ten VARCHAR(120), gioi VARCHAR(10), ngay_sinh DATE, sdt VARCHAR(20), email VARCHAR(150),
                     cccd VARCHAR(20), dia_chi VARCHAR(255), chuc_vu VARCHAR(30), vai_tro VARCHAR(30), vao_thang INT, trang_thai VARCHAR(20))
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _vh_nv VALUES
('NV007', 'Lê Thị Hồng Nhung', 'NU', '1996-04-12', '0903111007', 'nhung.le@hotel.com', '079196001007', 'Quận 3, TP. Hồ Chí Minh', 'LE_TAN', 'RECEPTIONIST', -10, 'DANG_LAM'),
('NV008', 'Phạm Quốc Bảo', 'NAM', '1994-09-02', '0903111008', 'bao.pham@hotel.com', '079094001008', 'Quận 10, TP. Hồ Chí Minh', 'LE_TAN', 'RECEPTIONIST', -6, 'DANG_LAM'),
('NV009', 'Trịnh Minh Tâm', 'NAM', '1993-12-20', '0903111009', 'tam.trinh@hotel.com', '079093001009', 'Quận Gò Vấp, TP. Hồ Chí Minh', 'LE_TAN', 'RECEPTIONIST', -14, 'NGHI_VIEC'),
('NV010', 'Ngô Thanh Hà', 'NU', '1998-06-18', '0903111010', 'ha.ngo@hotel.com', '079198001010', 'Quận Phú Nhuận, TP. Hồ Chí Minh', 'LE_TAN', 'RECEPTIONIST', -3, 'DANG_LAM'),
('NV011', 'Đỗ Khánh Linh', 'NU', '2000-02-25', '0903111011', 'linh.do@hotel.com', '079200001011', 'TP. Thủ Đức, TP. Hồ Chí Minh', 'LE_TAN', 'RECEPTIONIST', 19, 'DANG_LAM'),
('NV012', 'Huỳnh Văn Lực', 'NAM', '1988-03-08', '0903111012', 'luc.huynh@hotel.com', '079088001012', 'Quận 8, TP. Hồ Chí Minh', 'BUONG_PHONG', 'HOUSEKEEPING', -20, 'DANG_LAM'),
('NV013', 'Lý Thị Mến', 'NU', '1990-11-30', '0903111013', 'men.ly@hotel.com', '079190001013', 'Quận 4, TP. Hồ Chí Minh', 'BUONG_PHONG', 'HOUSEKEEPING', -8, 'DANG_LAM'),
('NV014', 'Mai Văn Toàn', 'NAM', '1995-07-14', '0903111014', 'toan.mai@hotel.com', '079095001014', 'Quận 6, TP. Hồ Chí Minh', 'BUONG_PHONG', 'HOUSEKEEPING', 2, 'DANG_LAM'),
('NV015', 'Tạ Thị Sương', 'NU', '1992-01-09', '0903111015', 'suong.ta@hotel.com', '079192001015', 'Quận 12, TP. Hồ Chí Minh', 'BUONG_PHONG', 'HOUSEKEEPING', 9, 'DANG_LAM'),
('NV016', 'Châu Minh Khôi', 'NAM', '1997-05-21', '0903111016', 'khoi.chau@hotel.com', '079097001016', 'Quận 5, TP. Hồ Chí Minh', 'DICH_VU', 'SERVICE', -5, 'DANG_LAM'),
('NV017', 'Kiều Bảo Ngọc', 'NU', '1999-08-03', '0903111017', 'ngoc.kieu@hotel.com', '079199001017', 'Quận Bình Thạnh, TP. Hồ Chí Minh', 'DICH_VU', 'SERVICE', 11, 'DANG_LAM'),
('NV018', 'Lâm Đức Thịnh', 'NAM', '1987-10-16', '0903111018', 'thinh.lam@hotel.com', '079087001018', 'Quận Tân Phú, TP. Hồ Chí Minh', 'KHO', 'WAREHOUSE', -12, 'DANG_LAM'),
('NV019', 'Phan Thị Diễm', 'NU', '1989-12-01', '0903111019', 'diem.phan@hotel.com', '079189001019', 'Quận 7, TP. Hồ Chí Minh', 'QUAN_LY', 'MANAGER', 4, 'DANG_LAM'),
('NV020', 'Võ Hoàng Phúc', 'NAM', '2001-04-27', '0903111020', 'phuc.vo@hotel.com', '079201001020', 'Quận Bình Tân, TP. Hồ Chí Minh', 'BUONG_PHONG', 'HOUSEKEEPING', 26, 'DANG_LAM');

INSERT IGNORE INTO tai_khoan (email, so_dien_thoai, mat_khau_hash, loai_tai_khoan, trang_thai, email_da_xac_thuc, lan_dang_nhap_cuoi, created_at, updated_at)
SELECT x.email, x.sdt, @nv_hash, 'NHAN_VIEN', IF(x.trang_thai = 'NGHI_VIEC', 'KHOA', 'HOAT_DONG'), 1, NULL,
       TIMESTAMP(DATE_ADD(@ls_base, INTERVAL x.vao_thang MONTH), '01:00:00'), TIMESTAMP(DATE_ADD(@ls_base, INTERVAL x.vao_thang MONTH), '01:00:00')
FROM _vh_nv x WHERE @nv_hash IS NOT NULL AND NOT EXISTS (SELECT 1 FROM tai_khoan t WHERE t.email = x.email);
INSERT IGNORE INTO nhan_vien (ma_nhan_vien, tai_khoan_id, chuc_vu_id, ho_ten, ngay_sinh, gioi_tinh, so_dien_thoai, email, cccd_ho_chieu, dia_chi, ngay_vao_lam, trang_thai, created_at)
SELECT x.ma, tk.id, cv.id, x.ho_ten, x.ngay_sinh, x.gioi, x.sdt, x.email, x.cccd, x.dia_chi, DATE_ADD(@ls_base, INTERVAL x.vao_thang MONTH), x.trang_thai,
       TIMESTAMP(DATE_ADD(@ls_base, INTERVAL x.vao_thang MONTH), '01:00:00')
FROM _vh_nv x JOIN tai_khoan tk ON tk.email = x.email JOIN chuc_vu cv ON cv.ma_chuc_vu = x.chuc_vu;
INSERT IGNORE INTO tai_khoan_vai_tro (tai_khoan_id, vai_tro_id)
SELECT tk.id, v.id FROM _vh_nv x JOIN tai_khoan tk ON tk.email = x.email JOIN vai_tro v ON v.ma_vai_tro = x.vai_tro;
-- Nhân viên demo cũ: ngày vào làm trước giai đoạn dữ liệu
UPDATE nhan_vien SET ngay_vao_lam = DATE_SUB(@ls_base, INTERVAL 30 + id * 2 MONTH)
WHERE id > 0 AND ma_nhan_vien IN ('NV001', 'NV002', 'NV003', 'NV004', 'NV005', 'NV006') AND (ngay_vao_lam IS NULL OR ngay_vao_lam > @ls_base);
INSERT IGNORE INTO cai_dat_thong_bao (tai_khoan_id, nhan_booking, nhan_thanh_toan, nhan_van_hanh, cho_phep_email, cho_phep_push)
SELECT tk.id, 1, 1, 1, 1, 1 FROM tai_khoan tk;

-- 2. CA LÀM VIỆC ----------------------------------------------------------------------------------------------
-- 5 "suất" lễ tân xoay vòng; NV009 nghỉ việc ở tháng 19, NV011 thay vào. Ca: 0 = 06–14, 1 = 14–22, 2 = 22–06 (giờ VN).
CREATE TABLE _vh_slot (slot INT, ma VARCHAR(30), tu INT, den INT, PRIMARY KEY (slot, tu)) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _vh_slot VALUES (0, 'NV002', -99, 999), (1, 'NV007', -99, 999), (2, 'NV008', -99, 999), (3, 'NV009', -99, 18), (3, 'NV011', 19, 999), (4, 'NV010', -99, 999);
CREATE TABLE _vh_ca (d INT, s INT, ngay DATE, bat_dau DATETIME, ket_thuc DATETIME, nv_id BIGINT, tk_id BIGINT, slot INT, ca_id BIGINT NULL,
                     PRIMARY KEY (d, s), KEY (ca_id)) ENGINE = InnoDB;
INSERT INTO _vh_ca (d, s, ngay, bat_dau, ket_thuc, nv_id, tk_id, slot)
SELECT n.n, sh.s, DATE_ADD(@ls_base, INTERVAL n.n DAY),
       DATE_SUB(TIMESTAMP(DATE_ADD(@ls_base, INTERVAL n.n DAY)), INTERVAL 1 HOUR) + INTERVAL 8 * sh.s HOUR,
       DATE_SUB(TIMESTAMP(DATE_ADD(@ls_base, INTERVAL n.n DAY)), INTERVAL 1 HOUR) + INTERVAL 8 * sh.s + 8 HOUR,
       nv.id, nv.tai_khoan_id, sl.slot
FROM _vh_num n
JOIN (SELECT 0 AS s UNION ALL SELECT 1 UNION ALL SELECT 2) sh
JOIN _vh_slot sl ON sl.slot = (n.n * 3 + sh.s) % 5
               AND TIMESTAMPDIFF(MONTH, @ls_base, DATE_ADD(@ls_base, INTERVAL n.n DAY)) BETWEEN sl.tu AND sl.den
JOIN nhan_vien nv ON nv.ma_nhan_vien = sl.ma
WHERE DATE_ADD(@ls_base, INTERVAL n.n DAY) < DATE_SUB(@ls_today, INTERVAL 1 DAY);
INSERT INTO ca_lam_viec (nhan_vien_id, bat_dau_luc, ket_thuc_luc, tien_dau_ca, trang_thai)
SELECT c.nv_id, c.bat_dau, c.ket_thuc, 2000000, 'DA_DONG' FROM _vh_ca c
WHERE NOT EXISTS (SELECT 1 FROM ca_lam_viec x WHERE x.nhan_vien_id = c.nv_id AND x.bat_dau_luc = c.bat_dau);
UPDATE _vh_ca c JOIN ca_lam_viec x ON x.nhan_vien_id = c.nv_id AND x.bat_dau_luc = c.bat_dau SET c.ca_id = x.id WHERE c.d >= 0;

-- Gán ca theo thời điểm: ca chứa thời điểm t có khóa d = ngày (giờ VN − 6h) − mốc, s = giờ đó / 8.
-- Hóa đơn phòng + thanh toán: người lập / người thu = lễ tân của ca.
UPDATE hoa_don_phong h
JOIN _vh_ca c ON c.d = DATEDIFF(DATE(h.ngay_lap + INTERVAL 1 HOUR), @ls_base) AND c.s = FLOOR(HOUR(h.ngay_lap + INTERVAL 1 HOUR) / 8)
SET h.nhan_vien_lap_id = c.nv_id
WHERE h.id > 0 AND h.ma_hoa_don LIKE 'HD-LS-%';
UPDATE thanh_toan_hoa_don_phong t
JOIN _vh_ca c ON c.d = DATEDIFF(DATE(t.thoi_gian_thanh_toan + INTERVAL 1 HOUR), @ls_base) AND c.s = FLOOR(HOUR(t.thoi_gian_thanh_toan + INTERVAL 1 HOUR) / 8)
SET t.nhan_vien_thu_id = c.nv_id, t.ca_lam_viec_id = c.ca_id
WHERE t.id > 0 AND t.ma_thanh_toan LIKE 'TT-HD-LS-%';
UPDATE thanh_toan_dich_vu t
JOIN _vh_ca c ON c.d = DATEDIFF(DATE(t.thoi_gian_thanh_toan + INTERVAL 1 HOUR), @ls_base) AND c.s = FLOOR(HOUR(t.thoi_gian_thanh_toan + INTERVAL 1 HOUR) / 8)
SET t.nhan_vien_thu_id = c.nv_id, t.ca_lam_viec_id = c.ca_id
WHERE t.id > 0 AND t.ma_thanh_toan LIKE 'TT-HDV-LS-%';
-- Cọc của booking đặt tại quầy / điện thoại (đã hủy hoặc không đến): xác nhận trong ca
UPDATE phieu_coc p
JOIN dat_phong d ON d.id = p.dat_phong_id
JOIN _vh_ca c ON c.d = DATEDIFF(DATE(p.thoi_gian_coc + INTERVAL 1 HOUR), @ls_base) AND c.s = FLOOR(HOUR(p.thoi_gian_coc + INTERVAL 1 HOUR) / 8)
SET p.nhan_vien_xac_nhan_id = c.nv_id, p.ca_lam_viec_id = c.ca_id
WHERE p.id > 0 AND p.ma_phieu_coc LIKE 'PC-LS-%' AND d.kenh_dat <> 'WEB';
-- Hóa đơn dịch vụ: nhân viên dịch vụ xoay vòng (NV016 vào trước giai đoạn, NV017 từ tháng 11)
UPDATE hoa_don_dich_vu h
SET h.nhan_vien_lap_id = (SELECT nv.id FROM nhan_vien nv WHERE nv.ma_nhan_vien =
        CASE h.id % 3 WHEN 0 THEN 'NV005' WHEN 1 THEN 'NV016'
             ELSE IF(h.ngay_lap >= DATE_ADD(@ls_base, INTERVAL 11 MONTH), 'NV017', 'NV005') END)
WHERE h.id > 0 AND h.ma_hoa_don LIKE 'HDV-LS-%';

-- Đối soát cuối ca theo từng phương thức (tiền mặt thỉnh thoảng lệch)
INSERT INTO doi_soat_ca (ca_lam_viec_id, phuong_thuc_id, tong_he_thong, tong_thuc_te, chenh_lech, ghi_chu, doi_soat_luc)
SELECT s.ca_id, s.pt_id, s.tong,
       s.tong + IF(pt.ma_phuong_thuc = 'TIEN_MAT', CASE WHEN s.ca_id % 29 = 0 THEN -50000 WHEN s.ca_id % 41 = 0 THEN 20000 ELSE 0 END, 0),
       IF(pt.ma_phuong_thuc = 'TIEN_MAT', CASE WHEN s.ca_id % 29 = 0 THEN -50000 WHEN s.ca_id % 41 = 0 THEN 20000 ELSE 0 END, 0),
       IF(pt.ma_phuong_thuc = 'TIEN_MAT', CASE WHEN s.ca_id % 29 = 0 THEN 'Thiếu tiền lẻ trả khách, đã báo quản lý'
                                                 WHEN s.ca_id % 41 = 0 THEN 'Thừa tiền khách không lấy lại tiền thối' END, NULL),
       c.ket_thuc
FROM (SELECT ca_id, pt_id, SUM(so_tien) AS tong FROM (
        SELECT ca_lam_viec_id AS ca_id, phuong_thuc_id AS pt_id, so_tien FROM thanh_toan_hoa_don_phong WHERE ma_thanh_toan LIKE 'TT-HD-LS-%' AND ca_lam_viec_id IS NOT NULL
        UNION ALL
        SELECT ca_lam_viec_id, phuong_thuc_id, so_tien FROM thanh_toan_dich_vu WHERE ma_thanh_toan LIKE 'TT-HDV-LS-%' AND ca_lam_viec_id IS NOT NULL
        UNION ALL
        SELECT ca_lam_viec_id, phuong_thuc_id, so_tien FROM phieu_coc WHERE ma_phieu_coc LIKE 'PC-LS-%' AND ca_lam_viec_id IS NOT NULL) u
      GROUP BY ca_id, pt_id) s
JOIN _vh_ca c ON c.ca_id = s.ca_id
JOIN phuong_thuc_thanh_toan pt ON pt.id = s.pt_id
WHERE NOT EXISTS (SELECT 1 FROM doi_soat_ca x WHERE x.ca_lam_viec_id = s.ca_id AND x.phuong_thuc_id = s.pt_id);

-- 3. NGƯỜI THỰC HIỆN ------------------------------------------------------------------------------------------
-- Lịch sử trạng thái: tạo booking web = tài khoản khách (nếu có); còn lại = lễ tân của ca
UPDATE lich_su_trang_thai_dat_phong h
JOIN dat_phong d ON d.id = h.dat_phong_id
JOIN _vh_ca c ON c.d = DATEDIFF(DATE(h.created_at + INTERVAL 1 HOUR), @ls_base) AND c.s = FLOOR(HOUR(h.created_at + INTERVAL 1 HOUR) / 8)
SET h.tai_khoan_thuc_hien_id = IF(h.trang_thai_moi = 'BOOKED' AND d.kenh_dat = 'WEB', d.tai_khoan_tao_id, c.tk_id)
WHERE h.id > 0 AND d.ma_dat_phong LIKE 'LS-%';
-- Duyệt hủy, hoàn tiền, phản hồi đánh giá: quản lý (NV019 từ tháng 4 chia việc với NV003)
UPDATE yeu_cau_huy_dat_phong y
SET y.nhan_vien_xu_ly_id = (SELECT id FROM nhan_vien WHERE ma_nhan_vien =
        IF(y.id % 2 = 0 AND y.thoi_gian_xu_ly >= DATE_ADD(@ls_base, INTERVAL 4 MONTH), 'NV019', 'NV003'))
WHERE y.id > 0 AND y.ma_yeu_cau LIKE 'YCH-LS-%';
UPDATE phieu_hoan_tien p JOIN yeu_cau_huy_dat_phong y ON y.id = p.yeu_cau_huy_id
SET p.nhan_vien_id = y.nhan_vien_xu_ly_id
WHERE p.id > 0 AND p.ma_phieu_hoan LIKE 'HT-LS-%';
UPDATE danh_gia g
SET g.nhan_vien_phan_hoi_id = (SELECT id FROM nhan_vien WHERE ma_nhan_vien =
        IF(g.id % 2 = 0 AND g.ngay_phan_hoi >= DATE_ADD(@ls_base, INTERVAL 4 MONTH), 'NV019', 'NV003'))
WHERE g.id > 0 AND g.ma_danh_gia LIKE 'DG-LS-%' AND g.phan_hoi_khach_san IS NOT NULL;

-- 4. BUỒNG PHÒNG ----------------------------------------------------------------------------------------------
-- 6 "suất" buồng phòng; người mới vào thay suất của người cũ từ tháng vào làm.
CREATE TABLE _vh_hk_slot (slot INT, ma VARCHAR(30), tu INT, den INT, PRIMARY KEY (slot, tu)) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _vh_hk_slot VALUES (0, 'NV004', -99, 999), (1, 'NV012', -99, 999), (2, 'NV013', -99, 999),
    (3, 'NV012', -99, 1), (3, 'NV014', 2, 999), (4, 'NV004', -99, 8), (4, 'NV015', 9, 999), (5, 'NV013', -99, 25), (5, 'NV020', 26, 999);

INSERT IGNORE INTO cong_viec_buong_phong (ma_cong_viec, phong_id, dat_phong_id, loai_cong_viec, nhan_vien_duoc_giao_id, nhan_vien_phan_cong_id,
                                          muc_do_uu_tien, bat_dau_du_kien, bat_dau_thuc_te, hoan_thanh_luc, trang_thai, ghi_chu)
SELECT CONCAT('LS-DON-', ct.id), ct.phong_id, d.id, 'DON_CHECKOUT', hk.id,
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = IF(ct.id % 2 = 0 AND ct.tra_phong_luc >= DATE_ADD(@ls_base, INTERVAL 4 MONTH), 'NV019', 'NV003')),
       IF(ct.id % 7 = 0, 'CAO', 'BINH_THUONG'),
       ct.tra_phong_luc, ct.tra_phong_luc + INTERVAL 10 + ct.id % 25 MINUTE, ct.tra_phong_luc + INTERVAL 50 + ct.id % 40 MINUTE, 'HOAN_THANH',
       IF(ct.id % 7 = 0, 'Có khách nhận phòng trong ngày – ưu tiên dọn trước', ELT(1 + ct.id % 4, 'Dọn phòng sau trả phòng', 'Thay ga gối, bổ sung minibar', 'Dọn phòng, kiểm tra minibar', 'Vệ sinh phòng tắm, thay khăn'))
FROM chi_tiet_dat_phong ct
JOIN dat_phong d ON d.id = ct.dat_phong_id
JOIN _vh_hk_slot sl ON sl.slot = ct.id % 6 AND TIMESTAMPDIFF(MONTH, @ls_base, DATE(ct.tra_phong_luc)) BETWEEN sl.tu AND sl.den
JOIN nhan_vien hk ON hk.ma_nhan_vien = sl.ma
WHERE ct.trang_thai = 'DA_TRA' AND ct.tra_phong_luc IS NOT NULL  -- mọi phòng đã trả (LS + demo) đều có công việc dọn
  AND NOT EXISTS (SELECT 1 FROM cong_viec_buong_phong x WHERE x.dat_phong_id = d.id AND x.phong_id = ct.phong_id AND x.loai_cong_viec = 'DON_CHECKOUT');

-- Kiểm tra định kỳ mỗi tháng và bảo trì (~40 ngày / phòng)
INSERT IGNORE INTO cong_viec_buong_phong (ma_cong_viec, phong_id, dat_phong_id, loai_cong_viec, nhan_vien_duoc_giao_id, nhan_vien_phan_cong_id,
                                          muc_do_uu_tien, bat_dau_du_kien, bat_dau_thuc_te, hoan_thanh_luc, trang_thai, ghi_chu)
SELECT CONCAT('LS-', IF(x.loai = 'KIEM_TRA', 'KT', 'BT'), '-', x.phong_id, '-', x.n), x.phong_id, NULL, x.loai, hk.id,
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV003'),
       IF(x.loai = 'BAO_TRI' AND x.n % 3 = 0, 'CAO', 'BINH_THUONG'),
       TIMESTAMP(x.ngay, '02:00:00'), TIMESTAMP(x.ngay, '02:20:00'),
       TIMESTAMP(x.ngay, IF(x.loai = 'KIEM_TRA', '03:00:00', '05:30:00')), 'HOAN_THANH',
       IF(x.loai = 'KIEM_TRA', 'Kiểm tra định kỳ: điện, nước, điều hòa, tivi, két sắt',
          ELT(1 + (x.n + x.phong_id) % 6, 'Bảo dưỡng, vệ sinh lưới lọc điều hòa', 'Thay bóng đèn đầu giường', 'Sửa vòi sen rò nước',
              'Thay pin remote tivi / điều hòa', 'Siết lại bản lề tủ quần áo', 'Thông tắc bồn rửa mặt'))
FROM (SELECT p.id AS phong_id, n.n, DATE_ADD(@ls_base, INTERVAL n.n DAY) AS ngay,
             IF((n.n + p.id * 3) % 30 = 0, 'KIEM_TRA', 'BAO_TRI') AS loai
      FROM phong p JOIN _vh_num n
      WHERE ((n.n + p.id * 3) % 30 = 0 OR (n.n + p.id * 11) % 41 = 0)
        AND DATE_ADD(@ls_base, INTERVAL n.n DAY) < DATE_SUB(@ls_today, INTERVAL 1 DAY)) x
JOIN _vh_hk_slot sl ON sl.slot = (x.n + x.phong_id) % 6 AND TIMESTAMPDIFF(MONTH, @ls_base, x.ngay) BETWEEN sl.tu AND sl.den
JOIN nhan_vien hk ON hk.ma_nhan_vien = sl.ma;

-- 5. KHÁCH LƯU TRÚ, ĐỔI PHÒNG, YÊU CẦU THAY ĐỔI --------------------------------------------------------------
CREATE TABLE _vh_ten (stt INT PRIMARY KEY, ho VARCHAR(20), dem_nam VARCHAR(20), dem_nu VARCHAR(20), ten_nam VARCHAR(20), ten_nu VARCHAR(20), quoc_tich VARCHAR(40))
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _vh_ten VALUES
(0, 'Nguyễn', 'Văn', 'Thị', 'An', 'Anh', 'Hoa Kỳ'), (1, 'Trần', 'Minh', 'Ngọc', 'Bình', 'Châu', 'Anh'), (2, 'Lê', 'Quốc', 'Thu', 'Cường', 'Giang', 'Pháp'),
(3, 'Phạm', 'Đức', 'Thanh', 'Dũng', 'Hà', 'Nhật Bản'), (4, 'Hoàng', 'Thanh', 'Phương', 'Hải', 'Hạnh', 'Hàn Quốc'), (5, 'Huỳnh', 'Hữu', 'Mỹ', 'Huy', 'Hương', 'Úc'),
(6, 'Phan', 'Gia', 'Khánh', 'Khang', 'Lan', 'Đức'), (7, 'Vũ', 'Công', 'Bảo', 'Khoa', 'Linh', 'Trung Quốc'), (8, 'Võ', 'Hoàng', 'Hồng', 'Long', 'Mai', 'Singapore'),
(9, 'Đặng', 'Tuấn', 'Kim', 'Nam', 'My', 'Canada'), (10, 'Bùi', 'Văn', 'Thị', 'Phúc', 'Ngân', 'Hoa Kỳ'), (11, 'Đỗ', 'Minh', 'Ngọc', 'Quân', 'Nhi', 'Thái Lan'),
(12, 'Hồ', 'Quốc', 'Thu', 'Sơn', 'Oanh', 'Anh'), (13, 'Ngô', 'Đức', 'Thanh', 'Tài', 'Quyên', 'Hàn Quốc'), (14, 'Dương', 'Thanh', 'Phương', 'Thắng', 'Thảo', 'Pháp'),
(15, 'Lý', 'Hữu', 'Mỹ', 'Trung', 'Trang', 'Nhật Bản'), (16, 'Trương', 'Gia', 'Khánh', 'Tú', 'Uyên', 'Úc'), (17, 'Đinh', 'Công', 'Bảo', 'Việt', 'Vy', 'Malaysia'),
(18, 'Lâm', 'Hoàng', 'Hồng', 'Vinh', 'Diệp', 'Đức'), (19, 'Mai', 'Tuấn', 'Kim', 'Hiếu', 'Thư', 'Canada');

-- Khách đại diện phòng đầu tiên = khách đặt; phòng khác và người đi cùng: tên sinh tự động; trẻ em không giấy tờ.
INSERT INTO khach_luu_tru (chi_tiet_dat_phong_id, ho_ten, ngay_sinh, gioi_tinh, loai_giay_to, so_giay_to, quoc_tich, la_khach_dai_dien)
SELECT ct.id,
       IF(n.n = 0 AND ct.id = f.first_ct, kh.ho_ten,
          IF(LEFT(kh.cccd_ho_chieu, 1) = 'B', CONCAT(ELT(1 + (ct.id + n.n) % 8, 'Michael', 'Anna', 'James', 'Emily', 'Daniel', 'Laura', 'Kenji', 'Mina'), ' ',
                                                    SUBSTRING_INDEX(kh.ho_ten, ' ', -1)),
             CONCAT(t.ho, ' ', IF((ct.id + n.n) % 2 = 0, CONCAT(t.dem_nam, ' ', t2.ten_nam), CONCAT(t.dem_nu, ' ', t2.ten_nu))))),
       IF(n.n = 0 AND ct.id = f.first_ct, kh.ngay_sinh, DATE_SUB(DATE(ct.nhan_phong_luc), INTERVAL 20 * 365 + (ct.id * 37 + n.n * 113) % 9000 DAY)),
       IF(n.n = 0 AND ct.id = f.first_ct, kh.gioi_tinh, IF((ct.id + n.n) % 2 = 0, 'NAM', 'NU')),
       IF(LEFT(kh.cccd_ho_chieu, 1) = 'B', 'HO_CHIEU', 'CCCD'),
       IF(n.n = 0 AND ct.id = f.first_ct, kh.cccd_ho_chieu,
          IF(LEFT(kh.cccd_ho_chieu, 1) = 'B', CONCAT('C', LPAD((ct.id * 7919 + n.n * 104729) % 10000000, 7, '0')),
             CONCAT('0', LPAD(1 + (ct.id + n.n) % 96, 2, '0'), LPAD((ct.id * 7919 + n.n * 104729) % 1000000000, 9, '0')))),
       IF(LEFT(kh.cccd_ho_chieu, 1) = 'B', t3.quoc_tich, 'Việt Nam'),
       IF(n.n = 0, 1, 0)
FROM chi_tiet_dat_phong ct
JOIN dat_phong d ON d.id = ct.dat_phong_id
JOIN khach_hang kh ON kh.id = d.khach_hang_id
JOIN (SELECT dat_phong_id, MIN(id) AS first_ct FROM chi_tiet_dat_phong GROUP BY dat_phong_id) f ON f.dat_phong_id = d.id
JOIN _vh_num n ON n.n < ct.so_nguoi_lon
JOIN _vh_ten t ON t.stt = (ct.id * 3 + n.n * 7) % 20
JOIN _vh_ten t2 ON t2.stt = (ct.id * 11 + n.n * 5) % 20
JOIN _vh_ten t3 ON t3.stt = kh.id % 20
WHERE ct.trang_thai = 'DA_TRA'  -- mọi phòng đã trả (LS + demo) đều có khách lưu trú đại diện
  AND NOT EXISTS (SELECT 1 FROM khach_luu_tru x WHERE x.chi_tiet_dat_phong_id = ct.id);
INSERT INTO khach_luu_tru (chi_tiet_dat_phong_id, ho_ten, ngay_sinh, gioi_tinh, loai_giay_to, so_giay_to, quoc_tich, la_khach_dai_dien)
SELECT ct.id, CONCAT(SUBSTRING_INDEX(kh.ho_ten, ' ', 1), ' ', IF((ct.id + n.n) % 2 = 0, 'Gia', 'Bảo'), ' ', IF((ct.id + n.n) % 2 = 0, t.ten_nam, t.ten_nu)),
       DATE_SUB(DATE(ct.nhan_phong_luc), INTERVAL 3 * 365 + (ct.id * 53 + n.n * 17) % 3000 DAY),
       IF((ct.id + n.n) % 2 = 0, 'NAM', 'NU'), NULL, NULL, IF(LEFT(kh.cccd_ho_chieu, 1) = 'B', t3.quoc_tich, 'Việt Nam'), 0
FROM chi_tiet_dat_phong ct
JOIN dat_phong d ON d.id = ct.dat_phong_id
JOIN khach_hang kh ON kh.id = d.khach_hang_id
JOIN _vh_num n ON n.n < ct.so_tre_em
JOIN _vh_ten t ON t.stt = (ct.id + n.n * 3) % 20
JOIN _vh_ten t3 ON t3.stt = kh.id % 20
WHERE ct.trang_thai = 'DA_TRA'
  AND NOT EXISTS (SELECT 1 FROM khach_luu_tru x WHERE x.chi_tiet_dat_phong_id = ct.id AND x.loai_giay_to IS NULL);

-- Đổi phòng lúc nhận phòng (~3%): phòng cũ cùng loại gặp sự cố
INSERT INTO lich_su_doi_phong (dat_phong_id, chi_tiet_dat_phong_id, phong_cu_id, phong_moi_id, nhan_vien_id, ly_do, doi_luc)
SELECT d.id, ct.id,
       (SELECT MIN(p2.id) FROM phong p2 WHERE p2.loai_phong_id = p.loai_phong_id AND p2.id <> p.id),
       ct.phong_id, c.nv_id,
       ELT(1 + d.id % 4, 'Điều hòa phòng cũ không mát, đổi phòng cùng loại', 'Khách xin đổi phòng tầng cao, view đẹp hơn',
           'Phòng cũ có mùi sơn mới, khách không thích', 'Vòi sen phòng cũ hỏng, chưa kịp sửa'),
       ct.nhan_phong_luc + INTERVAL 90 MINUTE
FROM chi_tiet_dat_phong ct
JOIN dat_phong d ON d.id = ct.dat_phong_id
JOIN phong p ON p.id = ct.phong_id
JOIN _vh_ca c ON c.d = DATEDIFF(DATE(ct.nhan_phong_luc + INTERVAL 150 MINUTE), @ls_base) AND c.s = FLOOR(HOUR(ct.nhan_phong_luc + INTERVAL 150 MINUTE) / 8)
WHERE d.ma_dat_phong LIKE 'LS-%' AND ct.trang_thai = 'DA_TRA' AND d.id % 33 = 0
  AND EXISTS (SELECT 1 FROM phong p2 WHERE p2.loai_phong_id = p.loai_phong_id AND p2.id <> p.id)
  AND NOT EXISTS (SELECT 1 FROM lich_su_doi_phong x WHERE x.chi_tiet_dat_phong_id = ct.id);

-- Yêu cầu đổi ngày / gia hạn / đổi phòng của khách (~4%): đa số hoàn thành, một số bị từ chối vì hết phòng
INSERT INTO yeu_cau_thay_doi_dat_phong (dat_phong_id, khach_hang_id, loai_yeu_cau, noi_dung, du_kien_nhan_moi, du_kien_tra_moi, phong_moi_id,
                                       trang_thai, nhan_vien_xu_ly_id, ket_qua, created_at, xu_ly_luc)
SELECT d.id, d.khach_hang_id, ELT(1 + d.id % 3, 'DOI_NGAY', 'GIA_HAN', 'DOI_PHONG'),
       ELT(1 + d.id % 3, 'Khách xin dời lịch lưu trú do thay đổi chuyến bay', 'Khách muốn ở thêm 1 đêm', 'Khách muốn đổi sang phòng khác cùng loại'),
       IF(d.id % 3 = 0, d.du_kien_nhan + INTERVAL IF(d.id % 69 = 0, 1, 0) DAY, NULL),
       IF(d.id % 3 = 2, NULL, d.du_kien_tra + INTERVAL IF(d.id % 69 = 0, 1, 0) DAY),
       IF(d.id % 3 = 2, IF(d.id % 69 = 0, (SELECT MIN(p2.id) FROM phong p2 WHERE p2.id <> ct.phong_id), ct.phong_id), NULL),
       IF(d.id % 69 = 0, 'TU_CHOI', 'HOAN_THANH'),
       (SELECT nv.id FROM nhan_vien nv WHERE nv.ma_nhan_vien = ELT(1 + d.id % 3, 'NV002', 'NV007', 'NV008')),
       IF(d.id % 69 = 0, 'Không còn phòng trống theo yêu cầu, khách giữ lịch cũ', 'Đã cập nhật booking theo yêu cầu'),
       LEAST(d.ngay_dat + INTERVAL 1 DAY, d.du_kien_nhan - INTERVAL 3 HOUR), LEAST(d.ngay_dat + INTERVAL 1 DAY, d.du_kien_nhan - INTERVAL 3 HOUR) + INTERVAL 2 HOUR
FROM dat_phong d
JOIN (SELECT dat_phong_id, MIN(id) AS ct_id FROM chi_tiet_dat_phong GROUP BY dat_phong_id) f ON f.dat_phong_id = d.id
JOIN chi_tiet_dat_phong ct ON ct.id = f.ct_id
WHERE d.ma_dat_phong LIKE 'LS-%' AND d.trang_thai = 'DA_TRA' AND d.id % 23 = 0
  AND NOT EXISTS (SELECT 1 FROM yeu_cau_thay_doi_dat_phong x WHERE x.dat_phong_id = d.id);

-- 6. KHO ------------------------------------------------------------------------------------------------------
INSERT IGNORE INTO kho (ma_kho, ten_kho, loai_kho, vi_tri, nhiet_do_tu, nhiet_do_den, ghi_chu, trang_thai, created_at, updated_at) VALUES
('KHO_BEP', 'Kho khô bếp', 'KHO_BEP', 'Tầng trệt, sau bếp nhà hàng', NULL, NULL, 'Gạo, cà phê hạt, bánh mì', 'HOAT_DONG', @ls_base, @ls_base),
('KHO_LANH', 'Kho lạnh bếp', 'KHO_LANH', 'Tầng trệt, cạnh bếp', 2, 8, 'Thịt, sữa, trứng, rau củ, trái cây', 'HOAT_DONG', @ls_base, @ls_base);
UPDATE kho SET ghi_chu = 'Đồ vải, vật tư buồng phòng' WHERE id > 0 AND ma_kho = 'KHO_TANG' AND ghi_chu = 'Kho demo, chưa có tồn';
INSERT IGNORE INTO nha_cung_cap (ma_nha_cung_cap, ten_nha_cung_cap, nguoi_lien_he, so_dien_thoai, email, dia_chi, ma_so_thue, ghi_chu, trang_thai, created_at, updated_at) VALUES
('NCC_HOACHAT', 'Hóa chất vệ sinh Đại Phát', 'Chị Thu', '0284567890', 'kinhdoanh@daiphat-clean.vn', 'Q. Bình Tân, TP.HCM', '0315678901', 'Giao hàng thứ 3 hằng tuần', 'HOAT_DONG', @ls_base, @ls_base),
('NCC_DOVAI', 'Dệt may khách sạn Hoàng Gia', 'Anh Khải', '0285678901', 'sales@detmayhoanggia.vn', 'Q. Tân Phú, TP.HCM', '0316789012', 'Đặt trước 7 ngày', 'HOAT_DONG', @ls_base, @ls_base),
('NCC_DIENMAY', 'Điện máy Ánh Dương', 'Anh Phát', '0286789012', 'b2b@dienmayanhduong.vn', 'Q. 10, TP.HCM', '0317890123', 'Bảo hành tại chỗ', 'HOAT_DONG', @ls_base, @ls_base);

INSERT IGNORE INTO danh_muc_hang_hoa (ma_hang, ten_hang, loai_hang, nhom_hang_id, don_vi_tinh_id, gia_von_tham_chieu, muc_ton_toi_thieu,
                                      theo_doi_lo, theo_doi_han_su_dung, theo_doi_ca_the, dieu_kien_bao_quan, mo_ta, trang_thai)
SELECT x.ma, x.ten, x.loai, nh.id, dv.id, x.gia, x.ton_min, x.lo, x.hsd, x.ca_the, x.bao_quan, x.mo_ta, 'HOAT_DONG'
FROM (
  SELECT 'GAO' AS ma, 'Gạo thơm ST25' AS ten, 'THUC_PHAM' AS loai, 'THUC_PHAM' AS nhom, 'KG' AS dvt, 24000 AS gia, 15 AS ton_min, 1 AS lo, 1 AS hsd, 0 AS ca_the, 'Nơi khô ráo' AS bao_quan, 'Nấu cơm, cháo buffet sáng' AS mo_ta
  UNION ALL SELECT 'TRUNG_GA', 'Trứng gà', 'THUC_PHAM', 'THUC_PHAM', 'CAI', 3500, 120, 1, 1, 0, 'Kho lạnh 2–8°C', 'Món trứng buffet sáng'
  UNION ALL SELECT 'BANH_MI', 'Bánh mì baguette', 'THUC_PHAM', 'THUC_PHAM', 'CAI', 4000, 40, 1, 1, 0, 'Dùng trong 3 ngày', 'Buffet sáng'
  UNION ALL SELECT 'SUA_TUOI', 'Sữa tươi tiệt trùng 1L', 'THUC_PHAM', 'DO_UONG', 'CHAI', 32000, 12, 1, 1, 0, 'Kho lạnh 2–8°C', 'Buffet sáng'
  UNION ALL SELECT 'THIT_HEO', 'Thịt heo', 'THUC_PHAM', 'THUC_PHAM', 'KG', 125000, 8, 1, 1, 0, 'Kho lạnh 2–8°C', 'Món mặn buffet'
  UNION ALL SELECT 'RAU_CU', 'Rau củ các loại', 'THUC_PHAM', 'THUC_PHAM', 'KG', 26000, 10, 1, 1, 0, 'Kho lạnh 2–8°C', 'Salad, món xào'
  UNION ALL SELECT 'TRAI_CAY', 'Trái cây tươi', 'THUC_PHAM', 'THUC_PHAM', 'KG', 42000, 10, 1, 1, 0, 'Kho lạnh 2–8°C', 'Tráng miệng buffet'
  UNION ALL SELECT 'CA_PHE_HAT', 'Cà phê hạt rang xay', 'THUC_PHAM', 'DO_UONG', 'KG', 290000, 2, 1, 1, 0, 'Nơi khô ráo, kín', 'Cà phê buffet sáng'
  UNION ALL SELECT 'NUOC_NGOT', 'Nước ngọt lon 330ml', 'HANG_MINIBAR', 'MINIBAR', 'LON', 9000, 48, 1, 1, 0, NULL, 'Minibar'
  UNION ALL SELECT 'SNACK', 'Snack khoai tây', 'HANG_MINIBAR', 'MINIBAR', 'GOI', 12000, 30, 1, 1, 0, NULL, 'Minibar'
  UNION ALL SELECT 'XA_BONG', 'Xà bông cục mini', 'VAT_TU', 'VAT_TU_BUONG', 'CAI', 3000, 100, 0, 0, 0, NULL, 'Vật tư phòng tắm'
  UNION ALL SELECT 'NUOC_GIAT', 'Nước giặt công nghiệp', 'VAT_TU', 'VE_SINH', 'LIT', 45000, 20, 0, 0, 0, NULL, 'Giặt đồ vải'
  UNION ALL SELECT 'NUOC_LAU_SAN', 'Nước lau sàn', 'VAT_TU', 'VE_SINH', 'LIT', 38000, 10, 0, 0, 0, NULL, 'Vệ sinh phòng, hành lang'
  UNION ALL SELECT 'GA_GIUONG', 'Bộ ga giường cotton', 'DO_VAI', 'DO_VAI', 'BO', 280000, 30, 0, 0, 0, NULL, 'Thay định kỳ'
  UNION ALL SELECT 'AO_GOI', 'Áo gối', 'DO_VAI', 'DO_VAI', 'CAI', 60000, 40, 0, 0, 0, NULL, 'Thay định kỳ'
  UNION ALL SELECT 'AM_SIEU_TOC', 'Ấm siêu tốc', 'TAI_SAN', 'TAI_SAN_PHONG', 'CAI', 650000, 0, 0, 0, 1, NULL, 'Tài sản trong phòng'
  UNION ALL SELECT 'KET_SAT', 'Két sắt điện tử', 'TAI_SAN', 'TAI_SAN_PHONG', 'CAI', 1800000, 0, 0, 0, 1, NULL, 'Tài sản trong phòng'
) x
LEFT JOIN nhom_hang nh ON nh.ma_nhom = x.nhom
JOIN don_vi_tinh dv ON dv.ma_don_vi = x.dvt;

-- Định mức tiêu hao: theo đêm phòng (dem), theo suất buffet sáng (bs), cố định / tháng; lô = số lần nhập / tháng; hạn dùng (ngày)
CREATE TABLE _vh_item (ma VARCHAR(40) PRIMARY KEY, kho VARCHAR(30), ncc VARCHAR(30), muc_dich VARCHAR(30), nguoi_nhan VARCHAR(150),
                       theo_dem DECIMAL(10,4), theo_bs DECIMAL(10,4), co_dinh DECIMAL(10,2), lan INT, han_ngay INT, le TINYINT, hong DECIMAL(5,3))
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _vh_item VALUES
('GAO', 'KHO_BEP', 'NCC_THUCPHAM', 'BEP', 'Bếp – buffet sáng', 0, 0.05, 0, 4, 180, 1, 0),
('TRUNG_GA', 'KHO_LANH', 'NCC_THUCPHAM', 'BEP', 'Bếp – buffet sáng', 0, 1.0, 0, 4, 21, 0, 0.02),
('BANH_MI', 'KHO_BEP', 'NCC_THUCPHAM', 'BEP', 'Bếp – buffet sáng', 0, 0.5, 0, 4, 4, 0, 0.03),
('SUA_TUOI', 'KHO_LANH', 'NCC_THUCPHAM', 'BEP', 'Bếp – buffet sáng', 0, 0.1, 0, 4, 30, 0, 0.01),
('THIT_HEO', 'KHO_LANH', 'NCC_THUCPHAM', 'BEP', 'Bếp – buffet sáng', 0, 0.06, 0, 4, 5, 1, 0.02),
('RAU_CU', 'KHO_LANH', 'NCC_THUCPHAM', 'BEP', 'Bếp – buffet sáng', 0, 0.08, 0, 4, 7, 1, 0.04),
('TRAI_CAY', 'KHO_LANH', 'NCC_THUCPHAM', 'BEP', 'Bếp – buffet sáng', 0, 0.1, 0, 4, 7, 1, 0.04),
('CA_PHE_HAT', 'KHO_BEP', 'NCC_THUCPHAM', 'BEP', 'Bếp – buffet sáng', 0, 0.015, 0, 4, 180, 1, 0),
('NUOC_SUOI', 'KHO_CHINH', 'NCC_NUOC', 'MINIBAR', 'Nhân viên minibar', 2.0, 0, 0, 1, 365, 0, 0),
('BIA_LON', 'KHO_CHINH', 'NCC_NUOC', 'MINIBAR', 'Nhân viên minibar', 0.3, 0, 0, 1, 270, 0, 0),
('NUOC_NGOT', 'KHO_CHINH', 'NCC_NUOC', 'MINIBAR', 'Nhân viên minibar', 0.3, 0, 0, 1, 270, 0, 0),
('CA_PHE_GOI', 'KHO_CHINH', 'NCC_NUOC', 'MINIBAR', 'Nhân viên minibar', 1.5, 0, 0, 1, 365, 0, 0),
('SNACK', 'KHO_CHINH', 'NCC_NUOC', 'MINIBAR', 'Nhân viên minibar', 0.2, 0, 0, 1, 180, 0, 0),
('DAU_GOI', 'KHO_TANG', 'NCC_VATTU', 'BUONG_PHONG', 'Tổ buồng phòng', 2.0, 0, 0, 1, 0, 0, 0),
('BAN_CHAI', 'KHO_TANG', 'NCC_VATTU', 'BUONG_PHONG', 'Tổ buồng phòng', 1.6, 0, 0, 1, 0, 0, 0),
('XA_BONG', 'KHO_TANG', 'NCC_VATTU', 'BUONG_PHONG', 'Tổ buồng phòng', 1.5, 0, 0, 1, 0, 0, 0),
('GIAY_VS', 'KHO_TANG', 'NCC_VATTU', 'BUONG_PHONG', 'Tổ buồng phòng', 0.5, 0, 0, 1, 0, 0, 0),
('NUOC_GIAT', 'KHO_CHINH', 'NCC_HOACHAT', 'BUONG_PHONG', 'Tổ giặt là', 0.05, 0, 0, 1, 0, 1, 0),
('NUOC_LAU_SAN', 'KHO_CHINH', 'NCC_HOACHAT', 'BUONG_PHONG', 'Tổ buồng phòng', 0.03, 0, 2, 1, 0, 1, 0),
('KHAN_TAM', 'KHO_TANG', 'NCC_DOVAI', 'BUONG_PHONG', 'Tổ buồng phòng', 0, 0, 8, 1, 0, 0, 0),
('GA_GIUONG', 'KHO_TANG', 'NCC_DOVAI', 'BUONG_PHONG', 'Tổ buồng phòng', 0, 0, 2, 1, 0, 0, 0),
('AO_GOI', 'KHO_TANG', 'NCC_DOVAI', 'BUONG_PHONG', 'Tổ buồng phòng', 0, 0, 4, 1, 0, 0, 0);

-- Các tháng: số đêm phòng đã ở và số suất bếp (buffet sáng kể cả suất tặng, ăn tối, room service + ~600 suất cơm nhân viên).
-- Tháng hiện tại ước theo tháng trước,
-- chỉ lấy các lần nhập đã diễn ra trước thời điểm cài đặt.
CREATE TABLE _vh_th (n INT PRIMARY KEY, thang DATE, dem INT, bs DECIMAL(12,2)) ENGINE = InnoDB;
INSERT INTO _vh_th
SELECT m.n, DATE_ADD(@ls_base, INTERVAL m.n MONTH),
       (SELECT COUNT(*) FROM gia_dem_dat_phong g JOIN chi_tiet_dat_phong c ON c.id = g.chi_tiet_dat_phong_id
         WHERE c.trang_thai IN ('DA_TRA', 'DANG_O') AND g.ngay_luu_tru >= DATE_ADD(@ls_base, INTERVAL m.n MONTH) AND g.ngay_luu_tru < DATE_ADD(@ls_base, INTERVAL m.n + 1 MONTH)),
       600 + (SELECT IFNULL(SUM(u.so_luong * CASE s.ma_dich_vu WHEN 'AN_TOI' THEN 1.5 ELSE 1 END), 0) FROM su_dung_dich_vu u JOIN dich_vu s ON s.id = u.dich_vu_id
         WHERE s.ma_dich_vu IN ('AN_SANG', 'AN_TOI', 'ROOM_SERVICE')
           AND u.thoi_gian_phuc_vu >= DATE_ADD(@ls_base, INTERVAL m.n MONTH) AND u.thoi_gian_phuc_vu < DATE_ADD(@ls_base, INTERVAL m.n + 1 MONTH))
FROM _vh_num m
WHERE m.n < 36;
INSERT INTO _vh_th SELECT 36, DATE_FORMAT(@ls_today, '%Y-%m-01'), t.dem, t.bs FROM _vh_th t WHERE t.n = 35;

-- Dòng nhập: mỗi tháng × mặt hàng × lần nhập (thực phẩm 4 lần / tháng)
CREATE TABLE _vh_line (id INT AUTO_INCREMENT PRIMARY KEY, n INT, lan INT, ma VARCHAR(40), hang_id BIGINT, kho_id BIGINT, ncc VARCHAR(30), muc_dich VARCHAR(30),
                       nguoi_nhan VARCHAR(150), so_luong DECIMAL(15,3), don_gia DECIMAL(15,2), ngay_nhap DATETIME, px_ngay DATETIME, han DATE NULL, lo TINYINT,
                       rk INT DEFAULT 99, xuat DECIMAL(15,3), hong DECIMAL(15,3), pn_id BIGINT NULL, ctpn_id BIGINT NULL, lo_id BIGINT NULL, px_id BIGINT NULL, ctpx_id BIGINT NULL,
                       KEY (n, lan, ncc), KEY (ma, ngay_nhap))
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _vh_line (n, lan, ma, hang_id, kho_id, ncc, muc_dich, nguoi_nhan, so_luong, don_gia, ngay_nhap, px_ngay, han, lo, xuat, hong)
SELECT x.n, x.lan, x.ma, x.hang_id, x.kho_id, x.ncc, x.muc_dich, x.nguoi_nhan, x.so_luong, x.don_gia, x.ngay_nhap,
       IF(x.muc_dich = 'BEP', x.ngay_nhap + INTERVAL 1 DAY, TIMESTAMP(DATE(x.ngay_nhap) + INTERVAL 14 DAY, '01:30:00')),
       x.han, x.lo, 0, 0
FROM (SELECT t.n, l.n AS lan, i.ma, h.id AS hang_id, k.id AS kho_id, i.ncc, i.muc_dich, i.nguoi_nhan, i.han_ngay, h.theo_doi_lo AS lo,
             GREATEST(1, ROUND((t.dem * i.theo_dem + t.bs * i.theo_bs + i.co_dinh) / i.lan, i.le)) AS so_luong,
             ROUND(h.gia_von_tham_chieu * (1 - 0.03 * FLOOR((36 - t.n) / 12)) * (1 + 0.01 * ((t.n + l.n) % 4)), -2) AS don_gia,
             TIMESTAMP(DATE_ADD(t.thang, INTERVAL 1 + 7 * l.n DAY), '02:00:00') AS ngay_nhap,
             IF(i.han_ngay > 0, DATE_ADD(DATE_ADD(t.thang, INTERVAL 1 + 7 * l.n DAY), INTERVAL i.han_ngay DAY), NULL) AS han
      FROM _vh_th t
      JOIN _vh_item i
      JOIN _vh_num l ON l.n < i.lan
      JOIN danh_muc_hang_hoa h ON h.ma_hang = i.ma
      JOIN kho k ON k.ma_kho = i.kho
      WHERE t.dem > 0 AND (t.dem * i.theo_dem + t.bs * i.theo_bs + i.co_dinh) > 0) x
WHERE x.ngay_nhap < UTC_TIMESTAMP() - INTERVAL 3 HOUR;
-- Thứ tự lần nhập từ mới đến cũ của từng mặt hàng: lần mới nhất còn tồn nhiều, lần trước đó còn ít; các lần cũ đã dùng hết
UPDATE _vh_line l JOIN (SELECT id, ROW_NUMBER() OVER (PARTITION BY ma ORDER BY ngay_nhap DESC) AS rk FROM _vh_line) r ON r.id = l.id SET l.rk = r.rk WHERE l.id > 0;
UPDATE _vh_line l JOIN _vh_item i ON i.ma = l.ma
SET l.hong = IF(l.rk <= 2, 0, ROUND(l.so_luong * i.hong, i.le))
WHERE l.id > 0;
UPDATE _vh_line l JOIN _vh_item i ON i.ma = l.ma
SET l.xuat = CASE
      WHEN l.px_ngay >= UTC_TIMESTAMP() THEN 0
      WHEN l.rk = 1 THEN ROUND(l.so_luong * IF(i.muc_dich = 'BEP', IF(i.han_ngay >= 21, 0.5, 0.6), IF(l.ma IN ('DAU_GOI', 'BAN_CHAI', 'NUOC_SUOI'), 0.9, 0.5)), i.le)
      WHEN l.rk = 2 AND i.muc_dich = 'BEP' THEN ROUND(l.so_luong * IF(i.han_ngay >= 21, 0.85, 1), i.le)
      ELSE l.so_luong - l.hong END
WHERE l.id > 0;

-- Phiếu nhập: 1 phiếu / nhà cung cấp / kho / lần nhập (đã xác nhận), VAT 8%, chiết khấu 2% đơn lớn; thủ kho lập, quản lý xác nhận
INSERT IGNORE INTO phieu_nhap (ma_phieu_nhap, nha_cung_cap_id, kho_id, nhan_vien_tao_id, nhan_vien_xac_nhan_id, ngay_nhap, xac_nhan_luc,
                               so_hoa_don_ncc, ngay_hoa_don_ncc, tong_tien_hang, chiet_khau, tien_thue, tong_thanh_toan, trang_thai, ghi_chu, created_at, updated_at)
SELECT CONCAT('LS-PN-', DATE_FORMAT(x.ngay, '%Y%m%d'), '-', x.ncc, '-', x.ma_kho), x.ncc_id, x.kho_id,
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = IF(x.n % 2 = 0, 'NV006', 'NV018')),
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = IF(x.n >= 4 AND x.lan % 2 = 1, 'NV019', 'NV003')),
       x.ngay, x.ngay + INTERVAL 2 HOUR,
       CONCAT('HĐ', DATE_FORMAT(x.ngay, '%y%m%d'), LPAD(x.ncc_id, 2, '0'), x.kho_id), DATE(x.ngay),
       x.tien, x.ck, ROUND((x.tien - x.ck) * 0.08, 0), ROUND((x.tien - x.ck) * 1.08, 0),
       'DA_XAC_NHAN', CONCAT(IF(x.ncc = 'NCC_THUCPHAM', 'Nhập thực phẩm tuần ', 'Nhập hàng định kỳ '), DATE_FORMAT(x.ngay, '%d/%m/%Y')),
       x.ngay, x.ngay + INTERVAL 2 HOUR
FROM (SELECT l.n, l.lan, l.ncc, ncc.id AS ncc_id, l.kho_id, k.ma_kho, MIN(l.ngay_nhap) AS ngay,
             SUM(ROUND(l.so_luong * l.don_gia, 0)) AS tien,
             IF(SUM(l.so_luong * l.don_gia) > 20000000, ROUND(SUM(l.so_luong * l.don_gia) * 0.02, -3), 0) AS ck
      FROM _vh_line l JOIN nha_cung_cap ncc ON ncc.ma_nha_cung_cap = l.ncc JOIN kho k ON k.id = l.kho_id
      GROUP BY l.n, l.lan, l.ncc, ncc.id, l.kho_id, k.ma_kho) x;
UPDATE _vh_line l JOIN kho k ON k.id = l.kho_id
JOIN phieu_nhap p ON p.ma_phieu_nhap = CONCAT('LS-PN-', DATE_FORMAT(l.ngay_nhap, '%Y%m%d'), '-', l.ncc, '-', k.ma_kho)
SET l.pn_id = p.id WHERE l.id > 0;
INSERT INTO chi_tiet_phieu_nhap (phieu_nhap_id, danh_muc_hang_hoa_id, so_luong, don_gia_nhap, thanh_tien, ghi_chu)
SELECT l.pn_id, l.hang_id, l.so_luong, l.don_gia, ROUND(l.so_luong * l.don_gia, 0), NULL
FROM _vh_line l
WHERE l.pn_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM chi_tiet_phieu_nhap c WHERE c.phieu_nhap_id = l.pn_id AND c.danh_muc_hang_hoa_id = l.hang_id);
UPDATE _vh_line l JOIN chi_tiet_phieu_nhap c ON c.phieu_nhap_id = l.pn_id AND c.danh_muc_hang_hoa_id = l.hang_id SET l.ctpn_id = c.id WHERE l.id > 0;

-- Lô hàng (hàng theo dõi lô / hạn dùng)
INSERT IGNORE INTO lo_hang (ma_lo, danh_muc_hang_hoa_id, chi_tiet_phieu_nhap_id, kho_id, ngay_san_xuat, han_su_dung, so_luong_ban_dau, don_gia_nhap, trang_thai, ghi_chu, created_at)
SELECT CONCAT('LS-', DATE_FORMAT(l.ngay_nhap, '%y%m%d'), '-', l.ma), l.hang_id, l.ctpn_id, l.kho_id,
       DATE_SUB(DATE(l.ngay_nhap), INTERVAL IF(l.muc_dich = 'BEP', 1, 30) DAY), l.han, l.so_luong, l.don_gia,
       CASE WHEN l.han < @ls_today THEN 'HET_HAN' WHEN l.han < @ls_today + INTERVAL 30 DAY THEN 'SAP_HET_HAN' ELSE 'CON_HAN' END,
       NULL, l.ngay_nhap
FROM _vh_line l WHERE l.lo = 1 AND l.ctpn_id IS NOT NULL;
UPDATE _vh_line l JOIN lo_hang o ON o.kho_id = l.kho_id AND o.danh_muc_hang_hoa_id = l.hang_id AND o.ma_lo = CONCAT('LS-', DATE_FORMAT(l.ngay_nhap, '%y%m%d'), '-', l.ma)
SET l.lo_id = o.id WHERE l.id > 0 AND l.lo = 1;

INSERT IGNORE INTO giao_dich_kho (ma_giao_dich, kho_id, danh_muc_hang_hoa_id, lo_hang_id, phieu_nhap_id, chi_tiet_phieu_nhap_id, nhan_vien_id,
                                  loai_giao_dich, so_luong_thay_doi, thoi_gian, tham_chieu, ghi_chu)
SELECT CONCAT('LS-NK-', l.ctpn_id), l.kho_id, l.hang_id, l.lo_id, l.pn_id, l.ctpn_id, p.nhan_vien_tao_id, 'NHAP', l.so_luong, p.xac_nhan_luc,
       p.ma_phieu_nhap, 'Nhập kho theo phiếu nhập'
FROM _vh_line l JOIN phieu_nhap p ON p.id = l.pn_id WHERE l.ctpn_id IS NOT NULL;

-- Phiếu xuất: thực phẩm xuất cho bếp sau mỗi lần nhập; vật tư / minibar xuất giữa tháng theo kho + mục đích
INSERT IGNORE INTO phieu_xuat (ma_phieu_xuat, kho_id, nhan_vien_tao_id, nhan_vien_xac_nhan_id, nguoi_nhan, muc_dich, ly_do, ngay_xuat, xac_nhan_luc, trang_thai, ghi_chu, created_at, updated_at)
SELECT CONCAT('LS-PX-', DATE_FORMAT(x.ngay, '%Y%m%d'), '-', k.ma_kho, '-', x.muc_dich), x.kho_id,
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = IF(x.n % 2 = 0, 'NV006', 'NV018')),
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = IF(x.n % 2 = 0, 'NV006', 'NV018')),
       x.nguoi_nhan, x.muc_dich,
       CASE x.muc_dich WHEN 'BEP' THEN 'Xuất nguyên liệu buffet sáng' WHEN 'MINIBAR' THEN 'Bổ sung minibar các tầng' ELSE 'Cấp vật tư buồng phòng' END,
       x.ngay, x.ngay + INTERVAL 1 HOUR, 'DA_XAC_NHAN', NULL, x.ngay, x.ngay + INTERVAL 1 HOUR
FROM (SELECT l.n, l.kho_id, l.muc_dich, l.px_ngay AS ngay, MIN(l.nguoi_nhan) AS nguoi_nhan
      FROM _vh_line l WHERE l.xuat > 0 GROUP BY l.n, l.kho_id, l.muc_dich, l.px_ngay) x
JOIN kho k ON k.id = x.kho_id;
UPDATE _vh_line l JOIN kho k ON k.id = l.kho_id
JOIN phieu_xuat p ON p.ma_phieu_xuat = CONCAT('LS-PX-', DATE_FORMAT(l.px_ngay, '%Y%m%d'), '-', k.ma_kho, '-', l.muc_dich)
SET l.px_id = p.id WHERE l.id > 0 AND l.xuat > 0;
INSERT INTO chi_tiet_phieu_xuat (phieu_xuat_id, danh_muc_hang_hoa_id, so_luong, ghi_chu)
SELECT l.px_id, l.hang_id, l.xuat, NULL FROM _vh_line l
WHERE l.px_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM chi_tiet_phieu_xuat c WHERE c.phieu_xuat_id = l.px_id AND c.danh_muc_hang_hoa_id = l.hang_id);
UPDATE _vh_line l JOIN chi_tiet_phieu_xuat c ON c.phieu_xuat_id = l.px_id AND c.danh_muc_hang_hoa_id = l.hang_id SET l.ctpx_id = c.id WHERE l.id > 0;
INSERT IGNORE INTO giao_dich_kho (ma_giao_dich, kho_id, danh_muc_hang_hoa_id, lo_hang_id, phieu_xuat_id, chi_tiet_phieu_xuat_id, nhan_vien_id,
                                  loai_giao_dich, so_luong_thay_doi, thoi_gian, tham_chieu, ghi_chu)
SELECT CONCAT('LS-XK-', l.ctpx_id), l.kho_id, l.hang_id, l.lo_id, l.px_id, l.ctpx_id, p.nhan_vien_tao_id, 'XUAT', -l.xuat, p.xac_nhan_luc,
       p.ma_phieu_xuat, 'Xuất kho theo phiếu xuất'
FROM _vh_line l JOIN phieu_xuat p ON p.id = l.px_id WHERE l.ctpx_id IS NOT NULL AND l.xuat > 0;
-- Hủy thực phẩm hỏng / quá hạn
INSERT IGNORE INTO giao_dich_kho (ma_giao_dich, kho_id, danh_muc_hang_hoa_id, lo_hang_id, nhan_vien_id, loai_giao_dich, so_luong_thay_doi, thoi_gian, tham_chieu, ghi_chu)
SELECT CONCAT('LS-HM-', l.ctpn_id), l.kho_id, l.hang_id, l.lo_id, (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV018'), 'HONG_MAT', -l.hong,
       LEAST(TIMESTAMP(IFNULL(l.han, DATE(l.ngay_nhap) + INTERVAL 5 DAY), '10:00:00'), l.ngay_nhap + INTERVAL 6 DAY), NULL,
       ELT(1 + l.id % 3, 'Hủy hàng hỏng, dập', 'Hủy hàng quá hạn sử dụng', 'Hủy hàng bảo quản không đạt')
FROM _vh_line l WHERE l.hong > 0 AND l.ctpn_id IS NOT NULL;
-- Kiểm kê sau lần nhập gần nhất: lệch nhỏ vài mặt hàng
INSERT IGNORE INTO giao_dich_kho (ma_giao_dich, kho_id, danh_muc_hang_hoa_id, nhan_vien_id, loai_giao_dich, so_luong_thay_doi, thoi_gian, tham_chieu, ghi_chu)
SELECT CONCAT('LS-KK-', l.ma), l.kho_id, l.hang_id, (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV018'), 'DIEU_CHINH',
       CASE l.ma WHEN 'DAU_GOI' THEN -6 WHEN 'XA_BONG' THEN -4 WHEN 'GIAY_VS' THEN 2 ELSE -1 END,
       l.ngay_nhap + INTERVAL 5 HOUR, 'Kiểm kê định kỳ', 'Chênh lệch sau kiểm kê thực tế'
FROM _vh_line l WHERE l.rk = 1 AND l.ma IN ('DAU_GOI', 'XA_BONG', 'GIAY_VS', 'KHAN_TAM') AND l.so_luong - l.xuat >= 6;

-- Tài sản mua tháng 3 mỗi năm, lắp vào phòng (giữ lại 1 cái dự phòng trong kho); vài cái đang bảo trì
CREATE TABLE _vh_asset (ma VARCHAR(40) PRIMARY KEY, so_luong INT, bao_hanh INT) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _vh_asset VALUES ('TV_43', 4, 24), ('MAY_SAY', 6, 12), ('AM_SIEU_TOC', 6, 12), ('KET_SAT', 3, 24);
CREATE TABLE _vh_ts (id INT AUTO_INCREMENT PRIMARY KEY, n INT, ma VARCHAR(40), hang_id BIGINT, so_luong INT, don_gia DECIMAL(15,2), bao_hanh INT, ngay DATETIME,
                     pn_id BIGINT NULL, ctpn_id BIGINT NULL, px_id BIGINT NULL, ctpx_id BIGINT NULL)
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _vh_ts (n, ma, hang_id, so_luong, don_gia, bao_hanh, ngay)
SELECT t.n, a.ma, h.id, a.so_luong, ROUND(h.gia_von_tham_chieu * (1 - 0.03 * FLOOR((36 - t.n) / 12)), -3), a.bao_hanh, TIMESTAMP(DATE_ADD(t.thang, INTERVAL 9 DAY), '03:00:00')
FROM _vh_th t JOIN _vh_asset a JOIN danh_muc_hang_hoa h ON h.ma_hang = a.ma
WHERE MONTH(t.thang) = 3 AND TIMESTAMP(DATE_ADD(t.thang, INTERVAL 9 DAY), '03:00:00') < UTC_TIMESTAMP() - INTERVAL 3 DAY;
INSERT IGNORE INTO phieu_nhap (ma_phieu_nhap, nha_cung_cap_id, kho_id, nhan_vien_tao_id, nhan_vien_xac_nhan_id, ngay_nhap, xac_nhan_luc,
                               so_hoa_don_ncc, ngay_hoa_don_ncc, tong_tien_hang, chiet_khau, tien_thue, tong_thanh_toan, trang_thai, ghi_chu, created_at, updated_at)
SELECT CONCAT('LS-PN-', DATE_FORMAT(MIN(s.ngay), '%Y%m%d'), '-TAISAN'), (SELECT id FROM nha_cung_cap WHERE ma_nha_cung_cap = 'NCC_DIENMAY'),
       (SELECT id FROM kho WHERE ma_kho = 'KHO_CHINH'), (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV018'), (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV003'),
       MIN(s.ngay), MIN(s.ngay) + INTERVAL 3 HOUR, CONCAT('HĐĐM', DATE_FORMAT(MIN(s.ngay), '%y%m')), DATE(MIN(s.ngay)),
       SUM(s.so_luong * s.don_gia), ROUND(SUM(s.so_luong * s.don_gia) * 0.03, -3),
       ROUND((SUM(s.so_luong * s.don_gia) - ROUND(SUM(s.so_luong * s.don_gia) * 0.03, -3)) * 0.1, 0),
       -- tổng thanh toán = tiền hàng − chiết khấu + thuế (tính từ đúng các số đã làm tròn ở trên)
       SUM(s.so_luong * s.don_gia) - ROUND(SUM(s.so_luong * s.don_gia) * 0.03, -3)
         + ROUND((SUM(s.so_luong * s.don_gia) - ROUND(SUM(s.so_luong * s.don_gia) * 0.03, -3)) * 0.1, 0), 'DA_XAC_NHAN', 'Mua sắm tài sản thay mới hằng năm', MIN(s.ngay), MIN(s.ngay) + INTERVAL 3 HOUR
FROM _vh_ts s GROUP BY s.n;
UPDATE _vh_ts s JOIN phieu_nhap p ON p.ma_phieu_nhap = CONCAT('LS-PN-', DATE_FORMAT(s.ngay, '%Y%m%d'), '-TAISAN') SET s.pn_id = p.id WHERE s.id > 0;
INSERT INTO chi_tiet_phieu_nhap (phieu_nhap_id, danh_muc_hang_hoa_id, so_luong, don_gia_nhap, thanh_tien, ghi_chu)
SELECT s.pn_id, s.hang_id, s.so_luong, s.don_gia, s.so_luong * s.don_gia, NULL FROM _vh_ts s
WHERE NOT EXISTS (SELECT 1 FROM chi_tiet_phieu_nhap c WHERE c.phieu_nhap_id = s.pn_id AND c.danh_muc_hang_hoa_id = s.hang_id);
UPDATE _vh_ts s JOIN chi_tiet_phieu_nhap c ON c.phieu_nhap_id = s.pn_id AND c.danh_muc_hang_hoa_id = s.hang_id SET s.ctpn_id = c.id WHERE s.id > 0;
INSERT IGNORE INTO giao_dich_kho (ma_giao_dich, kho_id, danh_muc_hang_hoa_id, phieu_nhap_id, chi_tiet_phieu_nhap_id, nhan_vien_id, loai_giao_dich, so_luong_thay_doi, thoi_gian, tham_chieu, ghi_chu)
SELECT CONCAT('LS-NK-', s.ctpn_id), p.kho_id, s.hang_id, s.pn_id, s.ctpn_id, p.nhan_vien_tao_id, 'NHAP', s.so_luong, p.xac_nhan_luc, p.ma_phieu_nhap, 'Nhập tài sản'
FROM _vh_ts s JOIN phieu_nhap p ON p.id = s.pn_id;
INSERT IGNORE INTO phieu_xuat (ma_phieu_xuat, kho_id, nhan_vien_tao_id, nhan_vien_xac_nhan_id, nguoi_nhan, muc_dich, ly_do, ngay_xuat, xac_nhan_luc, trang_thai, ghi_chu, created_at, updated_at)
SELECT CONCAT('LS-PX-', DATE_FORMAT(MIN(s.ngay), '%Y%m%d'), '-TAISAN'), (SELECT id FROM kho WHERE ma_kho = 'KHO_CHINH'),
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV018'), (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV018'),
       'Tổ kỹ thuật', 'BUONG_PHONG', 'Lắp đặt tài sản mới vào phòng', MIN(s.ngay) + INTERVAL 2 DAY, MIN(s.ngay) + INTERVAL 2 DAY + INTERVAL 2 HOUR,
       'DA_XAC_NHAN', 'Giữ 1 cái mỗi loại làm dự phòng', MIN(s.ngay) + INTERVAL 2 DAY, MIN(s.ngay) + INTERVAL 2 DAY
FROM _vh_ts s GROUP BY s.n;
UPDATE _vh_ts s JOIN phieu_xuat p ON p.ma_phieu_xuat = CONCAT('LS-PX-', DATE_FORMAT(s.ngay, '%Y%m%d'), '-TAISAN') SET s.px_id = p.id WHERE s.id > 0;
INSERT INTO chi_tiet_phieu_xuat (phieu_xuat_id, danh_muc_hang_hoa_id, so_luong, ghi_chu)
SELECT s.px_id, s.hang_id, s.so_luong - 1, 'Lắp vào phòng' FROM _vh_ts s
WHERE NOT EXISTS (SELECT 1 FROM chi_tiet_phieu_xuat c WHERE c.phieu_xuat_id = s.px_id AND c.danh_muc_hang_hoa_id = s.hang_id);
UPDATE _vh_ts s JOIN chi_tiet_phieu_xuat c ON c.phieu_xuat_id = s.px_id AND c.danh_muc_hang_hoa_id = s.hang_id SET s.ctpx_id = c.id WHERE s.id > 0;
INSERT IGNORE INTO giao_dich_kho (ma_giao_dich, kho_id, danh_muc_hang_hoa_id, phieu_xuat_id, chi_tiet_phieu_xuat_id, nhan_vien_id, loai_giao_dich, so_luong_thay_doi, thoi_gian, tham_chieu, ghi_chu)
SELECT CONCAT('LS-XK-TS-', s.ctpx_id), p.kho_id, s.hang_id, s.px_id, s.ctpx_id, p.nhan_vien_tao_id, 'XUAT', -(s.so_luong - 1), p.xac_nhan_luc, p.ma_phieu_xuat, 'Xuất lắp đặt vào phòng'
FROM _vh_ts s JOIN phieu_xuat p ON p.id = s.px_id;
INSERT IGNORE INTO tai_san_ca_the (ma_tai_san, danh_muc_hang_hoa_id, chi_tiet_phieu_nhap_id, phong_id, kho_id, so_serial, ngay_mua, gia_mua, han_bao_hanh,
                                   tinh_trang, trang_thai_su_dung, vi_tri_khac, ghi_chu, created_at, updated_at)
SELECT CONCAT('LS-TS-', YEAR(s.ngay), '-', s.ma, '-', u.n + 1), s.hang_id, s.ctpn_id,
       IF(u.n = s.so_luong - 1, NULL, (SELECT p.id FROM (SELECT id, ROW_NUMBER() OVER (ORDER BY id) - 1 AS stt FROM phong) p
                                       WHERE p.stt = (u.n * 5 + s.n + s.id) % (SELECT COUNT(*) FROM phong))),
       IF(u.n = s.so_luong - 1, (SELECT id FROM kho WHERE ma_kho = 'KHO_CHINH'), NULL),
       CONCAT(LEFT(s.ma, 3), '-', YEAR(s.ngay), '-', LPAD(s.id * 10 + u.n, 5, '0')), DATE(s.ngay), s.don_gia,
       DATE_ADD(DATE(s.ngay), INTERVAL s.bao_hanh MONTH),
       IF(u.n = 1 AND s.n < 12, 'BAO_TRI', 'TOT'),
       IF(u.n = s.so_luong - 1, 'TRONG_KHO', IF(u.n = 1 AND s.n < 12, 'BAO_TRI', 'DANG_SU_DUNG')),
       NULL, IF(u.n = 1 AND s.n < 12, 'Hỏng sau thời gian sử dụng, chờ thay linh kiện', NULL), s.ngay, s.ngay
FROM _vh_ts s JOIN _vh_num u ON u.n < s.so_luong;

-- VietQR: lệnh thanh toán hóa đơn / đặt cọc qua QR (đa số đã thanh toán, một ít hết hạn / khách hủy rồi trả cách khác)
INSERT IGNORE INTO vietqr_payment_order (order_id, hoa_don_phong_id, so_tien, noi_dung, qr_code, qr_data_url, trang_thai, ma_giao_dich,
                                         transaction_date_time, ghi_chu, tai_khoan_tao_id, created_at, updated_at, paid_at)
SELECT CONCAT('VQR-HD-', h.id), h.id, t.so_tien, CONCAT('TT ', h.ma_hoa_don), CONCAT('00020101021238570010A000000727012700069704360113LS', h.id, '5303704540', CAST(t.so_tien AS UNSIGNED)),
       '', 'PAID', t.ma_giao_dich, DATE_FORMAT(t.thoi_gian_thanh_toan + INTERVAL 7 HOUR, '%Y-%m-%d %H:%i:%s'), NULL, nv.tai_khoan_id,
       t.thoi_gian_thanh_toan - INTERVAL 4 MINUTE, t.thoi_gian_thanh_toan, t.thoi_gian_thanh_toan
FROM thanh_toan_hoa_don_phong t JOIN hoa_don_phong h ON h.id = t.hoa_don_phong_id JOIN phuong_thuc_thanh_toan pt ON pt.id = t.phuong_thuc_id
LEFT JOIN nhan_vien nv ON nv.id = t.nhan_vien_thu_id
WHERE t.ma_thanh_toan LIKE 'TT-HD-LS-%' AND pt.ma_phuong_thuc = 'VIETQR'
  AND NOT EXISTS (SELECT 1 FROM vietqr_payment_order o WHERE o.order_id = CONCAT('VQR-HD-', h.id));
INSERT IGNORE INTO vietqr_payment_order (order_id, hoa_don_phong_id, so_tien, noi_dung, qr_code, qr_data_url, trang_thai, ma_giao_dich,
                                         transaction_date_time, ghi_chu, tai_khoan_tao_id, created_at, updated_at, paid_at)
SELECT CONCAT('VQR-HDX-', h.id), h.id, t.so_tien, CONCAT('TT ', h.ma_hoa_don), CONCAT('00020101021238570010A000000727012700069704360113LSX', h.id),
       '', IF(h.id % 2 = 0, 'EXPIRED', 'CANCELLED'), NULL, NULL,
       IF(h.id % 2 = 0, 'Quá 15 phút chưa thanh toán', 'Khách đổi sang thanh toán thẻ'), nv.tai_khoan_id,
       t.thoi_gian_thanh_toan - INTERVAL 25 MINUTE, t.thoi_gian_thanh_toan - INTERVAL 8 MINUTE, NULL
FROM thanh_toan_hoa_don_phong t JOIN hoa_don_phong h ON h.id = t.hoa_don_phong_id JOIN phuong_thuc_thanh_toan pt ON pt.id = t.phuong_thuc_id
LEFT JOIN nhan_vien nv ON nv.id = t.nhan_vien_thu_id
WHERE t.ma_thanh_toan LIKE 'TT-HD-LS-%' AND pt.ma_phuong_thuc = 'THE' AND h.id % 25 = 0
  AND NOT EXISTS (SELECT 1 FROM vietqr_payment_order o WHERE o.order_id = CONCAT('VQR-HDX-', h.id));
INSERT IGNORE INTO vietqr_deposit_order (order_id, booking_id, account_id, amount, description, qr_code, qr_data_url, status, transaction_id, created_at, paid_at)
SELECT CONCAT('VQR-COC-', c.id), d.id, d.tai_khoan_tao_id, c.so_tien, CONCAT('Coc ', d.ma_dat_phong),
       CONCAT('00020101021238570010A000000727012700069704360113LSC', c.id), '', 'PAID', c.ma_giao_dich, c.thoi_gian_coc - INTERVAL 3 MINUTE, c.thoi_gian_coc
FROM phieu_coc c JOIN dat_phong d ON d.id = c.dat_phong_id
WHERE c.ma_phieu_coc LIKE 'PC-LS-%' AND c.cong_thanh_toan = 'VietQR' AND d.tai_khoan_tao_id IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM vietqr_deposit_order o WHERE o.order_id = CONCAT('VQR-COC-', c.id));

-- 7. THÔNG BÁO + NHẬT KÝ HỆ THỐNG -----------------------------------------------------------------------------
-- Thông báo trạng thái booking 120 ngày gần nhất gửi cho tài khoản có quyền xem booking + khách (nếu có tài khoản)
INSERT INTO thong_bao (loai_thong_bao, tieu_de, noi_dung, dat_phong_id, check_in_luc, check_out_luc, muc_do, duong_dan, tai_khoan_tao_id, created_at)
SELECT 'BOOKING',
       CONCAT('Đặt phòng ', d.ma_dat_phong, ': ', CASE h.trang_thai_moi WHEN 'BOOKED' THEN 'Đã xác nhận' WHEN 'DANG_O' THEN 'Khách đang ở'
              WHEN 'DA_TRA' THEN 'Đã trả phòng' WHEN 'DA_HUY' THEN 'Đã hủy' WHEN 'NO_SHOW' THEN 'Khách không đến' ELSE h.trang_thai_moi END),
       IFNULL(h.ly_do, ''), d.id, d.du_kien_nhan, d.du_kien_tra,
       IF(h.trang_thai_moi IN ('DA_HUY', 'NO_SHOW'), 'QUAN_TRONG', 'THONG_THUONG'), CONCAT('/bookings/', d.id), h.tai_khoan_thuc_hien_id, h.created_at
FROM lich_su_trang_thai_dat_phong h JOIN dat_phong d ON d.id = h.dat_phong_id
WHERE d.ma_dat_phong LIKE 'LS-%' AND h.created_at >= UTC_TIMESTAMP() - INTERVAL 120 DAY
  AND NOT EXISTS (SELECT 1 FROM thong_bao t WHERE t.dat_phong_id = d.id AND t.created_at = h.created_at AND t.loai_thong_bao = 'BOOKING');
INSERT IGNORE INTO thong_bao_tai_khoan (thong_bao_id, tai_khoan_id, kenh_gui, da_doc, da_doc_luc, trang_thai_gui, gui_luc)
SELECT t.id, r.tk_id, 'APP', IF(t.created_at < UTC_TIMESTAMP() - INTERVAL 2 DAY OR (t.id + r.tk_id) % 3 = 0, 1, 0),
       IF(t.created_at < UTC_TIMESTAMP() - INTERVAL 2 DAY OR (t.id + r.tk_id) % 3 = 0, t.created_at + INTERVAL 20 + (t.id + r.tk_id) % 300 MINUTE, NULL),
       'DA_GUI', t.created_at
FROM thong_bao t
JOIN dat_phong d ON d.id = t.dat_phong_id AND d.ma_dat_phong LIKE 'LS-%'
JOIN (SELECT DISTINCT tv.tai_khoan_id AS tk_id FROM tai_khoan_vai_tro tv JOIN tai_khoan tk ON tk.id = tv.tai_khoan_id AND tk.trang_thai = 'HOAT_DONG'
      JOIN vai_tro_quyen vq ON vq.vai_tro_id = tv.vai_tro_id JOIN quyen q ON q.id = vq.quyen_id AND q.ma_quyen = 'BOOKING_READ') r
WHERE t.loai_thong_bao = 'BOOKING';
INSERT IGNORE INTO thong_bao_tai_khoan (thong_bao_id, tai_khoan_id, kenh_gui, da_doc, da_doc_luc, trang_thai_gui, gui_luc)
SELECT t.id, kh.tai_khoan_id, 'APP', IF(t.created_at < UTC_TIMESTAMP() - INTERVAL 3 DAY, 1, 0),
       IF(t.created_at < UTC_TIMESTAMP() - INTERVAL 3 DAY, t.created_at + INTERVAL 2 HOUR, NULL), 'DA_GUI', t.created_at
FROM thong_bao t JOIN dat_phong d ON d.id = t.dat_phong_id AND d.ma_dat_phong LIKE 'LS-%' JOIN khach_hang kh ON kh.id = d.khach_hang_id
WHERE t.loai_thong_bao = 'BOOKING' AND kh.tai_khoan_id IS NOT NULL;
-- Thông báo voucher tặng cho khách có tài khoản
INSERT INTO thong_bao (loai_thong_bao, tieu_de, noi_dung, dat_phong_id, muc_do, duong_dan, tai_khoan_tao_id, created_at)
SELECT 'VOUCHER', CONCAT('Bạn được tặng voucher ', v.ma_voucher),
       CONCAT(IFNULL(v.ly_do, 'Quà tặng từ khách sạn'), '. Hạn dùng đến ', DATE_FORMAT(v.han_dung, '%d/%m/%Y'), '. Xem trong mục Voucher của tôi.'),
       v.dat_phong_nguon_id, 'THONG_THUONG', '/account/vouchers', v.tai_khoan_tang_id, v.ngay_tang
FROM voucher_tang v JOIN khach_hang kh ON kh.id = v.khach_hang_id
WHERE kh.tai_khoan_id IS NOT NULL AND v.ma_voucher NOT LIKE 'LEHOI%'
  AND NOT EXISTS (SELECT 1 FROM thong_bao t WHERE t.loai_thong_bao = 'VOUCHER' AND t.tieu_de = CONCAT('Bạn được tặng voucher ', v.ma_voucher));
INSERT IGNORE INTO thong_bao_tai_khoan (thong_bao_id, tai_khoan_id, kenh_gui, da_doc, da_doc_luc, trang_thai_gui, gui_luc)
SELECT t.id, kh.tai_khoan_id, 'APP', IF(t.created_at < UTC_TIMESTAMP() - INTERVAL 7 DAY, 1, 0),
       IF(t.created_at < UTC_TIMESTAMP() - INTERVAL 7 DAY, t.created_at + INTERVAL 1 DAY, NULL), 'DA_GUI', t.created_at
FROM thong_bao t JOIN voucher_tang v ON t.tieu_de = CONCAT('Bạn được tặng voucher ', v.ma_voucher) JOIN khach_hang kh ON kh.id = v.khach_hang_id
WHERE t.loai_thong_bao = 'VOUCHER' AND kh.tai_khoan_id IS NOT NULL;

-- Nhật ký: đăng nhập đầu ca, tạo booking, cập nhật trạng thái, lập hóa đơn, phiếu nhập / xuất
INSERT INTO nhat_ky_he_thong (tai_khoan_id, hanh_dong, doi_tuong, doi_tuong_id, du_lieu_cu, du_lieu_moi, dia_chi_ip, user_agent, created_at)
SELECT c.tk_id, 'LOGIN', 'tai_khoan', c.tk_id, NULL, NULL, CONCAT('192.168.1.', 20 + c.slot), 'HotelAdmin.WinForms/1.0 (Windows 11)', c.bat_dau + INTERVAL 3 MINUTE
FROM _vh_ca c
WHERE NOT EXISTS (SELECT 1 FROM nhat_ky_he_thong x WHERE x.hanh_dong = 'LOGIN' AND x.tai_khoan_id = c.tk_id AND x.created_at = c.bat_dau + INTERVAL 3 MINUTE);
INSERT INTO nhat_ky_he_thong (tai_khoan_id, hanh_dong, doi_tuong, doi_tuong_id, du_lieu_cu, du_lieu_moi, dia_chi_ip, user_agent, created_at)
SELECT h.tai_khoan_thuc_hien_id, IF(h.trang_thai_cu IS NULL, 'CREATE', 'UPDATE'), 'dat_phong', d.id,
       IF(h.trang_thai_cu IS NULL, NULL, JSON_OBJECT('ma_dat_phong', d.ma_dat_phong, 'trang_thai', h.trang_thai_cu)),
       IF(h.trang_thai_cu IS NULL,
          JSON_OBJECT('ma_dat_phong', d.ma_dat_phong, 'khach_hang_id', d.khach_hang_id, 'kenh_dat', d.kenh_dat, 'trang_thai', 'BOOKED',
                      'du_kien_nhan', DATE_FORMAT(d.du_kien_nhan, '%Y-%m-%dT%H:%i:%s'), 'du_kien_tra', DATE_FORMAT(d.du_kien_tra, '%Y-%m-%dT%H:%i:%s'),
                      'tong_tien_du_kien', d.tong_tien_du_kien),
          JSON_OBJECT('ma_dat_phong', d.ma_dat_phong, 'trang_thai', h.trang_thai_moi)),
       IF(d.kenh_dat = 'WEB' AND h.trang_thai_cu IS NULL, CONCAT('113.161.', d.id % 200, '.', 10 + d.id % 240), '192.168.1.21'),
       IF(d.kenh_dat = 'WEB' AND h.trang_thai_cu IS NULL, 'Mozilla/5.0 (Web khách hàng)', 'HotelAdmin.WinForms/1.0 (Windows 11)'),
       h.created_at
FROM lich_su_trang_thai_dat_phong h JOIN dat_phong d ON d.id = h.dat_phong_id
WHERE d.ma_dat_phong LIKE 'LS-%'
  AND NOT EXISTS (SELECT 1 FROM nhat_ky_he_thong x WHERE x.doi_tuong = 'dat_phong' AND x.doi_tuong_id = CAST(d.id AS CHAR) AND x.created_at = h.created_at);
INSERT INTO nhat_ky_he_thong (tai_khoan_id, hanh_dong, doi_tuong, doi_tuong_id, du_lieu_cu, du_lieu_moi, dia_chi_ip, user_agent, created_at)
SELECT nv.tai_khoan_id, 'CREATE', 'hoa_don_phong', h.id, NULL,
       JSON_OBJECT('ma_hoa_don', h.ma_hoa_don, 'dat_phong_id', h.dat_phong_id, 'tien_phong', h.tien_phong, 'tien_thue', h.tien_thue, 'tong_tien', h.tong_tien, 'trang_thai', h.trang_thai),
       '192.168.1.21', 'HotelAdmin.WinForms/1.0 (Windows 11)', h.ngay_lap
FROM hoa_don_phong h JOIN nhan_vien nv ON nv.id = h.nhan_vien_lap_id
WHERE h.ma_hoa_don LIKE 'HD-LS-%'
  AND NOT EXISTS (SELECT 1 FROM nhat_ky_he_thong x WHERE x.doi_tuong = 'hoa_don_phong' AND x.doi_tuong_id = CAST(h.id AS CHAR));
INSERT INTO nhat_ky_he_thong (tai_khoan_id, hanh_dong, doi_tuong, doi_tuong_id, du_lieu_cu, du_lieu_moi, dia_chi_ip, user_agent, created_at)
SELECT nv.tai_khoan_id, 'CREATE', 'hoa_don_dich_vu', h.id, NULL,
       JSON_OBJECT('ma_hoa_don', h.ma_hoa_don, 'dat_phong_id', h.dat_phong_id, 'tong_tien', h.tong_tien, 'trang_thai', h.trang_thai),
       '192.168.1.30', 'HotelAdmin.WinForms/1.0 (Windows 11)', h.ngay_lap
FROM hoa_don_dich_vu h JOIN nhan_vien nv ON nv.id = h.nhan_vien_lap_id
WHERE h.ma_hoa_don LIKE 'HDV-LS-%'
  AND NOT EXISTS (SELECT 1 FROM nhat_ky_he_thong x WHERE x.doi_tuong = 'hoa_don_dich_vu' AND x.doi_tuong_id = CAST(h.id AS CHAR));
INSERT INTO nhat_ky_he_thong (tai_khoan_id, hanh_dong, doi_tuong, doi_tuong_id, du_lieu_cu, du_lieu_moi, dia_chi_ip, user_agent, created_at)
SELECT nv.tai_khoan_id, 'CREATE', 'phieu_nhap', p.id, NULL,
       JSON_OBJECT('ma_phieu_nhap', p.ma_phieu_nhap, 'tong_thanh_toan', p.tong_thanh_toan, 'trang_thai', 'NHAP'),
       '192.168.1.40', 'HotelAdmin.WinForms/1.0 (Windows 11)', p.ngay_nhap
FROM phieu_nhap p JOIN nhan_vien nv ON nv.id = p.nhan_vien_tao_id
WHERE p.ma_phieu_nhap LIKE 'LS-PN-%'
  AND NOT EXISTS (SELECT 1 FROM nhat_ky_he_thong x WHERE x.doi_tuong = 'phieu_nhap' AND x.doi_tuong_id = CAST(p.id AS CHAR) AND x.hanh_dong = 'CREATE');
INSERT INTO nhat_ky_he_thong (tai_khoan_id, hanh_dong, doi_tuong, doi_tuong_id, du_lieu_cu, du_lieu_moi, dia_chi_ip, user_agent, created_at)
SELECT nv.tai_khoan_id, 'UPDATE', 'phieu_nhap', p.id, JSON_OBJECT('ma_phieu_nhap', p.ma_phieu_nhap, 'trang_thai', 'NHAP'),
       JSON_OBJECT('ma_phieu_nhap', p.ma_phieu_nhap, 'trang_thai', 'DA_XAC_NHAN'),
       '192.168.1.11', 'HotelAdmin.WinForms/1.0 (Windows 11)', p.xac_nhan_luc
FROM phieu_nhap p JOIN nhan_vien nv ON nv.id = p.nhan_vien_xac_nhan_id
WHERE p.ma_phieu_nhap LIKE 'LS-PN-%'
  AND NOT EXISTS (SELECT 1 FROM nhat_ky_he_thong x WHERE x.doi_tuong = 'phieu_nhap' AND x.doi_tuong_id = CAST(p.id AS CHAR) AND x.hanh_dong = 'UPDATE');

-- Lần đăng nhập cuối của tài khoản nhân viên = ca gần nhất
UPDATE tai_khoan tk
JOIN (SELECT tk_id, MAX(bat_dau) AS lan_cuoi FROM _vh_ca GROUP BY tk_id) c ON c.tk_id = tk.id
SET tk.lan_dang_nhap_cuoi = c.lan_cuoi + INTERVAL 3 MINUTE
WHERE tk.id > 0 AND (tk.lan_dang_nhap_cuoi IS NULL OR tk.lan_dang_nhap_cuoi < c.lan_cuoi);

DROP TABLE IF EXISTS _vh_digit, _vh_num, _vh_nv, _vh_slot, _vh_ca, _vh_hk_slot, _vh_ten, _vh_item, _vh_th, _vh_line, _vh_asset, _vh_ts;
SET SQL_SAFE_UPDATES = 1;
