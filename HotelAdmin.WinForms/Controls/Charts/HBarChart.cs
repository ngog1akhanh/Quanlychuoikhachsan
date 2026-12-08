using System.Drawing.Drawing2D;
using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>
/// Biểu đồ cột NGANG cho xếp hạng theo tên (top dịch vụ, top khách chi tiêu): tên bên trái, thanh + giá trị bên phải.
/// </summary>
public class HBarChart : ChartBase
{
    private List<(string Label, double Value)> items = [];
    private int hoverIndex = -1;

    public Color BarColor { get; set; } = AppTheme.LimeDark;

    public void SetData(IEnumerable<(string Label, double Value)> data)
    {
        items = data.ToList();
        hoverIndex = -1;
        Invalidate();
    }

    private float RowHeight => items.Count == 0 ? 0 : Math.Min(44f, (Height - 4) / (float)items.Count);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var i = RowHeight <= 0 ? -1 : (int)((e.Y - 2) / RowHeight);
        i = i < 0 || i >= items.Count ? -1 : i;
        if (i != hoverIndex) { hoverIndex = i; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        // [BDN-V1] Nền + không có dữ liệu thì hiện "Chưa có dữ liệu"
        var g = e.Graphics;
        g.Clear(AppTheme.EffectiveBack(Parent));
        AppTheme.HighQuality(g);
        if (items.Count == 0 || items.All(x => x.Value <= 0)) { PaintEmpty(g); return; }

        // [BDN-V2] Giá trị lớn nhất, độ rộng cột tên / cột số, chiều cao mỗi hàng
        var max = items.Max(x => x.Value);
        var nameW = Math.Min(Width * 2 / 5, items.Max(x => TextRenderer.MeasureText(x.Label, Font).Width) + 12);
        var valueW = items.Max(x => TextRenderer.MeasureText(Format(x.Value), AppTheme.SmallBold).Width) + 10;
        var rowH = RowHeight;
        var barH = Math.Max(6f, Math.Min(22f, rowH * 0.6f));
        var barMax = Math.Max(10, Width - nameW - valueW - 6);
        // [BDN-V4] Vẽ từng hàng: tên bên trái, thanh nền, thanh giá trị (dài = giá trị ÷ max), số bên phải
        for (var i = 0; i < items.Count; i++)
        {
            var y = 2 + i * rowH;
            var cy = y + rowH / 2;
            if (i == hoverIndex)
            {
                using var hl = new SolidBrush(Color.FromArgb(120, AppTheme.Hover));
                using var hp = AppTheme.RoundedRect(new RectangleF(0, y + 1, Width - 1, rowH - 2), 8);
                g.FillPath(hl, hp);
            }
            TextRenderer.DrawText(g, items[i].Label, Font, new Rectangle(0, (int)y, nameW - 8, (int)rowH), AppTheme.TextSoft,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            using (var track = new SolidBrush(Color.FromArgb(90, AppTheme.Border)))
            using (var tp = AppTheme.RoundedRect(new RectangleF(nameW, cy - barH / 2, barMax, barH), Math.Min(6, barH / 2)))
                g.FillPath(track, tp);
            var w = (float)(Math.Max(0, items[i].Value) / max * barMax);
            if (w >= 1)
            {
                using var brush = new SolidBrush(BarColor);
                using var path = AppTheme.RoundedRect(new RectangleF(nameW, cy - barH / 2, w, barH), Math.Min(6, barH / 2));
                g.FillPath(brush, path);
            }
            TextRenderer.DrawText(g, Format(items[i].Value), AppTheme.SmallBold, new Rectangle(nameW + barMax + 6, (int)y, valueW, (int)rowH), AppTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}
