using System.Drawing.Drawing2D;
using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>Một phần của biểu đồ tròn / thanh phân đoạn.</summary>
public sealed record ChartSegment(string Label, double Value, Color Color);

/// <summary>Biểu đồ donut + chú thích bên phải (giống "Booking by Platform").</summary>
public class DonutChart : ChartBase
{
    private List<ChartSegment> segments = [];

    public string CenterTitle { get; set; } = "";
    public string CenterValue { get; set; } = "";

    public void SetData(IEnumerable<ChartSegment> data)
    {
        segments = data.Where(s => s.Value > 0).ToList();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // [BDT-V1] Nền + tổng = 0 thì hiện "Chưa có dữ liệu"
        var g = e.Graphics;
        g.Clear(AppTheme.EffectiveBack(Parent));
        AppTheme.HighQuality(g);
        var total = segments.Sum(s => s.Value);
        if (total <= 0) { PaintEmpty(g); return; }

        // [BDT-V2] Khung hình tròn (chiếm ~½ chiều ngang) + độ dày vòng
        var size = Math.Min(Height - 10, (int)(Width * 0.48));
        var rect = new RectangleF(4, (Height - size) / 2f, size, size);
        var thickness = size * 0.26f;
        var start = -90f;
        // [BDT-V4] Vẽ từng lát: góc = giá trị ÷ tổng × 360°, bắt đầu từ -90° (đỉnh)
        foreach (var s in segments)
        {
            var sweep = (float)(s.Value / total * 360);
            using var pen = new Pen(s.Color, thickness);
            var inner = RectangleF.Inflate(rect, -thickness / 2, -thickness / 2);
            g.DrawArc(pen, inner, start, Math.Max(0.5f, sweep - 1.2f));
            start += sweep;
        }

        // [BDT-V5] Chữ ở giữa vòng (tổng + tiêu đề)
        // Chữ giữa
        var center = Rectangle.Round(rect);
        TextRenderer.DrawText(g, CenterValue, AppTheme.KpiSmall, new Rectangle(center.X, center.Y + center.Height / 2 - 22, center.Width, 26),
            AppTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, CenterTitle, AppTheme.Small, new Rectangle(center.X, center.Y + center.Height / 2 + 4, center.Width, 18),
            AppTheme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        // [BDT-V6] Chú thích bên phải: chấm màu, %, tên
        // Chú thích
        var lx = (int)rect.Right + 18;
        var lineH = 24;
        var ly = (Height - segments.Count * lineH) / 2;
        foreach (var s in segments)
        {
            using var b = new SolidBrush(s.Color);
            g.FillEllipse(b, lx, ly + 7, 10, 10);
            var pct = (s.Value / total * 100).ToString("0") + "%";
            TextRenderer.DrawText(g, pct, AppTheme.SmallBold, new Rectangle(lx + 16, ly, 40, lineH), AppTheme.Text, TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, s.Label, AppTheme.Small, new Rectangle(lx + 54, ly, Width - lx - 54, lineH), AppTheme.TextSoft,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            ly += lineH;
        }
    }
}
