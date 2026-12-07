using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

/// <summary>
/// Trang Đặt phòng (mục 7):
///  • Tab "Danh sách booking": tìm theo mã/tên/SĐT/số phòng, lọc trạng thái và khoảng ngày lưu trú, phân trang;
///    bên phải là chi tiết booking (giống mẫu Guest Profile) với các nút thao tác theo trạng thái.
///  • Tab "Yêu cầu hủy": quản lý duyệt/từ chối yêu cầu hủy booking đã cọc (mục 7.6).
/// </summary>
public sealed class BookingsPage : PageBase
{
    private const int PageSize = 30;
    private static readonly string[] Statuses = ["HOLD", "BOOKED", "CHO_DUYET_HUY", "DANG_O", "DA_TRA", "DA_HUY", "NO_SHOW"];

    private readonly SegmentedTabs tabs = new("Danh sách booking", "Yêu cầu hủy");
    private readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = AppTheme.Background };
    private readonly FlowLayoutPanel toolbar = new();

    // Danh sách
    private readonly TableLayoutPanel listLayout = new();
    private readonly RoundedTextBox search = new(Glyph.Search) { Width = 260, Height = 38, PlaceholderText = "Mã, tên khách, SĐT, số phòng…" };
    private readonly ComboBox status = Inputs.Combo([]);
    private readonly DateTimePicker fromDate = Inputs.Date(DateTime.Today.AddDays(-7));
    private readonly DateTimePicker toDate = Inputs.Date(DateTime.Today.AddDays(30));
    private readonly ModernGrid grid = new() { Dock = DockStyle.Fill };
    private readonly Label pageInfo = Inputs.Caption("", AppTheme.Small, AppTheme.TextMuted);
    private readonly BookingDetailView detail;
    private List<FrontDeskBookingItem> rows = [];
    private int page = 1;
    // Thứ tự danh sách: mặc định theo thời điểm khách đặt, booking mới đặt hiện trước.
    // Bấm tiêu đề "Mã / Đặt lúc" hoặc "Nhận" để đổi cột sắp xếp / đảo chiều.
    private string sortBy = "booked";
    private bool sortDescending = true;
    private bool changingOrder;
    private int total;
    private long? selectedId;

    // Yêu cầu hủy
    private readonly Panel cancelPanel = new() { Dock = DockStyle.Fill, BackColor = AppTheme.Background };
    private readonly ModernGrid cancelGrid = new() { Dock = DockStyle.Fill };
    private readonly CheckBox onlyPending = new() { Text = "Chỉ yêu cầu chờ duyệt", Checked = true, AutoSize = true };
    private List<CancellationRequestItem> cancels = [];

    public BookingsPage(ApiClient api, UserSession session) : base(api, session)
    {
        Padding = new Padding(24, 0, 24, 16);
        detail = new BookingDetailView(session) { Dock = DockStyle.Fill };
        detail.ActionRequested += async (_, action) => await OnDetailActionAsync(action);

        status.Items.Add(new Choice<string?>("Tất cả trạng thái", null));
        foreach (var s in Statuses) status.Items.Add(new Choice<string?>(StatusStyles.ForBooking(s).Label, s));
        status.SelectedIndex = 0;
        fromDate.ShowCheckBox = true;
        toDate.ShowCheckBox = true;
        fromDate.Checked = false;
        toDate.Checked = false;

        BuildToolbar();
        BuildList();
        BuildCancels();
        Controls.Add(content);
        Controls.Add(toolbar);
        tabs.SelectedIndexChanged += async (_, _) => await ReloadSafeAsync();
        ShowTab();
    }

    public override string Title => "Đặt phòng";

    // =====================================================================
    private void BuildToolbar()
    {
        toolbar.Dock = DockStyle.Top;
        toolbar.Height = 56;
        toolbar.WrapContents = false;
        toolbar.BackColor = AppTheme.Background;
        toolbar.Padding = new Padding(0, 4, 0, 8);
        toolbar.Controls.Add(tabs);
        if (Session.HasPermission("BOOKING_WRITE"))
        {
            var create = new FlatButton { Text = "Tạo booking", IconGlyph = "", Size = new Size(150, 40), Margin = new Padding(12, 0, 0, 0) };
            create.Click += async (_, _) => await CreateBookingAsync();
            toolbar.Controls.Add(create);
        }
    }

    private void BuildList()
    {
        listLayout.Dock = DockStyle.Fill;
        listLayout.ColumnCount = 2;
        listLayout.RowCount = 1;
        listLayout.BackColor = AppTheme.Background;
        listLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        listLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        listLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // ---- Trái: bộ lọc + lưới + phân trang ----
        var (listCard, listBody, _) = CreateCard("Danh sách booking", 0);
        listCard.Margin = new Padding(0, 0, 12, 0);
        // B3: màn hình hẹp thì bộ lọc tự xuống dòng (trước đây không xuống dòng nên nút "Lọc" bị che mất).
        var filters = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, BackColor = Color.Transparent, Padding = new Padding(0, 0, 0, 6) };
        status.Width = 160;
        fromDate.Width = 150;
        toDate.Width = 150;
        var apply = new FlatButton { Text = "Lọc", Size = new Size(70, 36) };
        apply.Click += async (_, _) => { page = 1; await ReloadSafeAsync(); };
        search.Inner.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            page = 1;
            await ReloadSafeAsync();
        };
        filters.Controls.AddRange([search, status, Inputs.Caption("Lưu trú từ", AppTheme.Small, AppTheme.TextMuted), fromDate,
            Inputs.Caption("đến", AppTheme.Small, AppTheme.TextMuted), toDate, apply]);
        foreach (Control c in filters.Controls) c.Margin = new Padding(0, c is Label ? 12 : 4, 8, 0);

        grid.AutoGenerateColumns = false;
        // 26/11: giảm bề rộng tối thiểu để không che chữ; hẹp quá thì bảng cuộn ngang (không cắt chữ).
        grid.AddText("code", "Mã / Đặt lúc", 115).MinimumWidth = 115;
        grid.Columns["code"]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.Columns["code"]!.SortMode = DataGridViewColumnSortMode.Programmatic;
        grid.Columns["code"]!.HeaderCell.ToolTipText = "Sắp theo thời điểm khách đặt phòng (bấm để đảo chiều)";
        grid.AddText("guest", "Khách", 120).DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.AddText("rooms", "Phòng", 60);
        grid.AddText("in", "Nhận", 92, "dd/MM/yyyy\nHH:mm").MinimumWidth = 92;
        grid.Columns["in"]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.Columns["in"]!.SortMode = DataGridViewColumnSortMode.Programmatic;
        grid.Columns["in"]!.HeaderCell.ToolTipText = "Sắp theo ngày nhận phòng (bấm để đảo chiều)";
        UpdateSortGlyphs();
        grid.ColumnHeaderMouseClick += async (_, e) =>
        {
            var column = e.ColumnIndex == grid.Columns["code"]!.Index ? "booked"
                : e.ColumnIndex == grid.Columns["in"]!.Index ? "arrival" : null;
            if (column is null || changingOrder) return;
            changingOrder = true;
            try
            {
                // Bấm lại cùng cột: đảo chiều. Chuyển sang cột khác: bắt đầu từ mới nhất / muộn nhất.
                sortDescending = column != sortBy || !sortDescending;
                sortBy = column;
                page = 1;
                UpdateSortGlyphs();
                await ReloadSafeAsync();
            }
            finally { changingOrder = false; }
        };
        grid.AddText("out", "Trả", 92, "dd/MM/yyyy\nHH:mm").MinimumWidth = 92;
        grid.Columns["out"]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.AddText("total", "Tổng tiền", 90, "#,0", DataGridViewContentAlignment.MiddleRight).MinimumWidth = 90;
        grid.AddText("channel", "Kênh", 75).MinimumWidth = 75;
        grid.AddStatus("status", "Trạng thái", v => StatusStyles.ForBooking(v as string), 110).MinimumWidth = 110;
        grid.ScrollBars = ScrollBars.Both;
        grid.SelectionChanged += async (_, _) => await OnSelectionChangedAsync();
        // Bấm đúp một dòng: mở trang chi tiết booking (cửa sổ lớn, có đủ nút thao tác).
        grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await OpenDetailPageAsync(e.RowIndex); };
        grid.ShowCellToolTips = true;
        grid.Cursor = Cursors.Hand;

        var pager = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
        var next = new FlatButton { IconGlyph = "", Size = new Size(40, 32), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border };
        var prev = new FlatButton { IconGlyph = "", Size = new Size(40, 32), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border };
        next.Click += async (_, _) => { if (page * PageSize < total) { page++; await ReloadSafeAsync(); } };
        prev.Click += async (_, _) => { if (page > 1) { page--; await ReloadSafeAsync(); } };
        pageInfo.Margin = new Padding(0, 8, 12, 0);
        pager.Controls.AddRange([next, prev, pageInfo]);

        listBody.Controls.Add(grid);
        listBody.Controls.Add(pager);
        listBody.Controls.Add(filters);

        // ---- Phải: chi tiết ----
        var (detailCard, detailBody, _) = CreateCard("Chi tiết booking", 0);
        detailBody.Controls.Add(detail);

        listLayout.Controls.Add(listCard, 0, 0);
        listLayout.Controls.Add(detailCard, 1, 0);
    }

    private void BuildCancels()
    {
        var (card, body, header) = CreateCard("Yêu cầu hủy booking", 0);
        onlyPending.Margin = new Padding(0, 10, 0, 0);
        onlyPending.CheckedChanged += async (_, _) => await ReloadSafeAsync();
        header.Controls.Add(onlyPending);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, WrapContents = false, BackColor = Color.Transparent };
        var canApprove = Session.HasPermission("CANCELLATION_APPROVE");
        var approve = new FlatButton { Text = "Duyệt hủy", IconGlyph = "", Size = new Size(130, 36), Enabled = canApprove };
        var reject = new FlatButton { Text = "Từ chối", IconGlyph = "", Size = new Size(110, 36), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border, Enabled = canApprove, Margin = new Padding(8, 0, 0, 0) };
        var view = new FlatButton { Text = "Xem booking", Size = new Size(130, 36), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border, Margin = new Padding(8, 0, 0, 0) };
        approve.Click += async (_, _) => await DecideAsync(true);
        reject.Click += async (_, _) => await DecideAsync(false);
        view.Click += async (_, _) =>
        {
            if (SelectedCancel() is not { } c) return;
            using var dlg = new DlgBookingDetail(Api, Session, c.BookingId);
            dlg.ShowDialog(FindForm());
            if (dlg.Changed) await ReloadSafeAsync();
        };
        actions.Controls.AddRange([approve, reject, view]);
        if (!canApprove) actions.Controls.Add(Inputs.Caption("Chỉ Quản lý/Admin được duyệt.", AppTheme.Small, AppTheme.TextMuted));

        cancelGrid.AutoGenerateColumns = false;
        cancelGrid.AddText("time", "Thời gian", 80);
        cancelGrid.AddText("booking", "Booking", 90);
        cancelGrid.AddText("guest", "Khách", 110);
        cancelGrid.AddText("reason", "Lý do", 170);
        cancelGrid.AddText("expected", "Hoàn dự kiến", 80, "#,0", DataGridViewContentAlignment.MiddleRight);
        cancelGrid.AddText("approved", "Hoàn duyệt", 80, "#,0", DataGridViewContentAlignment.MiddleRight);
        cancelGrid.AddText("status", "Trạng thái", 70);

        body.Controls.Add(cancelGrid);
        body.Controls.Add(actions);
        cancelPanel.Controls.Add(card);
    }

    private void ShowTab()
    {
        content.Controls.Clear();
        content.Controls.Add(tabs.SelectedIndex == 0 ? listLayout : cancelPanel);
    }

    // =====================================================================
    public override async Task LoadDataAsync()
    {
        ShowTab();
        if (tabs.SelectedIndex == 0) await LoadListAsync();
        else await LoadCancelsAsync();
    }

    private async Task LoadListAsync()
    {
        var st = status.SelectedItem is Choice<string?> c ? c.Value : null;
        DateOnly? fromD = fromDate.Checked ? DateOnly.FromDateTime(fromDate.Value) : null;
        DateOnly? toD = toDate.Checked ? DateOnly.FromDateTime(toDate.Value) : null;
        var result = await Api.SearchBookingsAsync(search.Text, st, fromD, toD, page, PageSize, sortBy: sortBy, descending: sortDescending);
        // Trang đã bị đóng (chuyển menu) khi đang chờ API → FrmMain đã Dispose trang, bảng không còn cột:
        // dừng lại thay vì ném "No row can be added to a DataGridView control that does not have columns".
        if (Gone(grid)) return;
        rows = result.Items;
        total = result.Total;
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        pageInfo.Text = $"{total} booking · trang {page}/{pages}";

        var keep = selectedId;
        grid.Rows.Clear();
        foreach (var b in rows)
        {
            var added = grid.Rows.Add($"{b.BookingCode}\n{b.BookedAt:dd/MM HH:mm}", $"{b.CustomerName}\n{b.CustomerPhone}".Trim(), b.Rooms, b.CheckIn,
                b.CheckOut, b.Total, BookingDetailView.ChannelText(b.Channel), b.Status);
            // Lia chuột vào dòng: khung xem nhanh thông tin booking.
            var tip = PreviewText(b);
            foreach (DataGridViewCell cell in grid.Rows[added].Cells) cell.ToolTipText = tip;
        }

        // Giữ dòng đang chọn sau khi tải lại.
        var index = keep is null ? -1 : rows.FindIndex(r => r.Id == keep);
        if (index >= 0)
        {
            grid.ClearSelection();
            grid.Rows[index].Selected = true;
            grid.CurrentCell = grid.Rows[index].Cells[0];
            await ShowDetailAsync(rows[index].Id);
        }
        else if (rows.Count == 0 && !IsDisposed)
        {
            detail.ShowMessage("Không có booking phù hợp bộ lọc.");
        }
    }

    private async Task OnSelectionChangedAsync()
    {
        if (grid.CurrentRow is null || grid.CurrentRow.Index >= rows.Count) return;
        var id = rows[grid.CurrentRow.Index].Id;
        if (id == selectedId && detail.Detail?.Summary.Id == id) return;
        selectedId = id;
        try { await ShowDetailAsync(id); }
        catch (ApiException ex) { detail.ShowMessage(ex.Message); }
    }

    private async Task ShowDetailAsync(long id)
    {
        var d = await Api.GetBookingDetailAsync(id);
        if (IsDisposed || detail.IsDisposed) return;
        detail.SetDetail(d);
    }

    /// <summary>Trang/bảng đã bị hủy hoặc chưa có cột (sau await).</summary>
    private bool Gone(DataGridView g) => IsDisposed || Disposing || g.IsDisposed || g.ColumnCount == 0;

    private async Task OpenDetailPageAsync(int rowIndex)
    {
        if (rowIndex >= rows.Count) return;
        using var dlg = new DlgBookingDetail(Api, Session, rows[rowIndex].Id);
        dlg.ShowDialog(FindForm());
        if (dlg.Changed) await ReloadSafeAsync();
    }

    private void UpdateSortGlyphs()
    {
        var glyph = sortDescending ? SortOrder.Descending : SortOrder.Ascending;
        grid.Columns["code"]!.HeaderCell.SortGlyphDirection = sortBy == "booked" ? glyph : SortOrder.None;
        grid.Columns["in"]!.HeaderCell.SortGlyphDirection = sortBy == "arrival" ? glyph : SortOrder.None;
    }

    private static string PreviewText(FrontDeskBookingItem b) => string.Join(Environment.NewLine,
        $"Mã: {b.BookingCode}",
        $"Đặt lúc: {b.BookedAt:dd/MM/yyyy HH:mm}",
        $"Khách: {b.CustomerName}{(string.IsNullOrWhiteSpace(b.CustomerPhone) ? "" : " · " + b.CustomerPhone)}",
        $"Phòng: {b.Rooms}",
        $"Nhận: {b.CheckIn:dd/MM/yyyy HH:mm}  →  Trả: {b.CheckOut:dd/MM/yyyy HH:mm} ({b.Nights} đêm)",
        $"Khách lưu trú: {b.Adults} người lớn, {b.Children} trẻ em",
        $"Tổng tiền: {b.Total:#,0} đ · Đã cọc: {b.DepositPaid:#,0} đ",
        $"Kênh: {BookingDetailView.ChannelText(b.Channel)} · Trạng thái: {StatusStyles.ForBooking(b.Status).Label}",
        "» Bấm đúp để mở trang chi tiết");

    private async Task OnDetailActionAsync(string action)
    {
        if (detail.Detail is null) return;
        if (action == "refresh" || await BookingActions.RunAsync(action, FindForm()!, Api, detail.Detail))
            await ReloadSafeAsync();
    }

    private async Task CreateBookingAsync()
    {
        using var dlg = new DlgCreateBooking(Api);
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK || dlg.CreatedBooking is null) return;
        selectedId = dlg.CreatedBooking.Summary.Id;
        tabs.SelectedIndex = 0;
        search.Text = dlg.CreatedBooking.Summary.BookingCode;
        page = 1;
        await ReloadSafeAsync();
    }

    // ---------------- Yêu cầu hủy ----------------
    private async Task LoadCancelsAsync()
    {
        var list = await Api.GetCancellationRequestsAsync(onlyPending.Checked ? "CHO_DUYET" : null);
        if (Gone(cancelGrid)) return;
        cancels = list;
        cancelGrid.Rows.Clear();
        foreach (var c in cancels)
            cancelGrid.Rows.Add(c.RequestedAt.ToString("dd/MM HH:mm"), c.BookingCode, c.CustomerName, c.Reason,
                c.ExpectedRefund, c.ApprovedRefund, BookingDetailView.CancelStatusText(c.Status));
    }

    private CancellationRequestItem? SelectedCancel()
        => cancelGrid.CurrentRow is { } r && r.Index < cancels.Count ? cancels[r.Index] : null;

    private async Task DecideAsync(bool approve)
    {
        if (SelectedCancel() is not { } c) { Ui.Error(FindForm(), "Chọn một yêu cầu."); return; }
        if (c.Status != "CHO_DUYET") { Ui.Error(FindForm(), "Yêu cầu này đã được xử lý."); return; }
        try
        {
            if (approve)
            {
                if (ApproveDialog(c) is not var (refund, note)) return;
                await Api.ApproveCancellationAsync(c.Id, refund, note);
                Ui.Info(FindForm(), refund > 0
                    ? $"Đã hủy booking {c.BookingCode}. Đã lập phiếu hoàn {refund:#,0} đ ở trạng thái Chờ xử lý.\n\n" +
                      "Sau khi trả tiền cho khách, thu ngân vào Hóa đơn → Phiếu hoàn tiền, bấm \"Xác nhận đã hoàn\" và nhập mã giao dịch."
                    : $"Đã hủy booking {c.BookingCode}. Không hoàn tiền cọc theo chính sách hủy (không lập phiếu hoàn).");
            }
            else
            {
                var note = Ui.Prompt(FindForm(), "Từ chối hủy", "Lý do từ chối:");
                if (note is null) return;
                await Api.RejectCancellationAsync(c.Id, note);
                Ui.Info(FindForm(), $"Đã từ chối. Booking {c.BookingCode} trở lại trạng thái Đã xác nhận.");
            }
            await ReloadSafeAsync();
        }
        catch (ApiException ex) { Ui.Error(FindForm(), ex.Message); }
    }

    /// <summary>
    /// A3: hộp duyệt hủy ghi rõ "Hủy trước X giờ → hoàn Y% = Z đ theo chính sách". Không còn tiền hoàn theo chính sách thì
    /// mặc định 0 đ (không lập phiếu hoàn) và nói rõ lý do; quản lý vẫn có thể hoàn vượt chính sách nhưng bắt buộc nhập lý do.
    /// </summary>
    private (decimal Refund, string? Note)? ApproveDialog(CancellationRequestItem c)
    {
        var hours = c.HoursBefore;
        var when = hours <= 0 ? "sau giờ nhận phòng" : hours >= 48 ? $"trước {hours / 24:0.#} ngày ({hours:0} giờ)" : $"trước {hours:0.#} giờ";
        var policy = string.IsNullOrWhiteSpace(c.PolicyName) ? "chính sách hủy của booking" : $"chính sách \"{c.PolicyName}\"";
        var rule = $"Khách yêu cầu hủy {when} giờ nhận phòng ({c.CheckIn:dd/MM/yyyy HH:mm}).\n" +
            $"Theo {policy}: hoàn {c.RefundPercent:0.##}% tiền cọc" + (c.CancellationFee > 0 ? $" trừ phí hủy {c.CancellationFee:#,0} đ" : "") +
            $" = {c.ExpectedRefund:#,0} đ (đã cọc {c.DepositPaid:#,0} đ).";
        var dlg = new FormDialog($"Duyệt hủy {c.BookingCode}", 600, c.CustomerName, columns: 1, okText: "Duyệt hủy");
        dlg.Note(rule).Height = 56;
        if (c.ExpectedRefund <= 0)
            dlg.Note(c.DepositPaid <= 0
                ? "Booking chưa có tiền cọc nên không có gì để hoàn."
                : "Theo chính sách không còn tiền hoàn → để 0 đ (không lập phiếu hoàn). Nhập số lớn hơn 0 chỉ khi quản lý quyết định hoàn ngoại lệ.").ForeColor = AppTheme.WarningFg;
        var amount = dlg.Money("refund", "Số tiền hoàn cọc (đ)", c.ExpectedRefund, Math.Max(c.DepositPaid, c.ExpectedRefund));
        amount.Enabled = c.DepositPaid > 0;
        dlg.TextField("note", "Ghi chú duyệt (bắt buộc nếu hoàn vượt chính sách)", null, multiline: true);
        dlg.Validator = v => (decimal)v["refund"]! > c.ExpectedRefund && string.IsNullOrWhiteSpace((string?)v["note"])
            ? $"Số tiền hoàn vượt mức chính sách ({c.ExpectedRefund:#,0} đ). Hãy nhập lý do hoàn ngoại lệ."
            : null;
        if (!dlg.ShowFor(FindForm())) return null;
        var note = (string?)dlg.Values["note"];
        return ((decimal)dlg.Values["refund"]!, string.IsNullOrWhiteSpace(note) ? null : note.Trim());
    }

    private void InitializeComponent()
    {
        SuspendLayout();
        // 
        // BookingsPage
        // 
        Name = "BookingsPage";
        Size = new Size(1428, 891);
        ResumeLayout(false);

    }

    private async Task ReloadSafeAsync()
    {
        try { await LoadDataAsync(); }
        catch (ApiException ex) { if (!IsDisposed) Ui.Error(FindForm(), ex.Message); }
        catch (Exception) when (IsDisposed || Disposing) { }
    }
}