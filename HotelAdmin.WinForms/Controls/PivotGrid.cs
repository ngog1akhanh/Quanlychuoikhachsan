using System.Text.RegularExpressions;
using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>
/// Bảng "xoay" (pivot) cho các tab xếp hạng của Báo cáo (Sản phẩm, HĐ theo nhân viên, HĐ theo khách hàng):
///  - mỗi dòng một đối tượng (sản phẩm / nhân viên / khách hàng), mỗi cột một kỳ, cột cuối "Tổng cộng";
///  - tiêu đề 2 tầng: tầng trên là năm ("Năm 2026") gộp qua các cột Q1..Q4 / T1..T12, tầng dưới là kỳ;
///  - ô tên vẽ 2 dòng: "1. Tên" in đậm + dòng phụ xám ("Loại phòng · Đã bán 64 đêm · Xem biểu đồ");
///  - dòng cuối "Tổng trong kỳ" in đậm, nền lime (AppTheme.Lime); cột tên được ghim khi cuộn ngang.
/// Bấm vào dòng phụ "Xem biểu đồ" → sự kiện <see cref="FocusToggled"/> (tab làm nổi đối tượng đó trên biểu đồ).
/// Giá trị ô giữ dạng chữ "1.234.000" để nút Xuất Excel đổi lại thành số như các bảng khác.
/// </summary>
public sealed class PivotGrid : ModernGrid
{
    /// <summary>Một dòng của bảng. Key = khóa đối tượng (null với dòng tổng).</summary>
    public sealed record Line(string Name, string? Sub, decimal[] Values, decimal Total, object? Key = null, bool IsTotal = false);

    // Màu theo AppTheme (đồng bộ với ModernGrid / toàn app: xanh mint – lime – forest), thay cho tông xanh dương cũ.
    private static readonly Color HeadDark = AppTheme.MintSoft;   // nền tiêu đề (tầng dưới / tiêu đề 1 tầng)
    private static readonly Color HeadBand = AppTheme.Mint;       // nền dải năm (tầng trên)
    private static readonly Color HeadLine = AppTheme.MintDark;   // đường phân cách dải năm
    private static readonly Color HeadText = AppTheme.Forest;     // chữ tiêu đề
    private static readonly Color TotalBack = AppTheme.Lime;      // dòng "Tổng trong kỳ"
    private static readonly Color TotalText = AppTheme.Text;
    private static readonly Color Link = AppTheme.Forest;         // chữ "Xem biểu đồ" / "Bỏ chọn"

    private readonly List<Line> lines = [];
    private string?[] groups = [];

    public PivotGrid()
    {
        AutoGenerateColumns = false;
        RowTemplate.Height = 52;
        ColumnHeadersDefaultCellStyle.BackColor = HeadDark;
        ColumnHeadersDefaultCellStyle.ForeColor = HeadText;
        ColumnHeadersDefaultCellStyle.SelectionBackColor = HeadDark;
        ColumnHeadersDefaultCellStyle.SelectionForeColor = HeadText;
        CellPainting += PaintCell;
        CellMouseClick += ClickCell;
        CellMouseMove += (_, e) => Cursor = e.ColumnIndex == 0 && e.RowIndex >= 0 && e.Y > RowTemplate.Height / 2 && !LineAt(e.RowIndex).IsTotal ? Cursors.Hand : Cursors.Default;
        Scroll += (_, _) => Invalidate();
    }

    /// <summary>Có tiêu đề 2 tầng (nhiều kỳ trong một năm) hay không.</summary>
    public bool HasGroups => groups.Any(g => g is not null);

    /// <summary>Đối tượng đang được làm nổi trên biểu đồ (để đổi chữ "Xem biểu đồ" ↔ "Bỏ chọn").</summary>
    public object? FocusKey { get; set; }

    /// <summary>Bấm "Xem biểu đồ" / "Bỏ chọn" trên một dòng.</summary>
    public event Action<object?>? FocusToggled;

