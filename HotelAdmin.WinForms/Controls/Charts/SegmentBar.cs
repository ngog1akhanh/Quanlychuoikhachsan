using System.Drawing.Drawing2D;
using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>Thanh phân đoạn + lưới số liệu (giống "Room Availability").</summary>
public class SegmentBar : ChartBase
{
    private List<ChartSegment> segments = [];

    public void SetData(IEnumerable<ChartSegment> data)
    {
        segments = data.ToList();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // [BDP-V1] Nền + không có dữ liệu thì hiện "Chưa có dữ liệu"
        var g = e.Graphics;
        g.Clear(AppTheme.EffectiveBack(Parent));
        AppTheme.HighQuality(g);
        var total = segments.Sum(s => s.Value);
        if (segments.Count == 0) { PaintEmpty(g); return; }

        // [BDP-V4] Thanh ngang chia đoạn: rộng mỗi đoạn = giá trị ÷ tổng × chiều ngang
        // Thanh ngang
        const int barH = 46;
        var x = 0f;
        var w = Width - 1f;
        foreach (var s in segments)
        {
            if (total <= 0 || s.Value <= 0) continue;
            var sw = (float)(s.Value / total * w);
            using var path = AppTheme.RoundedRect(new RectangleF(x, 0, Math.Max(4, sw - 3), barH), 6);
            using var brush = new SolidBrush(s.Color);
            g.FillPath(brush, path);
            x += sw;
        }

        // [BDP-V5] Lưới số liệu 2 cột dưới thanh (vạch màu, tên, số)
        // Lưới số liệu 2 cột
        var cols = 2;
        var cellW = Width / cols;
        var cellH = 56;
        for (var i = 0; i < segments.Count; i++)
        {
            var s = segments[i];
            var cx = (i % cols) * cellW;
            var cy = barH + 16 + (i / cols) * cellH;
            using (var b = new SolidBrush(s.Color))
                g.FillRectangle(b, cx, cy + 4, 4, cellH - 14);
            TextRenderer.DrawText(g, s.Label, AppTheme.Small, new Point(cx + 12, cy + 2), AppTheme.TextMuted);
            TextRenderer.DrawText(g, s.Value.ToString("0"), AppTheme.KpiSmall, new Point(cx + 10, cy + 18), AppTheme.Text);
        }
    }
}
