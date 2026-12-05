using HotelAdmin.Theme;

namespace HotelAdmin.Controls;

/// <summary>
/// Thẻ KPI: tiêu đề, icon, giá trị lớn và dòng ghi chú (giống 4 thẻ đầu dashboard mẫu).
/// 05/12: thêm chế độ <see cref="WrapText"/> (dùng ở màn Báo cáo) để không còn chữ bị cắt "…":
///  - tiêu đề và ghi chú được xuống tối đa 2 dòng;
///  - giá trị dài (vd tên nhân viên) tự thu nhỏ chữ cho vừa, quá dài thì xuống 2 dòng;
///  - rê chuột hiện chú thích đầy đủ (kèm <see cref="Detail"/>, vd số tiền chính xác từng đồng).
/// Thẻ có <see cref="DetailRequested"/> thì bấm được (con trỏ bàn tay, viền đậm khi rê chuột).
/// </summary>
public class StatCard : RoundedPanel
{
    private static readonly ToolTip Tip = new() { InitialDelay = 300, AutoPopDelay = 15000, ShowAlways = true };
    private static readonly float[] ValueSizes = [20f, 18f, 16f, 14.5f, 13f, 12f, 11f];
    private static readonly Dictionary<float, Font> ValueFonts = new();

    private string title = "";
    private string value = "—";
    private string note = "";
    private string? detail;
    private string? pill;
    private bool pillPositive = true;
    private bool wrapText;
    private bool hover;
    private EventHandler? detailRequested;
    private readonly Color normalBorder;

    public StatCard(string title, string glyph, bool highlight = false)
    {
        this.title = title;
        Glyph = glyph;
        Highlight = highlight;
        Height = 128;
        if (highlight)
        {
            FillColor = AppTheme.Mint;
            BorderColor = Color.Transparent;
        }
        normalBorder = BorderColor;
        UpdateTip();
    }

    public string Glyph { get; set; }
    public bool Highlight { get; }

    public string Title { get => title; set { title = value; UpdateTip(); Invalidate(); } }
    public string Value { get => value; set { this.value = value; UpdateTip(); Invalidate(); } }
    public string Note { get => note; set { note = value; UpdateTip(); Invalidate(); } }

    /// <summary>Dòng thêm chỉ hiện khi rê chuột (vd "1.756.051.400 đ"). null = không có.</summary>
    public string? Detail { get => detail; set { detail = value; UpdateTip(); } }

    /// <summary>Cho tiêu đề / ghi chú xuống 2 dòng và giá trị tự thu nhỏ (cần thẻ cao khoảng 160px).</summary>
    public bool WrapText { get => wrapText; set { wrapText = value; Invalidate(); } }

    /// <summary>Có người đăng ký sự kiện này thì thẻ bấm được (con trỏ bàn tay, viền đậm khi rê chuột).</summary>
    public event EventHandler? DetailRequested
    {
        add { detailRequested += value; Cursor = Cursors.Hand; Invalidate(); }
        remove { detailRequested -= value; if (detailRequested is null) Cursor = Cursors.Default; Invalidate(); }
    }

    private bool Clickable => detailRequested is not null;

    /// <summary>Đặt nhãn pill nhỏ (ví dụ "75%"), positive=false sẽ tô đỏ.</summary>
    public void SetPill(string? text, bool positive = true)
    {
        pill = text;
        pillPositive = positive;
        Invalidate();
    }

    private void UpdateTip()
    {
        var lines = new List<string> { $"{title}: {value}" };
        if (!string.IsNullOrWhiteSpace(note)) lines.Add(note);
        if (!string.IsNullOrWhiteSpace(detail)) lines.Add(detail);
        if (Clickable) lines.Add("Bấm để xem chi tiết");
        Tip.SetToolTip(this, string.Join(Environment.NewLine, lines));
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        detailRequested?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        UpdateTip();
        if (!Clickable) return;
        hover = true;
        BorderColor = AppTheme.Forest;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!hover) return;
        hover = false;
        BorderColor = normalBorder;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        AppTheme.HighQuality(g);
        var left = Padding.Left;
        var top = Padding.Top;
        var right = Width - Padding.Right;

