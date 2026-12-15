using HotelAdmin.Controls;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Forms.Dialogs;

/// <summary>
/// Điều phối các thao tác trên một booking (dùng chung cho trang Đặt phòng, Lễ tân, Sơ đồ phòng).
/// Trả về true nếu dữ liệu đã thay đổi (để màn hình gọi tải lại).
/// </summary>
public static class BookingActions
{
    public static async Task<bool> RunAsync(string action, IWin32Window owner, ApiClient api, FrontDeskBookingDetail d)
    {
        switch (action)
        {
            case "deposit":
                using (var dlg = new DlgDeposit(api, d)) return dlg.ShowDialog(owner) == DialogResult.OK;
            case "dates":
                using (var dlg = new DlgChangeDates(api, d)) return dlg.ShowDialog(owner) == DialogResult.OK;
            case "room":
                using (var dlg = new DlgChangeRoom(api, d)) return dlg.ShowDialog(owner) == DialogResult.OK;
            case "checkin":
                using (var dlg = new DlgCheckIn(api, d)) return dlg.ShowDialog(owner) == DialogResult.OK;
            case "checkout":
                using (var dlg = new DlgCheckOut(api, d)) return dlg.ShowDialog(owner) == DialogResult.OK;
            case "cancel":
                {
                    var hold = d.Summary.Status is "HOLD" or "CHO_COC";
                    var question = hold
                        ? "Booking chưa cọc sẽ bị hủy ngay và phòng được giải phóng. Lý do hủy:"
                        : "Booking đã cọc: hệ thống tạo yêu cầu hủy để quản lý duyệt. Lý do hủy:";
                    var reason = Ui.Prompt(owner, $"Hủy booking {d.Summary.BookingCode}", question);
                    if (reason is null) return false;
                    try
                    {
                        var result = await api.CancelBookingAsync(d.Summary.Id, reason);
                        Ui.Info(owner, result.Message);
                        return true;
                    }
                    catch (ApiException ex) { Ui.Error(owner, ex.Message); return false; }
                }
            case "cancelroom":
                return await CancelRoomAsync(owner, api, d);
            case "noshow":
                {
                    if (!Ui.Confirm(owner, $"Đánh dấu booking {d.Summary.BookingCode} là khách không đến?\nCác đêm từ hôm nay sẽ được giải phóng.\nTiền cọc đã thu ({Ui.Money(d.Summary.DepositPaid)}) được GIỮ LẠI toàn bộ, không hoàn (ghi rõ trên lịch sử booking).")) return false;
                    var note = Ui.Prompt(owner, "Ghi chú", "Ghi chú (không bắt buộc):", null, required: false);
                    try
                    {
                        await api.MarkNoShowAsync(d.Summary.Id, note);
                        return true;
                    }
                    catch (ApiException ex) { Ui.Error(owner, ex.Message); return false; }
                }
            default:
                return false;
        }
    }

    /// <summary>
    /// Hủy bớt một phòng (booking nhiều phòng, trước khi nhận phòng). Booking đang dùng khuyến mãi đơn nhóm mà còn dưới
    /// số phòng tối thiểu thì cảnh báo: mất khuyến mãi, các phòng còn lại tính giá thường, không còn quà tặng.
    /// </summary>
    private static async Task<bool> CancelRoomAsync(IWin32Window owner, ApiClient api, FrontDeskBookingDetail d)
    {
        var lose = d.Promotion is { MinRooms: { } min } && d.Rooms.Count - 1 < min;
        var dlg = new FormDialog($"Hủy bớt phòng · {d.Summary.BookingCode}", 560,
            "Phòng được xóa khỏi booking cùng các đêm đã giữ; tổng tiền tính lại. Tiền cọc thừa (nếu có) hoàn qua phiếu hoàn tiền.");
        dlg.Combo("detail_id", "Phòng cần hủy", d.Rooms.Select(r => ($"Phòng {r.RoomNumber} · {r.RoomTypeName} · {r.Amount:#,0} đ", r.DetailId)),
            d.Rooms.Last().DetailId, span: 2);
        if (lose)
        {
            var warn = dlg.Note($"⚠ Booking đang dùng \"{d.Promotion!.CampaignName} · {d.Promotion.TypeName}\" (từ {d.Promotion.MinRooms} phòng). " +
                                $"Hủy bớt còn {d.Rooms.Count - 1} phòng nên KHÔNG còn đủ điều kiện: các phòng còn lại tính giá thường và không còn quà tặng.");
            warn.ForeColor = AppTheme.DangerFg;
            warn.Height = 56;
        }
        dlg.TextField("reason", "Lý do", null, required: true, span: 2, multiline: true);
        ChangeResult? result = null;
        dlg.Validator = _ => lose && !Ui.Confirm(owner, "Khách vẫn muốn hủy bớt phòng dù mất khuyến mãi đơn nhóm?")
            ? "Chưa hủy phòng. Bấm Lưu lại nếu khách đồng ý mất khuyến mãi đơn nhóm." : null;
        dlg.OnSubmit = async v => result = await api.CancelRoomAsync(d.Summary.Id, (long)v["detail_id"]!, ((string)v["reason"]!).Trim());
        if (!dlg.ShowFor(owner)) return false;
        if (result is not null) Ui.Info(owner, $"{result.Message}\nTổng tiền phòng: {result.OldTotal:#,0} đ → {result.NewTotal:#,0} đ.");
        return true;
    }
}

