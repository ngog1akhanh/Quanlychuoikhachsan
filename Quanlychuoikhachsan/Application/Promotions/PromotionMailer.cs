using System.Globalization;
using System.Net;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Promotions;

/// <summary>
/// Báo khách khi được tặng voucher: thông báo trong tài khoản (hiện ở web, mục "Voucher của tôi" cũng liệt kê) và email.
/// Email dùng cấu hình Smtp:* (giống email quên mật khẩu); chưa cấu hình hoặc gửi lỗi thì bỏ qua, không làm hỏng thao tác chính.
/// </summary>
public sealed class PromotionMailer(IConfiguration config, ILogger<PromotionMailer>? logger = null)
{
    public async Task NotifyGiftAsync(HotelDbContext db, NotificationWriter notifications, VoucherTang gift, long? creatorId, CancellationToken ct)
    {
        if (gift.KhachHangId is not { } customerId) return;
        var customer = await db.KhachHangs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == customerId, ct);
        if (customer is null) return;
        var policy = await PromotionRules.LoadPolicyQuery(db).SingleAsync(x => x.Id == gift.ChinhSachGiaId, ct);
        var level = DiscountText(policy, gift);
        var title = $"Bạn được tặng voucher {gift.MaVoucher}";
        var content = $"{level} khi đặt phòng · hạn dùng đến {gift.HanDung:dd/MM/yyyy}"
            + (string.IsNullOrWhiteSpace(gift.LyDo) ? "" : $" · {gift.LyDo}") + ". Có thể tặng lại mã cho người thân.";
        if (customer.TaiKhoanId is { } accountId)
            await notifications.SendAsync("VOUCHER", title, content, [accountId], creatorId, null, ct);
        if (!string.IsNullOrWhiteSpace(customer.Email)) await SendEmailAsync(customer.Email!, customer.HoTen, title, content, ct);
    }

    /// <summary>"Giảm 20%" / "Giảm 200.000đ" – mức đầu tiên của hình thức (các loại phòng thường cùng mức).</summary>
    /// <summary>Mức giảm của voucher tặng: mức riêng nếu có, không thì theo hình thức Voucher của đợt.</summary>
    public static string DiscountText(ChinhSachGia policy, VoucherTang? gift)
        => gift?.KieuGiam is { } type && gift.GiaTriGiam is { } value
            ? (type == "GIAM_%" ? $"Giảm {value:0.##}%" : $"Giảm {value.ToString("#,0", CultureInfo.GetCultureInfo("vi-VN"))}đ") + " mỗi đêm"
            : DiscountText(policy);

    public static string DiscountText(ChinhSachGia policy)
    {
        var levels = policy.ChiTiet.Select(d => d.KieuDieuChinh == "GIAM_%" ? $"Giảm {d.GiaTri:0.##}%"
            : $"Giảm {d.GiaTri.ToString("#,0", CultureInfo.GetCultureInfo("vi-VN"))}đ").Distinct().ToList();
        return levels.Count switch { 0 => "Giảm giá", 1 => levels[0] + " mỗi đêm", _ => levels[0] + " mỗi đêm (tùy loại phòng)" };
    }

    private async Task SendEmailAsync(string email, string name, string title, string content, CancellationToken ct)
    {
        var host = config["Smtp:Host"]; var from = config["Smtp:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from)) return;
        try
        {
            using var smtp = new SmtpClient(host, config.GetValue("Smtp:Port", 587))
            { EnableSsl = true, Credentials = new NetworkCredential(config["Smtp:Username"], config["Smtp:Password"]) };
            using var message = new MailMessage(from, email, title, $"Chào {name},\n\n{content}\n\nNhập mã khi đặt phòng trên website hoặc đưa mã cho lễ tân.");
            await smtp.SendMailAsync(message, ct);
        }
        catch (Exception ex) when (ex is SmtpException or InvalidOperationException or FormatException)
        {
            logger?.LogWarning(ex, "Không gửi được email voucher tới {Email}", email);
        }
    }
}
