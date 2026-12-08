using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

/// <summary>
/// [CHUNG-GUI] Bố cục một tab báo cáo: hàng bộ lọc (G1), hàng thẻ KPI (G2 – hàm Kpi), lưới thẻ biểu đồ (G3 – hàm Card)
/// và bảng (G4 – hàm Grid); Loader (G5) chạy khi bấm "Xem"; Fill đổ dữ liệu vào bảng (G5.4).
/// </summary>
public sealed class ReportView : UserControl, IReloadable
{
    /// <summary>Tag của nút "Xem" / "Xuất Excel" trong hàng bộ lọc.</summary>
    public const string ActionTag = "report-action";
    private readonly FlowLayoutPanel filters = new() { Dock = DockStyle.Top, Height = 0, WrapContents = true, AutoScroll = true, BackColor = AppTheme.Background };
    // 05/12: cao 176 (trước 140) để tiêu đề / ghi chú thẻ KPI được xuống 2 dòng, không bị cắt "…".
    private readonly TableLayoutPanel kpis = new() { Dock = DockStyle.Top, Height = 176, RowCount = 1, BackColor = AppTheme.Background };
    private readonly TableLayoutPanel body = new() { Dock = DockStyle.Fill, BackColor = AppTheme.Background };
    private Control? last;

    public ReportView(int columns)
    {
        Dock = DockStyle.Fill;
        BackColor = AppTheme.Background;
        body.ColumnCount = columns;
        for (var i = 0; i < columns; i++) body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        Controls.Add(body);
        Controls.Add(kpis);
        Controls.Add(filters);
    }

    public Func<Task>? Loader { get; set; }

    /// <summary>Đổi tỉ lệ bề rộng các cột của lưới thẻ (vd 44 / 56: biểu đồ hẹp hơn bảng).</summary>
    public void SetColumnWidths(params float[] percents)
    {
        body.ColumnStyles.Clear();
        foreach (var p in percents) body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, p));
    }

    /// <summary>Dòng tiêu đề khi xuất CSV.</summary>
    public string? ExportTitle { get; set; }

    public List<(string Title, ModernGrid Grid)> Grids { get; } = [];

    public async Task ReloadAsync()
    {
        if (Loader is null) return;
        UseWaitCursor = true;
        try { await Loader(); }
        catch (ApiException ex) { if (!ex.IsUnauthorized && !IsDisposed) Ui.Error(FindForm(), ex.Message); }
        // Trang đã bị đóng (chuyển trang) khi đang chờ API: bỏ qua, không còn control để vẽ.
        catch (Exception) when (IsDisposed || Disposing) { }
        finally { if (!IsDisposed) UseWaitCursor = false; }
    }

    public void AddFilter(Control control)
    {
        filters.Height = 96;
        control.Margin = new Padding(0, control is Label ? 12 : 6, 8, 0);
        filters.Controls.Add(control);
    }

    /// <summary>Đưa nút "Xem" / "Xuất Excel" về cuối hàng bộ lọc (sau các ô lọc riêng như "Kho").</summary>
    public void MoveActionsToEnd()
    {
        foreach (var c in filters.Controls.Cast<Control>().Where(c => Equals(c.Tag, ActionTag)).ToList())
            filters.Controls.SetChildIndex(c, filters.Controls.Count - 1);
    }

    public StatCard Kpi(string title, string glyph, bool highlight = false)
    {
        var card = new StatCard(title, glyph, highlight) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 12), WrapText = true, Padding = new Padding(18, 16, 18, 14) };
        kpis.ColumnCount = kpis.Controls.Count + 1;
        kpis.ColumnStyles.Clear();
        for (var i = 0; i < kpis.ColumnCount; i++) kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / kpis.ColumnCount));
        kpis.Controls.Add(card, kpis.ColumnCount - 1, 0);
        return card;
    }

    /// <summary>Thẻ có tiêu đề chứa control (biểu đồ, bảng) ở ô (col, row).</summary>
    public RoundedPanel Card(string title, Control content, int col, int row, int colSpan = 1, int rowSpan = 1)
    {
        var card = new RoundedPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 12), Padding = new Padding(18, 12, 18, 14) };
        content.Dock = DockStyle.Fill;
        card.Controls.Add(content);
        card.Controls.Add(new Label { Text = title, Dock = DockStyle.Top, Height = 32, Font = AppTheme.CardTitle, ForeColor = AppTheme.Text, BackColor = Color.Transparent });
        while (body.RowCount < row + rowSpan)
        {
            body.RowCount++;
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        }
        body.Controls.Add(card, col, row);
        if (colSpan > 1) body.SetColumnSpan(card, colSpan);
        if (rowSpan > 1) body.SetRowSpan(card, rowSpan);
        last = card;
        return card;
    }

    /// <summary>Thẻ chứa bảng; cột: (tiêu đề, độ rộng, căn phải).</summary>
    public ModernGrid Grid(string title, int col, int row, params (string Header, float Weight, bool Right)[] cols)
    {
        var grid = new ModernGrid { AutoGenerateColumns = false };
        grid.RowTemplate.Height = 36;
        for (var i = 0; i < cols.Length; i++)
            grid.AddText("c" + i, cols[i].Header, cols[i].Weight, null,
                cols[i].Right ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.MiddleLeft);
        Card(title, grid, col, row);
        Grids.Add((title, grid));
        return grid;
    }

    /// <summary>Cho thẻ vừa thêm chiếm nhiều hàng.</summary>
    public void SpanLastRows(int rows)
    {
        if (last is null) return;
        while (body.RowCount < body.GetRow(last) + rows)
        {
            body.RowCount++;
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        }
        body.SetRowSpan(last, rows);
    }

    /// <summary>Đổi tiêu đề thẻ chứa control (bảng / biểu đồ) hoặc của chính thẻ.</summary>
    public static void SetTitle(Control cardOrContent, string title)
    {
        var card = cardOrContent as RoundedPanel ?? cardOrContent.Parent;
        if (card?.Controls.OfType<Label>().FirstOrDefault() is { } label) label.Text = title;
    }

    /// <summary>Cho thẻ vừa thêm chiếm nhiều cột.</summary>
    public void SpanLast(int columns)
    {
        if (last is not null) body.SetColumnSpan(last, columns);
    }

    public static void Fill(ModernGrid grid, IEnumerable<object?[]> rows)
    {
        // Bảng đã bị hủy / chưa có cột (trang đóng khi đang tải) → bỏ qua thay vì ném lỗi "No row can be added…".
        if (grid.IsDisposed || grid.ColumnCount == 0) return;
        grid.Rows.Clear();
        foreach (var row in rows) grid.Rows.Add(row.Select(v => v ?? "").ToArray());
    }
}
