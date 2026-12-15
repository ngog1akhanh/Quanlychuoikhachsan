using HotelAdmin.Controls;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Forms.Dialogs;

/// <summary>
/// Tạo booking tại quầy (mục 7.2): chọn ngày → tìm phòng trống → chọn phòng (xem giá từng đêm) →
/// chọn khách có sẵn hoặc nhập khách vãng lai → (tùy chọn) thu cọc để xác nhận ngay (mục 7.3).
/// Không thu cọc: booking ở trạng thái Giữ chỗ 15 phút theo dịch vụ booking dùng chung.
/// </summary>
public sealed class DlgCreateBooking : DialogBase
{
    private readonly ApiClient api;

    // Thời gian, số khách
    private readonly DateTimePicker checkIn = Inputs.Date(DateTime.Today.AddHours(14), true);
    private readonly DateTimePicker checkOut = Inputs.Date(DateTime.Today.AddDays(1).AddHours(12), true);
    private readonly NumericUpDown adults = Inputs.Number(2, 1, 50);
    private readonly NumericUpDown children = Inputs.Number(0, 0, 50);

    // Phòng
    private readonly DataGridView rooms = new();
    private readonly Label selection = Inputs.Caption("Chưa chọn phòng.", AppTheme.BodyBold);
    private List<AvailableRoom> available = [];
    // 14/12/2026 (feedback GV): form tạo booking chỉ hiện phòng đang Sẵn sàng (bỏ Đang ở / Cần dọn / Đang dọn).
    private CancellationTokenSource? roomSearchCts;
    private decimal total;
    private int priceVersion;

    // Khách
    private readonly RadioButton existingCustomer = new() { Text = "Khách có sẵn", Checked = true, AutoSize = true };
    private readonly RadioButton newCustomer = new() { Text = "Khách mới / vãng lai", AutoSize = true };
    private readonly TextBox customerSearch = Inputs.Text();
    private readonly ListBox customerList = new() { Height = 120, Font = AppTheme.Body, BorderStyle = BorderStyle.FixedSingle };
    private readonly TextBox newName = Inputs.Text();
    private readonly TextBox newPhone = Inputs.Text();
    private readonly TextBox newEmail = Inputs.Text();
    private readonly TextBox newIdentity = Inputs.Text();
    private readonly Panel existingPanel = new() { Height = 214 };
    // 07/12/2026: nút "…" mở tra cứu khách nâng cao; chọn xong tự điền khách vào danh sách và dòng tóm tắt.
    private readonly FlatButton findCustomer = FrmLookup.DotsButton("Tra cứu khách hàng nâng cao (nhiều điều kiện)");
    private readonly Label pickedCustomer = Inputs.Caption("", AppTheme.Small, AppTheme.TextSoft);
    private readonly Panel newPanel = new() { Height = 190, Visible = false };

    // Khác
    private readonly ComboBox channel = Inputs.Combo([new Choice<string>("Tại quầy", "QUAY"), new Choice<string>("Điện thoại", "DIEN_THOAI")]);
    private readonly TextBox special = Inputs.Text(null, true, 56);
    // Khuyến mãi (mục Khuyến mãi): khách chọn 1 – ưu đãi / đơn nhóm của đợt đang chạy, HOẶC nhập mã voucher.
    private readonly ComboBox promotion = Inputs.Combo([new Choice<long?>("Không dùng khuyến mãi", null)]);
    private readonly TextBox voucher = Inputs.Text();
    // 05/12/2026: voucher trong ví của khách đang chọn (bồi thường, cảm ơn...) – lễ tân chọn, khách không cần nhớ mã.
    private readonly ComboBox wallet = Inputs.Combo([new Choice<string?>("— Không dùng voucher trong ví —", null)]);
    private readonly Label voucherNote = Inputs.Caption("", AppTheme.Small, AppTheme.TextMuted);
    private readonly CheckBox takeDeposit = new() { Text = "Thu cọc ngay (xác nhận booking)", AutoSize = true, Checked = true };
    private readonly ComboBox method = Inputs.Combo([]);
    private readonly NumericUpDown deposit = Inputs.Number(0, 0, 10_000_000_000, 0, 50000);

    private CancellationTokenSource? searchCts;

    public DlgCreateBooking(ApiClient api)
        : base("Tạo booking tại quầy", 1120, 760, "Booking đủ cọc được xác nhận ngay; chưa cọc sẽ giữ phòng 15 phút.")
    {
        this.api = api;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AppTheme.Surface };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(BuildLeft(), 0, 0);
        layout.Controls.Add(BuildRight(), 1, 0);
        Body.AutoScroll = false;
        Body.Controls.Add(layout);

