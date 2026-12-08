using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

/// <summary>
/// Mục Khuyến mãi (dưới Hóa đơn &amp; thanh toán), mỗi tab: danh sách bên trái, chi tiết bên phải (giống trang Hóa đơn).
///  - "Đợt khuyến mãi": mỗi đợt (chiến dịch) có tối đa 3 hình thức khách chọn 1 – Ưu đãi (kèm quà tặng dịch vụ),
///    Voucher (chỉ giảm giá, có thể tự tặng voucher riêng khi trả phòng), Đơn nhóm (từ N phòng, kèm quà tặng).
///    Mỗi hình thức có mức giảm theo loại phòng, giới hạn lượt và bật/tắt riêng.
///  - "Voucher đã tặng": voucher riêng tặng khách (tự động / tặng tay có lý do), thu hồi voucher chưa dùng.
///  - "Lịch sử khuyến mãi": booking đã dùng khuyến mãi, các đêm được giảm và quà tặng đã dùng.
/// Giá theo mùa / ngày lễ (tăng giá, giá cố định) vẫn ở trang Giá phòng.
/// API: /v1/promotions/campaigns, /v1/promotions/offers, /v1/promotions/gift-vouchers, /v1/promotions/usages
/// </summary>
public sealed class PromotionsPage : ModulePage
{
    private static readonly string[] Weekdays = ["T2", "T3", "T4", "T5", "T6", "T7", "CN"];
    private static readonly (string Code, string Text)[] GiftUnits =
    [
        ("MOI_BOOKING", "Mỗi booking"), ("MOI_PHONG", "Mỗi phòng"), ("MOI_KHACH", "Mỗi khách"),
        ("MOI_DEM", "Mỗi ngày (cả booking)"), ("MOI_PHONG_MOI_DEM", "Mỗi phòng mỗi ngày"), ("MOI_KHACH_MOI_DEM", "Mỗi khách mỗi ngày")
    ];
    private readonly Lookups lookups;
    private readonly SplitDetailView campaignsView;

    public PromotionsPage(ApiClient api, UserSession session) : base(api, session)
    {
        lookups = new Lookups(api);
        campaignsView = new SplitDetailView(CampaignList(), "Chọn một đợt khuyến mãi để xem thông tin.",
            e => $"{J.Str(e, "name")} · {J.Str(e, "code")}", CampaignDetailAsync);
        AddTab("Đợt khuyến mãi", campaignsView);
        AddTab("Voucher đã tặng", new SplitDetailView(GiftList(), "Chọn một voucher để xem thông tin.",
            e => $"{J.Str(e, "code")} · {J.Str(e, "campaign_name")}", GiftDetailAsync));
        AddTab("Lịch sử khuyến mãi", new SplitDetailView(History(), "Chọn một lượt sử dụng để xem chi tiết.",
            e => $"Booking {J.Str(e, "booking_code")} · {J.Str(e, "promotion_name")}", UsageDetailAsync));
        BuildTabs();
    }

    public override string Title => "Khuyến mãi";

    private IWin32Window? Owner => FindForm();

    private static string TypeName(string type) => type switch { "UU_DAI" => "Ưu đãi", "VOUCHER" => "Voucher", "DON_NHOM" => "Đơn nhóm", _ => type };

    private static string DaysText(JsonElement e)
    {
        var days = J.Items(e, "weekdays").Select(d => d.GetInt32()).Where(d => d is >= 1 and <= 7).OrderBy(d => d).ToList();
        return days.Count == 7 ? "Mọi ngày trong tuần" : string.Join(", ", days.Select(d => Weekdays[d - 1]));
    }

    private static string LevelText(JsonElement line)
        => J.Str(line, "adjustment_type") == "GIAM_%" ? $"Giảm {J.Dec(line, "value"):0.##}% / đêm" : $"Giảm {J.MoneyVnd(J.Dec(line, "value"))} / đêm";

    private static string ChannelText(string code) => code switch { "WEB" => "Web", "QUAY" => "Tại quầy", "DIEN_THOAI" => "Điện thoại", _ => code };

    // =====================================================================
    // Đợt khuyến mãi
    // =====================================================================
    private DataView CampaignList()
    {
        var view = new DataView(Session, "Đợt khuyến mãi")
        {
            Loader = q => Api.GetJsonAsync(ApiClient.Url("v1/promotions/campaigns", ("status", q.Status), ("q", q.Search))),
            ServerSearch = true // API tìm cả mã voucher của đợt (không phải cột hiển thị)
        };
        view.AddSearch("Mã, tên đợt, mã voucher…", 200);
        view.AddStatusFilter(null, "HOAT_DONG", "NGUNG_HOAT_DONG")
            .Columns(
                Col.Text("Mã đợt", "code", 80),
                Col.Text("Tên đợt", "name", 150),
                Col.Custom("Hình thức", e => string.Join(" · ", J.Items(e, "types").Select(t => TypeName(t.GetString() ?? ""))), 130),
                Col.Custom("Phạm vi", e => J.Has(e, "customer_id") ? "Hợp đồng" : J.Str(e, "scope") == "NOI_BO" ? "Nội bộ" : "Công khai", 65),
                Col.Custom("Ngày khuyến mãi", e => $"{J.Day(e, "from"):dd/MM/yy} – {J.Day(e, "to"):dd/MM/yy}", 105),
                Col.Custom("Đã dùng", e => J.Int(e, "used_count").ToString(), 50),
                Col.Status("Tình trạng", "phase", 85))
            .AddAction("Bật / tắt đợt", r => ToggleCampaignAsync(r!.Value), "PRICING_WRITE")
            .AddAction("Sửa đợt", r => EditCampaignAsync(r!.Value), "PRICING_WRITE")
            .AddAction("Thêm đợt khuyến mãi", _ => EditCampaignAsync(null), "PRICING_WRITE", needsRow: false, primary: true);
        view.DefaultAction = r => EditCampaignAsync(r!.Value);
        return view;
    }