/// <summary>Hộp thoại xem chi tiết booking và thao tác (mở từ lịch phòng, sơ đồ phòng, lễ tân).</summary>
public sealed class DlgBookingDetail : DialogBase
{
    private readonly ApiClient api;
    private readonly long bookingId;
    private readonly BookingDetailView view;

    public DlgBookingDetail(ApiClient api, UserSession session, long bookingId) : base("Chi tiết booking", 860, 780)
    {
        this.api = api;
        this.bookingId = bookingId;
        view = new BookingDetailView(session) { Dock = DockStyle.Fill };
        view.ActionRequested += async (_, action) => await OnActionAsync(action);
        Body.AutoScroll = false;
        Body.Controls.Add(view);
        AddButton("Đóng", false, (_, _) => Close());
        Shown += async (_, _) => await ReloadAsync();
    }

    /// <summary>true nếu đã có thao tác làm thay đổi dữ liệu.</summary>
    public bool Changed { get; private set; }

    private async Task ReloadAsync()
    {
        await RunAsync(async () => view.SetDetail(await api.GetBookingDetailAsync(bookingId)));
    }

    private async Task OnActionAsync(string action)
    {
        if (action == "refresh" || view.Detail is null) { await ReloadAsync(); return; }
        if (await BookingActions.RunAsync(action, this, api, view.Detail))
        {
            Changed = true;
            await ReloadAsync();
        }
    }
}

/// <summary>Thu tiền cọc tại quầy để xác nhận booking đang giữ chỗ (mục 7.3).</summary>
public sealed class DlgDeposit : DialogBase
{
    private readonly ApiClient api;
    private readonly FrontDeskBookingDetail booking;
    private readonly ComboBox method = Inputs.Combo([]);
    private readonly NumericUpDown amount;
    private readonly TextBox note = Inputs.Text();
    private readonly string depositReference = Guid.NewGuid().ToString("N");

    public DlgDeposit(ApiClient api, FrontDeskBookingDetail booking)
        : base("Xác nhận tiền cọc", 520, 410, $"{booking.Summary.BookingCode} · Tổng tiền phòng {Ui.Money(booking.Summary.Total)}")
    {
        this.api = api;
        this.booking = booking;
        var remaining = Math.Max(0, booking.Summary.Total - booking.Summary.DepositPaid);
        // A1: điền đúng số cọc tối thiểu theo chính sách (API trả về); API cũ không trả thì gợi ý 30%.
        var minimum = booking.RequiredDeposit > 0 ? Math.Max(0, booking.RequiredDeposit - booking.Summary.DepositPaid) : SuggestDeposit(booking.Summary.Total);
        amount = Inputs.Number(Math.Min(remaining, Math.Ceiling(minimum)), 0, remaining, 0, 50000);

        var grid = new FormGrid(2);
        grid.Add("Phương thức", method);
        grid.Add(booking.RequiredDeposit > 0 ? $"Số tiền cọc (tối thiểu {Ui.Money(minimum)})" : "Số tiền cọc (gợi ý 30%)", amount);
        grid.Add("Ghi chú", note, 2);
        shiftWarning.AutoSize = false;
        shiftWarning.Height = 40;
        grid.AddFull(shiftWarning);
        Body.Controls.Add(grid);

        AddButton("Xác nhận cọc", true, async (_, _) => await SaveAsync());
        AddCancelButton();
        Shown += async (_, _) => await RunAsync(async () =>
        {
            FillMethods(method, await api.GetPaymentMethodsAsync());
            shiftWarning.Text = await ShiftWarningAsync(api) ?? "";
        });
    }

    private readonly Label shiftWarning = Inputs.Caption("", AppTheme.Small, AppTheme.WarningFg);

    public static decimal SuggestDeposit(decimal total) => Math.Ceiling(total * 0.3m);

    /// <summary>A2: cảnh báo khi người thu tiền chưa mở ca (khoản thu vẫn lưu nhưng không vào đối soát ca).</summary>
    public static async Task<string?> ShiftWarningAsync(ApiClient api)
    {
        try
        {
            return await api.HasOpenShiftAsync() ? null
                : "⚠ Bạn chưa mở ca thu ngân: khoản thu này vẫn được lưu nhưng KHÔNG vào đối soát ca. Mở ca ở Hóa đơn → Ca thu ngân trước khi thu.";
        }
        catch (ApiException) { return null; }
    }

