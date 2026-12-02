-- Dữ liệu mẫu mục Khuyến mãi (chạy sau seed_bo_sung.sql). Chạy lại nhiều lần không tạo trùng.
-- Đợt "Lễ hội cuối năm" có đủ 3 hình thức + quà tặng; "Khách mới" chỉ có voucher; "Ưu đãi giữa tuần" (dữ liệu cũ) chỉ có ưu đãi.

-- Chính sách giảm giá có sẵn trong dữ liệu mẫu là ưu đãi khách chọn.
UPDATE chinh_sach_gia SET loai_khuyen_mai = 'UU_DAI' WHERE ma_chinh_sach = 'UD_GIUA_TUAN' AND loai_khuyen_mai IS NULL;

-- ---------------- Đợt "Lễ hội cuối năm" ----------------
INSERT INTO dot_khuyen_mai (ma_dot, ten_dot, tu_ngay, den_ngay, thu_ap_dung, muc_uu_tien, mo_ta, trang_thai)
SELECT 'LEHOI', 'Lễ hội cuối năm', UTC_DATE(), DATE_ADD(UTC_DATE(), INTERVAL 90 DAY), '1,2,3,4,5,6,7', 20,
       'Giảm đến 20%, tặng ăn sáng; đoàn từ 3 phòng được thêm spa, giặt ủi và đưa đón sân bay.', 'HOAT_DONG'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM dot_khuyen_mai WHERE ma_dot = 'LEHOI');

INSERT INTO chinh_sach_gia (ma_chinh_sach, ten_chinh_sach, tu_ngay, den_ngay, muc_uu_tien, mo_ta, trang_thai, loai_khuyen_mai,
                            ma_voucher, so_phong_toi_thieu, so_luot_toi_da, dot_khuyen_mai_id, voucher_tang_khi_o_tu_dem, han_voucher_tang_ngay)
SELECT x.ma, x.ten, d.tu_ngay, d.den_ngay, d.muc_uu_tien, d.mo_ta, 'HOAT_DONG', x.loai, x.voucher, x.min_phong, x.luot, d.id, x.tang_dem, x.han
FROM dot_khuyen_mai d
JOIN (SELECT 'LEHOI_UD' AS ma, 'Lễ hội cuối năm · Ưu đãi' AS ten, 'UU_DAI' AS loai, NULL AS voucher, NULL AS min_phong, NULL AS luot, NULL AS tang_dem, NULL AS han
      UNION ALL SELECT 'LEHOI_VC', 'Lễ hội cuối năm · Voucher', 'VOUCHER', 'LEHOI20', NULL, 100, 3, 90
      UNION ALL SELECT 'LEHOI_DN', 'Lễ hội cuối năm · Đơn nhóm', 'DON_NHOM', NULL, 3, NULL, NULL, NULL) x
WHERE d.ma_dot = 'LEHOI' AND NOT EXISTS (SELECT 1 FROM chinh_sach_gia c WHERE c.ma_chinh_sach = x.ma);

INSERT IGNORE INTO chinh_sach_gia_thu (chinh_sach_gia_id, thu)
SELECT c.id, t.thu FROM chinh_sach_gia c
JOIN (SELECT 1 AS thu UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7) t
WHERE c.ma_chinh_sach IN ('LEHOI_UD', 'LEHOI_VC', 'LEHOI_DN');

INSERT INTO chi_tiet_chinh_sach_gia (chinh_sach_gia_id, loai_phong_id, kieu_dieu_chinh, gia_tri)
SELECT c.id, l.id, 'GIAM_%', CASE c.ma_chinh_sach WHEN 'LEHOI_UD' THEN 10 WHEN 'LEHOI_VC' THEN 20 ELSE 15 END
FROM chinh_sach_gia c JOIN loai_phong l ON l.trang_thai = 'HOAT_DONG'
WHERE c.ma_chinh_sach IN ('LEHOI_UD', 'LEHOI_VC', 'LEHOI_DN')
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_chinh_sach_gia d WHERE d.chinh_sach_gia_id = c.id AND d.loai_phong_id = l.id);

-- Quà tặng: ưu đãi tặng ăn sáng; đơn nhóm tặng ăn sáng, spa, giặt ủi (tối đa 3 kg/lần), đưa đón (1 đón + 1 tiễn).
INSERT INTO qua_tang_khuyen_mai (chinh_sach_gia_id, dich_vu_id, cach_tinh, so_luong, toi_da_moi_lan)
SELECT c.id, s.id, g.cach_tinh, g.so_luong, g.toi_da
FROM (SELECT 'LEHOI_UD' AS ma, 'AN_SANG' AS dv, 'MOI_KHACH_MOI_DEM' AS cach_tinh, 1 AS so_luong, NULL AS toi_da
      UNION ALL SELECT 'LEHOI_DN', 'AN_SANG', 'MOI_KHACH_MOI_DEM', 1, NULL
      UNION ALL SELECT 'LEHOI_DN', 'SPA_60', 'MOI_KHACH_MOI_DEM', 1, NULL
      UNION ALL SELECT 'LEHOI_DN', 'GIAT_UI', 'MOI_PHONG_MOI_DEM', 1, 3
      UNION ALL SELECT 'LEHOI_DN', 'DUA_DON', 'MOI_BOOKING', 2, NULL) g
