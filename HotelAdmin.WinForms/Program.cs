using System.Globalization;
using HotelAdmin.Forms;
using HotelAdmin.Services;

namespace HotelAdmin;

internal static class Program
{
    /// <summary>Cài đặt vùng của Windows lúc mở App (vd en-US). File CSV xuất ra vẫn theo vùng này để Excel trên máy mở đúng cột.</summary>
    internal static CultureInfo WindowsCulture { get; private set; } = CultureInfo.CurrentCulture;

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        // S-04: App luôn hiện số kiểu Việt Nam (560.000 đ, 1,5) dù Windows để vùng English.
        WindowsCulture = CultureInfo.CurrentCulture;
        var vi = (CultureInfo)CultureInfo.GetCultureInfo("vi-VN").Clone();
        CultureInfo.DefaultThreadCurrentCulture = vi;
        CultureInfo.CurrentCulture = vi;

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