    public static void FillMethods(ComboBox combo, List<PaymentMethodItem> methods)
    {
        combo.Items.Clear();
        foreach (var m in methods) combo.Items.Add(new Choice<long>(m.Name, m.Id));
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private async Task SaveAsync()
    {
        if (method.SelectedItem is not Choice<long> m) { Ui.Error(this, "Chọn phương thức thanh toán."); return; }
        if (amount.Value <= 0) { Ui.Error(this, "Số tiền cọc phải lớn hơn 0."); return; }
        var ok = await RunAsync(() => api.ConfirmDepositAsync(booking.Summary.Id, new DeskDepositRequest(m.Value, amount.Value, note.Text, depositReference)));
        if (ok) CloseOk();
    }
}

/// <summary>
/// Đổi ngày lưu trú / gia hạn (mục 7.4). Khách đang ở chỉ được đổi ngày trả phòng.
/// D2: gia hạn mà phòng đang ở đã có khách khác đặt các đêm thêm → chọn phòng trống cho các đêm gia hạn
/// (khách ở phòng cũ đến hết hạn cũ; đến ngày đó lễ tân bấm "Đổi phòng" để chuyển khách).
/// </summary>
public sealed class DlgChangeDates : DialogBase
{
    private readonly ApiClient api;
    private readonly FrontDeskBookingDetail booking;
    private readonly DateTimePicker checkIn;
    private readonly DateTimePicker checkOut;
    private readonly TextBox reason = Inputs.Text(null, true, 70);
    private readonly Label nights = Inputs.Caption("", AppTheme.BodyBold);
    private readonly ComboBox extensionRoom = Inputs.Combo([]);
    private readonly Label extensionInfo = Inputs.Caption("", AppTheme.Small, AppTheme.TextMuted);
    private readonly bool canExtendElsewhere;

    public DlgChangeDates(ApiClient api, FrontDeskBookingDetail booking)
        : base(booking.Summary.Status == "DANG_O" ? "Gia hạn / rút ngắn lưu trú" : "Đổi ngày lưu trú", 560,
            booking.Summary.Status == "DANG_O" && booking.Rooms.Count == 1 ? 520 : 420,
            $"{booking.Summary.BookingCode} · hiện tại {booking.Summary.CheckIn:dd/MM HH:mm} → {booking.Summary.CheckOut:dd/MM HH:mm}")
    {
        this.api = api;
        this.booking = booking;
        checkIn = Inputs.Date(booking.Summary.CheckIn, true);
        checkOut = Inputs.Date(booking.Summary.CheckOut, true);
        checkIn.Enabled = booking.Summary.Status != "DANG_O";
        canExtendElsewhere = booking.Summary.Status == "DANG_O" && booking.Rooms.Count == 1;

        var grid = new FormGrid(2);
        grid.Add("Nhận phòng", checkIn);
        grid.Add("Trả phòng", checkOut);
        grid.AddFull(nights);
        if (canExtendElsewhere)
        {
            var row = new FlowLayoutPanel { Height = 40, WrapContents = false, BackColor = AppTheme.Surface };
            extensionRoom.Width = 300;
            var find = new FlatButton { Text = "Kiểm tra phòng trống", Size = new Size(170, 34), Margin = new Padding(8, 0, 0, 0), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border };
            find.Click += async (_, _) => await LoadExtensionRoomsAsync();
            row.Controls.Add(extensionRoom);
            row.Controls.Add(find);
            grid.Add("Phòng cho các đêm gia hạn", row, 2);
            extensionInfo.AutoSize = false;
            extensionInfo.Height = 36;
            grid.AddFull(extensionInfo);
            ResetExtensionRooms();
        }
        grid.Add("Lý do", reason, 2);
        Body.Controls.Add(grid);

        checkIn.ValueChanged += (_, _) => UpdateNights();
        checkOut.ValueChanged += (_, _) => { UpdateNights(); ResetExtensionRooms(); };
        UpdateNights();

        AddButton("Lưu thay đổi", true, async (_, _) => await SaveAsync());
        AddCancelButton();
    }

    private DateOnly OldCheckOutDate => DateOnly.FromDateTime(booking.Summary.CheckOut);
    private DateOnly NewCheckOutDate => DateOnly.FromDateTime(checkOut.Value);
    private bool IsExtension => canExtendElsewhere && NewCheckOutDate > OldCheckOutDate;

    private void ResetExtensionRooms()
    {
        if (!canExtendElsewhere) return;
        extensionRoom.Items.Clear();
        extensionRoom.Items.Add(new Choice<long?>($"Giữ phòng hiện tại ({booking.Rooms[0].RoomNumber})", null));
        extensionRoom.SelectedIndex = 0;
        extensionRoom.Enabled = IsExtension;
        extensionInfo.ForeColor = AppTheme.TextMuted;
        extensionInfo.Text = IsExtension
            ? "Bấm \"Kiểm tra phòng trống\" nếu phòng hiện tại đã có khách đặt các đêm gia hạn."
            : "Chỉ dùng khi gia hạn (ngày trả mới sau ngày trả hiện tại).";
    }

