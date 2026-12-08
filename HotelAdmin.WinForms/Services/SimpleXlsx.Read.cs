using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace HotelAdmin.Services;

/// <summary>
/// ĐỌC file Excel .xlsx (07/12/2026) – cũng chỉ dùng ZipArchive + XML có sẵn của .NET, không cần gói NuGet.
/// Đọc sheet đầu tiên: chuỗi dùng chung (sharedStrings), chuỗi tại ô (inlineStr), số, TRUE/FALSE.
/// Trả về danh sách dòng, mỗi dòng là mảng chữ theo cột A, B, C… (ô trống = ""). Dòng trống hoàn toàn bị bỏ.
/// Số được trả về theo dạng invariant ("1500000", "2.5") để nơi gọi tự đổi kiểu.
/// </summary>
public static class XlsxReader
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static List<string[]> ReadFirstSheet(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return ReadFirstSheet(stream);
    }

    public static List<string[]> ReadFirstSheet(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var shared = new List<string>();
        if (zip.GetEntry("xl/sharedStrings.xml") is { } sst)
            foreach (var si in Load(sst).Root!.Elements(Main + "si"))
                shared.Add(string.Concat(si.Descendants(Main + "t").Select(t => t.Value)));

        var sheet = zip.GetEntry(FirstSheetPath(zip)) ?? zip.GetEntry("xl/worksheets/sheet1.xml")
            ?? throw new InvalidDataException("File Excel không có sheet nào.");
        var result = new List<string[]>();
        foreach (var row in Load(sheet).Descendants(Main + "row"))
        {
            var cells = new SortedDictionary<int, string>();
            var next = 0;
            foreach (var c in row.Elements(Main + "c"))
            {
                var col = c.Attribute("r") is { } r ? ColumnIndex(r.Value) : next;
                next = col + 1;
                cells[col] = CellText(c, shared);
            }
            if (cells.Count == 0 || cells.Values.All(string.IsNullOrWhiteSpace)) continue;
            var arr = new string[cells.Keys.Max() + 1];
            for (var i = 0; i < arr.Length; i++) arr[i] = cells.TryGetValue(i, out var v) ? v.Trim() : "";
            result.Add(arr);
        }
        return result;
    }

    private static XDocument Load(ZipArchiveEntry entry)
    {
        using var s = entry.Open();
        return XDocument.Load(s);
    }

    /// <summary>Đường dẫn sheet đầu tiên theo workbook.xml + workbook.xml.rels (file do Excel / Google Sheets / LibreOffice lưu).</summary>
    private static string FirstSheetPath(ZipArchive zip)
    {
        try
        {
            if (zip.GetEntry("xl/workbook.xml") is not { } wb || zip.GetEntry("xl/_rels/workbook.xml.rels") is not { } rels) return "";
            var id = Load(wb).Descendants(Main + "sheet").FirstOrDefault()?.Attribute(Rel + "id")?.Value;
            var target = Load(rels).Descendants(PkgRel + "Relationship").FirstOrDefault(x => x.Attribute("Id")?.Value == id)?.Attribute("Target")?.Value;
            if (target is null) return "";
            return target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
        }
        catch (System.Xml.XmlException) { return ""; }
    }

    private static string CellText(XElement c, List<string> shared)
    {
        var type = c.Attribute("t")?.Value;
        var v = c.Element(Main + "v")?.Value;
        return type switch
        {
            "s" when int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) && i >= 0 && i < shared.Count => shared[i],
            "inlineStr" => string.Concat(c.Descendants(Main + "t").Select(t => t.Value)),
            "b" => v == "1" ? "TRUE" : "FALSE",
            _ => v ?? ""
        };
    }

    /// <summary>"B12" → 1 (cột A = 0).</summary>
    private static int ColumnIndex(string reference)
    {
        var n = 0;
        foreach (var ch in reference)
        {
            if (!char.IsLetter(ch)) break;
            n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return Math.Max(0, n - 1);
    }

    /// <summary>Đổi chữ trong ô thành số: nhận "1500000", "1.500.000", "1,500,000", "2,5", "2.5".</summary>
    public static bool TryNumber(string? text, out decimal value)
    {
        value = 0;
        var t = (text ?? "").Replace("đ", "").Replace("VND", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "").Trim();
        if (t.Length == 0) return false;
        if (decimal.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !LooksGrouped(t, '.')) return true;
        // Kiểu Việt Nam: dấu chấm phân cách nghìn, dấu phẩy thập phân.
        if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.GetCultureInfo("vi-VN"), out value)) return true;
        return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>"1.500.000" (từ 2 dấu chấm trở lên) là số có phân cách nghìn; "2.5" / "0.125" (ô số của Excel) là số thập phân.</summary>
    private static bool LooksGrouped(string t, char sep) => t.Count(ch => ch == sep) > 1;
}
