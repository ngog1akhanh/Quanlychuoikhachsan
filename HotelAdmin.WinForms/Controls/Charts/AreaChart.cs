using System.Drawing.Drawing2D;
using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>Biểu đồ đường cong có tô vùng (doanh thu theo tháng), hover hiện tooltip.</summary>
public class AreaChart : ChartBase
{
    private string[] labels = [];
    private double[] values = [];
    private int hoverIndex = -1;

    public Color LineColor { get; set; } = ColorTranslator.FromHtml("#B8D44A");
    public Color FillTop { get; set; } = Color.FromArgb(150, 213, 246, 229);

    public void SetData(string[] labels, double[] values)
    {
        this.labels = labels;
        this.values = values;
        hoverIndex = -1;
        Invalidate();
    }

    private Rectangle Plot => new(58, 14, Math.Max(10, Width - 58 - 14), Math.Max(10, Height - 14 - 30));

    private PointF PointAt(int i, double max)
    {
        var p = Plot;
        var x = values.Length == 1 ? p.Left + p.Width / 2f : p.Left + i * (p.Width / (float)(values.Length - 1));
        var y = p.Bottom - (float)(values[i] / max) * p.Height;
        return new PointF(x, y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (values.Length == 0) return;
        var max = NiceMax(values.Max());
        var nearest = Enumerable.Range(0, values.Length).OrderBy(i => Math.Abs(PointAt(i, max).X - e.X)).First();
        if (nearest != hoverIndex) { hoverIndex = nearest; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        // [BDV-V1] Nền + chưa có dữ liệu thì hiện "Chưa có dữ liệu"
        var g = e.Graphics;
        g.Clear(AppTheme.EffectiveBack(Parent));
        AppTheme.HighQuality(g);
        if (values.Length == 0) { PaintEmpty(g); return; }

        // [BDV-V2] Khung vẽ + giá trị lớn nhất trục Y
        var p = Plot;
        var max = NiceMax(values.Max());

        // [BDV-V3] Lưới ngang + nhãn trục Y
        // Lưới ngang + nhãn trục Y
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

        // [BDV-V5] Nhãn trục X
        // Nhãn trục X
        for (var i = 0; i < labels.Length && i < values.Length; i++)
        {
            var pt = PointAt(i, max);
            TextRenderer.DrawText(g, labels[i], Font, new Rectangle((int)pt.X - 40, p.Bottom + 8, 80, 18), AppTheme.TextMuted,
                TextFormatFlags.HorizontalCenter);
        }

        // [BDV-V4] Vẽ đường cong + tô vùng gradient bên dưới
        var points = Enumerable.Range(0, values.Length).Select(i => PointAt(i, max)).ToArray();
        if (points.Length >= 2)
        {
            // Vùng tô gradient
            using (var area = new GraphicsPath())
            {
                area.AddCurve(points, 0.45f);
                area.AddLine(points[^1], new PointF(points[^1].X, p.Bottom));
                area.AddLine(new PointF(points[^1].X, p.Bottom), new PointF(points[0].X, p.Bottom));
                area.CloseFigure();
                using var fill = new LinearGradientBrush(new RectangleF(p.Left, p.Top - 1, p.Width, p.Height + 2),
                    FillTop, Color.FromArgb(10, FillTop), LinearGradientMode.Vertical);
                g.FillPath(fill, area);
            }
            using var line = new Pen(LineColor, 2.5f);
            g.DrawCurve(line, points, 0.45f);
        }

        // [BDV-V7] Điểm đang rê chuột + tooltip
        // Điểm hover + tooltip
        if (hoverIndex >= 0 && hoverIndex < points.Length)
        {
            var pt = points[hoverIndex];
            using (var guide = new Pen(AppTheme.LimeDark) { DashStyle = DashStyle.Dot })
                g.DrawLine(guide, pt.X, p.Top, pt.X, p.Bottom);
            using (var white = new SolidBrush(Color.White))
                g.FillEllipse(white, pt.X - 6, pt.Y - 6, 12, 12);
            using (var ring = new Pen(LineColor, 3f))
                g.DrawEllipse(ring, pt.X - 6, pt.Y - 6, 12, 12);
            DrawTooltip(g, pt, labels.ElementAtOrDefault(hoverIndex) ?? "", Format(values[hoverIndex]), ClientRectangle);
        }
    }
}