    /// <summary>Các nhóm của tiêu đề tầng trên (năm) theo thứ tự cột, kèm số cột gộp – dùng khi xuất Excel.</summary>
    public IEnumerable<(string Text, int Span)> Bands()
    {
        var i = 0;
        while (i < Columns.Count)
        {
            var g = i < groups.Length ? groups[i] : null;
            var j = i + 1;
            while (j < Columns.Count && g is not null && j < groups.Length && groups[j] == g) j++;
            yield return (g ?? "", j - i);
            i = j;
        }
    }

    /// <summary>
    /// Đổ dữ liệu. periodLabels: nhãn kỳ của API ("Q1/2026", "03/2026", "2026"…). Khi các kỳ thuộc nhiều tháng/quý của
    /// một năm thì tách thành tiêu đề 2 tầng (tầng trên "Năm 2026", tầng dưới "Q1" / "T3").
    /// </summary>
    public void SetData(string firstHeader, IReadOnlyList<string> periodLabels, IEnumerable<Line> rows)
    {
        lines.Clear();
        lines.AddRange(rows);
        Rows.Clear();
        Columns.Clear();

        var split = periodLabels.Select(Split).ToList();
        var twoTier = split.Count > 0 && split.All(s => s.Group is not null);
        groups = [null, .. split.Select(s => twoTier ? s.Group : null), null];
        ColumnHeadersHeight = twoTier ? 60 : 44;

        var name = AddText("name", firstHeader, 220);
        // Cột ghim không được ở chế độ Fill (DataGridView báo lỗi) → cố định bề rộng rồi mới ghim.
        name.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        name.MinimumWidth = 200;
        name.Width = 250;
        name.Frozen = true;
        for (var i = 0; i < periodLabels.Count; i++)
        {
            var c = AddText("p" + i, twoTier ? split[i].Short : periodLabels[i], 100, null, DataGridViewContentAlignment.MiddleRight);
            c.MinimumWidth = 92;
        }
        var total = AddText("total", "Tổng cộng", 130, null, DataGridViewContentAlignment.MiddleRight);
        total.MinimumWidth = 120;
        total.DefaultCellStyle.Font = AppTheme.BodyBold;
        foreach (DataGridViewColumn c in Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
        // Ít kỳ: giãn đều theo bề rộng; nhiều kỳ (12 tháng × nhiều năm): giữ bề rộng tối thiểu và cuộn ngang.
        AutoSizeColumnsMode = periodLabels.Count <= 8 ? DataGridViewAutoSizeColumnsMode.Fill : DataGridViewAutoSizeColumnsMode.None;
        if (AutoSizeColumnsMode == DataGridViewAutoSizeColumnsMode.None)
            foreach (DataGridViewColumn c in Columns) if (c != name) c.Width = c.MinimumWidth;

        foreach (var l in lines)
        {
            var i = Rows.Add([l.Name, .. l.Values.Select(v => (object)Fmt(v)), Fmt(l.Total) + " đ"]);
            var row = Rows[i];
            if (l.IsTotal)
            {
                row.DefaultCellStyle.BackColor = TotalBack;
                row.DefaultCellStyle.SelectionBackColor = TotalBack;
                row.DefaultCellStyle.ForeColor = TotalText;
                row.DefaultCellStyle.SelectionForeColor = TotalText;
                row.DefaultCellStyle.Font = AppTheme.BodyBold;
                row.Height = 40;
            }
        }
        ClearSelection();
        Invalidate();
    }

    private Line LineAt(int row) => row >= 0 && row < lines.Count ? lines[row] : new Line("", null, [], 0, IsTotal: true);

    private static string Fmt(decimal v) => v.ToString("#,0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"));

    /// <summary>"Q1/2026" → ("Q1", "Năm 2026"); "03/2026" → ("T3", "Năm 2026"); nhãn khác giữ nguyên, không có nhóm.</summary>
    private static (string Short, string? Group) Split(string label)
    {
        if (Regex.IsMatch(label, @"^Q\d/\d{4}$")) return (label[..2], "Năm " + label[3..]);
        if (Regex.IsMatch(label, @"^\d{2}/\d{4}$")) return ("T" + int.Parse(label[..2]), "Năm " + label[3..]);
        return (label, null);
    }

