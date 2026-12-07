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

// Nút "Xuất Excel": lưu các bảng của tab đang mở ra file .xlsx (SimpleXlsx) hoặc .csv.
public sealed partial class ReportsPage
{
    // =====================================================================
    /// <summary>
    /// "Xuất Excel" (05/12/2026): lưu các bảng của tab đang mở.
    ///  - Mặc định file Excel .xlsx có định dạng (SimpleXlsx): tiêu đề, phạm vi kỳ, thời điểm xuất; mỗi bảng có hàng tiêu đề tô màu,
    ///    viền, sọc, số tiền #,##0 (là SỐ, cộng / lọc / vẽ biểu đồ được), phần trăm 0.0%, dòng "Tổng" in đậm, độ rộng cột tự canh.
    ///  - Vẫn chọn được CSV ở ô "Save as type": dấu phân cách theo cài đặt vùng của Windows, số dạng số, chặn chèn công thức.
    /// </summary>
    private void ExportCsv()
    {
        if (CurrentView is not ReportView view) return;
        if (view.Grids.Count == 0 || view.Grids.All(g => g.Grid.Rows.Count == 0))
        {
            Ui.Info(FindForm(), "Tab này chưa có dữ liệu để xuất. Bấm \"Xem\" để tải báo cáo trước.");
            return;
        }
        var title = view.ExportTitle ?? "Báo cáo";
        using var save = new SaveFileDialog
        {
            Filter = "Excel có định dạng (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv",
            DefaultExt = "xlsx", AddExtension = true,
            FileName = $"{FileSafe(title)}-{DateTime.Now:yyyyMMdd-HHmm}"
        };
        if (save.ShowDialog(FindForm()) != DialogResult.OK) return;
        var asCsv = save.FilterIndex == 2 || save.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
        try
        {
            if (asCsv) File.WriteAllText(save.FileName, BuildCsv(view, title), new UTF8Encoding(true));
            else BuildXlsx(view, title).Save(save.FileName);
            Ui.Info(FindForm(), "Đã lưu " + save.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Error(FindForm(), $"Không lưu được file (có thể file đang mở trong Excel hoặc thư mục không cho ghi):\n{ex.Message}");
        }
    }

    /// <summary>Nút "In" (07/12/2026): in bảng số liệu đầu tiên có dữ liệu của tab đang mở, giữ nguyên cột như trên màn hình.</summary>
    private void PrintCurrent()
    {
        if (CurrentView is not ReportView view) return;
        if (view.Grids.FirstOrDefault(g => g.Grid.Rows.Count > 0) is not { Grid: not null } table)
        {
            Ui.Info(FindForm(), "Tab này chưa có dữ liệu để in. Bấm \"Xem\" để tải báo cáo trước.");
            return;
        }
        var columns = table.Grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).ToList();
        var bands = table.Grid is PivotGrid { HasGroups: true } pivot ? pivot.Bands().SelectMany(b => Enumerable.Repeat(b.Text, b.Span)).ToList() : null;
        ReportPrinter.Preview(FindForm(), new PrintDoc(
            view.ExportTitle ?? table.Title, null,
            [("Bảng", table.Title), ("Người in", Session.DisplayName)],
            columns.Select((c, i) => (bands is not null && i < bands.Count && bands[i].Length > 0 ? $"{c.HeaderText} {bands[i].Replace("Năm ", "")}" : c.HeaderText,
                Math.Max(30f, c.FillWeight), c.DefaultCellStyle.Alignment is DataGridViewContentAlignment.MiddleRight)).ToArray(),
            table.Grid.Rows.Cast<DataGridViewRow>().Select(r => columns.Select(c => r.Cells[c.Index].Value?.ToString() ?? "").ToArray()).ToList(),
            [], Signatures: false, Landscape: columns.Count > 6));
    }

