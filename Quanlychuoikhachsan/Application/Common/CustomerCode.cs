using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Common;

/// <summary>
/// Mã khách hàng ngắn, dễ đọc: "KH" + 8 ký tự (0-9, A-F), vd KH3F9A0C1B (S-11).
/// Trước khi dùng kiểm tra trùng trong database và sinh lại tối đa 5 lần (L-04), nên người dùng không gặp lỗi 409 khó hiểu.
/// </summary>
public static class CustomerCode
{
    public const string Prefix = "KH";

    /// <summary>Sinh một mã ngẫu nhiên (chưa kiểm tra trùng).</summary>
    public static string Random() => Prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(4));

    /// <summary>Sinh mã chưa có trong bảng khach_hang. Rất hiếm khi trùng 5 lần liên tiếp; khi đó dùng mã dài hơn (KH + 16 ký tự).</summary>
    public static async Task<string> NewAsync(HotelDbContext db, CancellationToken ct)
    {
        for (var i = 0; i < 5; i++)
        {
            var code = Random();
            if (!await db.KhachHangs.AnyAsync(x => x.MaKhachHang == code, ct)) return code;
        }
        return Prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
    }
}
