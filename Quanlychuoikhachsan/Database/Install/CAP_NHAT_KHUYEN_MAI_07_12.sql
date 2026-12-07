-- Cập nhật database ĐANG CHẠY (07/12/2026) – chạy một lần trong MySQL Workbench, chạy lại vẫn an toàn.
-- Bỏ thẻ ưu đãi viết tay "Giảm 10% đêm thứ Hai – thứ Năm" ở bảng noi_dung_web: trùng với đợt khuyến mãi thật
-- "Ưu đãi giữa tuần" (UD_GIUA_TUAN) và vẫn hiện trên web khi đợt đã tắt / hết hạn.
-- Database cài mới từ hotel_management_full.sql đã có sẵn thay đổi này.
DELETE FROM noi_dung_web WHERE loai = 'UU_DAI' AND tieu_de = 'Giảm 10% đêm thứ Hai – thứ Năm';