JOIN chinh_sach_gia c ON c.ma_chinh_sach = g.ma
JOIN dich_vu s ON s.ma_dich_vu = g.dv
WHERE NOT EXISTS (SELECT 1 FROM qua_tang_khuyen_mai q WHERE q.chinh_sach_gia_id = c.id AND q.dich_vu_id = s.id);

-- ---------------- Đợt "Khách mới": voucher CHAOMUNG200 giảm 200.000đ mỗi đêm, tối đa 50 lượt ----------------
INSERT INTO dot_khuyen_mai (ma_dot, ten_dot, tu_ngay, den_ngay, thu_ap_dung, muc_uu_tien, mo_ta, trang_thai)
SELECT 'KHACHMOI', 'Chào mừng khách mới', UTC_DATE(), DATE_ADD(UTC_DATE(), INTERVAL 90 DAY), '1,2,3,4,5,6,7', 15,
       'Nhập mã CHAOMUNG200 khi đặt phòng: giảm 200.000đ mỗi đêm.', 'HOAT_DONG'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM dot_khuyen_mai WHERE ma_dot = 'KHACHMOI');

-- Voucher cũ cùng mã (nếu CSDL đã chạy bản trước) chuyển vào đợt này thay vì tạo trùng mã.
SET @km_khachmoi = (SELECT id FROM dot_khuyen_mai WHERE ma_dot = 'KHACHMOI');
SET @km_khachmoi_has_voucher = (SELECT COUNT(*) > 0 FROM chinh_sach_gia WHERE loai_khuyen_mai = 'VOUCHER' AND dot_khuyen_mai_id = @km_khachmoi);
UPDATE chinh_sach_gia
SET dot_khuyen_mai_id = @km_khachmoi
WHERE ma_voucher = 'CHAOMUNG200' AND loai_khuyen_mai = 'VOUCHER' AND @km_khachmoi_has_voucher = 0
  AND (dot_khuyen_mai_id IS NULL OR dot_khuyen_mai_id <> @km_khachmoi);
DELETE FROM dot_khuyen_mai WHERE ma_dot = 'KM_VC_CHAOMUNG'
  AND NOT EXISTS (SELECT 1 FROM chinh_sach_gia c WHERE c.dot_khuyen_mai_id = dot_khuyen_mai.id);

INSERT INTO chinh_sach_gia (ma_chinh_sach, ten_chinh_sach, tu_ngay, den_ngay, muc_uu_tien, mo_ta, trang_thai, loai_khuyen_mai, ma_voucher, so_luot_toi_da, dot_khuyen_mai_id)
SELECT 'KM_VC_CHAOMUNG', 'Chào mừng khách mới · Voucher', d.tu_ngay, d.den_ngay, d.muc_uu_tien, d.mo_ta, 'HOAT_DONG', 'VOUCHER', 'CHAOMUNG200', 50, d.id
FROM dot_khuyen_mai d
WHERE d.ma_dot = 'KHACHMOI' AND NOT EXISTS (SELECT 1 FROM chinh_sach_gia WHERE ma_chinh_sach = 'KM_VC_CHAOMUNG' OR ma_voucher = 'CHAOMUNG200');

INSERT IGNORE INTO chinh_sach_gia_thu (chinh_sach_gia_id, thu)
SELECT c.id, t.thu FROM chinh_sach_gia c
JOIN (SELECT 1 AS thu UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7) t
WHERE c.ma_chinh_sach = 'KM_VC_CHAOMUNG';

INSERT INTO chi_tiet_chinh_sach_gia (chinh_sach_gia_id, loai_phong_id, kieu_dieu_chinh, gia_tri)
SELECT c.id, l.id, 'GIAM_TIEN', 200000 FROM chinh_sach_gia c JOIN loai_phong l ON l.trang_thai = 'HOAT_DONG'
WHERE c.ma_chinh_sach = 'KM_VC_CHAOMUNG'
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_chinh_sach_gia d WHERE d.chinh_sach_gia_id = c.id AND d.loai_phong_id = l.id);

-- ---------------- Khuyến mãi lẻ còn lại (vd "Ưu đãi giữa tuần"): mỗi cái thành một đợt riêng ----------------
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
