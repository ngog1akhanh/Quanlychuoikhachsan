using System.Drawing.Drawing2D;
using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>Một chuỗi dữ liệu của biểu đồ cột.</summary>
public sealed record BarSeries(string Name, Color Color, double[] Values);

/// <summary>
/// Biểu đồ cột nhóm, đầu cột bo tròn, có chú thích và tooltip.
/// Trục kỳ (cách 1 – 26/11): nhãn "MM/yyyy" hiện số tháng ngắn 1..12 + hàng năm bên dưới (2024 | 2025 | 2026),
/// vạch đứt giữa các năm, tooltip hiện đủ tháng/năm; kỳ đang chạy (chưa kết thúc) được làm mờ và gắn dấu *.
/// </summary>
public class BarChart : ChartBase
{
    private string[] labels = [];
    private string[] shortLabels = [];
    private string[]? groups;
    private List<BarSeries> series = [];
    private int hoverIndex = -1;

    /// <summary>Giá trị trục Y tối đa cố định (ví dụ 100 cho %); null = tự tính.</summary>
    public double? FixedMax { get; set; }

    /// <summary>Tự làm mờ kỳ đang chạy (tháng/quý/năm/ngày hiện tại). Tắt khi "So sánh cùng kỳ".</summary>
    public bool FadeCurrent { get; set; } = true;

    /// <summary>Chú thích nằm DƯỚI biểu đồ, tự xuống dòng (dùng cho các tab xếp hạng của Báo cáo). Mặc định: ở trên.</summary>
    public bool LegendBottom { get; set; }

    private int legendHeight;

    /// <summary>Chỉ số kỳ bị làm mờ; -1 = không có.</summary>
    public int FadedIndex { get; private set; } = -1;

    public void SetData(string[] labels, params BarSeries[] series)
    {
        this.labels = labels;
        (shortLabels, groups) = PeriodAxis(labels);
        this.series = series.ToList();
        FadedIndex = FadeCurrent ? CurrentPeriodIndex(labels) : -1;
        hoverIndex = -1;
        Invalidate();
    }

    /// <summary>Tách nhãn kỳ thành nhãn ngắn + nhóm (năm, hoặc tháng/năm khi theo ngày). Nhãn khác giữ nguyên, không có hàng nhóm.</summary>
    public static (string[] Short, string[]? Groups) PeriodAxis(string[] labels)
    {
        static bool All(string[] a, string pattern) => a.Length > 0 && a.All(l => System.Text.RegularExpressions.Regex.IsMatch(l, pattern));
        if (All(labels, @"^\d{2}/\d{4}$"))
            return (labels.Select(l => int.Parse(l[..2]).ToString()).ToArray(), labels.Select(l => l[3..]).ToArray());
        if (All(labels, @"^Q\d/\d{4}$"))
            return (labels.Select(l => l[..2]).ToArray(), labels.Select(l => l[3..]).ToArray());
        if (All(labels, @"^\d{2}/\d{2}/\d{4}$"))
            return (labels.Select(l => int.Parse(l[..2]).ToString()).ToArray(), labels.Select(l => $"Tháng {int.Parse(l.Substring(3, 2))}/{l[6..]}").ToArray());
        return (labels, null);
    }

    /// <summary>Vị trí kỳ chứa ngày hôm nay trong danh sách nhãn (MM/yyyy, Qn/yyyy, yyyy, dd/MM/yyyy); -1 nếu không có.</summary>
    public static int CurrentPeriodIndex(string[] labels)
    {
        var t = DateTime.Today;
        string[] keys = [t.ToString("MM/yyyy"), $"Q{(t.Month - 1) / 3 + 1}/{t.Year}", t.Year.ToString(), t.ToString("dd/MM/yyyy")];
        return Array.FindIndex(labels, l => keys.Contains(l));
    }

    private Rectangle Plot => LegendBottom
        ? new(56, 12, Math.Max(10, Width - 56 - 10), Math.Max(10, Height - 12 - (groups is null ? 28 : 50) - legendHeight))
        : new(46, 34, Math.Max(10, Width - 46 - 10), Math.Max(10, Height - 34 - (groups is null ? 28 : 50)));

