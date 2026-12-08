namespace QuanLyKhachSan.Web.Models.Room;

/// <summary>Dữ liệu đã dựng sẵn để hiển thị trang "Thông tin &amp; chính sách".</summary>
public sealed record HotelInfoView(
    string Name,
    string Address,
    string Phone,
    string PhoneRaw,
    string Email,
    string CheckInTime,
    string CheckOutTime,
    string? Description,
    IReadOnlyList<PolicyItem> Policies,
    IReadOnlyList<PromotionItem> Promotions,
    IReadOnlyList<EventItem> Events,
    // true = lấy từ database qua API; false = thông tin mặc định trong code (mock hoặc API lỗi).
    bool FromDatabase,
    // Nội dung web loại "Ưu đãi" viết tay (không gắn đợt khuyến mãi) – hiện riêng dưới mục Ưu đãi (07/12/2026).
    IReadOnlyList<PromotionItem>? Notices = null);

public sealed record PolicyItem(string Title, string Text);
// Points = các dòng hình thức của đợt (Ưu đãi / Voucher / Đơn nhóm, ngày áp dụng) – null với thông báo viết tay.
public sealed record PromotionItem(string Tag, string Title, string Text, string Period, IReadOnlyList<string>? Points = null);

/// <summary>Một chính sách cọc (để tạm tính cọc theo ngày nhận phòng, giống BookingService của API).</summary>
public sealed record DepositRule(string Name, string Type, decimal Value, DateOnly? From, DateOnly? To);
public sealed record EventItem(string Date, string Title, string Text, string? Tag = null);

/// <summary>
/// Một hình thức khuyến mãi khách chọn ở trang chi tiết phòng (Ưu đãi hoặc Đơn nhóm của một đợt). Mỗi booking dùng tối đa 1.
/// MinRooms: đơn nhóm cần đặt từ bấy nhiêu phòng; Gifts: quà tặng dịch vụ kèm theo; Priority: mức ưu tiên đề xuất của đợt.
/// </summary>
public sealed record RoomPromotion(long Id, string Name, string Summary, string Period,
    string Type = "UU_DAI", int? MinRooms = null, long? CampaignId = null, int Priority = 0,
    IReadOnlyList<string>? Gifts = null, bool HasVoucher = false)
{
    public bool IsGroup => Type == "DON_NHOM";
    public string TypeName => IsGroup ? "Đơn nhóm" : "Ưu đãi";
}

/// <summary>Thông báo đợt khuyến mãi đang chạy (thanh thông báo trên web).</summary>
/// <summary>
/// Một đợt khuyến mãi đang chạy – mỗi đợt là một trang trong hero trình chiếu ở trang chủ.
/// Text = tóm tắt ngắn; Lead = mô tả của đợt; Badge = nhãn lớn (vd "Giảm đến 20%"); Points = các hình thức ưu đãi.
/// </summary>
public sealed record CampaignNotice(long Id, string Name, string Text, DateOnly To,
    string? Lead = null, string? Badge = null, IReadOnlyList<string>? Points = null);
