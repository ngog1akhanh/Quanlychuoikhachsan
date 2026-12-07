using System.Drawing.Printing;
using HotelAdmin.Forms.Dialogs;

namespace HotelAdmin.Services;

/// <summary>
/// Một tài liệu cần in (07/12/2026): hóa đơn phòng, hóa đơn dịch vụ, bảng số liệu của tab Báo cáo.
/// Columns: (tiêu đề, tỉ lệ bề rộng, căn phải). Totals: các dòng tổng dưới bảng (Strong = in đậm, có kẻ trên).
/// </summary>
public sealed record PrintDoc(
    string Title,
    string? Code,
    (string Label, string? Value)[] Info,
    (string Header, float Weight, bool Right)[] Columns,
    List<string[]> Lines,
    (string Label, string Value, bool Strong)[] Totals,
    bool Signatures = true,
    bool Landscape = false,
    string? Note = null);

/// <summary>
/// In ấn bằng PrintDocument + PrintPreviewDialog có sẵn của WinForms (không cần Crystal Report / RDLC):
/// xem trước → In (chọn máy in, hoặc "Microsoft Print to PDF" để lưu PDF). Tự sang trang khi bảng dài,
/// lặp lại tiêu đề cột ở mỗi trang, đánh số trang ở chân trang.
/// </summary>
public static class ReportPrinter
{
    private static readonly Font HotelFont = new("Segoe UI Semibold", 15f);
    private static readonly Font TitleFont = new("Segoe UI Semibold", 13f);
    private static readonly Font BodyFont = new("Segoe UI", 9.5f);
    private static readonly Font BoldFont = new("Segoe UI", 9.5f, FontStyle.Bold);
    private static readonly Font SmallFont = new("Segoe UI", 8f);
    private static readonly Color HeadBack = HotelAdmin.Theme.AppTheme.Forest; // đồng bộ màu app (trước: xanh dương #1E3A8A)
    private static readonly Color LineColor = ColorTranslator.FromHtml("#D3D1C7");
    private static readonly Color Muted = ColorTranslator.FromHtml("#5F5E5A");

