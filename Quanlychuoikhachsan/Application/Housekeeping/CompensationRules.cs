using Quanlychuoikhachsan.Domain.Entities;

namespace Quanlychuoikhachsan.Application.Housekeeping;

/// <summary>
/// Số tiền bồi thường tính cho khách của một sự cố do khách gây ra (dùng chung cho hóa đơn, xem trước trả phòng và
/// kiểm tra khi sửa sự cố – trước đây công thức lặp ở 4 chỗ).
///  - Sự cố ĐÃ XỬ LÝ XONG: lấy chi phí thực tế, kể cả 0 (0 = miễn bồi thường cho khách).
///  - Chưa xử lý xong: có chi phí thực tế thì lấy, chưa có thì tạm tính theo chi phí dự kiến.
/// </summary>
public static class CompensationRules
{
    public const string Resolved = "DA_XU_LY";

    public static decimal Amount(TinhTrangPhong c) => Amount(c.TrangThaiXuLy, c.ChiPhiThucTe, c.ChiPhiDuKien);

    public static decimal Amount(string? status, decimal actualCost, decimal estimatedCost)
        => status == Resolved ? actualCost : actualCost > 0 ? actualCost : estimatedCost;
}