    /// <summary>
    /// Khung phải (07/12/2026): thông tin chung của đợt ở trên, bên dưới là 3 tab Ưu đãi / Voucher / Đơn nhóm.
    /// Mỗi tab: dải tóm tắt (bật/tắt, điều kiện, lượt dùng, tiền đã giảm, quà / voucher tặng, nút Tắt–Bật) và bảng
    /// mỗi dòng một loại phòng áp dụng. Bấm đúp dòng = mở hộp thoại sửa đợt; phím Delete = bỏ loại phòng khỏi hình thức đó.
    /// </summary>
    private Task<IEnumerable<Control>> CampaignDetailAsync(JsonElement e)
    {
        var controls = new List<Control>
        {
            SplitDetailView.Info(
                ("Ngày khuyến mãi", $"{J.DateText(J.Day(e, "from"))} – {J.DateText(J.Day(e, "to"))} · {DaysText(e).ToLowerInvariant()}"),
                ("Phạm vi", $"{J.Str(e, "scope_name")} · ưu tiên {J.Int(e, "priority")}"),
                ("Dành riêng cho", J.StrOrNull(e, "customer_name") is { } partner
                    ? $"{partner}{(J.StrOrNull(e, "customer_phone") is { } pp ? " · " + pp : "")} (giá hợp đồng, chỉ áp dụng cho booking của khách này)"
                    : null),
                ("Tình trạng", $"{Labels.Of(J.Str(e, "phase"))} · {J.Int(e, "used_count")} booking đã dùng"),
                ("Tổng tiền đã giảm", J.MoneyVnd(J.Dec(e, "discount_total"))),
                ("Mô tả", J.StrOrNull(e, "description"))),
            OfferTabs(e)
        };
        return Task.FromResult<IEnumerable<Control>>(controls);
    }

    /// <summary>Tab đang mở của khung chi tiết – giữ nguyên khi chọn đợt khác / tải lại.</summary>
    private string offerTab = "UU_DAI";

