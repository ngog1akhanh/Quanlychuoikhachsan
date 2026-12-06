namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>
/// Các mã trạng thái dùng trong báo cáo (giá trị lưu trong cột trang_thai của database).
/// Gom vào một chỗ để code báo cáo dễ đọc: viết ReportStatus.InvoiceCancelled thay cho chuỗi "DA_HUY".
/// </summary>
public static class ReportStatus
{
    // ---- Hóa đơn phòng / hóa đơn dịch vụ ----
    /// <summary>Hóa đơn nháp – chưa lập chính thức, KHÔNG tính doanh thu.</summary>
    public const string InvoiceDraft = "NHAP";
    /// <summary>Hóa đơn đã hủy – KHÔNG tính doanh thu.</summary>
    public const string InvoiceCancelled = "DA_HUY";
    /// <summary>Hóa đơn đã thanh toán đủ.</summary>
    public const string InvoicePaid = "DA_THANH_TOAN";

    // ---- Thanh toán / hoàn tiền / cọc ----
    /// <summary>Giao dịch thanh toán hoặc phiếu hoàn tiền thành công.</summary>
    public const string PaymentSuccess = "THANH_CONG";
    /// <summary>Phiếu cọc đã thanh toán.</summary>
    public const string DepositPaid = "DA_THANH_TOAN";
    /// <summary>Phiếu hoàn tiền đã hủy (không chi) – không trừ vào cọc giữ.</summary>
    public const string RefundCancelled = "DA_HUY";

    // ---- Đặt phòng / chi tiết đặt phòng ----
    /// <summary>Đặt phòng đã xác nhận, khách chưa đến.</summary>
    public const string BookingBooked = "BOOKED";
    /// <summary>Khách đang ở.</summary>
    public const string StayInHouse = "DANG_O";
    /// <summary>Khách đã trả phòng.</summary>
    public const string StayCheckedOut = "DA_TRA";
    /// <summary>Đặt phòng đã hủy – phần cọc không hoàn là phí hủy (doanh thu).</summary>
    public const string BookingCancelled = "DA_HUY";
    /// <summary>Khách không đến – cọc được giữ theo chính sách (doanh thu).</summary>
    public const string BookingNoShow = "NO_SHOW";
    /// <summary>Yêu cầu hủy đặt phòng đang chờ duyệt.</summary>
    public const string CancellationPending = "CHO_DUYET";

    // ---- Phòng, dịch vụ, kho ----
    /// <summary>Phòng ngừng sử dụng – không tính vào số phòng sẵn có.</summary>
    public const string RoomOutOfService = "NGUNG_SU_DUNG";
    /// <summary>Lượt sử dụng dịch vụ đã phục vụ xong.</summary>
    public const string ServiceDone = "HOAN_THANH";
    /// <summary>Phiếu nhập hàng đã xác nhận (hàng đã vào kho).</summary>
    public const string PurchaseConfirmed = "DA_XAC_NHAN";

    // ---- Loại dòng / loại sản phẩm / mã đợt ----
    /// <summary>Dòng tiền phòng trong chi tiết hóa đơn phòng (1 dòng = 1 đêm).</summary>
    public const string LineRoomCharge = "TIEN_PHONG";
    /// <summary>Loại sản phẩm "dịch vụ" trong thống kê theo sản phẩm.</summary>
    public const string ProductService = "DICH_VU";
    /// <summary>Loại sản phẩm "loại phòng" trong thống kê theo sản phẩm.</summary>
    public const string ProductRoomType = "LOAI_PHONG";
    /// <summary>Mã đợt khuyến mãi dùng để tặng voucher bồi thường.</summary>
    public const string CompensationCampaign = "BOI_THUONG";
}
