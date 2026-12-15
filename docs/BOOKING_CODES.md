# Mã và thứ tự booking

- Danh sách lễ tân mặc định sắp theo ngày giờ nhận phòng giảm dần, cùng thời điểm thì theo ID giảm dần; bấm tiêu đề Nhận để đảo tăng/giảm và trở về trang 1. Query arrivalDescending mặc định true, sắp xếp trên API trước phân trang.
- Cột Nhận/Trả hiện ngày/tháng/năm và giờ. Mã có chiều rộng tối thiểu để dễ đọc.
- Booking mới dùng `DP-` + ID database, tối thiểu 4 chữ số: DP-0001, DP-0123, DP-10000. Không reset theo ngày/năm, không cắt số khi vượt 9999. ID có thể có khoảng trống do giao dịch rollback.
- Mã GUID tạm chỉ tồn tại trong giao dịch tạo booking; API trả về mã DP- sau khi commit. Cả web và quầy dùng dịch vụ chung.
- Database cũ còn mã booking dạng khác: cài lại bằng `Database/Install/hotel_management_full.sql` (khối `seed_ma_dat_phong_dp.sql` ở cuối file đã chuyển toàn bộ mã sang DP-/HD-/HDV-/KH-). Liên kết cọc/hóa đơn/lịch lưu trú vẫn theo ID.
- Thông báo hoặc chứng từ văn bản đã phát hành có thể còn mã cũ, cần dùng bản đối chiếu. Không thay mã tham chiếu giao dịch ngân hàng.
- Không chạy lại riêng một khối seed trên database đã cài: các khối seed nhận diện dữ liệu bằng mã DEMO/TK, mà mã này đã được đổi ở cuối file.