    private async Task LoadExtensionRoomsAsync()
    {
        if (!IsExtension) { Ui.Info(this, "Chọn ngày trả phòng mới sau ngày trả hiện tại để gia hạn."); return; }
        List<AvailableRoom> free = [];
        if (!await RunAsync(async () => free = await api.GetAvailableRoomsAsync(OldCheckOutDate, NewCheckOutDate, booking.Summary.Id))) return;
        var current = booking.Rooms[0];
        var currentFree = free.Any(r => r.Id == current.RoomId);
        extensionRoom.Items.Clear();
        if (currentFree) extensionRoom.Items.Add(new Choice<long?>($"Giữ phòng hiện tại ({current.RoomNumber})", null));
        foreach (var r in free.Where(r => r.Id != current.RoomId).OrderBy(r => r.RoomTypeName != current.RoomTypeName).ThenBy(r => r.RoomNumber))
            extensionRoom.Items.Add(new Choice<long?>($"Phòng {r.RoomNumber} · {r.RoomTypeName} · {r.BaseNightlyPrice:#,0} đ/đêm", r.Id));
        extensionRoom.Enabled = extensionRoom.Items.Count > 0;
        if (extensionRoom.Items.Count > 0) extensionRoom.SelectedIndex = 0;
        extensionInfo.ForeColor = currentFree ? AppTheme.TextSoft : AppTheme.WarningFg;
        extensionInfo.Text = currentFree
            ? $"Phòng {current.RoomNumber} còn trống {OldCheckOutDate:dd/MM}–{NewCheckOutDate:dd/MM}: gia hạn tại chỗ, hoặc chọn phòng khác."
            : extensionRoom.Items.Count == 0
                ? $"Phòng {current.RoomNumber} đã có khách đặt và không còn phòng trống cho {OldCheckOutDate:dd/MM}–{NewCheckOutDate:dd/MM}."
                : $"Phòng {current.RoomNumber} đã có khách đặt {OldCheckOutDate:dd/MM}–{NewCheckOutDate:dd/MM}: chọn phòng cho các đêm gia hạn (khách ở phòng cũ đến {OldCheckOutDate:dd/MM}).";
    }

    private void UpdateNights()
    {
        var n = (checkOut.Value.Date - checkIn.Value.Date).Days;
        nights.Text = n > 0 ? $"{n} đêm. Giá các đêm giữ lại không đổi; đêm mới tính theo bảng giá hiện hành." : "Ngày trả phải sau ngày nhận.";
        nights.ForeColor = n > 0 ? AppTheme.TextSoft : AppTheme.DangerFg;
    }

    private async Task SaveAsync()
    {
        if (checkOut.Value.Date <= checkIn.Value.Date) { Ui.Error(this, "Ngày trả phòng phải sau ngày nhận phòng."); return; }
        var roomId = IsExtension ? (extensionRoom.SelectedItem as Choice<long?>)?.Value : null;
        ChangeResult? result = null;
        var ok = await RunAsync(async () =>
            result = await api.ChangeDatesAsync(booking.Summary.Id, new ChangeDatesRequest(checkIn.Value, checkOut.Value, reason.Text, roomId)));
        if (!ok || result is null) return;
        Ui.Info(this, result.Message);
        CloseOk();
    }
}

/// <summary>Đổi phòng cho khách (mục 7.5): chọn phòng trong booking và phòng mới còn trống cho các đêm còn lại.</summary>
public sealed class DlgChangeRoom : DialogBase
{
    private readonly ApiClient api;
    private readonly FrontDeskBookingDetail booking;
    private readonly ComboBox current;
    private readonly ModernGrid rooms = new() { Height = 260 };
    private readonly TextBox reason = Inputs.Text(null, true, 60);
    private List<AvailableRoom> available = [];