        AddButton("Tạo booking", true, async (_, _) => await SaveAsync());
        AddCancelButton();
        Shown += async (_, _) =>
        {
            await RunAsync(async () => DlgDeposit.FillMethods(method, await api.GetPaymentMethodsAsync()));
            await SearchRoomsAsync();
            await SearchCustomersAsync();
            await LoadPromotionsAsync();
        };
    }

    /// <summary>Booking vừa tạo (sau khi OK).</summary>
    public FrontDeskBookingDetail? CreatedBooking { get; private set; }

    // =====================================================================
    private Control BuildLeft()
    {
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 18, 0), BackColor = AppTheme.Surface };
        var top = new FormGrid(4);
        top.Add("Nhận phòng", checkIn);
        top.Add("Trả phòng", checkOut);
        top.Add("Người lớn", adults);
        top.Add("Trẻ em", children);
        var find = new FlatButton { Text = "Tìm phòng sẵn sàng", IconGlyph = Glyph.Search, Size = new Size(190, 36) };
        find.Click += async (_, _) => await SearchRoomsAsync();
        top.AddFull(find);
        find.Anchor = AnchorStyles.Left | AnchorStyles.Top;

        // Đổi ngày → tự tìm lại (không cần bấm nút).
        checkIn.ValueChanged += async (_, _) => await ScheduleRoomSearchAsync();
        checkOut.ValueChanged += async (_, _) => await ScheduleRoomSearchAsync();

        rooms.Dock = DockStyle.Fill;
        rooms.BackgroundColor = AppTheme.Surface;
        rooms.BorderStyle = BorderStyle.FixedSingle;
        rooms.RowHeadersVisible = false;
        rooms.AllowUserToAddRows = false;
        rooms.AllowUserToDeleteRows = false;
        rooms.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        rooms.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        rooms.EnableHeadersVisualStyles = false;
        rooms.ColumnHeadersDefaultCellStyle.BackColor = AppTheme.MintSoft;
        rooms.ColumnHeadersDefaultCellStyle.Font = AppTheme.SmallBold;
        rooms.RowTemplate.Height = 32;
        rooms.Columns.Add(new DataGridViewCheckBoxColumn { Name = "pick", HeaderText = "Chọn", FillWeight = 30 });
        rooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "room", HeaderText = "Phòng", FillWeight = 40, ReadOnly = true });
        rooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "floor", HeaderText = "Tầng", FillWeight = 30, ReadOnly = true });
        rooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "type", HeaderText = "Loại phòng", FillWeight = 70, ReadOnly = true });
        rooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "cap", HeaderText = "Sức chứa", FillWeight = 55, ReadOnly = true });
        rooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "price", HeaderText = "Giá/đêm", FillWeight = 60, ReadOnly = true, DefaultCellStyle = { Format = "#,0", Alignment = DataGridViewContentAlignment.MiddleRight } });
        rooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "status", HeaderText = "Hiện trạng", FillWeight = 60, ReadOnly = true, Visible = false });
        rooms.CurrentCellDirtyStateChanged += (_, _) => { if (rooms.IsCurrentCellDirty) rooms.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        rooms.CellValueChanged += async (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 0) await RecalcAsync(); };

        selection.AutoSize = false;
        selection.Height = 44;
        selection.Dock = DockStyle.Bottom;

        panel.Controls.Add(rooms);
        panel.Controls.Add(selection);
        panel.Controls.Add(top);
        return panel;
    }

    private Control BuildRight()
    {
        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8, 0, 0, 0), BackColor = AppTheme.Surface };
        var grid = new FormGrid(2);

        var radios = new FlowLayoutPanel { Height = 30, AutoSize = false, WrapContents = false, BackColor = AppTheme.Surface };
        radios.Controls.Add(existingCustomer);
        radios.Controls.Add(newCustomer);
        grid.Add("Khách hàng", radios, 2);

        // Khách có sẵn: ô tìm + danh sách
        customerSearch.PlaceholderText = "Tên, số điện thoại, email, CCCD…";
        customerSearch.Dock = DockStyle.Fill;
        findCustomer.Dock = DockStyle.Right;
        findCustomer.Click += async (_, _) => await PickCustomerAsync();
        var searchRow = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = AppTheme.Surface };
        searchRow.Controls.Add(customerSearch);
        searchRow.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 6, BackColor = AppTheme.Surface });
        searchRow.Controls.Add(findCustomer);
        customerList.Dock = DockStyle.Top;
        pickedCustomer.AutoSize = false;
        pickedCustomer.Dock = DockStyle.Top;
        pickedCustomer.Height = 48;
        existingPanel.Controls.Add(pickedCustomer);
        existingPanel.Controls.Add(customerList);
        existingPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 4, BackColor = AppTheme.Surface });
        existingPanel.Controls.Add(searchRow);
        customerSearch.TextChanged += async (_, _) => await SearchCustomersAsync();
        grid.Add("Tìm khách", existingPanel, 2);

        // Khách mới
        var newGrid = new FormGrid(2);
        newGrid.Add("Họ tên *", newName, 2);
        newGrid.Add("Số điện thoại", newPhone);
        newGrid.Add("CCCD / Hộ chiếu", newIdentity);
        newGrid.Add("Email", newEmail, 2);
        newPanel.Controls.Add(newGrid);
        grid.Add("Thông tin khách mới", newPanel, 2);

        // Đổi khách: tải lại khuyến mãi (giá hợp đồng riêng của công ty tour / đối tác chỉ hiện khi chọn đúng khách đó)
        customerList.SelectedIndexChanged += async (_, _) => await ReloadPromotionsAsync();
        existingCustomer.CheckedChanged += async (_, _) => await ReloadPromotionsAsync();
        existingCustomer.CheckedChanged += (_, _) =>
        {
            existingPanel.Visible = existingCustomer.Checked;
            newPanel.Visible = !existingCustomer.Checked;
        };

        grid.Add("Kênh đặt", channel);
        grid.Add("Phương thức cọc", method);
        grid.AddFull(takeDeposit);
        grid.Add("Số tiền cọc", deposit);
        grid.Add("Yêu cầu đặc biệt", special, 2);
        voucher.CharacterCasing = CharacterCasing.Upper;
        voucher.PlaceholderText = "Để trống nếu khách không có voucher";
        var applyVoucher = new FlatButton { Text = "Áp dụng", Size = new Size(90, 34), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border };
        applyVoucher.Click += async (_, _) => { if (VoucherCode is not null) promotion.SelectedIndex = 0; await RecalcAsync(); };
        voucher.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (VoucherCode is not null) promotion.SelectedIndex = 0;
            await RecalcAsync();
        };
        promotion.SelectionChangeCommitted += async (_, _) =>
        {
            if (PromotionId is not null) { voucher.Text = ""; wallet.SelectedIndex = 0; }
            await RecalcAsync();
        };
        wallet.SelectionChangeCommitted += async (_, _) =>
        {
            // Chọn voucher trong ví = điền mã vào ô voucher (mỗi booking 1 khuyến mãi nên bỏ ưu đãi đang chọn).
            voucher.Text = (wallet.SelectedItem as Choice<string?>)?.Value ?? "";
            if (VoucherCode is not null) promotion.SelectedIndex = 0;
            await RecalcAsync();
        };
        grid.Add("Khuyến mãi (ưu đãi / đơn nhóm)", promotion, 2);
        grid.Add("Voucher trong ví của khách", wallet, 2);
        grid.Add("Hoặc mã voucher", voucher);
        grid.Add("", applyVoucher);
        voucherNote.AutoSize = false;
        voucherNote.Height = 34;
        grid.AddFull(voucherNote);
        takeDeposit.CheckedChanged += (_, _) => { method.Enabled = deposit.Enabled = takeDeposit.Checked; };

        panel.Controls.Add(grid);
        return panel;
    }

    // =====================================================================
    /// <summary>Tìm lại sau khi ngừng đổi ngày 0,4 giây (tránh gọi API liên tục khi lăn chuột trên ô ngày).</summary>
    private async Task ScheduleRoomSearchAsync()
    {
        roomSearchCts?.Cancel();
        var cts = roomSearchCts = new CancellationTokenSource();
        try { await Task.Delay(400, cts.Token); }
        catch (TaskCanceledException) { return; }
        if (IsDisposed || Disposing) return;
        await SearchRoomsAsync(true);
    }

    private async Task SearchRoomsAsync(bool quiet = false)
    {
        var inDate = DateOnly.FromDateTime(checkIn.Value);
        var outDate = DateOnly.FromDateTime(checkOut.Value);
        if (outDate <= inDate)
        {
            if (quiet) { rooms.Rows.Clear(); available = []; total = 0; selection.Text = "Ngày trả phòng phải sau ngày nhận phòng."; }
            else Ui.Error(this, "Ngày trả phòng phải sau ngày nhận phòng.");
            return;
        }
        await RunAsync(async () =>
        {
            available = await api.GetAvailableRoomsAsync(inDate, outDate, readyOnly: true);
            rooms.Rows.Clear();
            foreach (var r in available)
                rooms.Rows.Add(false, r.RoomNumber, r.Floor ?? "", r.RoomTypeName, $"{r.MaxAdults} NL + {r.MaxChildren} TE",
                    r.BaseNightlyPrice + r.NightSurcharge, StatusStyles.ForRoom(r.Status).Label);
            total = 0;
            selection.Text = available.Count > 0
                ? $"{available.Count} phòng sẵn sàng. Tích chọn phòng để xem giá."
                : "Không còn phòng sẵn sàng trong khoảng ngày này.";
        });
    }

    private List<AvailableRoom> PickedRooms()
    {
        var list = new List<AvailableRoom>();
        foreach (DataGridViewRow row in rooms.Rows)
            if (row.Cells["pick"].Value is true && row.Index < available.Count) list.Add(available[row.Index]);
        return list;
    }

    /// <summary>Tính giá từng đêm của các phòng đã chọn bằng API xem trước giá (theo chính sách giá).</summary>
    private async Task RecalcAsync()
    {
        var picked = PickedRooms();
        var version = ++priceVersion;
        if (picked.Count == 0)
        {
            total = 0;
            selection.Text = "Chưa chọn phòng.";
            return;
        }
        var inDate = DateOnly.FromDateTime(checkIn.Value);
        var outDate = DateOnly.FromDateTime(checkOut.Value);
        selection.Text = "Đang tính giá…";
        try
        {
            decimal sum = 0;
            var code = VoucherCode;
            var promoId = code is null ? PromotionId : null;
            decimal before = 0;
            foreach (var r in picked)
            {
                sum += (await api.PreviewPriceAsync(r.Id, inDate, outDate, default, code, picked.Count, promoId, SelectedCustomerId)).Total;
                before += (await api.PreviewPriceAsync(r.Id, inDate, outDate)).Total;
            }
            if (version != priceVersion) return;
            total = sum;
            var chosen = code is not null ? $"voucher {code}" : promoId is not null ? promotion.Text : null;
            voucherNote.ForeColor = AppTheme.TextMuted;
            voucherNote.Text = chosen is null ? ""
                : before > sum ? $"Khuyến mãi ({chosen}): giảm {Ui.Money(before - sum)} so với giá thường. Quà tặng (nếu có) tự trừ khi ghi nhận dịch vụ."
                : $"Khuyến mãi ({chosen}) hợp lệ nhưng không áp dụng cho loại phòng / các đêm đã chọn.";
            var capacity = picked.Sum(r => r.MaxAdults);
            var warn = capacity < adults.Value ? $"  ·  ⚠ sức chứa {capacity} người lớn" : "";
            selection.Text = $"Đã chọn {string.Join(", ", picked.Select(r => r.RoomNumber))}  ·  {(outDate.DayNumber - inDate.DayNumber)} đêm  ·  Tổng {Ui.Money(total)}{warn}";
            deposit.Maximum = Math.Max(deposit.Minimum, total);
            deposit.Value = Math.Min(deposit.Maximum, DlgDeposit.SuggestDeposit(total));
        }
        catch (ApiException ex)
        {
            if (version != priceVersion) return;
            if (VoucherCode is not null || PromotionId is not null)
            {
                // Voucher sai / hết lượt, hoặc ưu đãi không áp dụng được (vd đơn nhóm chưa đủ phòng): báo dưới ô khuyến mãi.
                voucherNote.ForeColor = AppTheme.DangerFg;
                voucherNote.Text = ex.Message;
                selection.Text = "Khuyến mãi không dùng được – đổi lựa chọn, sửa / xóa mã voucher rồi bấm Áp dụng.";
                return;
            }
            selection.Text = "Không tính được giá: " + ex.Message;
        }
    }

    private string? VoucherCode => string.IsNullOrWhiteSpace(voucher.Text) ? null : voucher.Text.Trim().ToUpperInvariant();
    private long? PromotionId => (promotion.SelectedItem as Choice<long?>)?.Value;

    /// <summary>Khách đã chọn trong danh sách (null nếu đang nhập khách mới).</summary>
    private long? SelectedCustomerId => existingCustomer.Checked && customerList.SelectedItem is Choice<FrontDeskCustomer> c ? c.Value.Id : null;
    private long? loadedFor = -1;

    private async Task ReloadPromotionsAsync()
    {
        if (loadedFor == SelectedCustomerId) return;
        var keep = PromotionId;
        var codeBefore = VoucherCode;
        await LoadPromotionsAsync();
        var index = 0;
        for (var i = 0; i < promotion.Items.Count; i++)
            if (promotion.Items[i] is Choice<long?> c && c.Value == keep) { index = i; break; }
        promotion.SelectedIndex = index;
        // S-13: đổi khách làm mất voucher trong ví của khách cũ (hoặc mất ưu đãi riêng) → tính lại giá và tiền cọc,
        // nếu không màn hình vẫn hiện giá đã giảm theo voucher không còn dùng được.
        if (keep is not null || codeBefore != VoucherCode) await RecalcAsync();
    }

    /// <summary>
    /// Ưu đãi / đơn nhóm lễ tân chọn được: đợt công khai + đợt nội bộ + giá hợp đồng riêng của khách đang chọn
    /// (hợp đồng lên đầu, rồi theo mức ưu tiên).
    /// </summary>
    private async Task LoadPromotionsAsync()
    {
        var customerId = SelectedCustomerId;
        loadedFor = customerId;
        await LoadWalletAsync(customerId);
        promotion.Items.Clear();
        promotion.Items.Add(new Choice<long?>("Không dùng khuyến mãi", null));
        promotion.SelectedIndex = 0;
        try
        {
            var list = await api.GetJsonAsync("v1/front-desk/promotions" + (customerId is { } id ? $"?customerId={id}" : ""));
            foreach (var p in J.Items(list))
            {
                var type = J.Str(p, "type");
                var tag = J.Bool(p, "partner") ? "Hợp đồng riêng · " : J.Str(p, "scope") == "NOI_BO" ? "Nội bộ · " : "";
                var label = $"{tag}{J.Str(p, "campaign_name")} · {(type == "DON_NHOM" ? $"Đơn nhóm từ {J.Int(p, "min_rooms")} phòng" : "Ưu đãi")} · {J.Str(p, "discount")}";
                var gifts = J.Items(p, "gifts").Count;
                if (gifts > 0) label += $" · {gifts} quà tặng";
                promotion.Items.Add(new Choice<long?>(label, J.Long(p, "id")));
            }
        }
        catch (ApiException)
        {
            // Không tải được danh sách khuyến mãi thì vẫn tạo booking bình thường (vẫn nhập voucher được).
        }
    }

    /// <summary>Voucher trong ví của khách (chưa dùng, còn hạn): GET v1/front-desk/promotions/vouchers?customerId=.</summary>
    private async Task LoadWalletAsync(long? customerId)
    {
        // Đổi khách: bỏ voucher ví của khách trước (voucher không chuyển nhượng không dùng được cho khách khác).
        if (wallet.SelectedIndex > 0) voucher.Text = "";
        wallet.Items.Clear();
        wallet.Items.Add(new Choice<string?>(customerId is null ? "— Chọn khách có sẵn để xem voucher —" : "— Không dùng voucher trong ví —", null));
        wallet.SelectedIndex = 0;
        if (customerId is not { } id) return;
        try
        {
            var list = J.Items(await api.GetJsonAsync($"v1/front-desk/promotions/vouchers?customerId={id}"));
            foreach (var v in list)
            {
                var only = J.Bool(v, "transferable") ? "" : " · chỉ khách này";
                wallet.Items.Add(new Choice<string?>($"{J.Str(v, "discount")} · {J.Str(v, "campaign_name")} · HSD {J.Day(v, "expires_on"):dd/MM/yyyy}{only}", J.Str(v, "code")));
            }
            if (list.Count == 0) wallet.Items[0] = new Choice<string?>("— Khách không có voucher nào trong ví —", null);
        }
        catch (ApiException)
        {
            // Không tải được ví thì vẫn nhập mã voucher bằng tay được.
        }
    }

    /// <summary>
    /// Nút "…" cạnh ô tìm khách: mở tra cứu nâng cao, chọn một khách → tự điền vào danh sách (chọn sẵn) và
    /// hiện tóm tắt họ tên / SĐT / email / CCCD để lễ tân đối chiếu.
    /// </summary>
    private async Task PickCustomerAsync()
    {
        if (FrmLookup.Pick(this, api, null, LookupSpecs.Customers) is not { } row) return;
        var id = J.Long(row, "id");
        existingCustomer.Checked = true;
        searchCts?.Cancel();
        await RunAsync(async () =>
        {
            var list = await api.FindCustomersAsync(J.Str(row, "customer_code"));
            if (list.All(c => c.Id != id) && J.StrOrNull(row, "phone_number") is { } phone) list = await api.FindCustomersAsync(phone);
            if (list.All(c => c.Id != id)) list = await api.FindCustomersAsync(J.Str(row, "full_name"));
            customerList.Items.Clear();
            foreach (var c in list)
                customerList.Items.Add(new Choice<FrontDeskCustomer>($"{c.FullName}  ·  {c.Phone ?? "—"}  ·  {c.Stays} lần ở", c));
            var index = list.FindIndex(c => c.Id == id);
            if (index >= 0) customerList.SelectedIndex = index;
        });
        pickedCustomer.Text = $"Đã chọn: {J.Str(row, "customer_code")} · {J.Str(row, "full_name")} · SĐT {J.StrOrNull(row, "phone_number") ?? "—"}\n" +
                              $"Email {J.StrOrNull(row, "email") ?? "—"} · CCCD {J.StrOrNull(row, "identity_number") ?? "—"} · {J.Int(row, "stays")} lần ở";
    }

    private async Task SearchCustomersAsync()
    {
        searchCts?.Cancel();
        searchCts = new CancellationTokenSource();
        var token = searchCts.Token;
        try
        {
            await Task.Delay(250, token); // chờ người dùng gõ xong
            var list = await api.FindCustomersAsync(customerSearch.Text, token);
            if (token.IsCancellationRequested) return;
            customerList.Items.Clear();
            foreach (var c in list)
                customerList.Items.Add(new Choice<FrontDeskCustomer>($"{c.FullName}  ·  {c.Phone ?? "—"}  ·  {c.Stays} lần ở", c));
        }
        catch (TaskCanceledException) { }
        catch (ApiException ex) when (!token.IsCancellationRequested)
        {
            customerList.Items.Clear();
            customerList.Items.Add(ex.Message);
        }
        catch (ApiException)
        {
            // Lượt tìm cũ bị hủy vì người dùng gõ tiếp: bỏ qua.
        }
    }

    private async Task SaveAsync()
    {
        var picked = PickedRooms();
        if (picked.Count == 0) { Ui.Error(this, "Hãy chọn ít nhất một phòng."); return; }

        long? customerId = null;
        NewCustomerRequest? newCus = null;
        if (existingCustomer.Checked)
        {
            if (customerList.SelectedItem is not Choice<FrontDeskCustomer> c) { Ui.Error(this, "Chọn khách trong danh sách hoặc chuyển sang Khách mới."); return; }
            customerId = c.Value.Id;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(newName.Text)) { Ui.Error(this, "Nhập họ tên khách."); return; }
            if (string.IsNullOrWhiteSpace(newPhone.Text) && string.IsNullOrWhiteSpace(newEmail.Text))
            {
                Ui.Error(this, "Nhập số điện thoại hoặc email để liên hệ khách.");
                return;
            }
            newCus = new NewCustomerRequest(newName.Text.Trim(), newPhone.Text, newEmail.Text, newIdentity.Text, null);
        }

        DeskDepositRequest? dep = null;
        if (takeDeposit.Checked && deposit.Value > 0)
        {
            if (method.SelectedItem is not Choice<long> m) { Ui.Error(this, "Chọn phương thức thu cọc."); return; }
            dep = new DeskDepositRequest(m.Value, deposit.Value);
        }

        var ch = channel.SelectedItem is Choice<string> cc ? cc.Value : "QUAY";
        var request = new CreateDeskBookingRequest(customerId, newCus, picked.Select(r => r.Id).ToList(), checkIn.Value, checkOut.Value,
            (int)adults.Value, (int)children.Value, ch, special.Text, dep, VoucherCode, VoucherCode is null ? PromotionId : null);

        var ok = await RunAsync(async () => CreatedBooking = await api.CreateDeskBookingAsync(request));
        if (!ok || CreatedBooking is null) return;
        Ui.Info(this, $"Đã tạo booking {CreatedBooking.Summary.BookingCode} ({StatusStyles.ForBooking(CreatedBooking.Summary.Status).Label}).\nTổng tiền phòng {Ui.Money(CreatedBooking.Summary.Total)}.");
        CloseOk();
    }
}
