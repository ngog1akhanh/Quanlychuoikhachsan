using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace HotelAdmin.Services;

/// <summary>
/// Ghi file Excel .xlsx có định dạng (05/12/2026) – chỉ dùng thư viện có sẵn của .NET (ZipArchive), không cần gói NuGet.
/// Mỗi sheet gồm: tiêu đề lớn, dòng ghi chú (phạm vi, thời điểm xuất), rồi các bảng xếp dọc; mỗi bảng có tên bảng,
/// hàng tiêu đề cột (nền xanh đậm, chữ trắng), dòng dữ liệu có viền và sọc nhạt, số tiền dạng #,##0, phần trăm dạng 0.0%,
/// dòng bắt đầu bằng "Tổng" in đậm. Độ rộng cột tự canh theo nội dung, cố định dòng tiêu đề khi cuộn.
/// </summary>
public sealed class SimpleXlsx
{
    /// <summary>Kiểu hiển thị của một ô.</summary>
    public enum Kind { Text, Integer, Decimal, Percent }

    /// <summary>Một ô: chữ hoặc số (Percent: Number là tỉ lệ, vd 0.725 = 72,5%).</summary>
    public readonly record struct Cell(string? Text, decimal? Number, Kind Kind)
    {
        public static Cell Of(string text) => new(text, null, Kind.Text);
        public static Cell Of(decimal value, Kind kind) => new(null, value, kind);
    }

    public sealed class Sheet
    {
        internal readonly string Name;
        internal readonly List<(int Style, Cell[] Cells, double Height)> Rows = [];
        internal readonly List<(int Row, int FromCol, int ToCol)> Merges = [];
        internal int FreezeRow;
        internal Sheet(string name) => Name = name;

        /// <summary>Tiêu đề lớn (gộp ô trên toàn bộ bề rộng bảng).</summary>
        public Sheet Title(string text, int span = 6) { Merges.Add((Rows.Count + 1, 1, Math.Max(1, span))); Rows.Add((StTitle, [Cell.Of(text)], 24)); return this; }
        /// <summary>Dòng ghi chú chữ nghiêng xám.</summary>
        public Sheet Note(string text, int span = 6) { Merges.Add((Rows.Count + 1, 1, Math.Max(1, span))); Rows.Add((StNote, [Cell.Of(text)], 16)); return this; }
        public Sheet Blank() { Rows.Add((0, [], 8)); return this; }
        /// <summary>Tên một bảng.</summary>
        public Sheet TableTitle(string text) { Rows.Add((StTableTitle, [Cell.Of(text)], 20)); return this; }
        /// <summary>Hàng tiêu đề cột; freeze = cố định từ hàng này trở lên khi cuộn (chỉ dùng cho bảng đầu tiên).</summary>
        public Sheet Header(IEnumerable<string> headers, bool freeze = false)
        {
            Rows.Add((StHeader, headers.Select(Cell.Of).ToArray(), 22));
            if (freeze && FreezeRow == 0) FreezeRow = Rows.Count;
            return this;
        }
        /// <summary>Hàng tiêu đề tầng trên (vd "Năm 2026" gộp qua các cột Q1..Q4): mỗi phần tử = (chữ, số cột gộp).</summary>
        public Sheet Bands(IEnumerable<(string Text, int Span)> bands)
        {
            var cells = new List<Cell>();
            var col = 1;
            foreach (var (text, span) in bands)
            {
                cells.Add(Cell.Of(text));
                for (var k = 1; k < span; k++) cells.Add(Cell.Of(""));
                if (span > 1) Merges.Add((Rows.Count + 1, col, col + span - 1));
                col += Math.Max(1, span);
            }
            Rows.Add((StHeader, cells.ToArray(), 20));
            return this;
        }

        /// <summary>Dòng dữ liệu; total = dòng tổng (in đậm, nền nhạt).</summary>
        public Sheet Row(IEnumerable<Cell> cells, bool total = false, bool striped = false)
        {
            Rows.Add((total ? -2 : striped ? -1 : -3, cells.ToArray(), 18));
            return this;
        }
    }

    // Chỉ số kiểu trong styles.xml (cellXfs)
    private const int StTitle = 1, StNote = 2, StTableTitle = 3, StHeader = 4;
    // Ô dữ liệu: 5 chữ, 6 số nguyên, 7 số thập phân, 8 phần trăm; +4 = sọc nhạt; +8 = dòng tổng
    private static int DataStyle(Kind kind, int rowMode) => 5 + (int)kind + rowMode switch { -1 => 4, -2 => 8, _ => 0 };

    private readonly List<Sheet> sheets = [];

