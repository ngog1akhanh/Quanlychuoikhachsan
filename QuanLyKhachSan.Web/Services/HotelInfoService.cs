using System.Globalization;
using QuanLyKhachSan.Web.Models.Room;

namespace QuanLyKhachSan.Web.Services;

/// <summary>
/// GET /v1/public/hotel-info → thông tin khách sạn, chính sách cọc / hủy / phụ thu, chính sách giá đang giảm
/// và nội dung tự soạn (bảng noi_dung_web). Khi UseMockData = true thì dùng HotelInfo (dữ liệu mẫu trong code).
/// </summary>
public sealed class HotelInfoService
{
    private readonly ApiClient _api;
    private readonly ILogger<HotelInfoService> _logger;

    public HotelInfoService(ApiClient api, ILogger<HotelInfoService> logger)
    {
        _api = api;
        _logger = logger;
    }

    // ---- Dạng JSON API trả về (snake_case) ----
    private sealed record ApiHotel(string Name, string Address, string? Phone, string? Email, string? Website,
        string? CheckInTime, string? CheckOutTime, string? Description);
    private sealed record ApiDeposit(string Name, string Type, decimal Value, DateOnly? From = null, DateOnly? To = null);
    private sealed record ApiCancelRule(int MinimumHours, decimal RefundPercent, decimal FixedFee);
    private sealed record ApiCancellation(string Name, string? Description, List<ApiCancelRule>? Rules);
    private sealed record ApiSurcharge(string Type, string Name, int FromMinute, int? ToMinute, string Calculation, decimal Value);
    private sealed record ApiPromotionLine(string RoomTypeCode, string RoomTypeName, string AdjustmentType, decimal Value);
    // Một hình thức của đợt khuyến mãi mà khách CHỌN khi đặt: UU_DAI, hoặc DON_NHOM (chọn được khi đặt từ MinRooms phòng).
    // Name = tên đợt; Gifts = quà tặng dịch vụ; Priority = mức ưu tiên đề xuất; HasVoucher = đợt có thêm voucher.
    private sealed record ApiPromotion(long Id, string Code, string Name, string? Description, DateOnly From, DateOnly To,
        List<int>? Weekdays, List<ApiPromotionLine>? Lines, string? Type = "UU_DAI", int? MinRooms = null,
        long? CampaignId = null, string? CampaignCode = null, int Priority = 0, List<string>? Gifts = null, bool HasVoucher = false,
        int? RemainingUses = null);
    // Voucher mã chung của đợt công khai còn lượt (API không gửi mã – khách nhập mã khi đặt).
    private sealed record ApiVoucher(long Id, long? CampaignId, string? CampaignCode, string Name, string? Description, DateOnly From, DateOnly To,
        List<int>? Weekdays, List<ApiPromotionLine>? Lines, int Priority, int? RemainingUses);
    private sealed record ApiContent(long Id, string Type, string Title, string Body, string? Tag, string? PeriodText, DateOnly? EventDate);
    private sealed record ApiHotelInfo(ApiHotel? Hotel, int HoldMinutes, ApiDeposit? DepositPolicy, ApiCancellation? CancellationPolicy,
        List<ApiSurcharge>? Surcharges, List<ApiPromotion>? Promotions, List<ApiContent>? Contents,
        List<ApiDeposit>? DepositPolicies = null, List<ApiVoucher>? Vouchers = null);

    /// <summary>
    /// Ưu đãi + đơn nhóm + voucher của mọi đợt (07/12/2026) – voucher đổi sang cùng dạng ApiPromotion (Type = VOUCHER, HasVoucher = true)
    /// để gom theo đợt giống App (một đợt = một thẻ có tối đa 3 hình thức).
    /// </summary>
    private static List<ApiPromotion> AllOffers(ApiHotelInfo? info)
        => (info?.Promotions ?? [])
            .Concat((info?.Vouchers ?? []).Select(v => new ApiPromotion(v.Id, v.CampaignCode ?? "", v.Name, v.Description, v.From, v.To,
                v.Weekdays, v.Lines, "VOUCHER", null, v.CampaignId, v.CampaignCode, v.Priority, null, true, v.RemainingUses)))
            .ToList();

