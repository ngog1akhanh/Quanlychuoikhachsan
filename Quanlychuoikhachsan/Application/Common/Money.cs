using System.Globalization;

namespace Quanlychuoikhachsan.Application.Common;

/// <summary>
/// Định dạng tiền trong thông báo / lịch sử: luôn dấu chấm ngăn nghìn (276.000 đ), không phụ thuộc ngôn ngữ của máy chủ
/// (chuỗi {x:N0} trên Linux / Invariant cho ra 276,000).
/// </summary>
public static class Money
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>276000 → "276.000 đ".</summary>
    public static string Vnd(decimal amount) => amount.ToString("#,0", Vi) + " đ";
}
