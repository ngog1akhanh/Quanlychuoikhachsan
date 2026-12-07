using System.Text.Json;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>
/// Bố cục "chia đôi" giống trang Đặt phòng: danh sách bên trái, chi tiết dòng đang chọn bên phải.
/// Chọn dòng khác là khung phải tự tải lại; bấm đúp / nút "Xem chi tiết" của danh sách vẫn mở hộp thoại đầy đủ.
/// </summary>
public sealed class SplitDetailView : UserControl, IReloadable
{
    private readonly DataView list;
    private readonly Func<JsonElement, Task<IEnumerable<Control>>> build;
    private readonly FlowLayoutPanel flow = new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = AppTheme.Surface
    };
    private readonly Label title = new() { Dock = DockStyle.Top, Height = 34, Font = AppTheme.CardTitle, ForeColor = AppTheme.Text, BackColor = Color.Transparent };
    private readonly string emptyText;
    private readonly Func<JsonElement, string> titleOf;
    private int version;

    public SplitDetailView(DataView list, string emptyText, Func<JsonElement, string> titleOf,
        Func<JsonElement, Task<IEnumerable<Control>>> build, float listPercent = 58)
    {
        this.list = list;
        this.build = build;
        this.emptyText = emptyText;
        this.titleOf = titleOf;
        Dock = DockStyle.Fill;
        BackColor = AppTheme.Background;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AppTheme.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, listPercent));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100 - listPercent));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        list.Dock = DockStyle.Fill;
        list.Margin = new Padding(0, 0, 12, 0);
        var card = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 14), Margin = new Padding(0) };
        card.Controls.Add(flow);
        card.Controls.Add(title);
        layout.Controls.Add(list, 0, 0);
        layout.Controls.Add(card, 1, 0);
        Controls.Add(layout);

        flow.SizeChanged += (_, _) => FitWidths();
        list.SelectionChanged += async (_, _) => await ShowSelectedAsync();
        ShowEmpty();
    }

    public async Task ReloadAsync()
    {
        await list.ReloadAsync();
        await ShowSelectedAsync();
    }

    private void ShowEmpty()
    {
        title.Text = "Chi tiết";
        flow.Controls.Clear();
        flow.Controls.Add(new Label { Text = emptyText, AutoSize = true, Font = AppTheme.Body, ForeColor = AppTheme.TextMuted, Margin = new Padding(0, 8, 0, 0) });
    }

    private async Task ShowSelectedAsync()
    {
        var current = ++version;
        if (list.Selected is not { } row) { ShowEmpty(); return; }
        // Đợi một chút để lướt nhanh qua nhiều dòng không gọi API liên tục.
        await Task.Delay(150);
        if (current != version || IsDisposed) return;
        try
        {
            var controls = (await build(row)).ToList();
            if (current != version || IsDisposed || flow.IsDisposed) return; // đã chọn dòng khác hoặc trang đã đóng
            flow.SuspendLayout();
            flow.Controls.Clear();
            title.Text = titleOf(row);
            foreach (var c in controls) flow.Controls.Add(c);
            flow.ResumeLayout();
            FitWidths();
        }
        catch (ApiException ex)
        {
            if (current != version || IsDisposed) return;
            flow.Controls.Clear();
            flow.Controls.Add(new Label { Text = ex.Message, AutoSize = true, MaximumSize = new Size(Math.Max(200, flow.ClientSize.Width - 10), 0), ForeColor = AppTheme.DangerFg, Font = AppTheme.Body });
        }
    }

    private void FitWidths()
    {
        var w = Math.Max(200, flow.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4);
        flow.SuspendLayout();
        foreach (Control c in flow.Controls)
        {
            if (c is Label l && l.AutoSize) { l.MaximumSize = new Size(w, 0); continue; }
            c.Width = w;
            // Bảng nhãn – giá trị: giá trị dài tự xuống dòng trong đúng bề rộng cột (không sinh thanh cuộn ngang).
            if (c is TableLayoutPanel { Tag: InfoTag } info)
            {
                info.SuspendLayout();
                foreach (Control cell in info.Controls)
                    if (cell is Label v)
                        v.MaximumSize = new Size(info.GetColumn(v) == 0 ? InfoLabelWidth - 8 : Math.Max(80, w - InfoLabelWidth), 0);
                info.ResumeLayout();
            }
        }
        flow.ResumeLayout();
    }

    private const string InfoTag = "split-info";
    private const int InfoLabelWidth = 150;

    // ---------------- Khối nội dung dùng lại ----------------

    /// <summary>Lưới nhãn – giá trị 2 cột (1 cặp mỗi hàng) cho khung chi tiết hẹp.</summary>
    public static Control Info(params (string Label, string? Value)[] pairs)
    {
        // GrowAndShrink: khi khung rộng ra, bảng co lại theo chiều cao thật của chữ (trước đây GrowOnly để thừa khoảng trống).
        var table = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4), Tag = InfoTag
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, InfoLabelWidth));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (label, value) in pairs)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, Font = AppTheme.SmallBold, ForeColor = AppTheme.TextSoft, Margin = new Padding(0, 4, 8, 4) });
            table.Controls.Add(new Label
            {
                Text = string.IsNullOrWhiteSpace(value) ? "—" : value, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top,
                Font = AppTheme.Body, ForeColor = AppTheme.Text, Margin = new Padding(0, 4, 0, 4)
            });
        }
        return table;
    }

    /// <summary>Tiêu đề mục nhỏ.</summary>
    public static Control Section(string text)
        => new Label { Text = text, AutoSize = false, Height = 26, Font = AppTheme.BodyBold, ForeColor = AppTheme.Text, Margin = new Padding(0, 6, 0, 2), TextAlign = ContentAlignment.BottomLeft };

    /// <summary>Bảng dòng con, cao vừa số dòng (tối đa maxRows dòng, còn lại cuộn).</summary>
    public static Control Table(IEnumerable<JsonElement> rows, int maxRows, params Col[] cols)
    {
        var list = rows.ToList();
        if (list.Count == 0)
            return new Label { Text = "Không có dữ liệu", AutoSize = true, Font = AppTheme.Small, ForeColor = AppTheme.TextMuted, Margin = new Padding(0, 4, 0, 8) };
        var grid = new ModernGrid { AutoGenerateColumns = false, Margin = new Padding(0, 0, 0, 8), ShowCellToolTips = true };
        grid.RowTemplate.Height = 34;
        grid.ColumnHeadersHeight = 36;
        for (var i = 0; i < cols.Length; i++)
        {
            var c = cols[i];
            if (c.Kind == ColKind.Status) grid.AddStatus("c" + i, c.Header, v => Labels.Style(v as string), c.Weight);
            else grid.AddText("c" + i, c.Header, c.Weight, null,
                c.Kind == ColKind.Right ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.MiddleLeft);
        }
        foreach (var row in list)
        {
            var added = grid.Rows.Add(cols.Select(c => c.Value(row) ?? "").ToArray());
            // Rê chuột để xem đủ chữ khi cột hẹp.
            foreach (DataGridViewCell cell in grid.Rows[added].Cells) cell.ToolTipText = cell.Value?.ToString() ?? "";
        }
        grid.Height = grid.ColumnHeadersHeight + Math.Min(list.Count, maxRows) * grid.RowTemplate.Height + 4;
        return grid;
    }
}