    /// <summary>
    /// Nạp chính sách cọc (để trang chi tiết phòng tạm tính cọc theo ngày nhận phòng). Gọi lại API tối đa 5 phút / lần.
    /// </summary>
    public async Task EnsureDepositRulesAsync(CancellationToken ct = default)
    {
        if (_api.UseMock || DateTime.UtcNow - HotelInfo.DepositRulesLoadedAt < TimeSpan.FromMinutes(5)) return;
        try
        {
            var info = await _api.GetAsync<ApiHotelInfo>("v1/public/hotel-info", ct);
            if (info is not null) ApplyDeposits(info);
        }
        catch (ApiException ex) { _logger.LogWarning("Không tải được chính sách cọc: {Message}", ex.Message); }
    }

    private static void ApplyDeposits(ApiHotelInfo info)
    {
        if (info.DepositPolicy is { Type: "PHAN_TRAM", Value: > 0 and <= 100 } dp) HotelInfo.DepositRate = dp.Value / 100m;
        HotelInfo.DepositRules = (info.DepositPolicies ?? (info.DepositPolicy is { } d ? [d] : []))
            .Select(x => new DepositRule(x.Name, x.Type, x.Value, x.From, x.To)).ToList();
        HotelInfo.DepositRulesLoadedAt = DateTime.UtcNow;
    }

    public async Task<HotelInfoView> GetAsync(CancellationToken ct = default)
    {
        if (_api.UseMock) return Fallback();
        try
        {
            var info = await _api.GetAsync<ApiHotelInfo>("v1/public/hotel-info", ct);
            return info is null ? Fallback() : Build(info);
        }
        catch (ApiException ex)
        {
            _logger.LogWarning("Không tải được /v1/public/hotel-info: {Message}", ex.Message);
            return Fallback();
        }
    }

    /// <summary>Thông tin mặc định trong code – chỉ dùng khi chạy mock hoặc API lỗi (không hiện ưu đãi / sự kiện mẫu).</summary>
    private static HotelInfoView Fallback() => new(
        HotelInfo.Name, HotelInfo.Address, HotelInfo.Phone, HotelInfo.PhoneRaw, HotelInfo.Email,
        HotelInfo.CheckInTime, HotelInfo.CheckOutTime, HotelInfo.Slogan,
        HotelInfo.Policies.Select(p => new PolicyItem(p.Title, p.Text)).ToList(),
        [], [], FromDatabase: false);

