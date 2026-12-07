using System.Text.Json;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>Kiểu hiển thị của một cột.</summary>
public enum ColKind { Text, Right, Status }

/// <summary>Định nghĩa cột của DataView: tiêu đề + hàm lấy giá trị từ dòng JSON.</summary>
public sealed record Col(string Header, Func<JsonElement, object?> Value, float Weight = 100, ColKind Kind = ColKind.Text)
{
    public static Col Text(string header, string path, float weight = 100) => new(header, e => J.Str(e, path), weight);
    public static Col Custom(string header, Func<JsonElement, object?> value, float weight = 100) => new(header, value, weight);
    public static Col Money(string header, string path, float weight = 80) => new(header, e => J.Money(J.Dec(e, path)), weight, ColKind.Right);
    public static Col Qty(string header, string path, float weight = 60) => new(header, e => J.Qty(J.Dec(e, path)), weight, ColKind.Right);
    public static Col Time(string header, string path, float weight = 90) => new(header, e => J.TimeText(J.Time(e, path)), weight);
    public static Col Day(string header, string path, float weight = 80) => new(header, e => J.DateText(J.Day(e, path) ?? J.Time(e, path)), weight);
    public static Col Label(string header, string path, float weight = 80) => new(header, e => Labels.Of(J.StrOrNull(e, path)), weight);
    public static Col Status(string header, string path, float weight = 90) => new(header, e => J.StrOrNull(e, path), weight, ColKind.Status);
    public static Col Bool(string header, string path, float weight = 50) => new(header, e => J.Bool(e, path) ? "Có" : "", weight);
}

/// <summary>Tham số tải danh sách.</summary>
public sealed record DataQuery(int Page, int PageSize, string? Search, string? Status);

/// <summary>Trang con có thể tải lại (một tab của module).</summary>
public interface IReloadable
{
    Task ReloadAsync();
}