    public static void Preview(IWin32Window? owner, PrintDoc doc)
    {
        var hotel = AppConfig.Load().HotelName;
        using var print = new PrintDocument { DocumentName = doc.Title + (doc.Code is null ? "" : " " + doc.Code) };
        print.DefaultPageSettings.Landscape = doc.Landscape;
        print.DefaultPageSettings.Margins = new Margins(50, 50, 50, 50);
        var next = 0;          // dòng bảng sẽ in tiếp
        var page = 0;
        print.BeginPrint += (_, _) => { next = 0; page = 0; };
        print.PrintPage += (_, e) =>
        {
            page++;
            var g = e.Graphics!;
            var area = e.MarginBounds;
            var y = (float)area.Top;
            var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

            // [IN-1] Đầu trang (chỉ trang 1): tên khách sạn, tiêu đề, mã chứng từ, thông tin 2 cột
            if (page == 1)
            {
                g.DrawString(hotel, HotelFont, Brushes.Black, area.Left, y);
                g.DrawString("In lúc " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"), SmallFont, new SolidBrush(Muted),
                    new RectangleF(area.Left, y + 6, area.Width, 16), new StringFormat { Alignment = StringAlignment.Far });
                y += 30;
                using (var pen = new Pen(HeadBack, 2)) g.DrawLine(pen, area.Left, y, area.Right, y);
                y += 10;
                var title = doc.Title.ToUpperInvariant();
                var tw = g.MeasureString(title, TitleFont).Width;
                g.DrawString(title, TitleFont, Brushes.Black, area.Left + (area.Width - tw) / 2, y);
                y += 26;
                if (doc.Code is not null)
                {
                    var code = "Số: " + doc.Code;
                    g.DrawString(code, BodyFont, new SolidBrush(Muted), area.Left + (area.Width - g.MeasureString(code, BodyFont).Width) / 2, y);
                    y += 22;
                }
                y += 6;
                var info = doc.Info.Where(i => !string.IsNullOrWhiteSpace(i.Value)).ToList();
                var colW = area.Width / 2f;
                for (var i = 0; i < info.Count; i++)
                {
                    var x = area.Left + (i % 2) * colW;
                    g.DrawString(info[i].Label + ":", BoldFont, Brushes.Black, x, y);
                    var lw = g.MeasureString(info[i].Label + ": ", BoldFont).Width;
                    g.DrawString(info[i].Value, BodyFont, Brushes.Black, new RectangleF(x + lw, y, colW - lw - 8, 18), sf);
                    if (i % 2 == 1 || i == info.Count - 1) y += 20;
                }
                y += 10;
            }

            // [IN-2] Bảng: hàng tiêu đề (lặp lại mỗi trang) + các dòng, sang trang khi hết chỗ
            var weights = doc.Columns.Sum(c => c.Weight);
            var xs = new List<float> { area.Left };
            foreach (var c in doc.Columns) xs.Add(xs[^1] + area.Width * c.Weight / weights);
            const float rowH = 22f;
            void Cell(string text, int col, float top, Font font, Brush brush)
            {
                var rect = new RectangleF(xs[col] + 4, top + 3, xs[col + 1] - xs[col] - 8, rowH - 4);
                g.DrawString(text, font, brush, rect, new StringFormat(sf) { Alignment = doc.Columns[col].Right ? StringAlignment.Far : StringAlignment.Near });
            }
            if (page == 1 || next < doc.Lines.Count)
            {
                using (var head = new SolidBrush(HeadBack)) g.FillRectangle(head, area.Left, y, area.Width, rowH);
                for (var c = 0; c < doc.Columns.Length; c++) Cell(doc.Columns[c].Header, c, y, BoldFont, Brushes.White);
                y += rowH;
            }
            using var line = new Pen(LineColor);
            var footerSpace = 30f;
            while (next < doc.Lines.Count && y + rowH <= area.Bottom - footerSpace)
            {
                var row = doc.Lines[next];
                var strong = row.Length > 0 && (row[0].StartsWith("Tổng", StringComparison.OrdinalIgnoreCase));
                for (var c = 0; c < doc.Columns.Length && c < row.Length; c++) Cell(row[c], c, y, strong ? BoldFont : BodyFont, Brushes.Black);
                y += rowH;
                g.DrawLine(line, area.Left, y, area.Right, y);
                next++;
            }
            if (doc.Lines.Count == 0) { g.DrawString("(Không có dòng nào)", BodyFont, new SolidBrush(Muted), area.Left + 4, y + 3); y += rowH; }

            // [IN-3] Phần cuối (trang cuối): các dòng tổng, ghi chú, chữ ký
            var needEnd = doc.Totals.Length * 22 + (doc.Note is null ? 0 : 36) + (doc.Signatures ? 100 : 0) + 20;
            if (next >= doc.Lines.Count && y + needEnd <= area.Bottom - footerSpace)
            {
                y += 10;
                var tx = area.Left + area.Width * 0.5f;
                foreach (var (label, value, strong) in doc.Totals)
                {
                    if (strong) g.DrawLine(Pens.Black, tx, y, area.Right, y);
                    var font = strong ? BoldFont : BodyFont;
                    g.DrawString(label, font, Brushes.Black, tx, y + 2);
                    g.DrawString(value, font, Brushes.Black, new RectangleF(tx, y + 2, area.Right - tx, 20), new StringFormat { Alignment = StringAlignment.Far });
                    y += 22;
                }
                if (doc.Note is not null)
                {
                    y += 8;
                    g.DrawString(doc.Note, SmallFont, new SolidBrush(Muted), new RectangleF(area.Left, y, area.Width, 34));
                    y += 34;
                }
                if (doc.Signatures)
                {
                    y += 24;
                    var half = area.Width / 2f;
                    var center = new StringFormat { Alignment = StringAlignment.Center };
                    g.DrawString("Khách hàng", BoldFont, Brushes.Black, new RectangleF(area.Left, y, half, 20), center);
                    g.DrawString("Nhân viên lập", BoldFont, Brushes.Black, new RectangleF(area.Left + half, y, half, 20), center);
                    g.DrawString("(Ký, ghi rõ họ tên)", SmallFont, new SolidBrush(Muted), new RectangleF(area.Left, y + 18, half, 16), center);
                    g.DrawString("(Ký, ghi rõ họ tên)", SmallFont, new SolidBrush(Muted), new RectangleF(area.Left + half, y + 18, half, 16), center);
                }
                e.HasMorePages = false;
            }
            else e.HasMorePages = true;

            // Chân trang: số trang
            g.DrawString($"Trang {page}", SmallFont, new SolidBrush(Muted), new RectangleF(area.Left, area.Bottom - 16, area.Width, 16), new StringFormat { Alignment = StringAlignment.Far });
        };

        using var preview = new PrintPreviewDialog
        {
            Document = print, Width = 1000, Height = 800, StartPosition = FormStartPosition.CenterParent,
            Text = "Xem trước khi in – " + doc.Title, UseAntiAlias = true
        };
        try { preview.ShowDialog(owner); }
        catch (InvalidPrinterException ex) { Ui.Error(owner, "Máy chưa cài máy in nào (kể cả Microsoft Print to PDF): " + ex.Message); }
    }
}
