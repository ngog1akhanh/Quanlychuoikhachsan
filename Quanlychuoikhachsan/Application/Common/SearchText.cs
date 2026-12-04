using System.Globalization;
using System.Text;

namespace Quanlychuoikhachsan.Application.Common;

/// <summary>
/// Chuẩn hóa ô tìm kiếm (05/12/2026):
///  - Tên tiếng Việt: không phân biệt hoa thường, có dấu / không dấu, và "đ" = "d" (gõ "do thuy linh" ra "Đỗ Thùy Linh").
///    Database (utf8mb4_unicode_ci) đã bỏ qua dấu thanh nhưng KHÔNG coi "đ" = "d" → truy vấn SQL so thêm bản đã đổi đ → d.
///  - Số điện thoại: bỏ dấu cách, chấm, gạch, ngoặc; "+84" / "84" đầu số đổi thành "0" ("0901 234 567", "+84901234567" → "0901234567").
/// </summary>
public static class SearchText
{
    /// <summary>Đổi đ/Đ thành d/D (dùng cho truy vấn SQL; phần dấu thanh để collation của database xử lý).</summary>
    public static string FoldD(string text) => text.Replace('đ', 'd').Replace('Đ', 'D');

    /// <summary>Bỏ dấu + đ → d + chữ thường (so sánh trong bộ nhớ).</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var decomposed = FoldD(text).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant().Trim();
    }

    /// <summary>value có chứa term không (không dấu, không phân biệt hoa thường).</summary>
    public static bool Matches(string? value, string term) => Normalize(value).Contains(Normalize(term), StringComparison.Ordinal);

    /// <summary>
    /// Nếu ô tìm kiếm là số điện thoại (chỉ gồm số và dấu cách . - ( ) +) thì trả về dãy số đã chuẩn hóa, ngược lại null.
    /// </summary>
    public static string? PhoneDigits(string term)
    {
        var t = term.Trim();
        if (t.Length == 0 || t.Any(c => !(char.IsDigit(c) || c is ' ' or '.' or '-' or '(' or ')' or '+'))) return null;
        var digits = new string(t.Where(char.IsDigit).ToArray());
        if (digits.Length < 3) return null;
        if (digits.StartsWith("84") && digits.Length >= 11) digits = "0" + digits[2..];
        return digits;
    }

    /// <summary>Số điện thoại lưu trong database có chứa term không (so theo dãy số đã chuẩn hóa).</summary>
    public static bool PhoneMatches(string? phone, string term)
        => PhoneDigits(term) is { } digits && phone is not null && (PhoneDigits(phone) ?? phone).Contains(digits, StringComparison.Ordinal);
}
