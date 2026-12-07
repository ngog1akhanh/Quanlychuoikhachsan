using System.Text.RegularExpressions;

namespace Quanlychuoikhachsan.Application.Common;

/// <summary>
/// Đổi lỗi kiểm tra dữ liệu tự động của ASP.NET ([Required], [StringLength]...) sang câu tiếng Việt cho người dùng,
/// vd "Vui lòng nhập Lý do." thay cho "One or more validation errors occurred.".
/// </summary>
public static class ValidationText
{
    private static readonly Dictionary<string, string> Fields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["reason"] = "Lý do", ["note"] = "Ghi chú", ["name"] = "Tên", ["code"] = "Mã", ["description"] = "Mô tả",
        ["email"] = "Email", ["phone"] = "Số điện thoại", ["password"] = "Mật khẩu", ["full_name"] = "Họ tên", ["fullname"] = "Họ tên",
        ["weekdays"] = "Thứ áp dụng", ["voucher_code"] = "Mã voucher", ["voucher"] = "Mã voucher", ["status"] = "Trạng thái",
        ["amount"] = "Số tiền", ["room_ids"] = "Phòng", ["roomids"] = "Phòng", ["check_in"] = "Ngày nhận phòng", ["check_out"] = "Ngày trả phòng",
        ["offer_id"] = "Hình thức khuyến mãi", ["customer_id"] = "Khách hàng", ["booking_id"] = "Booking"
    };

    public static string Describe(IEnumerable<(string Key, List<string> Errors)> errors)
    {
        var parts = new List<string>();
        foreach (var (key, messages) in errors)
        {
            var field = FieldName(key);
            foreach (var message in messages.DefaultIfEmpty(""))
                parts.Add(Translate(field, message));
        }
        var distinct = parts.Distinct().ToList();
        return distinct.Count == 0 ? "Dữ liệu gửi lên chưa hợp lệ." : string.Join(" ", distinct);
    }

    private static string FieldName(string key)
    {
        // "$.reason", "r.Reason", "Reason" → "reason"
        var last = key.Split('.', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? key;
        last = last.TrimStart('$');
        if (Fields.TryGetValue(last, out var name)) return name;
        var snake = Regex.Replace(last, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();
        return Fields.TryGetValue(snake, out var name2) ? name2 : (last.Length == 0 ? "Dữ liệu" : last);
    }

    private static string Translate(string field, string message)
    {
        if (message.Contains("is required", StringComparison.OrdinalIgnoreCase) || message.Contains("must not be empty", StringComparison.OrdinalIgnoreCase))
            return $"Vui lòng nhập {field}.";
        var max = Regex.Match(message, @"maximum length of '?(\d+)'?");
        if (max.Success) return $"{field} tối đa {max.Groups[1].Value} ký tự.";
        var min = Regex.Match(message, @"minimum length of '?(\d+)'?");
        if (min.Success) return $"{field} cần ít nhất {min.Groups[1].Value} giá trị / ký tự.";
        if (message.Contains("could not be converted", StringComparison.OrdinalIgnoreCase) || message.Contains("is not valid", StringComparison.OrdinalIgnoreCase))
            return $"{field} không đúng định dạng.";
        return $"{field} không hợp lệ.";
    }
}
