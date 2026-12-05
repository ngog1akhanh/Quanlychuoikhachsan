namespace Quanlychuoikhachsan.Application.Common;

/// <summary>
/// Sinh mã khách hàng ngắn, dễ đọc: "KH" + 8 ký tự in hoa (vd KH4A8D7C2A).
/// 06/12/2026: trước đây dùng cả GUID cắt 30 ký tự ("KH4a8d7c2ad1d24cf6b1a55910c4f6") – quá dài, khác kiểu mã mẫu KHDEMO01.
/// 8 ký tự hex ≈ 4,3 tỷ giá trị; cột ma_khach_hang có ràng buộc UNIQUE nên trùng (rất hiếm) sẽ báo lỗi thay vì ghi đè.
/// </summary>
public static class CustomerCode
{
    public static string New() => "KH" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
}