    public DlgChangeRoom(ApiClient api, FrontDeskBookingDetail booking)
        : base("Đổi phòng", 640, 600, $"{booking.Summary.BookingCode} · {booking.Customer.FullName}")
    {
        this.api = api;
        this.booking = booking;
        current = Inputs.Combo(booking.Rooms.Select(r => (object)new Choice<BookingRoomLine>($"Phòng {r.RoomNumber} ({r.RoomTypeName})", r)));

        rooms.AddText("RoomNumber", "Phòng", 50);
        rooms.AddText("Floor", "Tầng", 40);
        rooms.AddText("RoomTypeName", "Loại phòng", 90);
        rooms.AddText("Capacity", "Sức chứa", 60);
        rooms.AddText("Price", "Giá/đêm", 70, "#,0", DataGridViewContentAlignment.MiddleRight);
        rooms.AddStatus("Status", "Tình trạng", v => StatusStyles.ForRoom(v as string), 80);

        var grid = new FormGrid(1);
        grid.Add("Phòng cần đổi", current);
        grid.AddFull(Inputs.Caption(booking.Summary.Status == "DANG_O"
            ? "Khách đang ở: phòng mới phải Sẵn sàng; phòng cũ chuyển sang Cần dọn."
            : "Chỉ hiển thị phòng còn trống cho toàn bộ các đêm của booking.", AppTheme.Small, AppTheme.TextMuted));
        grid.Add("Phòng mới còn trống", rooms);
        grid.Add("Lý do", reason);
        Body.Controls.Add(grid);

        AddButton("Đổi phòng", true, async (_, _) => await SaveAsync());
        AddCancelButton();
        Shown += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var s = booking.Summary;
        var fromDate = s.Status == "DANG_O" ? DateOnly.FromDateTime(DateTime.Today) : DateOnly.FromDateTime(s.CheckIn);
        var toDate = DateOnly.FromDateTime(s.CheckOut);
        if (toDate <= fromDate) toDate = fromDate.AddDays(1);
        var mine = booking.Rooms.Select(r => r.RoomId).ToHashSet();
        await RunAsync(async () =>
        {
            // 14/12/2026: khách đang ở thì chuyển sang phòng mới ngay → chỉ đưa phòng đang Sẵn sàng (trước đây hiện cả phòng Cần dọn / Đang dọn).
            available = (await api.GetAvailableRoomsAsync(fromDate, toDate, s.Id, readyOnly: s.Status == "DANG_O")).Where(r => !mine.Contains(r.Id)).ToList();
            rooms.Rows.Clear();
            foreach (var r in available)
                rooms.Rows.Add(r.RoomNumber, r.Floor ?? "", r.RoomTypeName, $"{r.MaxAdults} NL + {r.MaxChildren} TE", r.BaseNightlyPrice + r.NightSurcharge, r.Status);
        });
    }

    private async Task SaveAsync()
    {
        if (current.SelectedItem is not Choice<BookingRoomLine> line) { Ui.Error(this, "Chọn phòng cần đổi."); return; }
        if (rooms.CurrentRow is null || rooms.CurrentRow.Index >= available.Count) { Ui.Error(this, "Chọn phòng mới."); return; }
        var target = available[rooms.CurrentRow.Index];
        ChangeResult? result = null;
        var ok = await RunAsync(async () =>
            result = await api.ChangeRoomAsync(booking.Summary.Id, new ChangeRoomRequest(line.Value.DetailId, target.Id, reason.Text)));
        if (!ok || result is null) return;
        Ui.Info(this, result.Message);
        CloseOk();
    }
}

/// <summary>Nhận phòng (mục 8.2) kèm khai báo khách lưu trú (mục 8.3).</summary>
public sealed class DlgCheckIn : DialogBase
{
    private static readonly string[] Genders = ["", "Nam", "Nữ", "Khác"];
    private static readonly string[] DocTypes = ["CCCD", "Hộ chiếu", "GPLX", "Khác"];

    private readonly ApiClient api;
    private readonly FrontDeskBookingDetail booking;
    private readonly DataGridView guests = new();


    public DlgCheckIn(ApiClient api, FrontDeskBookingDetail booking)
        : base("Nhận phòng", 900, 620, $"{booking.Summary.BookingCode} · {booking.Customer.FullName} · {booking.Summary.Nights} đêm")
    {
        this.api = api;
        this.booking = booking;

        var notReady = booking.Rooms.Where(r => r.RoomStatus != "SAN_SANG").ToList();
        var roomInfo = string.Join("   ", booking.Rooms.Select(r => $"Phòng {r.RoomNumber}: {StatusStyles.ForRoom(r.RoomStatus).Label}"));
        var grid = new FormGrid(1);
        grid.AddFull(Inputs.Caption(roomInfo, AppTheme.BodyBold));
        if (notReady.Count > 0)
        {
            grid.AddFull(Inputs.Caption($"Cảnh báo: phòng {string.Join(", ", notReady.Select(r => r.RoomNumber))} chưa sẵn sàng. Nên đợi buồng phòng hoặc đổi phòng.",
                AppTheme.Small, AppTheme.DangerFg));

        }
        grid.AddFull(Inputs.Caption("Khai báo người ở thực tế (dòng cuối để thêm khách). Ngày sinh: nhập họ tên trước, rồi bấm vào ô Ngày sinh để chọn trên lịch; nhấn Delete để xóa.", AppTheme.Small, AppTheme.TextMuted));
        BuildGuestGrid();
        grid.AddFull(guests);
        Body.Controls.Add(grid);

        AddButton("Nhận phòng", true, async (_, _) => await SaveAsync());
        AddCancelButton();
    }

