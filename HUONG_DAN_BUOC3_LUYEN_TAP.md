# Bước 3 – Công cụ luyện viết lại + bản đồ code cập nhật

Gói này KHÔNG đổi code của đồ án. Chỉ thêm công cụ ôn tập và cập nhật 1 file tài liệu.

## Chép vào đồ án
| File trong zip | Chép vào | Ghi chú |
| --- | --- | --- |
| `tools/LuyenTap/Program.cs` | `tools/LuyenTap/Program.cs` (thư mục mới) | công cụ luyện |
| `tools/LuyenTap/LuyenTap.csproj` | `tools/LuyenTap/LuyenTap.csproj` | net9.0, không dùng gói NuGet |
| `tools/LuyenTap/.gitignore` | `tools/LuyenTap/.gitignore` | bỏ qua bin/, obj/, .backup/ |
| `docs/BAN_DO_CODE_BAO_CAO.md` | đè lên file cùng tên | thêm lớp DAL (mục 2.1b), mã đoạn code (mục 6), công cụ luyện (mục 7), sửa công thức Tổng chi / Doanh thu theo phương án A |

KHÔNG thêm `tools/LuyenTap` vào HeThongQuanLyKhachSan.sln (để build đồ án không bị ảnh hưởng).

## Dùng
Mở terminal ở thư mục gốc đồ án (chỗ có HeThongQuanLyKhachSan.sln):

    dotnet run --project tools/LuyenTap -- ds DT        (liệt kê đoạn của báo cáo Doanh thu)
    dotnet run --project tools/LuyenTap -- xoa          (xóa ngẫu nhiên 1 đoạn)
    dotnet run --project tools/LuyenTap -- xoa DT-B4    (xóa đúng đoạn [DT-B4])
    dotnet run --project tools/LuyenTap -- kiemtra      (chấm %)
    dotnet run --project tools/LuyenTap -- dapan        (xem đáp án)
    dotnet run --project tools/LuyenTap -- khoiphuc     (trả code gốc – luôn chạy khi luyện xong)

Viết code giữa 2 dòng `// >>> VIẾT LẠI ĐOẠN [..]` và `// <<< HẾT ĐOẠN [..]`, đừng xóa 2 dòng này.
Có 236 đoạn (cần đã chép Bước 1 và Bước 2; thiếu Bước 2 thì chỉ có đoạn BLL/DAL).

Lưu ý: trước khi nộp / bảo vệ, chạy `khoiphuc` nếu còn đang luyện dở (hoặc kiểm tra không còn file tools/LuyenTap/.backup/dang_luyen.json).