/// <summary>
/// Thẻ danh sách dùng chung cho các module: tiêu đề + nút thao tác, ô tìm kiếm, lọc trạng thái,
/// lưới dữ liệu JSON và phân trang. Mỗi module chỉ khai báo cột, hàm tải và các thao tác.
/// </summary>
public sealed class DataView : UserControl, IReloadable
{
    private readonly UserSession session;
    private readonly RoundedPanel card = new() { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 14) };
    private readonly FlowLayoutPanel actions = new()
    {
        Dock = DockStyle.Right,
        AutoSize = true,
        FlowDirection = FlowDirection.RightToLeft,
        WrapContents = false,
        BackColor = Color.Transparent,
        Margin = new Padding(0)
    };
    private readonly FlowLayoutPanel filters = new()
    {
        Dock = DockStyle.Top,
        Height = 0,
        WrapContents = false,
        BackColor = Color.Transparent,
        Padding = new Padding(0, 0, 0, 6)
    };
    private readonly ModernGrid grid = new() { Dock = DockStyle.Fill };
    private readonly Label info = Inputs.Caption("", AppTheme.Small, AppTheme.TextMuted);
    private readonly FlowLayoutPanel pager = new()
    {
        Dock = DockStyle.Bottom,
        Height = 44,
        FlowDirection = FlowDirection.RightToLeft,
        BackColor = Color.Transparent,
        Padding = new Padding(0, 8, 0, 0)
    };
    private readonly List<(FlatButton Button, bool NeedsRow, Func<JsonElement, bool>? When)> buttons = [];
    private Col[] columns = [];
    private RoundedTextBox? search;
    private ComboBox? statusBox;
    private List<JsonElement> all = [];
    private List<JsonElement> rows = [];
    private int page = 1;
    private int total = -1;
    private bool loading;

    public DataView(UserSession session, string title)
    {
        this.session = session;
        Dock = DockStyle.Fill;
        BackColor = AppTheme.Background;
        Padding = new Padding(0);

        var header = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Color.Transparent };
        header.Controls.Add(new Label
        {
            Text = title,
            Font = AppTheme.CardTitle,
            ForeColor = AppTheme.Text,
            AutoSize = true,
            Location = new Point(0, 8),
            BackColor = Color.Transparent
        });
        header.Controls.Add(actions);

        grid.AutoGenerateColumns = false;
        grid.SelectionChanged += (_, _) => { UpdateButtons(); SelectionChanged?.Invoke(this, EventArgs.Empty); };
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0 && DefaultAction is not null) await RunActionAsync(DefaultAction, true);
        };

        var next = new FlatButton { IconGlyph = "", Size = new Size(40, 30), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border };
        var prev = new FlatButton { IconGlyph = "", Size = new Size(40, 30), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border };
        next.Click += async (_, _) => { if (Paged && total > page * PageSize) { page++; await ReloadAsync(); } };
        prev.Click += async (_, _) => { if (Paged && page > 1) { page--; await ReloadAsync(); } };
        info.Margin = new Padding(0, 7, 12, 0);
        pager.Controls.AddRange([next, prev, info]);

        card.Controls.Add(grid);
        card.Controls.Add(pager);
        card.Controls.Add(filters);
        card.Controls.Add(header);
        Controls.Add(card);
    }

    /// <summary>Hàm tải dữ liệu (bắt buộc).</summary>
    public Func<DataQuery, Task<JsonElement>>? Loader { get; set; }

    /// <summary>true: API phân trang (page/pageSize, trả total); false: tải hết, tìm kiếm tại máy.</summary>
    public bool Paged { get; set; }
    /// <summary>
    /// 05/12/2026: API đã tự lọc theo ô tìm kiếm (gửi q lên) → KHÔNG lọc lại trên các cột đang hiện.
    /// Trước đây lọc 2 lần nên tìm theo SĐT / mã voucher / tên đợt (không phải cột hiển thị) ra danh sách trống.
    /// </summary>
    public bool ServerSearch { get; set; }

    public int PageSize { get; set; } = 30;

    /// <summary>Thao tác khi bấm đúp một dòng.</summary>
    public Func<JsonElement?, Task<bool>>? DefaultAction { get; set; }

    /// <summary>Lia chuột vào một dòng thì hiện khung xem nhanh toàn bộ thông tin của dòng (kèm gợi ý bấm đúp).</summary>
    public bool HoverPreview { get; set; }

    /// <summary>Đường dẫn trường id dùng để giữ dòng đang chọn sau khi tải lại.</summary>
    public string IdPath { get; set; } = "id";

    public event EventHandler? SelectionChanged;

    public IReadOnlyList<JsonElement> Rows => rows;

    public JsonElement? Selected
        => grid.CurrentRow is { Index: var i } && i >= 0 && i < rows.Count ? rows[i] : null;

    public string? SearchText => string.IsNullOrWhiteSpace(search?.Text) ? null : search!.Text.Trim();

    public string? StatusFilter => (statusBox?.SelectedItem as Choice<string?>)?.Value;

    // ---------------- Cấu hình ----------------
    public DataView Columns(params Col[] cols)
    {
        columns = cols;
        grid.Columns.Clear();
        for (var i = 0; i < cols.Length; i++)
        {
            var c = cols[i];
            if (c.Kind == ColKind.Status) grid.AddStatus("c" + i, c.Header, v => Labels.Style(v as string), c.Weight);
            else grid.AddText("c" + i, c.Header, c.Weight, null,
                c.Kind == ColKind.Right ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.MiddleLeft);
        }
        return this;
    }

    public DataView AddSearch(string placeholder, int width = 240)
    {
        search = new RoundedTextBox(Glyph.Search) { Width = width, Height = 36, PlaceholderText = placeholder };
        search.Inner.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            page = 1;
            await ReloadAsync();
        };
        AddFilter(search);
        return this;
    }

    /// <summary>Lọc trạng thái; codes rỗng = không có bộ lọc.</summary>
    public DataView AddStatusFilter(string? initial, params string[] codes)
    {
        statusBox = Inputs.Combo([]);
        statusBox.Width = 170;
        statusBox.Items.Add(new Choice<string?>("Tất cả trạng thái", null));
        foreach (var code in codes) statusBox.Items.Add(new Choice<string?>(Labels.Style(code).Label, code));
        statusBox.SelectedIndex = initial is null ? 0 : Math.Max(0, Array.IndexOf(codes, initial) + 1);
        statusBox.SelectionChangeCommitted += async (_, _) => { page = 1; await ReloadAsync(); };
        AddFilter(statusBox);
        return this;
    }

    /// <summary>Thêm control lọc tùy ý vào thanh lọc (ComboBox kho, ô ngày...).</summary>
    public T AddFilter<T>(T control) where T : Control
    {
        filters.Height = 46;
        control.Margin = new Padding(0, control is Label ? 10 : 2, 8, 0);
        filters.Controls.Add(control);
        return control;
    }

    /// <summary>Thêm nút "Lọc" tải lại theo bộ lọc hiện tại.</summary>
    public DataView AddApplyButton(string text = "Lọc")
    {
        var apply = new FlatButton { Text = text, Size = new Size(70, 34), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border };
        apply.Click += async (_, _) => { page = 1; await ReloadAsync(); };
        AddFilter(apply);
        return this;
    }

    /// <summary>
    /// Thêm nút thao tác ở góc phải tiêu đề (thêm theo thứ tự từ phải sang trái).
    /// Trả true trong run để tải lại danh sách. Ẩn nút nếu người dùng không có quyền.
    /// </summary>
    public DataView AddAction(string text, Func<JsonElement?, Task<bool>> run, string? permission = null, bool needsRow = true,
        bool primary = false, Func<JsonElement, bool>? when = null)
    {
        if (permission is not null && !permission.Split('|').Any(session.HasPermission)) return this;
        var button = new FlatButton
        {
            Text = text,
            Size = new Size(TextRenderer.MeasureText(text, AppTheme.BodyBold).Width + 28, 34),
            FillColor = primary ? AppTheme.Lime : AppTheme.Surface,
            HoverColor = primary ? AppTheme.LimeHover : AppTheme.Hover,
            BorderColor = primary ? Color.Transparent : AppTheme.Border,
            Margin = new Padding(6, 4, 0, 0)
        };
        button.Click += async (_, _) => await RunActionAsync(run, needsRow);
        actions.Controls.Add(button);
        buttons.Add((button, needsRow, when));
        UpdateButtons();
        return this;
    }

    /// <summary>
    /// Thêm nút "Xem" và bấm đúp để mở hộp "Xem chi tiết": hiện mọi cột của dòng (chữ dài không bị cắt)
    /// cộng các trường bổ sung (extra). configure dùng để thêm nút thao tác vào hộp (vd. "Sửa").
    /// Nếu trang đã có DefaultAction (vd. mở form sửa) thì giữ nguyên, chỉ thêm nút "Xem".
    /// </summary>
    public DataView AddDetails(Func<JsonElement, string> title, Func<JsonElement, IEnumerable<(string Label, string? Value)>>? extra = null,
        Action<JsonElement, DetailDialog>? configure = null)
    {
        Task<bool> Show(JsonElement? r) => Task.FromResult(ShowDetails(r!.Value, title(r.Value), extra, configure));
        AddAction("Xem", Show);
        if (DefaultAction is null) DefaultAction = Show;
        return this;
    }

    /// <summary>Mở hộp chi tiết của một dòng; trả true nếu một nút thao tác trong hộp đã chạy xong (cần tải lại).</summary>
    public bool ShowDetails(JsonElement row, string title, Func<JsonElement, IEnumerable<(string Label, string? Value)>>? extra = null,
        Action<JsonElement, DetailDialog>? configure = null)
    {
        var pairs = columns.Select(c => (Label: c.Header, Value: CellText(c, row)))
            .Concat(extra?.Invoke(row) ?? Enumerable.Empty<(string Label, string? Value)>())
            .ToArray();
        var height = Math.Clamp(190 + (pairs.Length + 1) / 2 * 40, 320, 640);
        using var dlg = new DetailDialog(title, null, 820, height);
        dlg.Info(pairs);
        configure?.Invoke(row, dlg);
        return dlg.ShowDialog(FindForm()) == DialogResult.OK;
    }

    /// <summary>Nội dung khung xem nhanh khi lia chuột: "Cột: giá trị" từng dòng, bỏ ô trống.</summary>
    private string PreviewText(JsonElement row)
    {
        var lines = columns.Select(c => (c.Header, Value: CellText(c, row)))
            .Where(x => !string.IsNullOrWhiteSpace(x.Value))
            .Select(x => $"{x.Header}: {x.Value}").ToList();
        if (DefaultAction is not null) lines.Add("» Bấm đúp để xem chi tiết");
        return string.Join(Environment.NewLine, lines);
    }

    private static string? CellText(Col c, JsonElement row)
    {
        var value = c.Value(row);
        if (c.Kind == ColKind.Status) return value is string code && code.Length > 0 ? Labels.Style(code).Label : null;
        return value?.ToString();
    }

    // ---------------- Tải dữ liệu ----------------
    public async Task ReloadAsync()
    {
        if (Loader is null || loading) return;
        loading = true;
        var keepId = Selected is { } current ? J.Str(current, IdPath) : null;
        UseWaitCursor = true;
        try
        {
            var data = await Loader(new DataQuery(page, PageSize, SearchText, StatusFilter));
            if (IsDisposed || Disposing || grid.IsDisposed) return; // trang đã bị đóng khi đang chờ API
            all = J.Items(data);
            total = J.Total(data);
            rows = Paged || ServerSearch || SearchText is null ? all : all.Where(MatchesSearch).ToList();
            Fill(keepId);
        }
        catch (ApiException ex) when (!IsDisposed)
        {
            all = rows = [];
            Fill(null);
            info.Text = ex.Message.Length > 90 ? ex.Message[..90] + "…" : ex.Message;
            if (!ex.IsUnauthorized) Ui.Error(FindForm(), ex.Message);
        }
        catch (Exception) when (IsDisposed || Disposing) { }
        finally
        {
            if (!IsDisposed) UseWaitCursor = false;
            loading = false;
        }
    }

    private bool MatchesSearch(JsonElement row)
    {
        // 05/12/2026: không phân biệt dấu, "đ" = "d" (gõ "nguyen", "do" ra "Nguyễn", "Đỗ").
        var s = Fold(SearchText!);
        return columns.Any(c => Fold(c.Value(row)?.ToString()).Contains(s, StringComparison.Ordinal));
    }

    /// <summary>Bỏ dấu tiếng Việt, đ → d, chữ thường.</summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var decomposed = text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString().ToLowerInvariant();
    }

    private void Fill(string? keepId)
    {
        if (grid.IsDisposed || grid.ColumnCount == 0) return;
        grid.Rows.Clear();
        grid.ShowCellToolTips = true;
        foreach (var row in rows)
        {
            var added = grid.Rows.Add(columns.Select(c => c.Value(row) ?? "").ToArray());
            if (!HoverPreview) continue;
            var tip = PreviewText(row);
            foreach (DataGridViewCell cell in grid.Rows[added].Cells) cell.ToolTipText = tip;
        }
        grid.Cursor = HoverPreview && DefaultAction is not null ? Cursors.Hand : Cursors.Default;
        if (keepId is not null)
        {
            var index = rows.FindIndex(r => J.Str(r, IdPath) == keepId);
            if (index >= 0) grid.CurrentCell = grid.Rows[index].Cells[0];
        }
        if (Paged && total >= 0)
        {
            var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            info.Text = $"{total} dòng · trang {page}/{pages}";
        }
        else info.Text = rows.Count == all.Count ? $"{rows.Count} dòng" : $"{rows.Count}/{all.Count} dòng";
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var selected = Selected;
        foreach (var (button, needsRow, when) in buttons)
            button.Enabled = !needsRow || (selected is { } row && (when is null || when(row)));
    }

    private async Task RunActionAsync(Func<JsonElement?, Task<bool>> run, bool needsRow)
    {
        var selected = Selected;
        if (needsRow && selected is null)
        {
            Ui.Error(FindForm(), "Chọn một dòng trong danh sách.");
            return;
        }
        try
        {
            if (await run(selected)) await ReloadAsync();
        }
        catch (ApiException ex)
        {
            Ui.Error(FindForm(), ex.Message);
        }
    }

    /// <summary>Đổi về trang 1 (khi bộ lọc bên ngoài thay đổi).</summary>
    public void ResetPage() => page = 1;
}
