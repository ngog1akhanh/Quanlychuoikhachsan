using QuanLyKhachSan.Web.Models.Booking;
using QuanLyKhachSan.Web.Models.Room;

namespace QuanLyKhachSan.Web.State;

/// <summary>
/// Lưu "giỏ" đặt phòng giữa các trang: điều kiện tìm, kết quả tìm, phòng đã chọn, booking đang giữ chỗ.
/// </summary>
public sealed class BookingState
{
    public void ResetGuest()
    {
        Guest = new();
        CurrentBooking = null;
    }

    public RoomSearchQuery Query { get; set; } = new();
    public List<PublicRoom> Results { get; private set; } = new();
    public bool HasSearched { get; set; }

    private readonly Dictionary<long, PublicRoom> _selected = new();
    public IReadOnlyCollection<PublicRoom> SelectedRooms => _selected.Values;
    public int SelectedCount => _selected.Count;

    /// <summary>Booking vừa tạo (HOLD) – dùng cho Checkout / BookingDetail (API chưa có GET booking theo id).</summary>
    public BookingResponse? CurrentBooking { get; set; }
    public GuestInformation Guest { get; set; } = new();

    // ---- Loại giường mong muốn (giường đơn / giường đôi) ----
    // Chưa có cột riêng trong database: khi giữ phòng, lựa chọn này được ghép vào "Yêu cầu đặc biệt"
    // để lễ tân thấy trên booking. null = phòng đã có loại giường cố định, không cần chọn.
    public const string SingleBed = "Giường đơn";
    public const string DoubleBed = "Giường đôi";
    public string? BedPreference { get; private set; }

    public void SetBedPreference(string? value)
    {
        BedPreference = value is SingleBed or DoubleBed ? value : null;
        Changed?.Invoke();
    }

    /// <summary>Yêu cầu đặc biệt gửi lên API: dòng loại giường (nếu có) + ghi chú khách nhập.</summary>
    public string? ComposeSpecialRequest()
    {
        var note = Guest.SpecialRequest?.Trim();
        var bed = BedPreference is null ? null : $"Loại giường mong muốn: {BedPreference}.";
        var text = string.Join("\n", new[] { bed, note }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return text.Length == 0 ? null : text;
    }

    public event Action? Changed;

    public void SetResults(RoomSearchQuery query, IEnumerable<PublicRoom> rooms)
    {
        Query = query.Clone();
        Results = rooms.ToList();
        HasSearched = true;
        _selected.Clear();
        ClearPromotionCore();
        Changed?.Invoke();
    }

    // ---- Ưu đãi: mỗi booking tối đa 1 ưu đãi; giá sau ưu đãi do API báo cho từng phòng ----
    public long? PromotionId { get; private set; }
    public string? PromotionName { get; private set; }
    /// <summary>Mã voucher đang dùng (thay cho ưu đãi; mỗi booking chỉ một trong hai).</summary>
    public string? VoucherCode { get; private set; }
    /// <summary>Voucher chọn từ ví (không hiện mã trên giao diện).</summary>
    public bool VoucherFromWallet { get; private set; }
    /// <summary>Khách đã chọn ưu đãi hoặc nhập voucher.</summary>
    public bool HasDiscountChoice => PromotionId is not null || VoucherCode is not null;
    private readonly Dictionary<long, decimal> _promoTotals = new();

    /// <summary>Tổng tiền kỳ lưu trú của một phòng sau ưu đãi (null = chưa có / không có ưu đãi).</summary>
    public decimal? PromoTotal(long roomId) => _promoTotals.TryGetValue(roomId, out var v) ? v : null;

    public void SetPromotion(long id, string name, IEnumerable<RoomQuote> quotes)
    {
        if (PromotionId != id) _promoTotals.Clear();
        PromotionId = id;
        PromotionName = name;
        VoucherCode = null;
        VoucherFromWallet = false;
        foreach (var q in quotes) _promoTotals[q.RoomId] = q.Total;
        Changed?.Invoke();
    }

    /// <summary>Dùng voucher (giá sau giảm do API báo cho từng phòng); thay ưu đãi đang chọn nếu có.</summary>
    /// <param name="displayName">Tên hiển thị (voucher chọn từ ví: tên đợt + mức giảm, không hiện mã). null = "Voucher MÃ".</param>
    public void SetVoucher(string code, IEnumerable<RoomQuote> quotes, string? displayName = null)
    {
        if (VoucherCode != code) _promoTotals.Clear();
        PromotionId = null;
        VoucherCode = code;
        PromotionName = displayName ?? "Voucher " + code;
        VoucherFromWallet = displayName is not null;
        foreach (var q in quotes) _promoTotals[q.RoomId] = q.Total;
        Changed?.Invoke();
    }

    public void ClearPromotion()
    {
        ClearPromotionCore();
        Changed?.Invoke();
    }

    private void ClearPromotionCore()
    {
        PromotionId = null;
        PromotionName = null;
        VoucherCode = null;
        VoucherFromWallet = false;
        _promoTotals.Clear();
    }

    /// <summary>Chọn đúng <paramref name="rooms"/> cho nhóm phòng <paramref name="groupKey"/> (bỏ các phòng khác cùng nhóm).</summary>
    public void SelectGroup(string groupKey, IEnumerable<PublicRoom> rooms)
    {
        foreach (var id in _selected.Values.Where(r => r.GroupKey == groupKey).Select(r => r.Id).ToList()) _selected.Remove(id);
        foreach (var r in rooms) _selected[r.Id] = r;
        Changed?.Invoke();
    }

    /// <summary>
    /// Trong nhóm <paramref name="pool"/>, giữ đúng các phòng <paramref name="chosen"/> (thêm / bớt theo số khách gõ).
    /// Số phòng đổi thì giá ưu đãi / voucher đã báo không còn đúng (đơn nhóm phụ thuộc số phòng) → bỏ lựa chọn khuyến mãi.
    /// </summary>
    public void SetRooms(IEnumerable<PublicRoom> pool, IEnumerable<PublicRoom> chosen)
    {
        var before = _selected.Count;
        foreach (var r in pool) _selected.Remove(r.Id);
        foreach (var r in chosen) _selected[r.Id] = r;
        if (_selected.Count != before && HasDiscountChoice) ClearPromotionCore();
        Changed?.Invoke();
    }

    public bool IsSelected(long roomId) => _selected.ContainsKey(roomId);

    public void Toggle(PublicRoom room)
    {
        if (!_selected.Remove(room.Id)) _selected[room.Id] = room;
        if (HasDiscountChoice) ClearPromotionCore(); // số phòng đổi → báo giá khuyến mãi cũ không còn đúng
        Changed?.Invoke();
    }

    public void Remove(long roomId)
    {
        if (!_selected.Remove(roomId)) return;
        if (HasDiscountChoice) ClearPromotionCore();
        Changed?.Invoke();
    }

    /// <summary>Tổng giá gốc (không ưu đãi).</summary>
    public decimal EstimatedBaseTotal => _selected.Values.Sum(r => r.UnitPrice) * Query.Nights;
    /// <summary>Tổng tạm tính: phòng nào có giá ưu đãi thì dùng giá đó.</summary>
    public decimal EstimatedTotal => _selected.Values.Sum(r => PromoTotal(r.Id) ?? r.UnitPrice * Query.Nights);
    public decimal EstimatedDeposit => Math.Round(EstimatedTotal * HotelInfo.DepositRate, 0);

    public void ClearSelection()
    {
        _selected.Clear();
        CurrentBooking = null;
        BedPreference = null;
        ClearPromotionCore();
        Changed?.Invoke();
    }
}