    private void ClickCell(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.ColumnIndex != 0 || e.RowIndex < 0 || e.Button != MouseButtons.Left) return;
        var line = LineAt(e.RowIndex);
        if (line.IsTotal || line.Key is null || e.Y <= Rows[e.RowIndex].Height / 2) return;
        FocusToggled?.Invoke(line.Key);
    }

    private void PaintCell(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        var g = e.Graphics!;
        // ---- Tiêu đề: nền mint (AppTheme); cột kỳ có tầng trên (năm) được vẽ gộp ở OnPaint, tầng dưới là nhãn kỳ.
        if (e.RowIndex == -1 && e.ColumnIndex >= 0)
        {
            var band = HasGroups && e.ColumnIndex < groups.Length && groups[e.ColumnIndex] is not null;
            using (var b = new SolidBrush(HeadDark)) g.FillRectangle(b, e.CellBounds);
            var text = Columns[e.ColumnIndex].HeaderText;
            var rect = band ? new Rectangle(e.CellBounds.X, e.CellBounds.Y + e.CellBounds.Height / 2, e.CellBounds.Width, e.CellBounds.Height / 2) : e.CellBounds;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                        (e.ColumnIndex == 0 ? TextFormatFlags.Left : TextFormatFlags.Right);
            rect.Inflate(-10, 0);
            TextRenderer.DrawText(g, text, AppTheme.SmallBold, rect, HeadText, flags);
            e.Handled = true;
            return;
        }
        // ---- Ô tên: 2 dòng (tên đậm + dòng phụ có chữ "Xem biểu đồ" màu Forest).
        if (e.RowIndex >= 0 && e.ColumnIndex == 0)
        {
            var line = LineAt(e.RowIndex);
            if (line.IsTotal || line.Sub is null) return;
            e.PaintBackground(e.CellBounds, true);
            var r = e.CellBounds;
            TextRenderer.DrawText(g, line.Name, AppTheme.BodyBold, new Rectangle(r.X + 12, r.Y + 6, r.Width - 16, 20), AppTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            var link = Equals(FocusKey, line.Key) ? "Bỏ chọn" : "Xem biểu đồ";
            var subText = line.Sub + " · ";
            var subW = TextRenderer.MeasureText(g, subText, AppTheme.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
            var maxSub = Math.Max(0, r.Width - 28 - TextRenderer.MeasureText(g, link, AppTheme.Small, Size.Empty, TextFormatFlags.NoPadding).Width);
            TextRenderer.DrawText(g, subText, AppTheme.Small, new Rectangle(r.X + 12, r.Y + 27, Math.Min(subW, maxSub), 18), AppTheme.TextSoft,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, link, AppTheme.Small, new Point(r.X + 12 + Math.Min(subW, maxSub), r.Y + 27), Link, TextFormatFlags.NoPadding);
            using (var pen = new Pen(GridColor)) g.DrawLine(pen, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
            e.Handled = true;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!HasGroups || Columns.Count == 0) return;
        // Tầng trên của tiêu đề: gộp các cột cùng năm thành một dải "Năm 2026" (chỉ vẽ phần nằm bên phải cột tên đã ghim).
        var g = e.Graphics;
        var nameRect = GetColumnDisplayRectangle(0, false);
        var clipLeft = nameRect.Right;
        var half = ColumnHeadersHeight / 2;
        var i = 1;
        while (i < Columns.Count - 1)
        {
            var group = groups[i];
            var j = i;
            var left = int.MaxValue; var right = int.MinValue;
            while (j < Columns.Count - 1 && groups[j] == group)
            {
                var rc = GetColumnDisplayRectangle(j, false);
                if (rc.Width > 0) { left = Math.Min(left, rc.Left); right = Math.Max(right, rc.Right); }
                j++;
            }
            if (group is not null && right > left)
            {
                left = Math.Max(left, clipLeft);
                if (right > left)
                {
                    var band = new Rectangle(left, 0, right - left, half);
                    using (var b = new SolidBrush(HeadBand)) g.FillRectangle(b, band);
                    using (var p = new Pen(HeadLine))
                    {
                        g.DrawLine(p, band.Left, 0, band.Left, ColumnHeadersHeight);
                        g.DrawLine(p, band.Left, half, band.Right, half);
                    }
                    TextRenderer.DrawText(g, group, AppTheme.SmallBold, band, HeadText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            }
            i = j;
        }
    }
}
