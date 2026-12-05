using HotelAdmin.Forms;
using HotelAdmin.Services;

namespace HotelAdmin;

/// <summary>Vùng (Region) gốc của Windows trước khi app đổi sang định dạng số Việt Nam.</summary>
internal static class AppCulture
{
    public static System.Globalization.CultureInfo Windows { get; set; } = System.Globalization.CultureInfo.CurrentCulture;
}

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        // UI-01 (06/12/2026): số tiền luôn hiện kiểu Việt Nam "560.000 đ" kể cả khi Windows để vùng English (trước đây ra "560,000").
        // Giữ lại vùng của Windows cho file CSV (Excel trên máy đọc CSV theo dấu phân cách của vùng Windows).
        AppCulture.Windows = System.Globalization.CultureInfo.CurrentCulture;
        var vi = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.GetCultureInfo("vi-VN").Clone();
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = vi;
        System.Globalization.CultureInfo.CurrentCulture = vi;

        var config = AppConfig.Load();
        var api = new ApiClient(config);

        // Vòng lặp: đăng nhập -> mở app; khi đăng xuất hoặc hết phiên thì quay lại màn hình đăng nhập.
        while (true)
        {
            using var login = new FrmLogin(api, config);
            if (login.ShowDialog() != DialogResult.OK || login.Session is null) return;

            using var main = new FrmMain(api, login.Session, config);
            Application.Run(main);
            if (!main.LogoutRequested) return;
            api.ClearToken();
        }
    }
}