    /// <summary>File Excel có định dạng: 1 sheet, các bảng xếp dọc giống màn hình.</summary>
    private static SimpleXlsx BuildXlsx(ReportView view, string title)
    {
        var book = new SimpleXlsx();
        var sheet = book.AddSheet("Báo cáo");
        var span = Math.Max(2, view.Grids.Max(g => g.Grid.Columns.Cast<DataGridViewColumn>().Count(c => c.Visible)));
        sheet.Title(title, span);
        sheet.Note($"Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm} · Hệ thống quản lý khách sạn · Số tiền tính bằng đồng (VNĐ)", span);
        var single = view.Grids.Count(g => g.Grid.Rows.Count > 0) == 1;
        foreach (var (tableTitle, grid) in view.Grids)
        {
            if (grid.Rows.Count == 0) continue;
            var columns = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).ToList();
            sheet.Blank().TableTitle(tableTitle);
            if (grid is PivotGrid { HasGroups: true } pivot) sheet.Bands(pivot.Bands());
            sheet.Header(columns.Select(c => c.HeaderText), freeze: single);
            var index = 0;
            foreach (DataGridViewRow row in grid.Rows)
            {
                var cells = columns.Select(c => TextColumn(c.HeaderText)
                    ? SimpleXlsx.Cell.Of((row.Cells[c.Index].Value?.ToString() ?? "").Trim())
                    : TypedCell(row.Cells[c.Index].Value?.ToString() ?? "")).ToList();
                var first = cells.Count > 0 ? cells[0].Text ?? "" : "";
                var total = first.StartsWith("Tổng", StringComparison.OrdinalIgnoreCase) || first.StartsWith("Cộng", StringComparison.OrdinalIgnoreCase);
                sheet.Row(cells, total, striped: !total && index++ % 2 == 1);
            }
        }
        return book;
    }

    /// <summary>S-08: cột kỳ / thời gian / mã luôn giữ dạng chữ (năm "2024" không thành số 2.024, mã "0012" giữ số 0).</summary>
    private static bool TextColumn(string header)
    {
        var h = header.Trim();
        return h is "Kỳ" or "Năm" or "Tháng" or "Quý" or "Ngày" or "Giờ" or "Số phòng" or "SĐT" or "Số điện thoại"
            || h.StartsWith("Mã", StringComparison.OrdinalIgnoreCase) || h.StartsWith("Ngày ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Đổi chữ hiển thị trên bảng thành ô Excel: "8.283.582.500 đ" → số 8283582500 (#,##0); "72,5%" → 0,725 (0.0%).</summary>
    private static SimpleXlsx.Cell TypedCell(string text)
    {
        var t = text.Trim();
        var percent = false;
        if (t.EndsWith('%')) { percent = true; t = t[..^1].Trim(); }
        else if (t.EndsWith(" đ", StringComparison.Ordinal)) t = t[..^2].Trim();
        else if (t.EndsWith(" VND", StringComparison.Ordinal)) t = t[..^4].Trim();
        if (t.Length > 1 && t[0] == '0' && t[1] != ',') return SimpleXlsx.Cell.Of(text.Trim()); // SĐT, mã có số 0 đầu
        if (!ViNumber.IsMatch(t) || !decimal.TryParse(t, NumberStyles.Number, Vi, out var number)) return SimpleXlsx.Cell.Of(text.Trim());
        if (percent) return SimpleXlsx.Cell.Of(number / 100m, SimpleXlsx.Kind.Percent);
        return SimpleXlsx.Cell.Of(number, number == decimal.Truncate(number) ? SimpleXlsx.Kind.Integer : SimpleXlsx.Kind.Decimal);
    }

    /// <summary>[XL-CSV] CSV: dấu phân cách theo cài đặt vùng của Windows, số ghi dạng số, chặn chèn công thức.</summary>
    private static string BuildCsv(ReportView view, string title)
    {
        // S-04: App hiển thị kiểu Việt Nam, còn CSV vẫn theo vùng Windows (Program.WindowsCulture) để Excel trên máy mở đúng.
        var culture = Program.WindowsCulture;
        var sep = culture.TextInfo.ListSeparator is { Length: 1 } ls ? ls : ",";
        var sb = new StringBuilder();
        sb.AppendLine(Csv(title, sep));
        foreach (var (tableTitle, grid) in view.Grids)
        {
            sb.AppendLine().AppendLine(Csv(tableTitle, sep));
            sb.AppendLine(string.Join(sep, grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).Select(c => Csv(c.HeaderText, sep))));
            foreach (DataGridViewRow row in grid.Rows)
                sb.AppendLine(string.Join(sep, row.Cells.Cast<DataGridViewCell>().Where(c => c.OwningColumn.Visible)
                    .Select(c => Csv(CellValue(c.Value?.ToString() ?? "", culture), sep))));
        }
        return sb.ToString();
    }

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Regex ViNumber = new(@"^-?(\d{1,3}(\.\d{3})+|\d+)(,\d+)?$", RegexOptions.Compiled);

    /// <summary>"8.283.582.500 đ" → 8283582500; "72,5%" → 72,5% (theo dấu thập phân của máy); chữ giữ nguyên.</summary>
    private static string CellValue(string text, CultureInfo culture)
    {
        var t = text.Trim();
        var percent = false;
        if (t.EndsWith('%')) { percent = true; t = t[..^1].Trim(); }
        else if (t.EndsWith(" đ", StringComparison.Ordinal)) t = t[..^2].Trim();
        else if (t.EndsWith(" VND", StringComparison.Ordinal)) t = t[..^4].Trim();
        // Mã có số 0 đầu (SĐT, mã phiếu) giữ nguyên dạng chữ.
        if (t.Length > 1 && t[0] == '0' && t[1] != ',') return text.Trim();
        if (!ViNumber.IsMatch(t) || !decimal.TryParse(t, NumberStyles.Number, Vi, out var number)) return text.Trim();
        return number.ToString("0.############", culture) + (percent ? "%" : "");
    }

    private static string Csv(string value, string sep)
    {
        // Chặn chèn công thức khi mở bằng Excel (tên khách, mô tả bắt đầu bằng = + @).
        if (value.Length > 0 && (value[0] is '=' or '+' or '@' or '\t' || (value[0] == '-' && !ViNumber.IsMatch(value) && !decimal.TryParse(value, out _))))
            value = "'" + value;
        return value.Contains(sep) || value.Contains('"') || value.Contains('\n') || value.Contains('\r') || value != value.Trim()
            ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    private static string FileSafe(string title)
    {
        var bad = Path.GetInvalidFileNameChars();
        var name = new string(title.Select(c => bad.Contains(c) || c == ',' ? '-' : c).ToArray()).Trim();
        return name.Length > 80 ? name[..80] : name;
    }
}
