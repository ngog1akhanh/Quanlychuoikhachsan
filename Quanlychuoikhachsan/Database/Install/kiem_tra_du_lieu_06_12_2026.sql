-- ============================================================
-- KIỂM TRA DỮ LIỆU SAU KHI CÀI hotel_management_full.sql (bản 06/12/2026 tối) – test case DB-09, DB-10.
-- Chạy trong MySQL Workbench (Execute all). Mỗi dòng kết quả có cột so_loi: TẤT CẢ phải bằng 0.
-- Chỉ đọc dữ liệu, không sửa gì.
-- ============================================================
USE hotel_management;

SELECT 'A1-1 Số khách ở đầu booking khác tổng các phòng' AS kiem_tra, COUNT(*) AS so_loi
FROM dat_phong d JOIN (SELECT dat_phong_id, SUM(so_nguoi_lon) nl, SUM(so_tre_em) te FROM chi_tiet_dat_phong GROUP BY dat_phong_id) x ON x.dat_phong_id = d.id
WHERE d.so_nguoi_lon <> x.nl OR d.so_tre_em <> x.te
UNION ALL
SELECT 'A1-2 Booking Đã hủy nhưng lịch sử cuối không phải DA_HUY', COUNT(*)
FROM dat_phong d WHERE d.trang_thai = 'DA_HUY'
  AND (SELECT h.trang_thai_moi FROM lich_su_trang_thai_dat_phong h WHERE h.dat_phong_id = d.id ORDER BY h.created_at DESC, h.id DESC LIMIT 1) <> 'DA_HUY'
UNION ALL
SELECT 'A1-2 Hủy trước cả lúc đặt phòng', COUNT(*)
FROM lich_su_trang_thai_dat_phong h JOIN dat_phong d ON d.id = h.dat_phong_id WHERE h.trang_thai_moi = 'DA_HUY' AND h.created_at < d.ngay_dat
UNION ALL
SELECT 'A1-4 Booking thiếu giá từng đêm (trừ HOLD / hết hạn giữ chỗ)', COUNT(*)
FROM dat_phong d WHERE d.trang_thai NOT IN ('HOLD', 'HET_HAN')
  AND NOT EXISTS (SELECT 1 FROM gia_dem_dat_phong g JOIN chi_tiet_dat_phong c ON c.id = g.chi_tiet_dat_phong_id WHERE c.dat_phong_id = d.id)
UNION ALL
SELECT 'A1-4 Booking thiếu lịch sử trạng thái', COUNT(*)
FROM dat_phong d WHERE NOT EXISTS (SELECT 1 FROM lich_su_trang_thai_dat_phong h WHERE h.dat_phong_id = d.id)
UNION ALL
SELECT 'A1-5 Phòng đã trả thiếu khách lưu trú đại diện', COUNT(*)
FROM chi_tiet_dat_phong ct WHERE ct.trang_thai = 'DA_TRA'
  AND NOT EXISTS (SELECT 1 FROM khach_luu_tru k WHERE k.chi_tiet_dat_phong_id = ct.id AND k.la_khach_dai_dien = 1)
UNION ALL
SELECT 'A1-5 Phòng đã trả thiếu công việc dọn trả phòng', COUNT(*)
FROM chi_tiet_dat_phong ct WHERE ct.trang_thai = 'DA_TRA'
  AND NOT EXISTS (SELECT 1 FROM cong_viec_buong_phong c WHERE c.dat_phong_id = ct.dat_phong_id AND c.phong_id = ct.phong_id AND c.loai_cong_viec = 'DON_CHECKOUT')
UNION ALL
SELECT 'A1-6 Booking đã trả phòng không có hóa đơn phòng', COUNT(*)
FROM dat_phong d WHERE d.trang_thai = 'DA_TRA' AND NOT EXISTS (SELECT 1 FROM hoa_don_phong h WHERE h.dat_phong_id = d.id)
UNION ALL
SELECT 'A1-6 Cọc của booking đã trả phòng chưa trừ vào hóa đơn', COUNT(*)
FROM phieu_coc c JOIN dat_phong d ON d.id = c.dat_phong_id
WHERE d.trang_thai = 'DA_TRA' AND c.trang_thai = 'DA_THANH_TOAN' AND NOT EXISTS (SELECT 1 FROM ap_dung_coc_hoa_don a WHERE a.phieu_coc_id = c.id)
UNION ALL
SELECT 'A1-7 Voucher tặng được dùng cho booking đặt trước ngày tặng', COUNT(*)
FROM dat_phong d JOIN voucher_tang v ON v.id = d.voucher_tang_id WHERE d.ngay_dat < v.ngay_tang
UNION ALL
SELECT 'A1-9 Tiền hoàn khi hủy khác chính sách hủy (≥48h 100%, ≥24h 50%)', COUNT(*)
FROM yeu_cau_huy_dat_phong y JOIN dat_phong d ON d.id = y.dat_phong_id JOIN phieu_coc c ON c.dat_phong_id = d.id
WHERE y.trang_thai = 'DA_DUYET' AND d.chinh_sach_huy_id IS NOT NULL
  AND y.so_tien_hoan_duyet <> ROUND(c.so_tien * IFNULL((SELECT x.phan_tram_hoan FROM chi_tiet_chinh_sach_huy x
        WHERE x.chinh_sach_huy_id = d.chinh_sach_huy_id AND x.so_gio_truoc_toi_thieu <= TIMESTAMPDIFF(HOUR, y.thoi_gian_yeu_cau, d.du_kien_nhan)
        ORDER BY x.so_gio_truoc_toi_thieu DESC LIMIT 1), 0) / 100, 0)