    public Sheet AddSheet(string name)
    {
        var clean = new string(name.Where(c => c is not ('[' or ']' or ':' or '*' or '?' or '/' or '\\')).ToArray()).Trim();
        if (clean.Length == 0) clean = "Sheet" + (sheets.Count + 1);
        if (clean.Length > 31) clean = clean[..31];
        var unique = clean; var n = 2;
        while (sheets.Any(s => s.Name.Equals(unique, StringComparison.OrdinalIgnoreCase))) unique = clean[..Math.Min(clean.Length, 28)] + " " + n++;
        var sheet = new Sheet(unique);
        sheets.Add(sheet);
        return sheet;
    }

    public void Save(string path)
    {
        using var stream = File.Create(path);
        Save(stream);
    }

    public void Save(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        Write(zip, "[Content_Types].xml", ContentTypes());
        Write(zip, "_rels/.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Write(zip, "xl/workbook.xml", Workbook());
        Write(zip, "xl/_rels/workbook.xml.rels", WorkbookRels());
        Write(zip, "xl/styles.xml", Styles);
        for (var i = 0; i < sheets.Count; i++) Write(zip, $"xl/worksheets/sheet{i + 1}.xml", SheetXml(sheets[i]));
    }

    private static void Write(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write(content);
    }

    private string ContentTypes()
    {
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
            "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
        for (var i = 1; i <= sheets.Count; i++)
            sb.Append($"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
        return sb.Append("</Types>").ToString();
    }

    private string Workbook()
    {
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
        for (var i = 0; i < sheets.Count; i++) sb.Append($"<sheet name=\"{X(sheets[i].Name)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
        return sb.Append("</sheets></workbook>").ToString();
    }

    private string WorkbookRels()
    {
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        for (var i = 0; i < sheets.Count; i++)
            sb.Append($"<Relationship Id=\"rId{i + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>");
        sb.Append($"<Relationship Id=\"rId{sheets.Count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
        return sb.Append("</Relationships>").ToString();
    }

    private static string SheetXml(Sheet sheet)
    {
        // Độ rộng cột theo nội dung dài nhất (bỏ qua tiêu đề / ghi chú gộp ô), giới hạn 10–60 ký tự.
        var widths = new Dictionary<int, double>();
        foreach (var (style, cells, _) in sheet.Rows)
        {
            if (style is StTitle or StNote) continue;
            for (var c = 0; c < cells.Length; c++)
            {
                var len = Display(cells[c]).Length * (style == StHeader ? 1.15 : 1.0) + 3;
                if (style == StTableTitle) continue; // tên bảng được phép tràn sang ô bên phải
                widths[c] = Math.Max(widths.GetValueOrDefault(c, 10), Math.Min(60, len));
            }
        }
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
        // S-08: bật "Fit to page" – thiếu dòng này thì Excel bỏ qua fitToWidth ở pageSetup, bảng rộng bị in ra nhiều trang.
        sb.Append("<sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr>");
        sb.Append("<sheetViews><sheetView workbookViewId=\"0\" showGridLines=\"0\">");
        if (sheet.FreezeRow > 0)
            sb.Append($"<pane ySplit=\"{sheet.FreezeRow}\" topLeftCell=\"A{sheet.FreezeRow + 1}\" activePane=\"bottomLeft\" state=\"frozen\"/>");
        sb.Append("</sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/>");
        if (widths.Count > 0)
        {
            sb.Append("<cols>");
            foreach (var (c, w) in widths.OrderBy(x => x.Key))
                sb.Append($"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{w.ToString("0.#", CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
            sb.Append("</cols>");
        }
        sb.Append("<sheetData>");
        for (var r = 0; r < sheet.Rows.Count; r++)
        {
            var (style, cells, height) = sheet.Rows[r];
            sb.Append($"<row r=\"{r + 1}\" ht=\"{height.ToString(CultureInfo.InvariantCulture)}\" customHeight=\"1\">");
            for (var c = 0; c < cells.Length; c++)
            {
                var cell = cells[c];
                var refName = Col(c) + (r + 1);
                var s = style > 0 ? style : DataStyle(cell.Kind, style);
                if (cell.Number is { } number)
                    sb.Append($"<c r=\"{refName}\" s=\"{s}\"><v>{number.ToString(CultureInfo.InvariantCulture)}</v></c>");
                else
                    sb.Append($"<c r=\"{refName}\" s=\"{s}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{X(cell.Text ?? "")}</t></is></c>");
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData>");
        if (sheet.Merges.Count > 0)
        {
            sb.Append($"<mergeCells count=\"{sheet.Merges.Count}\">");
            foreach (var (row, from, to) in sheet.Merges) sb.Append($"<mergeCell ref=\"{Col(from - 1)}{row}:{Col(to - 1)}{row}\"/>");
            sb.Append("</mergeCells>");
        }
        sb.Append("<pageMargins left=\"0.5\" right=\"0.5\" top=\"0.6\" bottom=\"0.6\" header=\"0.3\" footer=\"0.3\"/>");
        sb.Append("<pageSetup orientation=\"landscape\" paperSize=\"9\" fitToWidth=\"1\" fitToHeight=\"0\"/>");
        return sb.Append("</worksheet>").ToString();
    }

    private static string Display(Cell cell) => cell.Number is { } n
        ? cell.Kind == Kind.Percent ? (n * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%" : n.ToString("#,##0.###", CultureInfo.InvariantCulture)
        : cell.Text ?? "";

    private static string Col(int index)
    {
        var name = ""; index++;
        while (index > 0) { var m = (index - 1) % 26; name = (char)('A' + m) + name; index = (index - m) / 26; }
        return name;
    }

    private static string X(string text)
    {
        // Bỏ ký tự điều khiển không hợp lệ trong XML, rồi escape.
        var clean = new string(text.Where(ch => ch is '\t' or '\n' or '\r' || ch >= ' ').ToArray());
        return SecurityElement.Escape(clean) ?? "";
    }

    // Màu: xanh đậm 1F4E78 (tiêu đề), sọc nhạt F2F6FA, dòng tổng DDEBF7, viền BFBFBF.
    private const string Styles =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
        "<numFmts count=\"3\"><numFmt numFmtId=\"164\" formatCode=\"#,##0\"/><numFmt numFmtId=\"165\" formatCode=\"#,##0.###\"/><numFmt numFmtId=\"166\" formatCode=\"0.0%\"/></numFmts>" +
        "<fonts count=\"6\">" +
        "<font><sz val=\"10\"/><name val=\"Arial\"/></font>" +                                   // 0 thường
        "<font><b/><sz val=\"14\"/><color rgb=\"FF1F4E78\"/><name val=\"Arial\"/></font>" +       // 1 tiêu đề
        "<font><i/><sz val=\"9\"/><color rgb=\"FF595959\"/><name val=\"Arial\"/></font>" +        // 2 ghi chú
        "<font><b/><sz val=\"11\"/><color rgb=\"FF1F4E78\"/><name val=\"Arial\"/></font>" +       // 3 tên bảng
        "<font><b/><sz val=\"10\"/><color rgb=\"FFFFFFFF\"/><name val=\"Arial\"/></font>" +       // 4 tiêu đề cột
        "<font><b/><sz val=\"10\"/><name val=\"Arial\"/></font>" +                                // 5 dòng tổng
        "</fonts>" +
        "<fills count=\"5\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
        "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF1F4E78\"/><bgColor indexed=\"64\"/></patternFill></fill>" +   // 2 tiêu đề cột
        "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFF2F6FA\"/><bgColor indexed=\"64\"/></patternFill></fill>" +   // 3 sọc
        "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFDDEBF7\"/><bgColor indexed=\"64\"/></patternFill></fill>" +   // 4 tổng
        "</fills>" +
        "<borders count=\"3\"><border><left/><right/><top/><bottom/><diagonal/></border>" +
        "<border><left style=\"thin\"><color rgb=\"FFBFBFBF\"/></left><right style=\"thin\"><color rgb=\"FFBFBFBF\"/></right><top style=\"thin\"><color rgb=\"FFBFBFBF\"/></top><bottom style=\"thin\"><color rgb=\"FFBFBFBF\"/></bottom><diagonal/></border>" +
        "<border><left style=\"thin\"><color rgb=\"FFBFBFBF\"/></left><right style=\"thin\"><color rgb=\"FFBFBFBF\"/></right><top style=\"medium\"><color rgb=\"FF1F4E78\"/></top><bottom style=\"thin\"><color rgb=\"FFBFBFBF\"/></bottom><diagonal/></border>" +
        "</borders>" +
        "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
        "<cellXfs count=\"17\">" +
        "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +                                                                                     // 0
        "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"><alignment vertical=\"center\"/></xf>" +                                   // 1 tiêu đề
        "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +                                                                        // 2 ghi chú
        "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"><alignment vertical=\"center\"/></xf>" +                                   // 3 tên bảng
        "<xf numFmtId=\"0\" fontId=\"4\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\" wrapText=\"1\"/></xf>" + // 4 tiêu đề cột
        // 5–8: dữ liệu thường (chữ, nguyên, thập phân, %)
        "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\" indent=\"1\"/></xf>" +
        "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        "<xf numFmtId=\"166\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        // 9–12: dòng sọc
        "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"3\" borderId=\"1\" xfId=\"0\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\" indent=\"1\"/></xf>" +
        "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"3\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"3\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        "<xf numFmtId=\"166\" fontId=\"0\" fillId=\"3\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        // 13–16: dòng tổng
        "<xf numFmtId=\"0\" fontId=\"5\" fillId=\"4\" borderId=\"2\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        "<xf numFmtId=\"164\" fontId=\"5\" fillId=\"4\" borderId=\"2\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        "<xf numFmtId=\"165\" fontId=\"5\" fillId=\"4\" borderId=\"2\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        "<xf numFmtId=\"166\" fontId=\"5\" fillId=\"4\" borderId=\"2\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
        "</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>";
}