    private Control OfferTabs(JsonElement campaign)
    {
        var offers = J.Items(campaign, "offers").ToDictionary(o => J.Str(o, "type"));
        var canWrite = Session.HasPermission("PRICING_WRITE");
        var host = new Panel { Height = 400, BackColor = Color.Transparent, Margin = new Padding(0, 8, 0, 4) };
        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, WrapContents = false, BackColor = Color.Transparent };
        var strip = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Color.Transparent, Padding = new Padding(0, 6, 0, 6) };
        var summary = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, Font = AppTheme.Small, ForeColor = AppTheme.TextSoft, TextAlign = ContentAlignment.MiddleLeft };
        var toggle = new FlatButton { Dock = DockStyle.Right, Width = 130, FillColor = AppTheme.Surface, BorderColor = AppTheme.Border, Visible = false };
        strip.Controls.Add(summary);
        strip.Controls.Add(toggle);
        var body = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface };
        var footer = new Label { Dock = DockStyle.Bottom, Height = 26, Font = AppTheme.Small, ForeColor = AppTheme.TextMuted, TextAlign = ContentAlignment.MiddleLeft };
        var tip = new ToolTip();
        host.Controls.Add(body);
        host.Controls.Add(footer);
        host.Controls.Add(strip);
        host.Controls.Add(tabs);

        var buttons = new Dictionary<string, FlatButton>();
        foreach (var type in new[] { "UU_DAI", "VOUCHER", "DON_NHOM" })
        {
            var count = offers.TryGetValue(type, out var o) ? J.Items(o, "lines").Count : 0;
            var b = new FlatButton { Text = $"{TypeName(type)} ({count})", Size = new Size(118, 34), Margin = new Padding(0, 0, 6, 0), Font = AppTheme.BodyBold };
            b.Click += (_, _) => { offerTab = type; Show(); };
            buttons[type] = b;
            tabs.Controls.Add(b);
        }

        void Show()
        {
            foreach (var (t, b) in buttons)
            {
                var active = t == offerTab;
                b.FillColor = active ? AppTheme.Lime : AppTheme.Surface;
                b.BorderColor = active ? AppTheme.LimeDark : AppTheme.Border;
                b.Invalidate();
            }
            body.Controls.Clear();
            var type = offerTab;
            var name = TypeName(type);
            if (!offers.TryGetValue(type, out var o))
            {
                // Tab chưa có hình thức này: lời nhắn + nút "Thêm …" mở hộp thoại sửa đợt
                summary.Text = "";
                toggle.Visible = false;
                footer.Text = $"Hiển thị 0 loại phòng áp dụng {name.ToLowerInvariant()}";
                var empty = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(16, 40, 16, 0), BackColor = AppTheme.Surface };
                empty.Controls.Add(new Label { Text = $"Đợt này chưa có hình thức {name.ToLowerInvariant()}.", AutoSize = true, Font = AppTheme.Body, ForeColor = AppTheme.TextMuted });
                if (canWrite)
                {
                    var add = new FlatButton { Text = $"Thêm {name.ToLowerInvariant()}", Size = new Size(150, 32), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border, Margin = new Padding(0, 10, 0, 0) };
                    add.Click += async (_, _) => { if (await EditCampaignAsync(campaign)) await campaignsView.ReloadAsync(); };
                    empty.Controls.Add(add);
                }
                body.Controls.Add(empty);
                return;
            }

            // Dải tóm tắt của hình thức
            var on = J.Str(o, "status") == "HOAT_DONG";
            var used = type == "VOUCHER" ? J.Int(o, "used_public") : J.Int(o, "used_count");
            var parts = new List<string>
            {
                on ? (J.Bool(o, "running") ? "Đang áp dụng" : "Đang bật") : "Đã tắt",
                Condition(type, o),
                "Đã dùng " + (J.Has(o, "max_uses") ? $"{used} / {J.Int(o, "max_uses")} lượt" : $"{used} lượt (không giới hạn)"),
                "Đã giảm " + J.MoneyVnd(J.Dec(o, "discount_total"))
            };
            if (type == "VOUCHER")
                parts.Add(J.Has(o, "gift_after_nights")
                    ? $"Tự tặng khi ở từ {J.Int(o, "gift_after_nights")} đêm · hạn {J.Int(o, "gift_valid_days")} ngày · đã tặng {J.Int(o, "gifts_issued")}"
                    : $"Không tự tặng · đã tặng tay {J.Int(o, "gifts_issued")}");
            else if (GiftsText(o) is { } g) parts.Add("Quà: " + g);
            summary.Text = string.Join("  ·  ", parts);
            summary.ForeColor = on ? AppTheme.TextSoft : AppTheme.TextMuted;
            tip.SetToolTip(summary, string.Join("\n", parts));
            toggle.Visible = canWrite;
            toggle.Text = on ? $"Tắt {name.ToLowerInvariant()}" : $"Bật {name.ToLowerInvariant()}";
            toggle.Tag = (J.Long(o, "id"), on, type);

            // Bảng: mỗi dòng một loại phòng
            var grid = new ModernGrid { Dock = DockStyle.Fill, AutoGenerateColumns = false, ShowCellToolTips = true };
            grid.RowTemplate.Height = 36;
            if (type == "VOUCHER") grid.AddText("code", "MÃ VOUCHER", 90);
            grid.AddText("room", "LOẠI PHÒNG", 110);
            grid.AddText("level", "MỨC GIẢM", 110);
            grid.AddText("cond", type == "DON_NHOM" ? "SỐ PHÒNG TỐI THIỂU" : "ĐIỀU KIỆN", 110);
            if (type != "VOUCHER") grid.AddText("gift", "QUÀ TẶNG", 120);
            grid.AddStatus("status", "TRẠNG THÁI", v => Labels.Style(v as string), 85);
            var lines = J.Items(o, "lines");
            var gifts = J.Items(o, "gifts").Select(x => J.Str(x, "service_name")).ToList();
            foreach (var l in lines)
            {
                var cells = new List<object?>();
                if (type == "VOUCHER") cells.Add(J.StrOrNull(o, "voucher_code") ?? "(chỉ voucher tặng)");
                cells.Add(J.Str(l, "room_type_name"));
                cells.Add(LevelText(l));
                cells.Add(type switch { "DON_NHOM" => $"Từ {J.Int(o, "min_rooms")} phòng", "VOUCHER" => "Nhập mã khi đặt", _ => "Khách chọn khi đặt" });
                if (type != "VOUCHER") cells.Add(gifts.Count == 0 ? "Không" : string.Join(", ", gifts));
                cells.Add(on ? "HOAT_DONG" : "NGUNG_HOAT_DONG");
                var i = grid.Rows.Add(cells.ToArray());
                grid.Rows[i].Tag = J.Long(l, "room_type_id");
            }
            if (canWrite)
            {
                grid.CellDoubleClick += async (_, a) =>
                {
                    if (a.RowIndex < 0) return;
                    if (await EditCampaignAsync(campaign)) await campaignsView.ReloadAsync();
                };
                grid.KeyDown += async (_, k) =>
                {
                    if (k.KeyCode != Keys.Delete || grid.CurrentRow?.Tag is not long roomTypeId) return;
                    k.Handled = true;
                    await RemoveRoomTypeAsync(campaign, o, type, roomTypeId, grid.CurrentRow.Cells["room"].Value?.ToString() ?? "");
                };
            }
            body.Controls.Add(grid);
            footer.Text = $"Hiển thị {lines.Count} loại phòng áp dụng {name.ToLowerInvariant()}" +
                          (canWrite ? " • Nhấp đúp dòng để sửa, phím Delete để bỏ loại phòng khỏi " + name.ToLowerInvariant() : "");
        }

        toggle.Click += async (_, _) =>
        {
            if (toggle.Tag is not ValueTuple<long, bool, string> t) return;
            var (id, on, type) = t;
            if (!Ui.Confirm(Owner, on ? $"Tắt hình thức {TypeName(type)} của đợt \"{J.Str(campaign, "name")}\"?\nBooking đã dùng vẫn giữ giá đã giảm."
                                      : $"Bật lại hình thức {TypeName(type)}?")) return;
            try
            {
                await Api.PatchJsonAsync($"v1/promotions/offers/{id}/status", new { status = on ? "NGUNG_HOAT_DONG" : "HOAT_DONG" });
                await campaignsView.ReloadAsync();
            }
            catch (ApiException ex) { Ui.Error(Owner, ex.Message); }
        };
        Show();
        return host;
    }

    private static string Condition(string type, JsonElement o) => type switch
    {
        "VOUCHER" => J.StrOrNull(o, "voucher_code") is { } vc ? $"Nhập mã {vc}" : "Không có mã chung, chỉ tặng voucher riêng",
        "DON_NHOM" => $"Khách chọn khi đặt từ {J.Int(o, "min_rooms")} phòng",
        _ => "Khách chọn khi đặt"
    };

    private static string? GiftsText(JsonElement o)
    {
        var gifts = J.Items(o, "gifts");
        return gifts.Count == 0 ? null : string.Join("; ", gifts.Select(g => $"{J.Str(g, "service_name")} {J.Str(g, "text")}"));
    }

    /// <summary>
    /// Phím Delete trên bảng của một tab: bỏ một loại phòng khỏi hình thức. Gửi lại đợt với đúng hình thức đó
    /// (các hình thức khác để null = API giữ nguyên). Không cho bỏ dòng cuối cùng – khi đó hãy tắt hình thức.
    /// </summary>
    private async Task RemoveRoomTypeAsync(JsonElement campaign, JsonElement offer, string type, long roomTypeId, string roomName)
    {
        var lines = J.Items(offer, "lines");
        if (lines.Count <= 1)
        {
            Ui.Info(Owner, $"Đây là loại phòng cuối cùng của {TypeName(type).ToLowerInvariant()}. Muốn ngừng áp dụng hãy bấm \"Tắt {TypeName(type).ToLowerInvariant()}\".");
            return;
        }
        if (!Ui.Confirm(Owner, $"Bỏ {roomName} khỏi {TypeName(type).ToLowerInvariant()} của đợt \"{J.Str(campaign, "name")}\"?\nBooking đã đặt vẫn giữ giá đã giảm.")) return;
        var request = new
        {
            enabled = J.Str(offer, "status") == "HOAT_DONG",
            lines = lines.Where(l => J.Long(l, "room_type_id") != roomTypeId).Select(l => new
            {
                room_type_id = J.Long(l, "room_type_id"), adjustment_type = J.Str(l, "adjustment_type"), value = J.Dec(l, "value")
            }).ToList(),
            max_uses = J.Has(offer, "max_uses") ? J.Int(offer, "max_uses") : (int?)null,
            voucher_code = J.StrOrNull(offer, "voucher_code"),
            gift_after_nights = J.Has(offer, "gift_after_nights") ? J.Int(offer, "gift_after_nights") : (int?)null,
            gift_valid_days = J.Has(offer, "gift_valid_days") ? J.Int(offer, "gift_valid_days") : (int?)null,
            min_rooms = J.Has(offer, "min_rooms") ? J.Int(offer, "min_rooms") : (int?)null,
            gifts = J.Items(offer, "gifts").Select(g => new
            {
                service_id = J.Long(g, "service_id"), unit = J.Str(g, "unit"), quantity = J.Dec(g, "quantity"),
                max_per_use = J.Has(g, "max_per_use") ? J.Dec(g, "max_per_use") : (decimal?)null
            }).ToList()
        };
        var body = new
        {
            code = J.Str(campaign, "code"), name = J.Str(campaign, "name"),
            from = J.Str(campaign, "from"), to = J.Str(campaign, "to"),
            priority = J.Int(campaign, "priority"),
            weekdays = J.Items(campaign, "weekdays").Select(d => d.GetInt32()).ToList(),
            offer = type == "UU_DAI" ? request : null,
            voucher = type == "VOUCHER" ? request : null,
            group = type == "DON_NHOM" ? request : null,
            description = J.StrOrNull(campaign, "description"),
            status = J.Str(campaign, "status"),
            scope = J.Str(campaign, "scope"),
            customer_id = J.Has(campaign, "customer_id") ? J.Long(campaign, "customer_id") : (long?)null
        };
        try
        {
            await Api.PutJsonAsync($"v1/promotions/campaigns/{J.Long(campaign, "id")}", body);
            await campaignsView.ReloadAsync();
        }
        catch (ApiException ex) { Ui.Error(Owner, ex.Message); }
    }

    private async Task<bool> ToggleCampaignAsync(JsonElement row)
    {
        var next = J.Str(row, "status") == "HOAT_DONG" ? "NGUNG_HOAT_DONG" : "HOAT_DONG";
        if (!Ui.Confirm(Owner, next == "HOAT_DONG" ? $"Bật đợt \"{J.Str(row, "name")}\"?"
                : $"Tắt cả đợt \"{J.Str(row, "name")}\"?\nMọi hình thức trong đợt ngừng áp dụng cho booking mới. Booking đã đặt và voucher đã tặng vẫn giữ.")) return false;
        await Api.PatchJsonAsync($"v1/promotions/campaigns/{J.Long(row, "id")}/status", new { status = next });
        return true;
    }

    // ---------------------------------------------------------------------
    // Hộp thoại thêm / sửa đợt khuyến mãi
    // ---------------------------------------------------------------------
    private sealed record OfferEditor(string Type, Control Panel, CheckBox Enabled, Func<object> Read, Func<string?> Validate, Func<string?> Code);

    /// <summary>Ô tìm khách (tên / SĐT / email) + danh sách chọn; trả về panel và hàm đọc id khách đã chọn.</summary>
    private (FlowLayoutPanel Panel, Func<long?> Selected) CustomerPicker(long? currentId, string? currentName, string emptyText)
    {
        var panel = new FlowLayoutPanel { Height = 40, WrapContents = false, BackColor = Color.Transparent };
        var search = Inputs.Text(); search.Width = 200; search.PlaceholderText = "Tên, SĐT, email…"; search.Margin = new Padding(0, 4, 8, 0);
        var find = new FlatButton { Text = "Tìm", Size = new Size(70, 32), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border, Margin = new Padding(0, 4, 8, 0) };
        var list = Inputs.Combo([new Choice<long?>(emptyText, null)]); list.Width = 320; list.Margin = new Padding(0, 4, 0, 0);
        if (currentId is { } id)
        {
            list.Items.Add(new Choice<long?>(currentName ?? $"Khách #{id}", id));
            list.SelectedIndex = 1;
        }
        panel.Controls.AddRange([search, find, list]);
        async Task FindAsync()
        {
            try
            {
                var found = await Api.FindCustomersAsync(search.Text.Trim());
                list.Items.Clear();
                list.Items.Add(new Choice<long?>(found.Count == 0 ? "Không tìm thấy khách" : emptyText, null));
                foreach (var c in found) list.Items.Add(new Choice<long?>($"{c.FullName} · {c.Phone ?? c.Email ?? "—"}", c.Id));
                list.SelectedIndex = found.Count == 1 ? 1 : 0;
                if (found.Count > 1) list.DroppedDown = true;
            }
            catch (ApiException ex) { Ui.Error(Owner, ex.Message); }
        }
        find.Click += async (_, _) => await FindAsync();
        search.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await FindAsync(); } };
        return (panel, () => (list.SelectedItem as Choice<long?>)?.Value);
    }

    private async Task<bool> EditCampaignAsync(JsonElement? row)
    {
        var types = await lookups.RoomTypesAsync();
        var services = J.Items(await Api.GetJsonAsync("v1/services/manage?status=HOAT_DONG&pageSize=200"))
            .Select(s => ($"{J.Str(s, "ten_dich_vu")} ({J.Str(s, "don_vi_tinh")})", (object)J.Long(s, "id"))).ToList();
        var dlg = new FormDialog(row is null ? "Thêm đợt khuyến mãi" : "Sửa đợt khuyến mãi", 900,
            "Khách chọn 1 trong các hình thức đang bật. Ngày, thứ, mức ưu tiên dùng chung cho cả đợt; mỗi hình thức có mức giảm, giới hạn lượt và bật/tắt riêng. " +
            "Booking đã đặt giữ nguyên giá.", columns: 4);
        dlg.TextField("code", "Mã đợt", FormDialog.S(row, "code"), required: true);
        dlg.TextField("name", "Tên đợt", FormDialog.S(row, "name"), required: true, span: 2);
        dlg.Number("priority", "Mức ưu tiên", FormDialog.D(row, "priority", 10), 0, 1000);
        dlg.Date("from", "Từ ngày", FormDialog.Day(row, "from") ?? DateTime.Today);
        dlg.Date("to", "Đến ngày", FormDialog.Day(row, "to") ?? DateTime.Today.AddMonths(1));
        dlg.Codes("status", "Trạng thái đợt", FormDialog.S(row, "status") ?? "HOAT_DONG", "HOAT_DONG", "NGUNG_HOAT_DONG");
        dlg.Combo("scope", "Phạm vi",
            new (string Text, string Value)[] { ("Công khai – hiện trên web và tại quầy", "CONG_KHAI"), ("Nội bộ – chỉ lễ tân / quản lý áp dụng tại quầy", "NOI_BO") },
            FormDialog.S(row, "scope") ?? "CONG_KHAI", span: 2);
        var (partnerPanel, partnerId) = CustomerPicker(FormDialog.L(row, "customer_id"), FormDialog.S(row, "customer_name"),
            "— Không, áp dụng cho mọi khách —");
        dlg.Custom("customer_id", "Dành riêng cho khách hàng / đối tác (vd công ty tour ký hợp đồng giá) – chọn thì đợt tự thành Nội bộ", partnerPanel, () => partnerId());

        var selected = row is { } r0 ? J.Items(r0, "weekdays").Select(d => d.GetInt32()).ToList() : new List<int> { 1, 2, 3, 4, 5, 6, 7 };
        var dayBoxes = new FlowLayoutPanel { Height = 34, WrapContents = false, BackColor = Color.Transparent };
        var checks = Weekdays.Select((d, i) => new CheckBox { Text = d, Checked = selected.Contains(i + 1), AutoSize = true, Margin = new Padding(0, 6, 14, 0) }).ToList();
        dayBoxes.Controls.AddRange(checks.ToArray<Control>());
        dlg.Custom("weekdays", "Áp dụng vào các thứ", dayBoxes, () => checks.Select((c, i) => (c, i)).Where(x => x.c.Checked).Select(x => x.i + 1).ToList());

        var offers = row is { } r1 ? J.Items(r1, "offers").ToDictionary(o => J.Str(o, "type")) : new Dictionary<string, JsonElement>();
        var editors = new[]
        {
            OfferSection("UU_DAI", offers.TryGetValue("UU_DAI", out var a) ? a : null, row is null, 10, types, services),
            OfferSection("VOUCHER", offers.TryGetValue("VOUCHER", out var b) ? b : null, false, 20, types, services),
            OfferSection("DON_NHOM", offers.TryGetValue("DON_NHOM", out var c) ? c : null, false, 15, types, services)
        };
        foreach (var ed in editors) dlg.Custom(ed.Type, "", ed.Panel, ed.Read);
        dlg.TextField("description", "Mô tả (đợt công khai: hiện cho khách trên web)", FormDialog.S(row, "description"), span: 4, multiline: true);

        dlg.Validator = v =>
        {
            if (((List<int>)v["weekdays"]!).Count == 0) return "Chọn ít nhất một thứ áp dụng.";
            if (string.CompareOrdinal((string)v["from"]!, (string)v["to"]!) > 0) return "Ngày kết thúc phải sau ngày bắt đầu.";
            if (!editors.Any(x => x.Enabled.Checked) && !offers.Any()) return "Bật ít nhất một hình thức (ưu đãi, voucher hoặc đơn nhóm).";
            var isInternal = v["customer_id"] is not null || (string?)v["scope"] == "NOI_BO";
            if (!isInternal && editors.FirstOrDefault(x => x.Type == "VOUCHER") is { } vEd && vEd.Enabled.Checked && vEd.Code() is null)
                return "Voucher của đợt công khai cần mã chung. Đợt nội bộ (vd bồi thường) có thể để trống mã, chỉ dùng để tặng voucher riêng.";
            return editors.Where(x => x.Enabled.Checked).Select(x => x.Validate()).FirstOrDefault(x => x is not null);
        };
        dlg.OnSubmit = v =>
        {
            var body = new
            {
                code = ((string)v["code"]!).Trim().ToUpperInvariant(),
                name = ((string)v["name"]!).Trim(),
                from = v["from"], to = v["to"],
                priority = Convert.ToInt32(v["priority"]),
                weekdays = v["weekdays"],
                offer = v["UU_DAI"], voucher = v["VOUCHER"], group = v["DON_NHOM"],
                description = string.IsNullOrWhiteSpace(v["description"] as string) ? null : ((string)v["description"]!).Trim(),
                status = v["status"],
                scope = v["customer_id"] is null ? v["scope"] : "NOI_BO",
                customer_id = v["customer_id"]
            };
            return row is { } r ? Api.PutJsonAsync($"v1/promotions/campaigns/{J.Long(r, "id")}", body) : Api.PostJsonAsync("v1/promotions/campaigns", body);
        };
        return dlg.ShowFor(Owner);
    }

    /// <summary>Khung một hình thức trong hộp thoại đợt: ô bật, điều kiện, bảng mức giảm theo loại phòng, bảng quà tặng.</summary>
    private static OfferEditor OfferSection(string type, JsonElement? offer, bool enabledByDefault, decimal defaultPercent,
        List<(string Text, long Value)> types, List<(string Text, object Value)> services)
    {
        var hint = type switch
        {
            "UU_DAI" => "khách chọn khi đặt phòng, có thể kèm quà tặng dịch vụ",
            "VOUCHER" => "khách nhập mã, chỉ giảm giá (thường giảm cao hơn vì không kèm quà)",
            _ => "khách chọn được khi đặt đủ số phòng, có thể kèm quà tặng"
        };
        var panel = new RoundedPanel { Padding = new Padding(14, 10, 14, 10), Margin = new Padding(0, 6, 0, 6), FillColor = AppTheme.Background };
        var enabled = new CheckBox
        {
            Text = $"{TypeName(type)} · {hint}", AutoSize = true, Font = AppTheme.BodyBold,
            Checked = offer is { } o0 ? J.Str(o0, "status") == "HOAT_DONG" : enabledByDefault, Location = new Point(14, 10)
        };
        panel.Controls.Add(enabled);

        // Hàng điều kiện
        var fields = new FlowLayoutPanel { Location = new Point(14, 42), Height = 36, WrapContents = false, BackColor = Color.Transparent, AutoSize = false };
        NumericUpDown Field(string caption, decimal value, decimal min, decimal max, int width = 70)
        {
            fields.Controls.Add(new Label { Text = caption, AutoSize = true, Font = AppTheme.Small, ForeColor = AppTheme.TextSoft, Margin = new Padding(0, 8, 6, 0) });
            var n = Inputs.Number(value, min, max);
            n.Width = width; n.Margin = new Padding(0, 2, 16, 0);
            fields.Controls.Add(n);
            return n;
        }
        var maxUses = Field("Giới hạn lượt (0 = không giới hạn)", offer is { } o1 && J.Has(o1, "max_uses") ? J.Int(o1, "max_uses") : 0, 0, 1_000_000, 80);
        TextBox? voucherCode = null;
        NumericUpDown? giftAfter = null, giftDays = null, minRooms = null;
        if (type == "VOUCHER")
        {
            fields.Controls.Add(new Label { Text = "Mã voucher chung (đợt nội bộ được để trống)", AutoSize = true, Font = AppTheme.Small, ForeColor = AppTheme.TextSoft, Margin = new Padding(0, 8, 6, 0) });
            voucherCode = Inputs.Text(offer is { } o2 ? J.StrOrNull(o2, "voucher_code") : null);
            voucherCode.Width = 120; voucherCode.CharacterCasing = CharacterCasing.Upper; voucherCode.Margin = new Padding(0, 2, 16, 0);
            fields.Controls.Add(voucherCode);
            giftAfter = Field("Tự tặng khi ở từ (đêm, 0 = không)", offer is { } o3 && J.Has(o3, "gift_after_nights") ? J.Int(o3, "gift_after_nights") : 0, 0, 365, 60);
            giftDays = Field("Hạn voucher tặng (ngày)", offer is { } o4 && J.Has(o4, "gift_valid_days") ? J.Int(o4, "gift_valid_days") : 90, 1, 3650, 70);
        }
        if (type == "DON_NHOM")
            minRooms = Field("Từ số phòng", offer is { } o5 && J.Has(o5, "min_rooms") ? J.Int(o5, "min_rooms") : 3, 2, 100, 60);
        panel.Controls.Add(fields);

        // Bảng mức giảm theo loại phòng (+ bảng quà tặng bên phải, trừ voucher)
        var typeItems = types.Select(t => (t.Text, (object)t.Value)).ToList();
        var levels = new LinesEditor(150, true,
            new LineCol("room_type_id", "Phòng áp dụng", LineKind.Combo, 130, typeItems),
            new LineCol("adjustment_type", "Cách giảm", LineKind.Combo, 85, [(Labels.Of("GIAM_%"), "GIAM_%"), (Labels.Of("GIAM_TIEN"), "GIAM_TIEN")]),
            new LineCol("value", "Mức (% hoặc đ/đêm)", LineKind.Number, 80));
        if (offer is { } o6)
            foreach (var l in J.Items(o6, "lines"))
                levels.AddRow(new Dictionary<string, object?> { ["room_type_id"] = J.Long(l, "room_type_id"), ["adjustment_type"] = J.Str(l, "adjustment_type"), ["value"] = J.Dec(l, "value") });
        else
            foreach (var t in types)
                levels.AddRow(new Dictionary<string, object?> { ["room_type_id"] = t.Value, ["adjustment_type"] = "GIAM_%", ["value"] = defaultPercent });

        LinesEditor? gifts = null;
        if (type != "VOUCHER")
        {
            gifts = new LinesEditor(150, true,
                new LineCol("service_id", "Quà tặng (dịch vụ)", LineKind.Combo, 130, services),
                new LineCol("unit", "Cách tính", LineKind.Combo, 120, GiftUnits.Select(u => (u.Text, (object)u.Code)).ToList()),
                new LineCol("quantity", "Số lượng", LineKind.Number, 55, Decimals: 2),
                new LineCol("max_per_use", "Tối đa mỗi lần", LineKind.Number, 65, Decimals: 2));
            if (offer is { } o7)
                foreach (var g in J.Items(o7, "gifts"))
                    gifts.AddRow(new Dictionary<string, object?>
                    {
                        ["service_id"] = J.Long(g, "service_id"), ["unit"] = J.Str(g, "unit"), ["quantity"] = J.Dec(g, "quantity"),
                        ["max_per_use"] = J.Has(g, "max_per_use") ? J.Dec(g, "max_per_use") : null
                    });
        }
        var tables = new TableLayoutPanel { Location = new Point(14, 84), Height = 178, ColumnCount = gifts is null ? 1 : 2, BackColor = Color.Transparent };
        tables.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        tables.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        if (gifts is null) tables.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        else { tables.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45)); tables.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55)); }
        tables.Controls.Add(Inputs.Caption("Mức giảm theo loại phòng (xóa dòng loại phòng không áp dụng)", AppTheme.SmallBold, AppTheme.TextSoft), 0, 0);
        levels.Dock = DockStyle.Fill; levels.Margin = new Padding(0, 0, gifts is null ? 0 : 10, 0);
        tables.Controls.Add(levels, 0, 1);
        if (gifts is not null)
        {
            tables.Controls.Add(Inputs.Caption("Quà tặng dịch vụ · \"Tối đa mỗi lần\" cho dịch vụ tính theo kg… (để trống = không giới hạn)", AppTheme.SmallBold, AppTheme.TextSoft), 1, 0);
            gifts.Dock = DockStyle.Fill;
            tables.Controls.Add(gifts, 1, 1);
        }
        panel.Controls.Add(tables);
        panel.Height = 84 + tables.Height + 12;
        panel.Resize += (_, _) => { fields.Width = panel.ClientSize.Width - 28; tables.Width = panel.ClientSize.Width - 28; };

        void Sync() { fields.Enabled = tables.Enabled = enabled.Checked; }
        enabled.CheckedChanged += (_, _) => Sync();
        Sync();

        object Read() => new
        {
            enabled = enabled.Checked,
            lines = levels.Lines().Select(x => new
            {
                room_type_id = Convert.ToInt64(x["room_type_id"]),
                adjustment_type = (string)x["adjustment_type"]!,
                value = Convert.ToDecimal(x["value"])
            }).ToList(),
            max_uses = maxUses.Value > 0 ? (int?)maxUses.Value : null,
            voucher_code = string.IsNullOrWhiteSpace(voucherCode?.Text) ? null : voucherCode.Text.Trim().ToUpperInvariant(),
            gift_after_nights = giftAfter is { Value: > 0 } ga ? (int?)ga.Value : null,
            gift_valid_days = giftDays is null ? null : (int?)giftDays.Value,
            min_rooms = minRooms is null ? null : (int?)minRooms.Value,
            gifts = gifts?.Lines().Select(x => new
            {
                service_id = Convert.ToInt64(x["service_id"]),
                unit = (string)x["unit"]!,
                quantity = Convert.ToDecimal(x["quantity"]),
                max_per_use = x["max_per_use"] is null ? (decimal?)null : Convert.ToDecimal(x["max_per_use"])
            }).ToList()
        };

        string? Validate()
        {
            var name = TypeName(type);
            var l = levels.Lines();
            if (l.Count == 0) return $"{name}: thêm ít nhất một loại phòng áp dụng.";
            if (l.Any(x => x["room_type_id"] is null || x["adjustment_type"] is null || x["value"] is null)) return $"{name}: mỗi dòng cần đủ loại phòng, cách giảm và mức.";
            if (l.Select(x => x["room_type_id"]).Distinct().Count() != l.Count) return $"{name}: mỗi loại phòng chỉ một dòng.";
            if (l.Any(x => Convert.ToDecimal(x["value"]) <= 0)) return $"{name}: mức giảm phải lớn hơn 0.";
            if (l.Any(x => (string?)x["adjustment_type"] == "GIAM_%" && Convert.ToDecimal(x["value"]) > 100)) return $"{name}: giảm theo % tối đa 100.";
            if (voucherCode is not null && voucherCode.Text.Trim().Length is > 0 and < 3) return "Voucher: mã voucher chung ít nhất 3 ký tự.";
            if (gifts is not null)
            {
                var g = gifts.Lines();
                if (g.Any(x => x["service_id"] is null || x["unit"] is null || x["quantity"] is null)) return $"{name}: mỗi quà tặng cần đủ dịch vụ, cách tính và số lượng.";
                if (g.Select(x => x["service_id"]).Distinct().Count() != g.Count) return $"{name}: mỗi dịch vụ tặng chỉ một dòng.";
                if (g.Any(x => Convert.ToDecimal(x["quantity"]) <= 0)) return $"{name}: số lượng quà tặng phải lớn hơn 0.";
            }
            return null;
        }

        return new OfferEditor(type, panel, enabled, Read, Validate,
            () => string.IsNullOrWhiteSpace(voucherCode?.Text) ? null : voucherCode.Text.Trim());
    }

    // =====================================================================
    // Voucher đã tặng
    // =====================================================================
    private DataView GiftList()
    {
        var view = new DataView(Session, "Voucher đã tặng")
        {
            Loader = q => Api.GetJsonAsync(ApiClient.Url("v1/promotions/gift-vouchers", ("status", q.Status), ("q", q.Search))),
            ServerSearch = true // API tìm cả SĐT khách, tên đợt, booking (không phải cột hiển thị)
        };
        view.AddSearch("Mã voucher, khách, đợt…", 200);
        view.AddStatusFilter(null, "CHUA_DUNG", "DA_DUNG", "HET_HAN", "DA_THU_HOI")
            .Columns(
                Col.Text("Mã voucher", "code", 110),
                Col.Text("Đợt", "campaign_code", 70),
                Col.Text("Tặng cho", "customer_name", 120),
                Col.Custom("Dùng cho", e => J.Bool(e, "transferable") ? "Ai có mã" : "Chỉ khách này", 80),
                Col.Label("Cách tặng", "method", 70),
                Col.Custom("Hạn dùng", e => $"{J.Day(e, "expires_on"):dd/MM/yyyy}", 75),
                Col.Status("Trạng thái", "status", 80))
            .AddAction("Thu hồi", r => RevokeAsync(r!.Value), "PRICING_WRITE")
            .AddAction("Tặng voucher", _ => GiveVoucherAsync(), "PRICING_WRITE", needsRow: false, primary: true);
        return view;
    }

    private static Task<IEnumerable<Control>> GiftDetailAsync(JsonElement e)
    {
        var phone = J.StrOrNull(e, "customer_phone");
        IEnumerable<Control> controls =
        [
            SplitDetailView.Info(
                ("Mức giảm", J.Str(e, "discount") + " · chỉ giảm giá, không kèm quà"),
                ("Đợt khuyến mãi", $"{J.Str(e, "campaign_name")} ({J.Str(e, "campaign_code")})"),
                ("Tặng cho", J.StrOrNull(e, "customer_name") is { } n ? (phone is null ? n : $"{n} · {phone}") : "—"),
                ("Dùng cho", J.Bool(e, "transferable")
                    ? "Ai có mã cũng dùng được (voucher trao tay / in giấy)"
                    : "Chỉ khách được tặng (voucher trong ví: web chọn khi đã đăng nhập, quầy chọn đúng khách)"),
                ("Cách tặng", J.Str(e, "method") == "TU_DONG"
                    ? $"Tự động sau khi trả phòng{(J.StrOrNull(e, "source_booking_code") is { } sb ? $" (booking {sb})" : "")}"
                    : "Tặng tay"),
                ("Lý do", J.StrOrNull(e, "reason")),
                ("Người tặng", J.StrOrNull(e, "issued_by") ?? "Hệ thống"),
                ("Ngày tặng", $"{J.Time(e, "issued_at"):dd/MM/yyyy HH:mm}"),
                ("Hạn dùng", $"{J.Day(e, "expires_on"):dd/MM/yyyy}"),
                ("Trạng thái", Labels.Of(J.Str(e, "status")) + (J.StrOrNull(e, "used_booking_code") is { } ub ? $" · booking {ub}" : "")),
                ("Đã gửi khách", J.Bool(e, "transferable")
                    ? "Thông báo tài khoản web và email (có ghi mã voucher)"
                    : "Thông báo tài khoản web và email (KHÔNG ghi mã – voucher nằm trong mục Voucher của tôi)"))
        ];
        return Task.FromResult(controls);
    }

    private async Task<bool> GiveVoucherAsync()
    {
        var campaigns = J.Items(await Api.GetJsonAsync("v1/promotions/campaigns"));
        // Đợt "Bồi thường" (nội bộ, không mã chung) lên đầu để tặng voucher đền bù nhanh
        var offers = campaigns.OrderByDescending(c => J.Str(c, "code") == "BOI_THUONG").ThenByDescending(c => J.Str(c, "phase") == "DANG_CHAY")
            .SelectMany(c => J.Items(c, "offers").Where(o => J.Str(o, "type") == "VOUCHER")
                .Select(o => ($"{J.Str(c, "name")} · {J.StrOrNull(o, "voucher_code") ?? "chỉ voucher riêng"} · {string.Join(", ", J.Items(o, "lines").Select(LevelText).Distinct().Take(1))}",
                    (object)J.Long(o, "id"), J.Has(o, "gift_valid_days") ? J.Int(o, "gift_valid_days") : 90)))
            .ToList();
        if (offers.Count == 0)
        {
            Ui.Info(Owner, "Chưa có đợt khuyến mãi nào có hình thức Voucher. Thêm hoặc sửa một đợt, bật hình thức Voucher trước.");
            return false;
        }
        var dlg = new FormDialog("Tặng voucher", 660,
            "Hệ thống sinh một voucher riêng, lưu vào ví (tài khoản web) của khách và báo qua thông báo / email. Voucher chỉ giảm giá, dùng một lần. " +
            "Mặc định chỉ khách được tặng dùng (thông báo không ghi mã). Tích \"Cho phép chuyển nhượng\" nếu là voucher trao tay / in giấy. " +
            "Bồi thường: chọn đợt \"Bồi thường / chăm sóc khách hàng\" và nhập mức giảm riêng nếu cần.");
        var offerBox = dlg.Combo("offer_id", "Voucher của đợt", offers.Select(o => (o.Item1, o.Item2)), offers[0].Item2, span: 2);

        var (customerPanel, customerId) = CustomerPicker(null, null, "— Chọn khách —");
        dlg.Custom("customer_id", "Tặng cho khách", customerPanel, () => customerId());

        var days = dlg.Number("valid_days", "Hạn dùng (ngày)", offers[0].Item3, 1, 3650);
        offerBox.SelectedIndexChanged += (_, _) =>
        {
            var id = (offerBox.SelectedItem as Choice<object?>)?.Value;
            if (offers.FirstOrDefault(o => Equals(o.Item2, id)) is { Item1: not null } match) days.Value = match.Item3;
        };
        dlg.Combo("discount_type", "Mức giảm của voucher này",
            new (string Text, string Value)[] { ("Theo mức của đợt", ""), ("Giảm % mỗi đêm", "GIAM_%"), ("Giảm tiền mỗi đêm", "GIAM_TIEN") }, "", span: 1);
        dlg.Number("discount_value", "Mức giảm riêng (% hoặc đ/đêm)", 0, 0, 100_000_000);
        dlg.TextField("reason", "Lý do tặng", null, required: true, span: 2, multiline: true);
        // 05/12/2026: mặc định voucher nằm trong ví của khách, chỉ khách đó dùng; tích ô này cho voucher trao tay (ai có mã cũng dùng).
        dlg.Check("transferable", "Cho phép chuyển nhượng (voucher trao tay / in giấy – ai có mã cũng dùng được)", false, span: 2);
        dlg.Validator = v =>
        {
            if (v["customer_id"] is null) return "Tìm và chọn khách được tặng voucher.";
            var type = v["discount_type"] as string;
            var value = Convert.ToDecimal(v["discount_value"]);
            if (!string.IsNullOrEmpty(type) && value <= 0) return "Nhập mức giảm riêng lớn hơn 0 (hoặc chọn \"Theo mức của đợt\").";
            if (type == "GIAM_%" && value > 100) return "Giảm theo % tối đa 100.";
            return null;
        };
        dlg.OnSubmit = async v =>
        {
            var result = await Api.PostJsonAsync("v1/promotions/gift-vouchers", new
            {
                offer_id = (long)v["offer_id"]!,
                customer_id = (long)v["customer_id"]!,
                reason = ((string)v["reason"]!).Trim(),
                valid_days = Convert.ToInt32(v["valid_days"]),
                discount_type = string.IsNullOrEmpty(v["discount_type"] as string) ? null : v["discount_type"],
                discount_value = string.IsNullOrEmpty(v["discount_type"] as string) ? null : (decimal?)Convert.ToDecimal(v["discount_value"]),
                transferable = (bool)v["transferable"]!
            });
            Ui.Info(Owner, (bool)v["transferable"]!
                ? $"Đã tặng voucher {J.Str(result, "code")}, hạn dùng đến {J.Day(result, "expires_on"):dd/MM/yyyy}. Ai có mã cũng dùng được – đưa mã cho khách."
                : $"Đã tặng voucher {J.Str(result, "code")} vào ví của khách, hạn dùng đến {J.Day(result, "expires_on"):dd/MM/yyyy}. Chỉ khách này dùng được (web: chọn trong Voucher của bạn; quầy: chọn đúng khách).");
        };
        return dlg.ShowFor(Owner);
    }

    private async Task<bool> RevokeAsync(JsonElement row)
    {
        if (J.Str(row, "status") is "DA_DUNG" or "DA_THU_HOI")
        {
            Ui.Info(Owner, "Chỉ thu hồi được voucher chưa dùng.");
            return false;
        }
        if (!Ui.Confirm(Owner, $"Thu hồi voucher {J.Str(row, "code")} của {J.Str(row, "customer_name")}?\nKhách sẽ không dùng được mã này nữa.")) return false;
        await Api.PostJsonAsync($"v1/promotions/gift-vouchers/{J.Long(row, "id")}/revoke", new { });
        return true;
    }

    // =====================================================================
    // Lịch sử khuyến mãi: danh sách bên trái, chi tiết lượt dùng bên phải (giống trang Hóa đơn)
    // =====================================================================
    private DataView History()
    {
        var from = Inputs.Date(DateTime.Today.AddMonths(-3));
        var to = Inputs.Date(DateTime.Today);
        from.Width = to.Width = 130;
        var summary = Inputs.Caption("", AppTheme.SmallBold, AppTheme.TextSoft);
        var view = new DataView(Session, "Lịch sử sử dụng khuyến mãi") { ServerSearch = true }; // API tìm cả SĐT, mã đợt, mã voucher
        view.Loader = async q =>
        {
            var data = await Api.GetJsonAsync(ApiClient.Url("v1/promotions/usages",
                ("from", DateOnly.FromDateTime(from.Value)), ("to", DateOnly.FromDateTime(to.Value)), ("q", q.Search)));
            var items = J.Items(data);
            var counted = items.Where(e => J.Bool(e, "counted")).ToList();
            summary.Text = $"{counted.Count} lượt sử dụng · giảm tiền phòng {J.MoneyVnd(counted.Sum(e => J.Dec(e, "discount")))}"
                           + $" · dịch vụ tặng {J.MoneyVnd(counted.Sum(e => J.Dec(e, "free_services")))}"
                           + (items.Count > counted.Count ? $" · {items.Count - counted.Count} booking đã hủy (không tính lượt)" : "");
            return data;
        };
        view.AddSearch("Booking, khách, đợt, mã voucher…", 230);
        view.AddFilter(Inputs.Caption("Đặt từ", AppTheme.SmallBold, AppTheme.TextSoft));
        view.AddFilter(from);
        view.AddFilter(Inputs.Caption("đến", AppTheme.SmallBold, AppTheme.TextSoft));
        view.AddFilter(to);
        view.AddApplyButton("Xem");
        view.AddFilter(summary);
        view.IdPath = "usage_key";
        view.Columns(
            Col.Custom("Ngày đặt", e => $"{J.Time(e, "booked_at"):dd/MM/yyyy}", 80),
            Col.Text("Booking", "booking_code", 70),
            Col.Text("Khách hàng", "customer_name", 130),
            Col.Text("Khuyến mãi", "promotion_name", 150),
            Col.Money("Đã giảm", "discount", 80));
        return view;
    }

    /// <summary>Khung phải tab Lịch sử: thông tin lượt dùng, các đêm được giảm, quà tặng đã dùng.</summary>
    private async Task<IEnumerable<Control>> UsageDetailAsync(JsonElement e)
    {
        var detail = await Api.GetJsonAsync($"v1/promotions/usages/{J.Long(e, "booking_id")}");
        var nights = J.Items(detail, "nights");
        var gifts = J.Items(detail, "gifts");
        var phone = J.StrOrNull(e, "customer_phone");
        var promo = $"{J.Str(e, "campaign_name")} · {Labels.Of(J.Str(e, "type"))}"
                    + (J.StrOrNull(e, "voucher_code") is { } code ? $" · mã {code}{(J.Bool(e, "gift_voucher") ? " (voucher tặng)" : "")}" : "");
        var controls = new List<Control>
        {
            SplitDetailView.Info(
                ("Khách hàng", phone is null ? J.Str(e, "customer_name") : $"{J.Str(e, "customer_name")} · {phone}"),
                ("Ngày đặt", $"{J.Time(e, "booked_at"):dd/MM/yyyy HH:mm} · {ChannelText(J.Str(e, "channel"))}"),
                ("Nhận – trả", $"{J.Time(e, "check_in"):dd/MM} – {J.Time(e, "check_out"):dd/MM/yyyy} · {J.Int(e, "rooms")} phòng"),
                ("Trạng thái", Labels.Of(J.Str(e, "booking_status")) + (J.Bool(e, "counted") ? " · tính lượt" : " · không tính lượt")),
                ("Khuyến mãi", promo),
                ("Tổng booking", J.MoneyVnd(J.Dec(e, "booking_total"))),
                ("Đã giảm tiền phòng", J.MoneyVnd(J.Dec(e, "discount"))),
                ("Dịch vụ được tặng", J.MoneyVnd(J.Dec(e, "free_services")))),
            SplitDetailView.Section($"Các đêm được giảm ({nights.Count})"),
            SplitDetailView.Table(nights, 10,
                Col.Custom("Đêm", n => $"{J.Day(n, "date"):dd/MM/yyyy}", 75),
                Col.Text("Phòng", "room_number", 55),
                Col.Money("Giá gốc", "base_price", 80),
                Col.Money("Giảm", "discount", 75))
        };
        if (gifts.Count > 0)
        {
            controls.Add(SplitDetailView.Section("Quà tặng đã dùng"));
            controls.Add(SplitDetailView.Table(gifts, 8,
                Col.Text("Dịch vụ", "service_name", 100),
                Col.Text("Hạn mức", "rule", 130),
                Col.Custom("Đã dùng", g => $"{J.Dec(g, "used_total"):0.##} / {J.Dec(g, "total"):0.##} {J.Str(g, "unit")}", 80)));
        }
        return controls;
    }
}