UNION ALL
SELECT 'A2-11 Phiếu nhập: tổng thanh toán ≠ tiền hàng − chiết khấu + thuế', COUNT(*)
FROM phieu_nhap WHERE tong_thanh_toan <> tong_tien_hang - chiet_khau + tien_thue
UNION ALL
SELECT 'A2-14 Phòng Cần dọn / Đang dọn không có công việc đang mở', COUNT(*)
FROM phong p WHERE p.trang_thai IN ('CAN_DON', 'DANG_DON')
  AND NOT EXISTS (SELECT 1 FROM cong_viec_buong_phong c WHERE c.phong_id = p.id AND c.loai_cong_viec <> 'KIEM_TRA' AND c.trang_thai NOT IN ('HOAN_THANH', 'DA_HUY'))
UNION ALL
SELECT 'A2-16 Cọc phương thức VietQR nhưng cổng MANUAL', COUNT(*)
FROM phieu_coc c JOIN phuong_thuc_thanh_toan p ON p.id = c.phuong_thuc_id WHERE p.ma_phuong_thuc = 'VIETQR' AND c.cong_thanh_toan = 'MANUAL'
UNION ALL
SELECT 'A2-17 Cổng thanh toán viết khác "VietQR" / "MANUAL"', COUNT(*)
FROM (SELECT cong_thanh_toan g FROM phieu_coc UNION ALL SELECT cong_thanh_toan FROM thanh_toan_hoa_don_phong) x
WHERE x.g IS NOT NULL AND BINARY x.g NOT IN (BINARY 'VietQR', BINARY 'MANUAL')
UNION ALL
SELECT 'A2-18 Cọc VietQR không có đơn cọc VietQR', COUNT(*)
FROM phieu_coc c WHERE c.cong_thanh_toan = 'VietQR' AND NOT EXISTS (SELECT 1 FROM vietqr_deposit_order o WHERE o.booking_id = c.dat_phong_id)
UNION ALL
SELECT 'A2-13 Trạng thái lô hàng sai so với hạn dùng', COUNT(*)
FROM lo_hang WHERE han_su_dung IS NOT NULL AND trang_thai IN ('CON_HAN', 'SAP_HET_HAN', 'HET_HAN')
  AND trang_thai <> CASE WHEN han_su_dung < DATE(UTC_TIMESTAMP() + INTERVAL 7 HOUR) THEN 'HET_HAN'
                         WHEN han_su_dung <= DATE(UTC_TIMESTAMP() + INTERVAL 7 HOUR) + INTERVAL 7 DAY THEN 'SAP_HET_HAN' ELSE 'CON_HAN' END
UNION ALL
SELECT 'O-07 Hồ sơ khách tạo sau lần đặt phòng đầu tiên', COUNT(*)
FROM khach_hang kh WHERE kh.created_at > (SELECT MIN(d.ngay_dat) FROM dat_phong d WHERE d.khach_hang_id = kh.id)
UNION ALL
SELECT 'A2-22 Quyền chưa có tên tiếng Việt', COUNT(*) FROM quyen WHERE ten_quyen = ma_quyen
UNION ALL
SELECT 'B1-7 Còn dữ liệu seed TK-*', COUNT(*) FROM dat_phong WHERE ma_dat_phong LIKE 'TK-%'
UNION ALL
SELECT 'Kiểm tra cũ: phòng bị đặt trùng ngày', COUNT(*) FROM (SELECT phong_id, ngay_luu_tru FROM khoa_lich_phong GROUP BY phong_id, ngay_luu_tru HAVING COUNT(*) > 1) x
UNION ALL
SELECT 'Kiểm tra cũ: hóa đơn đã thanh toán lệch tổng chi tiết', COUNT(*)
FROM hoa_don_phong h WHERE h.trang_thai = 'DA_THANH_TOAN' AND h.tong_tien <> (SELECT SUM(c.thanh_tien) FROM chi_tiet_hoa_don_phong c WHERE c.hoa_don_phong_id = h.id)
UNION ALL
SELECT 'Kiểm tra cũ: tồn kho âm', COUNT(*) FROM (SELECT kho_id, danh_muc_hang_hoa_id FROM giao_dich_kho GROUP BY kho_id, danh_muc_hang_hoa_id HAVING SUM(so_luong_thay_doi) < 0) x;

-- DB-10: phân bố mức hoàn cọc của các booking hủy trong dữ liệu lịch sử (phải có đủ 3 mức 100% / 50% / 0%).
SELECT CONCAT(ROUND(100 * y.so_tien_hoan_duyet / c.so_tien), '%') AS muc_hoan, COUNT(*) AS so_booking
FROM yeu_cau_huy_dat_phong y JOIN phieu_coc c ON c.dat_phong_id = y.dat_phong_id
WHERE y.ma_yeu_cau LIKE 'YCH-LS-%'
GROUP BY muc_hoan ORDER BY muc_hoan DESC;
