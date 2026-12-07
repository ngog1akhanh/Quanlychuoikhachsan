using System.Drawing.Drawing2D;
using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>
/// Lớp nền cho biểu đồ tự vẽ bằng GDI+ (không cần thư viện ngoài). Thuộc LỚP GIAO DIỆN (GUI).
/// Mã biểu đồ: [BDC] cột (BarChart) · [BDT] tròn (DonutChart) · [BDN] thanh ngang (HBarChart) ·
///             [BDV] vùng (AreaChart) · [BDP] thanh phân đoạn (SegmentBar).
/// Hàm OnPaint của mọi biểu đồ vẽ theo cùng thứ tự (bước nào không có thì bỏ):
///   V1 nền + "Chưa có dữ liệu" → V2 khung + giá trị max → V3 lưới + nhãn trục Y → V4 vẽ dữ liệu
///   → V5 nhãn trục X / chữ phụ → V6 chú thích → V7 tooltip khi rê chuột.
/// Dữ liệu đưa vào biểu đồ bằng hàm SetData(...) (gọi ở bước G5.3 của mỗi tab báo cáo).
/// </summary>
public abstract class ChartBase : Control
{
    protected ChartBase()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = AppTheme.Small;
    }

    /// <summary>Định dạng giá trị trên trục và tooltip.</summary>
    public Func<double, string> Format { get; set; } = v => v.ToString("#,0");

    /// <summary>Thông báo hiển thị khi chưa có dữ liệu.</summary>
    public string EmptyText { get; set; } = "Chưa có dữ liệu";

    /// <summary>[BD-CHUNG] Làm tròn giá trị lớn nhất lên số "đẹp" (1; 1,5; 2; 2,5; 3; 4; 5; 6; 8; 10 × 10ⁿ) để chia trục Y.</summary>
    protected static double NiceMax(double max)
    {
        if (max <= 0) return 1;
        var exp = Math.Pow(10, Math.Floor(Math.Log10(max)));
        foreach (var step in new[] { 1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 })
            if (step * exp >= max) return step * exp;
        return 10 * exp;
    }

    /// <summary>[BD-CHUNG] Hiện chữ "Chưa có dữ liệu" giữa biểu đồ.</summary>
    protected void PaintEmpty(Graphics g)
    {
        TextRenderer.DrawText(g, EmptyText, AppTheme.Body, ClientRectangle, AppTheme.TextMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    /// <summary>[BD-CHUNG] Vẽ khung tooltip (tiêu đề + giá trị) phía trên điểm đang rê chuột.</summary>
    protected static void DrawTooltip(Graphics g, PointF anchor, string title, string value, Rectangle bounds)
    {
        var titleSize = TextRenderer.MeasureText(title, AppTheme.Small);
        var valueSize = TextRenderer.MeasureText(value, AppTheme.BodyBold);
        var w = Math.Max(titleSize.Width, valueSize.Width) + 18;
        const int h = 46;
        var x = Math.Max(bounds.Left, Math.Min(anchor.X - w / 2f, bounds.Right - w));
        var y = Math.Max(bounds.Top, anchor.Y - h - 12);
        var rect = new RectangleF(x, y, w, h);
        using (var path = AppTheme.RoundedRect(rect, 8))
        using (var brush = new SolidBrush(AppTheme.Lime))
        using (var pen = new Pen(AppTheme.LimeDark))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, title, AppTheme.Small, new Rectangle((int)x + 9, (int)y + 5, w, 16), AppTheme.TextSoft, TextFormatFlags.Left);
        TextRenderer.DrawText(g, value, AppTheme.BodyBold, new Rectangle((int)x + 9, (int)y + 21, w, 20), AppTheme.Text, TextFormatFlags.Left);
    }
}