    private void BuildGuestGrid()
    {
        guests.Height = 330;
        guests.BackgroundColor = AppTheme.Surface;
        guests.BorderStyle = BorderStyle.FixedSingle;
        guests.RowHeadersVisible = false;
        guests.AllowUserToAddRows = true;
        guests.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        guests.EnableHeadersVisualStyles = false;
        guests.ColumnHeadersDefaultCellStyle.BackColor = AppTheme.MintSoft;
        guests.ColumnHeadersDefaultCellStyle.Font = AppTheme.SmallBold;
        guests.RowTemplate.Height = 30;
        guests.Font = AppTheme.Body;

        var room = new DataGridViewComboBoxColumn { Name = "room", HeaderText = "Phòng", FillWeight = 50, FlatStyle = FlatStyle.Flat };
        foreach (var r in booking.Rooms) room.Items.Add(r.RoomNumber);
        var gender = new DataGridViewComboBoxColumn { Name = "gender", HeaderText = "Giới tính", FillWeight = 50, FlatStyle = FlatStyle.Flat };
        foreach (var g in Genders) gender.Items.Add(g);
        var doc = new DataGridViewComboBoxColumn { Name = "doctype", HeaderText = "Loại giấy tờ", FillWeight = 60, FlatStyle = FlatStyle.Flat };
        foreach (var t in DocTypes) doc.Items.Add(t);

        guests.Columns.Add(room);
        guests.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = "Họ tên", FillWeight = 120 });
        // Ngày sinh không gõ tay: ô chỉ đọc, bấm vào thì hiện lịch để chọn (PickBirthDate).
        // Giá trị ô là DateTime hoặc null, hiển thị dd/MM/yyyy.
        var birth = new DataGridViewTextBoxColumn { Name = "birth", HeaderText = "Ngày sinh", FillWeight = 60, ReadOnly = true, ValueType = typeof(DateTime) };
        birth.DefaultCellStyle.Format = "dd/MM/yyyy";
        birth.DefaultCellStyle.FormatProvider = System.Globalization.CultureInfo.InvariantCulture;
        birth.DefaultCellStyle.NullValue = "(dd/MM/yyyy)";
        guests.Columns.Add(birth);
        guests.Columns.Add(gender);
        guests.Columns.Add(doc);
        guests.Columns.Add(new DataGridViewTextBoxColumn { Name = "docno", HeaderText = "Số giấy tờ", FillWeight = 80 });
        guests.Columns.Add(new DataGridViewTextBoxColumn { Name = "nation", HeaderText = "Quốc tịch", FillWeight = 60 });
        guests.Columns.Add(new DataGridViewCheckBoxColumn { Name = "rep", HeaderText = "Đại diện", FillWeight = 40 });
        guests.DefaultValuesNeeded += (_, e) =>
        {
            e.Row.Cells["room"].Value = booking.Rooms.FirstOrDefault()?.RoomNumber;
            e.Row.Cells["doctype"].Value = "CCCD";
            e.Row.Cells["nation"].Value = "Việt Nam";
            e.Row.Cells["rep"].Value = false;
        };
        guests.DataError += (_, e) => e.ThrowException = false;
        guests.CellClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && guests.Columns[e.ColumnIndex].Name == "birth") PickBirthDate(e.RowIndex);
        };
        guests.KeyDown += (_, e) =>
        {
            var cell = guests.CurrentCell;
            if (cell?.OwningColumn?.Name != "birth" || cell.OwningRow is null) return;
            if (e.KeyCode is Keys.F2 or Keys.Space)
            {
                e.Handled = true;
                PickBirthDate(cell.RowIndex);
            }
            else if (e.KeyCode is Keys.Delete or Keys.Back && !cell.OwningRow.IsNewRow)
            {
                e.Handled = true;
                cell.Value = null;   // xóa ngày sinh (để trống)
            }
        };

        var roomOf = booking.Rooms.ToDictionary(r => r.DetailId, r => r.RoomNumber);
        if (booking.Guests.Count > 0)
        {
            foreach (var g in booking.Guests)
                guests.Rows.Add(roomOf.GetValueOrDefault(g.DetailId, booking.Rooms[0].RoomNumber), g.FullName,
                    (object?)g.BirthDate?.ToDateTime(TimeOnly.MinValue) ?? DBNull.Value, Genders.Contains(g.Gender ?? "") ? g.Gender ?? "" : "",
                    DocTypes.Contains(g.DocumentType ?? "") ? g.DocumentType ?? "" : "CCCD", g.DocumentNumber ?? "", g.Nationality ?? "", g.IsRepresentative);
        }
        else
        {
            // Gợi ý: khách đặt phòng là người đại diện ở phòng đầu tiên.
            var first = true;
            foreach (var r in booking.Rooms)
            {
                guests.Rows.Add(r.RoomNumber, first ? booking.Customer.FullName : "", DBNull.Value, "", "CCCD",
                    first ? booking.Customer.IdentityNumber ?? "" : "", "Việt Nam", first);
                first = false;
            }
        }
    }

    /// <summary>
    /// Hiện lịch (MonthCalendar) ngay dưới ô Ngày sinh; bấm một ngày là ghi vào ô và đóng lịch.
    /// Bấm tiêu đề tháng/năm trên lịch để nhảy nhanh theo năm. Nhấn Esc hoặc bấm ra ngoài để đóng.
    /// </summary>
    private void PickBirthDate(int rowIndex)
    {
        var row = guests.Rows[rowIndex];
        if (row.IsNewRow)
        {
            Ui.Error(this, "Nhập họ tên khách trước, sau đó chọn ngày sinh.");
            return;
        }
        var current = row.Cells["birth"].Value as DateTime?;

        var calendar = new MonthCalendar
        {
            MaxSelectionCount = 1,
            MinDate = new DateTime(1900, 1, 1),
            MaxDate = DateTime.Today,
            ShowTodayCircle = false
        };
        var initial = current ?? new DateTime(1990, 1, 1);
        calendar.SetDate(initial < calendar.MinDate ? calendar.MinDate : initial > calendar.MaxDate ? calendar.MaxDate : initial);

        var popup = new ToolStripDropDown { Padding = Padding.Empty };
        popup.Items.Add(new ToolStripControlHost(calendar) { Margin = Padding.Empty, Padding = Padding.Empty });
        calendar.DateSelected += (_, e) =>
        {
            row.Cells["birth"].Value = e.Start.Date;
            popup.Close();
        };
        popup.Closed += (_, _) =>
        {
            // Dispose after ToolStrip finishes closing, even if the parent handle is already gone.
            var cleanup = new System.Windows.Forms.Timer { Interval = 1 };
            cleanup.Tick += (_, _) =>
            {
                cleanup.Stop();
                popup.Dispose();
                cleanup.Dispose();
            };
            cleanup.Start();
        };

        var cell = guests.GetCellDisplayRectangle(guests.Columns["birth"]!.Index, rowIndex, false);
        popup.Show(guests, new Point(cell.Left, cell.Bottom));
    }

    private async Task SaveAsync()
    {
        // Commit both pending checkbox edits and text before submitting guests.
        guests.CommitEdit(DataGridViewDataErrorContexts.Commit);
        guests.EndEdit();
        var detailOf = booking.Rooms.ToDictionary(r => r.RoomNumber, r => r.DetailId);
        var list = new List<StayGuestDto>();
        foreach (DataGridViewRow row in guests.Rows)
        {
            if (row.IsNewRow) continue;
            var name = (row.Cells["name"].Value as string ?? "").Trim();
            if (name.Length == 0) continue;
            var roomNumber = row.Cells["room"].Value as string ?? "";
            if (!detailOf.TryGetValue(roomNumber, out var detailId)) { Ui.Error(this, $"Khách {name}: chọn phòng."); return; }
            DateOnly? birth = row.Cells["birth"].Value is DateTime d ? DateOnly.FromDateTime(d) : null;
            if (birth > DateOnly.FromDateTime(DateTime.Today)) { Ui.Error(this, $"Khách {name}: ngày sinh không được sau hôm nay."); return; }
            list.Add(new StayGuestDto(null, detailId, name, birth, Empty(row.Cells["gender"].Value as string),
                Empty(row.Cells["doctype"].Value as string), Empty(row.Cells["docno"].Value as string),
                Empty(row.Cells["nation"].Value as string), row.Cells["rep"].Value is true));
        }
        var missingRooms = booking.Rooms.Where(r => list.All(g => g.DetailId != r.DetailId)).Select(r => r.RoomNumber).ToList();
        if (missingRooms.Count > 0 && !Ui.Confirm(this, $"Phòng {string.Join(", ", missingRooms)} chưa khai báo khách nào. Vẫn nhận phòng?")) return;

        var ok = await RunAsync(() => api.CheckInAsync(booking.Summary.Id, new DeskCheckInRequest(list)));
        if (!ok) return;
        Ui.Info(this, $"Đã nhận phòng cho booking {booking.Summary.BookingCode}. Phòng chuyển sang Đang ở.");
        CloseOk();
    }

    private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>Chốt hóa đơn, xác nhận thu đủ tiền rồi mới trả phòng.</summary>
