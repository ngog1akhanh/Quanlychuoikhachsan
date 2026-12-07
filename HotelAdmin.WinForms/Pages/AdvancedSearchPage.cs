using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Services;

namespace HotelAdmin.Pages;

/// <summary>
/// Trang "Tìm kiếm nâng cao" (07/12/2026): một form tra cứu nhiều điều kiện cùng lúc cho khách hàng, hóa đơn phòng,
/// hóa đơn dịch vụ, mặt hàng và nhà cung cấp. Dùng chung LookupPanel với hộp thoại tra cứu của nút "…".
/// Chỉ hiện tab mà tài khoản có quyền đọc.
/// </summary>
public sealed class AdvancedSearchPage : ModulePage
{
    public AdvancedSearchPage(ApiClient api, UserSession session) : base(api, session)
    {
        if (Can("CUSTOMER_READ")) AddTab("Khách hàng", new LookupPanel(api, session, LookupSpecs.Customers));
        if (Can("BILLING_READ")) AddTab("Hóa đơn phòng", new LookupPanel(api, session, LookupSpecs.RoomInvoices));
        if (Can("BILLING_READ")) AddTab("Hóa đơn dịch vụ", new LookupPanel(api, session, LookupSpecs.ServiceInvoices));
        if (Can("INVENTORY_READ")) AddTab("Mặt hàng", new LookupPanel(api, session, LookupSpecs.InventoryItems));
        if (Can("INVENTORY_READ")) AddTab("Nhà cung cấp", new LookupPanel(api, session, LookupSpecs.Suppliers));
        BuildTabs();
    }

    public override string Title => "Tìm kiếm nâng cao";

    private bool Can(string codes) => Session.IsAdmin || codes.Split('|').Any(Session.HasPermission);
}