    /// <summary>Vị trí từng mục chú thích khi đặt dưới biểu đồ (xuống dòng khi hết bề rộng).</summary>
    private List<(BarSeries Series, Point At)> BottomLegend(Graphics g)
    {
        var items = new List<(BarSeries, Point)>();
        int x = 56, row = 0;
        foreach (var s in series)
        {
            var w = TextRenderer.MeasureText(g, s.Name, Font).Width + 26;
            if (x + w > Width - 6 && x > 56) { x = 56; row++; }
            items.Add((s, new Point(x, row * 20)));
            x += w;
        }
        legendHeight = series.Count == 0 ? 0 : (row + 1) * 20 + 8;
        return items;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (labels.Length == 0) return;
        var p = Plot;
        var slot = p.Width / (float)labels.Length;
        var i = (int)((e.X - p.Left) / slot);
        i = i < 0 || i >= labels.Length ? -1 : i;
        if (i != hoverIndex) { hoverIndex = i; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        // [BDC-V1] Nền + chưa có dữ liệu thì hiện "Chưa có dữ liệu"
        var g = e.Graphics;
        g.Clear(AppTheme.EffectiveBack(Parent));
        AppTheme.HighQuality(g);
        if (labels.Length == 0 || series.Count == 0) { PaintEmpty(g); return; }

        // [BDC-V6] Chú thích (chấm màu + tên chuỗi) ở trên cùng – hoặc dưới cùng khi LegendBottom
        var lx = 0;
        if (LegendBottom)
        {
            var items = BottomLegend(g);
            var top = Height - legendHeight + 4;
            foreach (var (s, at) in items)
            {
                using var b = new SolidBrush(s.Color);
                using var dot = AppTheme.RoundedRect(new RectangleF(at.X, top + at.Y + 4, 10, 10), 2);
                g.FillPath(b, dot);
                TextRenderer.DrawText(g, s.Name, Font, new Point(at.X + 14, top + at.Y), AppTheme.TextSoft);
            }
        }
        else foreach (var s in series)
        {
            using var b = new SolidBrush(s.Color);
            g.FillEllipse(b, lx, 6, 9, 9);
            TextRenderer.DrawText(g, s.Name, Font, new Point(lx + 13, 2), AppTheme.TextSoft);
            lx += TextRenderer.MeasureText(s.Name, Font).Width + 28;
        }
        if (FadedIndex >= 0)
            TextRenderer.DrawText(g, "* kỳ hiện tại, chưa kết thúc", Font, new Rectangle(lx, 2, Math.Max(0, Width - lx), 18), AppTheme.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.EndEllipsis);

        // [BDC-V2] Khung vẽ + giá trị lớn nhất trục Y (làm tròn đẹp)
        var p = Plot;
        var max = FixedMax ?? NiceMax(series.SelectMany(s => s.Values).DefaultIfEmpty(0).Max());
        // [BDC-V3] Lưới ngang + nhãn trục Y (5 mức: 0, ¼, ½, ¾, max)
        using (var grid = new Pen(AppTheme.Border) { DashStyle = DashStyle.Dash })
        {
            for (var i = 0; i <= 4; i++)
            {
                var y = p.Bottom - i * p.Height / 4f;
                g.DrawLine(grid, p.Left, y, p.Right, y);
                TextRenderer.DrawText(g, Format(max * i / 4), Font, new Rectangle(0, (int)y - 9, p.Left - 8, 18), AppTheme.TextMuted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }

        // [BDC-V4] Vẽ cột: mỗi kỳ 1 "ô" (slot), mỗi chuỗi 1 cột; chiều cao = giá trị ÷ max × chiều cao khung
        var slot = p.Width / (float)labels.Length;
        var barW = Math.Max(1f, Math.Min(26f, slot * 0.6f / series.Count));
        var gap = series.Count > 1 && slot < 30 ? 1 : 4;
        var groupW = barW * series.Count + (series.Count - 1) * gap;
        // Nhãn quá dày (nhiều ngày / nhiều tháng) thì chỉ vẽ mỗi "step" kỳ một nhãn.
        var labelW = shortLabels.Max(l => TextRenderer.MeasureText(l + "*", Font).Width) + 6;
        var step = Math.Max(1, (int)Math.Ceiling(labelW / slot));
        for (var i = 0; i < labels.Length; i++)
        {
            var cx = p.Left + slot * i + slot / 2;
            var faded = i == FadedIndex;
            if (i == hoverIndex)
            {
                using var hl = new SolidBrush(Color.FromArgb(120, AppTheme.Hover));
                using var hp = AppTheme.RoundedRect(new RectangleF(cx - slot / 2 + 2, p.Top, Math.Max(2, slot - 4), p.Height), Math.Min(8, slot / 3));
                g.FillPath(hl, hp);
            }
            for (var s = 0; s < series.Count; s++)
            {
                var v = i < series[s].Values.Length ? series[s].Values[i] : 0;
                var h = (float)(Math.Max(0, v) / max * p.Height);
                if (h < 1) continue;
                var x = cx - groupW / 2 + s * (barW + gap);
                using var path = AppTheme.RoundedRect(new RectangleF(x, p.Bottom - h, barW, h), Math.Min(6, barW / 2));
                using var brush = new SolidBrush(faded ? Color.FromArgb(85, series[s].Color) : series[s].Color);
                g.FillPath(brush, path);
                if (faded)
                {
                    using var pen = new Pen(series[s].Color) { DashStyle = DashStyle.Dash };
                    g.DrawPath(pen, path);
                }
            }
            // [BDC-V5] Nhãn trục X (bỏ bớt khi quá dày)
            if (i % step == 0 || faded)
                TextRenderer.DrawText(g, shortLabels[i] + (faded ? "*" : ""), Font, new Rectangle((int)(cx - Math.Max(slot, labelW) / 2), p.Bottom + 6, (int)Math.Max(slot, labelW), 18),
                    faded ? AppTheme.TextSoft : AppTheme.TextMuted, TextFormatFlags.HorizontalCenter);
        }

        // Hàng nhóm (năm) dưới trục + vạch đứt giữa các nhóm.
        if (groups is not null)
        {
            using var sep = new Pen(AppTheme.TextMuted) { DashStyle = DashStyle.Dash };
            var start = 0;
            for (var i = 1; i <= groups.Length; i++)
            {
                if (i < groups.Length && groups[i] == groups[start]) continue;
                var x0 = p.Left + slot * start; var x1 = p.Left + slot * i;
                if (start > 0) g.DrawLine(sep, x0, p.Top, x0, p.Bottom + 44);
                using (var line = new Pen(AppTheme.Border))
                    g.DrawLine(line, x0 + 6, p.Bottom + 28, x1 - 6, p.Bottom + 28);
                TextRenderer.DrawText(g, groups[start], AppTheme.SmallBold, new Rectangle((int)x0, p.Bottom + 29, (int)(x1 - x0), 18), AppTheme.TextSoft,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
                start = i;
            }
        }

        // [BDC-V7] Tooltip khi rê chuột vào một kỳ
        if (hoverIndex >= 0)
        {
            var cx = p.Left + slot * hoverIndex + slot / 2;
            var text = string.Join("  ·  ", series.Select(s => $"{s.Name}: {Format(hoverIndex < s.Values.Length ? s.Values[hoverIndex] : 0)}"));
            var top = series.Max(s => hoverIndex < s.Values.Length ? s.Values[hoverIndex] : 0);
            var title = FullLabel(labels[hoverIndex]) + (hoverIndex == FadedIndex ? " – kỳ hiện tại, chưa kết thúc" : "");
            DrawTooltip(g, new PointF(cx, p.Bottom - (float)(top / max * p.Height)), title, text, ClientRectangle);
        }
    }

    private static string FullLabel(string label)
        => System.Text.RegularExpressions.Regex.IsMatch(label, @"^\d{2}/\d{4}$") ? $"Tháng {int.Parse(label[..2])}/{label[3..]}"
            : System.Text.RegularExpressions.Regex.IsMatch(label, @"^Q\d/\d{4}$") ? $"Quý {label[1]}/{label[3..]}" : label;
}
