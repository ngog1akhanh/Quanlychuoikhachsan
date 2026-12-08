using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Forms.Dialogs;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

/// <summary>
/// Module Báo cáo (mục 18): doanh thu, hóa đơn theo kỳ / nhân viên / khách hàng, sản phẩm, đặt phòng & công suất, khách hàng,
/// nhập–xuất–tồn, vận hành trong ngày.
/// 26/11 (cách A): MỌI tab có hàng bộ lọc riêng "Xem · Từ năm/đến năm (hoặc Từ ngày/đến ngày) · Xem · Xuất Excel";
/// bỏ ô Từ/đến ngày trên thanh công cụ. Báo cáo theo ngày cho phép xem nhiều năm (API không còn giới hạn 366 ngày).
/// "Xuất Excel" lưu các bảng của tab đang mở ra file .xlsx có định dạng (hoặc CSV).
///
/// Cách chia file (thư mục Pages/Reports, tất cả là MỘT class ReportsPage – partial):
///  - ReportsPage.cs              : khung trang, danh sách tab, hàm gọi API chung (file này)
///  - ReportsPage.PeriodFilter.cs : bộ lọc kỳ dùng chung, nút Xem / Xuất Excel
///  - ReportsPage.&lt;Tên tab&gt;.cs   : mỗi tab một file (xem chú thích cạnh AddTab bên dưới)
///  - ReportsPage.Export.cs       : xuất Excel / CSV
///  - ReportView.cs               : khung bố cục dùng chung của một tab (KPI + thẻ biểu đồ / bảng)
/// </summary>
public sealed partial class ReportsPage : ModulePage
{
    private readonly Lookups lookups;

    public ReportsPage(ApiClient api, UserSession session) : base(api, session)
    {
        lookups = new Lookups(api);
        AddTab("Doanh thu", Revenue());                    // ReportsPage.Revenue.cs
        AddTab("HĐ theo thời gian", InvoicesByPeriod());   // ReportsPage.InvoicesByPeriod.cs
        AddTab("HĐ theo nhân viên", InvoicesByStaff());    // ReportsPage.InvoicesByStaff.cs
        AddTab("HĐ theo khách hàng", InvoicesByCustomer()); // ReportsPage.InvoicesByCustomer.cs (07/12/2026)
        AddTab("Sản phẩm", ProductsByYear());              // ReportsPage.ProductsByYear.cs (đã gộp tab "Dịch vụ" – 07/12/2026)
        AddTab("Đặt phòng & công suất", Bookings());       // ReportsPage.Bookings.cs
        AddTab("Khách hàng", Customers());                 // ReportsPage.Customers.cs
        AddTab("Nhập – xuất – tồn", Inventory());          // ReportsPage.Inventory.cs
        AddTab("Vận hành hôm nay", Operations());          // ReportsPage.Operations.cs
        BuildTabs();
        Toolbar.Height = 56;
    }

    public override string Title => "Báo cáo";

    private Task<JsonElement> Report(PeriodFilter f, string name, params (string, object?)[] extra)
    {
        var (from, to) = f.Dates;
        return Api.GetJsonAsync(ApiClient.Url($"v1/reports/{name}", [("from", from), ("to", to), .. extra]));
    }

    private bool ValidRange(PeriodFilter f)
    {
        if (!Valid(f)) return false;
        var (from, to) = f.Dates;
        if (to < from) { Ui.Error(FindForm(), "Ngày kết thúc phải sau ngày bắt đầu."); return false; }
        return true;
    }

    /// <summary>Gộp biểu đồ công suất: ≤ 62 ngày theo ngày, ≤ 3 năm theo tháng, dài hơn theo quý.</summary>
    private static string OccupancyGroup(DateOnly from, DateOnly to)
        => to.DayNumber - from.DayNumber <= 62 ? "day" : to.DayNumber - from.DayNumber <= 1100 ? "month" : "quarter";
}
