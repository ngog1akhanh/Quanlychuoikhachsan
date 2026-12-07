using HotelAdmin.Controls;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Forms.Dialogs;

/// <summary>
/// Nhập dữ liệu từ Excel (07/12/2026): chọn file .xlsx → đọc sheet đầu (XlsxReader) → xem trước từng dòng,
/// dòng lỗi tô đỏ kèm lý do → bấm "Nhập" chỉ lấy các dòng hợp lệ. Dòng đầu tiên của sheet là tiêu đề cột.
/// Cột được nhận theo TÊN tiêu đề (không phân biệt dấu / hoa thường), nên đổi thứ tự cột trong file vẫn đọc đúng.
/// </summary>
public sealed class ExcelImportDialog : DialogBase
{
    private readonly ModernGrid grid = new() { Dock = DockStyle.Fill };
    private readonly Label summary = Inputs.Caption("", AppTheme.BodyBold, AppTheme.Text);
    private readonly List<(string[] Values, string? Error)> rows = [];

    private ExcelImportDialog(string title, string[] headers, List<(string[] Values, string? Error)> data, string okText)
        : base(title, 980, 640, "Dòng tô đỏ có lỗi và sẽ bị bỏ qua. Sửa file Excel rồi nhập lại nếu cần.")
    {
        rows = data;
        grid.AutoGenerateColumns = false;
        grid.AddText("row", "Dòng", 40);
        for (var i = 0; i < headers.Length; i++) grid.AddText("c" + i, headers[i], 100);
        grid.AddText("err", "Kiểm tra", 170);
        foreach (var (values, error) in rows)
        {
            var index = grid.Rows.Add([.. new object[] { grid.Rows.Count + 2 }, .. values.Select(v => (object)v), error ?? "Hợp lệ"]);
            if (error is not null)
            {
                grid.Rows[index].DefaultCellStyle.BackColor = AppTheme.DangerBg;
                grid.Rows[index].DefaultCellStyle.ForeColor = AppTheme.DangerFg;
            }
        }
        var ok = rows.Count(r => r.Error is null);
        summary.Text = $"{rows.Count} dòng đọc được · {ok} hợp lệ · {rows.Count - ok} lỗi";
        summary.Dock = DockStyle.Top;
        summary.Height = 30;
        Body.AutoScroll = false;
        Body.Controls.Add(grid);
        Body.Controls.Add(summary);
        AddButton(ok == 0 ? "Không có dòng hợp lệ" : $"{okText} {ok} dòng", true, (_, _) => { if (ok > 0) CloseOk(); });
        AddCancelButton();
    }

    /// <summary>
    /// Chọn file, đọc, kiểm tra và xem trước. headers: tên cột cần đọc (đúng thứ tự trả về); required: số cột đầu bắt buộc có trong file.
    /// validate: trả về lỗi của một dòng (null = hợp lệ). Kết quả: các dòng hợp lệ (giá trị theo thứ tự headers) hoặc null nếu hủy.
    /// </summary>
    public static List<string[]>? Run(IWin32Window? owner, string title, string[] headers, int required,
        Func<string[], string?> validate, string okText = "Nhập")
    {
        using var open = new OpenFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", Title = title };
        if (open.ShowDialog(owner) != DialogResult.OK) return null;
        List<string[]> sheet;
        try { sheet = XlsxReader.ReadFirstSheet(open.FileName); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            Ui.Error(owner, $"Không đọc được file Excel (file phải là .xlsx, không đặt mật khẩu; nếu đang mở trong Excel hãy lưu lại):\n{ex.Message}");
            return null;
        }
        if (sheet.Count < 2) { Ui.Error(owner, "File không có dữ liệu: dòng 1 là tiêu đề cột, dữ liệu từ dòng 2."); return null; }

        // Ghép cột theo tên tiêu đề
        var head = sheet[0].Select(DataView.Fold).ToList();
        var map = headers.Select(h => head.FindIndex(x => x == DataView.Fold(h))).ToArray();
        var missing = headers.Take(required).Where((_, i) => map[i] < 0).ToList();
        if (missing.Count > 0)
        {
            Ui.Error(owner, $"Không thấy cột: {string.Join(", ", missing)}.\nDòng 1 của sheet phải có các tiêu đề: {string.Join(" | ", headers)} (bấm \"Tải file mẫu\" để lấy mẫu).");
            return null;
        }
        var data = sheet.Skip(1).Select(r =>
        {
            var values = map.Select(i => i >= 0 && i < r.Length ? r[i] : "").ToArray();
            return (values, validate(values));
        }).ToList();
        using var dlg = new ExcelImportDialog(title, headers, data, okText);
        return dlg.ShowDialog(owner) == DialogResult.OK ? data.Where(x => x.Item2 is null).Select(x => x.values).ToList() : null;
    }

    /// <summary>Lưu file Excel mẫu (dòng tiêu đề + các dòng ví dụ) bằng SimpleXlsx.</summary>
    public static void SaveTemplate(IWin32Window? owner, string fileName, string title, string[] headers, params string[][] examples)
    {
        using var save = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = fileName, DefaultExt = "xlsx", AddExtension = true };
        if (save.ShowDialog(owner) != DialogResult.OK) return;
        var book = new SimpleXlsx();
        var sheet = book.AddSheet("Mau nhap");
        sheet.Header(headers, freeze: true);
        foreach (var ex in examples)
            sheet.Row(ex.Select(v => XlsxReader.TryNumber(v, out var d) && !v.StartsWith('0') ? SimpleXlsx.Cell.Of(d, SimpleXlsx.Kind.Integer) : SimpleXlsx.Cell.Of(v)));
        try
        {
            book.Save(save.FileName);
            Ui.Info(owner, $"Đã lưu file mẫu {save.FileName}.\n{title}: điền từ dòng 2, giữ nguyên dòng tiêu đề.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Error(owner, "Không lưu được file mẫu: " + ex.Message);
        }
    }
}