    private static HotelInfoView Build(ApiHotelInfo info)
    {
        // Tạm tính tiền cọc trên web theo đúng chính sách cọc trong DB (không cố định 30%), theo ngày nhận phòng.
        ApplyDeposits(info);
        var hotel = info.Hotel;
        var checkIn = hotel?.CheckInTime ?? HotelInfo.CheckInTime;
        var checkOut = hotel?.CheckOutTime ?? HotelInfo.CheckOutTime;
        var phone = string.IsNullOrWhiteSpace(hotel?.Phone) ? HotelInfo.Phone : hotel!.Phone!;
        var contents = info.Contents ?? [];

        var policies = new List<PolicyItem>
        {
            new("Nhận / trả phòng", $"Nhận phòng từ {checkIn}, trả phòng trước {checkOut}."
                + ((info.Surcharges?.Count ?? 0) > 0 ? " Nhận sớm hoặc trả trễ có phụ thu theo mục bên dưới." : "")),
            new("Giữ phòng & đặt cọc", $"Phòng được giữ {info.HoldMinutes} phút kể từ lúc bắt đầu đặt. Quá thời gian mà chưa cọc, "
                + "hệ thống tự giải phóng phòng. " + DepositText(info.DepositPolicy)
                + ((info.DepositPolicies ?? []).Any(x => x.From is not null || x.To is not null)
                    ? " Khách sạn có chính sách cọc theo thời điểm: tiền cọc tính theo chính sách áp dụng cho ngày nhận phòng của bạn."
                    : "")),
            new("Hủy phòng", CancellationText(info.CancellationPolicy)),
        };
        var early = SurchargeText(info.Surcharges, "NHAN_SOM");
        var late = SurchargeText(info.Surcharges, "TRA_TRE");
        if (early is not null || late is not null)
            policies.Add(new("Phụ thu nhận sớm / trả trễ", string.Join(" ", new[] { early, late }.Where(x => x is not null))));
        policies.AddRange(contents.Where(c => c.Type == "CHINH_SACH").Select(c => new PolicyItem(c.Title, c.Body)));

        // 07/12/2026: mục "Ưu đãi" chỉ lấy từ đợt khuyến mãi của App – mỗi đợt một thẻ (Ưu đãi / Voucher / Đơn nhóm như 3 tab của App).
        // Nội dung web loại UU_DAI (viết tay, không gắn đợt nào) tách sang "Thông báo khác" để không lẫn với khuyến mãi thật.
        var promotions = AllOffers(info)
            .GroupBy(p => p.CampaignId ?? -p.Id)
            .OrderByDescending(g => g.Max(p => p.Priority))
            .Select(g => CampaignCard(g.ToList()))
            .ToList();
        var notices = contents.Where(c => c.Type == "UU_DAI")
            .Select(c => new PromotionItem(c.Tag ?? "THÔNG BÁO", c.Title, c.Body, c.PeriodText ?? "")).ToList();

        var events = contents.Where(c => c.Type == "SU_KIEN")
            .Select(c => new EventItem(c.EventDate?.ToString("dd/MM/yyyy") ?? c.PeriodText ?? "Sắp diễn ra", c.Title, c.Body, c.Tag))
            .ToList();

        return new HotelInfoView(
            hotel?.Name ?? HotelInfo.Name, hotel?.Address ?? HotelInfo.Address, phone,
            new string(phone.Where(char.IsDigit).ToArray()), hotel?.Email ?? HotelInfo.Email,
            checkIn, checkOut, hotel?.Description, policies, promotions, events, FromDatabase: true, Notices: notices);
    }