        DrawIcon(g, right, top);
        if (wrapText) PaintWrapped(g, left, top, right);
        else PaintClassic(g, left, top, right);
    }

    /// <summary>Icon nhỏ góc phải trên.</summary>
    private void DrawIcon(Graphics g, int right, int top)
    {
        var iconRect = new RectangleF(right - 34, top - 4, 34, 34);
        using (var path = AppTheme.RoundedRect(iconRect, 9))
        {
            using var brush = new SolidBrush(Highlight ? AppTheme.Surface : AppTheme.Mint);
            g.FillPath(brush, path);
        }
        TextRenderer.DrawText(g, Glyph, AppTheme.Icon(11f), Rectangle.Round(iconRect), AppTheme.Forest,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    /// <summary>Kiểu cũ (một dòng, cắt "…") – giữ nguyên cho Dashboard và các màn khác.</summary>
    private void PaintClassic(Graphics g, int left, int top, int right)
    {
        // Tiêu đề
        TextRenderer.DrawText(g, title, AppTheme.Body, new Rectangle(left, top, right - left - 44, 22), AppTheme.TextSoft,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Giá trị
        TextRenderer.DrawText(g, value, AppTheme.Kpi, new Rectangle(left - 2, top + 26, right - left, 40), AppTheme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Pill + ghi chú
        var y = Height - Padding.Bottom - 22;
        var x = DrawPill(g, left, y);
        TextRenderer.DrawText(g, note, AppTheme.Small, new Rectangle(x, y, right - x, 22), AppTheme.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    /// <summary>Kiểu mới: tiêu đề 2 dòng, giá trị tự thu nhỏ cho vừa, ghi chú 2 dòng.</summary>
    private void PaintWrapped(Graphics g, int left, int top, int right)
    {
        const TextFormatFlags wrap = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

        // B1. Tiêu đề: tối đa 2 dòng, chừa chỗ cho icon
        var titleWidth = Math.Max(40, right - left - 44);
        var titleHeight = Math.Min(LineHeight(AppTheme.Body) * 2, Measure(title, AppTheme.Body, titleWidth));
        TextRenderer.DrawText(g, title, AppTheme.Body, new Rectangle(left, top, titleWidth, titleHeight), AppTheme.TextSoft, wrap);
        var y = top + Math.Max(titleHeight, 22) + 4;

        // B2. Ghi chú ở cuối thẻ (tối đa 2 dòng)
        var bottom = Height - Padding.Bottom;
        var width = right - left;
        var noteHeight = string.IsNullOrEmpty(note) ? 0 : Math.Min(LineHeight(AppTheme.Small) * 2, Measure(note, AppTheme.Small, width));
        if (noteHeight > 0)
        {
            var x = left;
            if (!string.IsNullOrEmpty(pill)) x = DrawPill(g, left, bottom - noteHeight);
            TextRenderer.DrawText(g, note, AppTheme.Small, new Rectangle(x, bottom - noteHeight, right - x, noteHeight), AppTheme.TextMuted, wrap);
        }

        // B3. Giá trị (vùng còn lại giữa tiêu đề và ghi chú):
        //     1) cỡ chữ lớn nhất mà vừa 1 dòng; 2) không có thì cỡ lớn nhất mà xuống dòng vẫn vừa chiều cao;
        //     3) vẫn không vừa thì cỡ nhỏ nhất, 1 dòng, cắt "…" (rê chuột vẫn xem được đầy đủ).
        var valueBox = new Rectangle(left - 2, y, width + 2, Math.Max(24, bottom - noteHeight - 4 - y));
        const TextFormatFlags oneLine = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        foreach (var size in ValueSizes)
        {
            var font = ValueFont(size);
            if (TextRenderer.MeasureText(value, font, Size.Empty, TextFormatFlags.NoPrefix).Width <= valueBox.Width)
            {
                TextRenderer.DrawText(g, value, font, valueBox, AppTheme.Text, oneLine);
                return;
            }
        }
        foreach (var size in ValueSizes)
        {
            var font = ValueFont(size);
            if (Measure(value, font, valueBox.Width) <= valueBox.Height)
            {
                TextRenderer.DrawText(g, value, font, valueBox, AppTheme.Text, wrap | TextFormatFlags.VerticalCenter);
                return;
            }
        }
        TextRenderer.DrawText(g, value, ValueFont(ValueSizes[^1]), valueBox, AppTheme.Text, oneLine);
    }

    private int DrawPill(Graphics g, int x, int y)
    {
        if (string.IsNullOrEmpty(pill)) return x;
        var w = TextRenderer.MeasureText(pill, AppTheme.SmallBold).Width + 14;
        var rect = new RectangleF(x, y, w, 22);
        using var path = AppTheme.RoundedRect(rect, 11);
        using var brush = new SolidBrush(pillPositive ? (Highlight ? AppTheme.Surface : AppTheme.Lime) : AppTheme.DangerBg);
        g.FillPath(brush, path);
        TextRenderer.DrawText(g, pill, AppTheme.SmallBold, Rectangle.Round(rect), pillPositive ? AppTheme.Text : AppTheme.DangerFg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        return x + w + 8;
    }

    private static Font ValueFont(float size)
    {
        if (!ValueFonts.TryGetValue(size, out var font))
        {
            font = size >= 20f ? AppTheme.Kpi : new Font("Segoe UI Semibold", size);
            ValueFonts[size] = font;
        }
        return font;
    }

    private static int LineHeight(Font font) => TextRenderer.MeasureText("Ag", font).Height;

    private static int Measure(string text, Font font, int width)
        => TextRenderer.MeasureText(string.IsNullOrEmpty(text) ? " " : text, font, new Size(width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
}