public sealed class DlgCheckOut : DialogBase
{
    private readonly ApiClient api;
    private readonly FrontDeskBookingDetail booking;
    private readonly NumericUpDown surcharge = Inputs.Number(0, 0, 1_000_000_000, 2, 50000);
    private readonly NumericUpDown vat = Inputs.Number(10, 0, 100, 2, 1);
    private readonly ComboBox method = Inputs.Combo([]);
    private readonly Label summary = Inputs.Caption("Đang tải…", AppTheme.Body, AppTheme.TextSoft);
    private readonly Label totals = Inputs.Caption("", AppTheme.KpiSmall);
    private readonly Label notes = Inputs.Caption("", AppTheme.Small, AppTheme.WarningFg);
    private CheckOutPreview? preview;
    private InvoiceLine? invoice;
    private InvoicePayment? pendingPayment;

    public DlgCheckOut(ApiClient api, FrontDeskBookingDetail booking)
        : base("Thanh toán và trả phòng", 740, 620, $"{booking.Summary.BookingCode} · {booking.Customer.FullName}")
    {
        this.api = api;
        this.booking = booking;
        summary.AutoSize = false;
        summary.Height = 100;
        notes.AutoSize = false;
        notes.Height = 85;
        totals.AutoSize = false;
        totals.Height = 70;
        var grid = new FormGrid(2);
        grid.AddFull(summary);
        grid.Add("Phụ thu nhập thêm (đ)", surcharge);
        grid.Add("Thuế VAT (%)", vat);
        grid.Add("Phương thức thu tiền", method);
        grid.AddFull(totals);
        grid.AddFull(notes);
        Body.Controls.Add(grid);
        surcharge.ValueChanged += (_, _) => Recalc();
        vat.ValueChanged += (_, _) => Recalc();
        AddButton("1. Chốt hóa đơn", false, async (_, _) => await PrepareAsync());
        AddButton("2. Xác nhận thu tiền", false, async (_, _) => await PayAsync());
        AddButton("3. Trả phòng", true, async (_, _) => await SaveAsync());
        AddCancelButton();
        Shown += async (_, _) => await RunAsync(LoadAsync);
    }