    private static string Percent(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "%";

    private static string DepositText(ApiDeposit? p) => p?.Type switch
    {
        "PHAN_TRAM" => $"Tiền cọc {Percent(p.Value)} tổng tiền phòng.",
        "DEM_DAU" => "Tiền cọc bằng tiền phòng đêm đầu tiên.",
        "SO_TIEN_CO_DINH" => $"Tiền cọc {Fmt.Money(p.Value)} cho mỗi booking.",
        _ => "Tiền cọc theo chính sách tại thời điểm đặt phòng."
    };

    private static string CancellationText(ApiCancellation? p)
    {
        const string intro = "Khách gửi yêu cầu hủy kèm lý do, quản lý sẽ duyệt. ";
        var rules = p?.Rules?.OrderByDescending(r => r.MinimumHours).ToList();
        if (p is null || rules is null || rules.Count == 0)
            return intro + "Tiền cọc hoàn theo chính sách hủy và thời điểm gửi yêu cầu.";

        var parts = new List<string>();
        for (var i = 0; i < rules.Count; i++)
        {
            var r = rules[i];
            var when = r.MinimumHours > 0
                ? $"hủy trước từ {r.MinimumHours} giờ"
                : i > 0 ? $"hủy dưới {rules[i - 1].MinimumHours} giờ" : "hủy bất kỳ lúc nào";
            var refund = r.RefundPercent > 0 ? $"hoàn {Percent(r.RefundPercent)} tiền cọc" : "không hoàn cọc";
            if (r.FixedFee > 0) refund += $" (trừ phí {Fmt.Money(r.FixedFee)})";
            parts.Add($"{when}: {refund}");
        }
        var text = string.Join("; ", parts);
        return intro + $"Chính sách “{p.Name}” – " + char.ToLower(text[0]) + text[1..] + ". Tính theo giờ nhận phòng dự kiến.";
    }

    private static string? SurchargeText(List<ApiSurcharge>? list, string type)
    {
        var items = list?.Where(s => s.Type == type).OrderBy(s => s.FromMinute).ToList();
        if (items is null || items.Count == 0) return null;
        var label = type == "NHAN_SOM" ? "Nhận sớm" : "Trả trễ";
        var parts = items.Select(s =>
        {
            var range = s.ToMinute is null ? (s.FromMinute <= 1 ? "bất kỳ thời gian nào" : $"trên {Hours(s.FromMinute - 1)}") : $"{(s.FromMinute <= 1 ? "đến" : Hours(s.FromMinute - 1) + " –")} {Hours(s.ToMinute.Value)}";
            var value = s.Calculation == "PHAN_TRAM" ? $"{Percent(s.Value)} giá một đêm" : Fmt.Money(s.Value);
            return $"{range}: {value}";
        });
        return $"{label} {string.Join("; ", parts)}.";
    }

    private static string Hours(int minutes) => minutes % 60 == 0 ? $"{minutes / 60} giờ" : $"{minutes / 60} giờ {minutes % 60} phút";

    private static readonly string[] DayNames = ["", "T2", "T3", "T4", "T5", "T6", "T7", "CN"];

    /// <summary>
    /// Các hình thức khuyến mãi (Ưu đãi / Đơn nhóm) khách chọn được cho một loại phòng trong kỳ lưu trú: có dòng giảm giá
    /// cho loại phòng đó và có ít nhất một đêm (theo ngày + thứ) nằm trong khoảng nhận – trả phòng. Sắp theo mức ưu tiên đợt.
    /// </summary>
    public async Task<IReadOnlyList<RoomPromotion>> GetRoomPromotionsAsync(string roomTypeCode, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default)
    {
        if (_api.UseMock) return [];
        ApiHotelInfo? info;
        try { info = await _api.GetAsync<ApiHotelInfo>("v1/public/hotel-info", ct); }
        catch (ApiException ex)
        {
            _logger.LogWarning("Không tải được ưu đãi: {Message}", ex.Message);
            return [];
        }
        var result = new List<RoomPromotion>();
        foreach (var p in (info?.Promotions ?? []).Where(x => x.Type is null or "UU_DAI" or "DON_NHOM"))
        {
            var line = p.Lines?.FirstOrDefault(l => string.Equals(l.RoomTypeCode, roomTypeCode, StringComparison.OrdinalIgnoreCase));
            var days = p.Weekdays ?? [];
            if (line is null) continue;
            var nights = 0;
            for (var d = checkIn; d < checkOut; d = d.AddDays(1))
            {
                var weekday = d.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)d.DayOfWeek;
                if (d >= p.From && d <= p.To && days.Contains(weekday)) nights++;
            }
            if (nights == 0) continue;
            var amount = line.AdjustmentType == "GIAM_%" ? Percent(line.Value) : Fmt.Money(line.Value) + "/đêm";
            var dayText = days.Count is 0 or 7 ? "mọi đêm" : "đêm " + string.Join(", ", days.Where(x => x is >= 1 and <= 7).Select(x => DayNames[x]));
            var total = checkOut.DayNumber - checkIn.DayNumber;
            var summary = $"Giảm {amount} · {dayText}" + (nights < total ? $" · áp dụng {nights}/{total} đêm của bạn" : "");
            result.Add(new RoomPromotion(p.Id, p.Name, summary, $"Đến hết {p.To:dd/MM/yyyy}",
                p.Type ?? "UU_DAI", p.MinRooms, p.CampaignId, p.Priority, p.Gifts ?? [], p.HasVoucher));
        }
        return result.OrderByDescending(x => x.Priority).ThenBy(x => x.CampaignId).ThenBy(x => x.IsGroup).ToList();
    }

