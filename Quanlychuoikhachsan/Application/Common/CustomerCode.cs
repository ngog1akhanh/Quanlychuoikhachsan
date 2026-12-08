using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Common;

/// <summary>
/// Mã khách hàng. 08/12/2026: mã chính thức là "KH-" + id (ít nhất 4 chữ số, vd KH-0203) – cùng quy tắc với mã đặt phòng
/// (DP-0170) và hóa đơn (HD-0170); dữ liệu demo cũng được đổi theo quy tắc này khi cài database.
/// Lúc thêm khách chưa có id nên vẫn gán trước một mã tạm ngẫu nhiên không trùng ("KH" + 8 ký tự hex, S-11 / L-04),
/// lưu xong thì đổi sang <see cref="FromId"/> (trong cùng transaction nếu nơi gọi có transaction).
/// </summary>
public static class CustomerCode
{
    public const string Prefix = "KH";

    /// <summary>Mã chính thức theo id: KH-0001, KH-0203, KH-12345.</summary>
    public static string FromId(long id) => Prefix + "-" + id.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Sinh một mã tạm ngẫu nhiên (chưa kiểm tra trùng).</summary>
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