    private async Task LoadAsync()
    {
        var detail = await api.GetBookingDetailAsync(booking.Summary.Id);
        invoice = detail.Invoices.SingleOrDefault(x => x.Status is not ("NHAP" or "DA_HUY"));
        preview = await api.GetCheckOutPreviewAsync(booking.Summary.Id);
        DlgDeposit.FillMethods(method, await api.GetPaymentMethodsAsync());
        surcharge.Enabled = vat.Enabled = invoice is null;
        summary.Text = $"Tiền phòng: {Ui.Money(preview.RoomAmount)}\n" +
            $"Phụ thu tự động: {Ui.Money(preview.EarlyCheckInSurcharge + preview.LateCheckOutSurcharge)}\n" +
            $"Bồi thường: {Ui.Money(preview.Compensation)} · Cọc áp dụng: {Ui.Money(preview.Deposit)}";
        notes.Text = invoice is null ? "Chốt hóa đơn trước khi thu tiền. Số tiền chốt có thể thay đổi nếu phát sinh trả trễ."
            : "Hóa đơn đã chốt. Nếu cần sửa, phải hủy và lập lại bằng nghiệp vụ hóa đơn.";
        if (await DlgDeposit.ShiftWarningAsync(api) is { } warning) notes.Text += "\n" + warning;
        Recalc();
    }

    private void Recalc()
    {
        if (preview is null) return;
        var taxable = preview.RoomAmount + preview.EarlyCheckInSurcharge + preview.LateCheckOutSurcharge + surcharge.Value + preview.Compensation;
        var total = invoice?.Total ?? taxable + Math.Round(taxable * vat.Value / 100m, 2, MidpointRounding.AwayFromZero);
        var due = invoice?.Due ?? Math.Max(0, total - preview.Deposit);
        totals.Text = $"Tổng {Ui.Money(total)} · Còn thu {Ui.Money(due)}";
    }

    private async Task PrepareAsync()
    {
        if (preview is null) return;
        if (!Ui.Confirm(this, "Chốt hóa đơn với phụ thu và VAT đang hiển thị?")) return;
        await RunAsync(async () =>
        {
            // Đọc lại trước khi gửi để tiếp tục được nếu lần chốt trước mất phản hồi.
            await LoadAsync();
            if (invoice is null) await api.PrepareInvoiceAsync(booking.Summary.Id, surcharge.Value, vat.Value / 100m);
            await LoadAsync();
        });
    }

    private async Task PayAsync()
    {
        if (invoice is null) { Ui.Error(this, "Hãy chốt hóa đơn trước."); return; }
        if (pendingPayment is null)
        {
            if (invoice.Due <= 0) { Ui.Info(this, "Hóa đơn đã thanh toán đủ."); return; }
            if (method.SelectedItem is not Choice<long> selected) { Ui.Error(this, "Chọn phương thức thu tiền."); return; }
            if (!Ui.Confirm(this, $"Xác nhận đã nhận {Ui.Money(invoice.Due)} bằng phương thức đã chọn?")) return;
            pendingPayment = new InvoicePayment(selected.Value, invoice.Due, Guid.NewGuid().ToString("N"));
        }
        await RunAsync(async () =>
        {
            // Giữ nguyên mã, phương thức và số tiền khi thử lại sau lỗi kết nối.
            await api.PayInvoiceAsync(invoice.Id, pendingPayment);
            pendingPayment = null;
            await LoadAsync();
        });
    }

    private async Task SaveAsync()
    {
        if (invoice is null || invoice.Due > 0) { Ui.Error(this, "Cần chốt và thanh toán đủ hóa đơn trước khi trả phòng."); return; }
        if (!Ui.Confirm(this, "Xác nhận trả phòng và chuyển phòng sang Cần dọn?")) return;
        if (await RunAsync(async () =>
        {
            var result = await api.CheckOutAsync(booking.Summary.Id, new DeskCheckOutRequest(0));
            Ui.Info(this, result.Message);
        })) CloseOk();
    }
}