    /// <summary>Các đợt khuyến mãi đang chạy hôm nay – mỗi đợt một trang trong hero trình chiếu ở trang chủ (ưu tiên cao trước).</summary>
    public async Task<IReadOnlyList<CampaignNotice>> GetRunningCampaignsAsync(CancellationToken ct = default)
    {
        if (_api.UseMock) return [];
        ApiHotelInfo? info;
        try { info = await _api.GetAsync<ApiHotelInfo>("v1/public/hotel-info", ct); }
        catch (ApiException) { return []; }
        var today = DateOnly.FromDateTime(DateTime.Today);
        return AllOffers(info)
            .Where(p => p.From <= today && p.To >= today)
            .GroupBy(p => p.CampaignId ?? -p.Id)
            .Select(g =>
            {
                var first = g.OrderByDescending(p => p.Priority).First();
                var best = g.Where(p => p.Type != "VOUCHER").SelectMany(p => p.Lines ?? []).Where(l => l.AdjustmentType == "GIAM_%").Select(l => l.Value).DefaultIfEmpty(0).Max();
                var parts = new List<string>();
                if (best > 0) parts.Add($"giảm đến {Percent(best)}");
                if (g.Any(p => (p.Gifts?.Count ?? 0) > 0)) parts.Add("tặng kèm dịch vụ");
                if (g.Any(p => p.Type == "DON_NHOM")) parts.Add($"ưu đãi đặt từ {g.Where(p => p.Type == "DON_NHOM").Min(p => p.MinRooms ?? 2)} phòng");
                if (g.Any(p => p.HasVoucher)) parts.Add("có voucher");
                var lead = g.OrderByDescending(p => p.Priority).Select(p => p.Description?.Trim()).FirstOrDefault(d => !string.IsNullOrEmpty(d));
                return (first.Priority, Notice: new CampaignNotice(g.Key, first.Name, string.Join(" · ", parts), g.Max(p => p.To),
                    lead, CampaignBadge(g.ToList()), CampaignPoints(g.ToList())));
            })
            .OrderByDescending(x => x.Priority).Select(x => x.Notice).ToList();
    }

    /// <summary>Nhãn lớn của đợt: mức giảm % cao nhất, không có thì mức giảm tiền mỗi đêm, không có nữa thì "Có voucher".</summary>
    private static string CampaignBadge(List<ApiPromotion> group)
    {
        var lines = group.Where(p => p.Type != "VOUCHER").SelectMany(p => p.Lines ?? []).ToList();
        var percent = lines.Where(l => l.AdjustmentType == "GIAM_%").Select(l => l.Value).DefaultIfEmpty(0).Max();
        if (percent > 0) return $"Giảm đến {Percent(percent)}";
        var money = lines.Where(l => l.AdjustmentType != "GIAM_%").Select(l => l.Value).DefaultIfEmpty(0).Max();
        if (money > 0) return $"−{Fmt.Money(money)} / đêm";
        return group.Any(p => p.HasVoucher) ? "Có voucher" : "Ưu đãi";
    }

    /// <summary>Tối đa 4 dòng mô tả các hình thức ưu đãi của đợt (giảm giá, quà tặng, đơn nhóm, voucher).</summary>
    private static IReadOnlyList<string> CampaignPoints(List<ApiPromotion> group)
    {
        static string Discount(ApiPromotion p)
        {
            var lines = p.Lines ?? [];
            var percent = lines.Where(l => l.AdjustmentType == "GIAM_%").Select(l => l.Value).DefaultIfEmpty(0).Max();
            if (percent > 0) return $"giảm {Percent(percent)}";
            var money = lines.Select(l => l.Value).DefaultIfEmpty(0).Max();
            return money > 0 ? $"giảm {Fmt.Money(money)}/đêm" : "";
        }
        static string Gifts(ApiPromotion p) => p.Gifts is { Count: > 0 } g ? " + tặng " + string.Join(", ", g) : "";

        var points = new List<string>();
        foreach (var p in group.Where(p => p.Type is null or "UU_DAI").OrderByDescending(p => p.Priority))
        {
            var text = (Discount(p) + Gifts(p)).Trim(' ', '+');
            if (text != "") points.Add("Đặt phòng thường: " + text);
        }
        foreach (var p in group.Where(p => p.Type == "DON_NHOM").OrderBy(p => p.MinRooms))
        {
            var text = (Discount(p) + Gifts(p)).Trim(' ', '+');
            points.Add($"Đặt từ {p.MinRooms ?? 2} phòng: " + (text == "" ? "ưu đãi đơn nhóm" : text));
        }
        foreach (var p in group.Where(p => p.Type == "VOUCHER"))
        {
            var text = Discount(p);
            points.Add("Voucher: " + (text == "" ? "giảm giá" : text) + " – nhập mã khi đặt phòng");
        }
        if (!group.Any(p => p.Type == "VOUCHER") && group.Any(p => p.HasVoucher)) points.Add("Có voucher giảm thêm – nhập mã khi đặt phòng");
        return points.Distinct().Take(4).ToList();
    }

    /// <summary>
    /// Một thẻ "Ưu đãi" cho một đợt khuyến mãi: mô tả đợt (nếu có) + mỗi hình thức một dòng với MỨC GIẢM THẬT theo loại phòng
    /// (trước 07/12/2026 có mô tả thì bỏ mất mức giảm, và mỗi hình thức tách thành một thẻ trùng tên).
    /// </summary>
    private static PromotionItem CampaignCard(List<ApiPromotion> group)
    {
        static string Levels(ApiPromotion p)
        {
            var lines = p.Lines ?? [];
            if (lines.Count == 0) return "giảm giá";
            return string.Join("; ", lines.GroupBy(l => (l.AdjustmentType, l.Value)).Select(g =>
            {
                var amount = g.Key.AdjustmentType == "GIAM_%" ? Percent(g.Key.Value) : Fmt.Money(g.Key.Value) + "/đêm";
                return $"giảm {amount} cho {string.Join(", ", g.Select(l => l.RoomTypeName))}";
            }));
        }
        static string GiftText(ApiPromotion p) => p.Gifts is { Count: > 0 } g ? " · tặng " + string.Join("; ", g) : "";

        var first = group.OrderByDescending(p => p.Priority).First();
        var points = new List<string>();
        foreach (var p in group.Where(p => p.Type is null or "UU_DAI"))
            points.Add($"Ưu đãi (chọn khi đặt phòng): {Levels(p)}{GiftText(p)}.");
        foreach (var p in group.Where(p => p.Type == "VOUCHER"))
            points.Add($"Voucher (nhập mã khi đặt phòng): {Levels(p)}" + (p.RemainingUses is { } left ? $" · còn {left} lượt" : "") + ".");
        foreach (var p in group.Where(p => p.Type == "DON_NHOM").OrderBy(p => p.MinRooms))
            points.Add($"Đơn nhóm từ {p.MinRooms ?? 2} phòng (chọn khi đặt): {Levels(p)}{GiftText(p)}.");
        var days = first.Weekdays ?? [];
        points.Add(days.Count is 0 or 7 ? "Áp dụng mọi đêm trong thời gian khuyến mãi." : "Áp dụng các đêm " + string.Join(", ", days.Where(d => d is >= 1 and <= 7).Select(d => DayNames[d])) + ".");

        var today = DateOnly.FromDateTime(DateTime.Today);
        var from = group.Min(p => p.From);
        var to = group.Max(p => p.To);
        var period = from <= today ? $"Đến hết {to:dd/MM/yyyy}" : $"{from:dd/MM/yyyy} – {to:dd/MM/yyyy}";
        var tag = group.Any(p => p.Type is null or "UU_DAI") ? "ƯU ĐÃI" : group.Any(p => p.Type == "DON_NHOM") ? "ĐẶT THEO ĐOÀN" : "VOUCHER";
        var lead = group.Select(p => p.Description?.Trim()).FirstOrDefault(d => !string.IsNullOrEmpty(d)) ?? "";
        return new PromotionItem(tag, first.Name, lead, period, points);
    }
}
