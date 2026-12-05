using HotelAdmin.Controls;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Forms.Dialogs;

// =====================================================================
// Hộp thoại chi tiết mở từ thẻ KPI của màn Báo cáo (05/12):
//  - StaffLeaderDialog  : bấm thẻ "Nhân viên dẫn đầu" (tab HĐ theo nhân viên)
//  - ProductLeaderDialog: bấm thẻ "Sản phẩm dẫn đầu" / "Loại phòng doanh thu cao nhất" (tab Sản phẩm theo năm)
// Dữ liệu lấy từ kết quả tab đang hiển thị (không gọi lại API thống kê).
// =====================================================================

/// <summary>Tổng của một nhân viên trong kỳ (một dòng "staff" của API invoice-stats/staff).</summary>
public sealed record StaffTotal(long? Id, string Code, string Name, int InvoiceCount, decimal Room, decimal Service, decimal Total);

/// <summary>Doanh thu của một sản phẩm trong kỳ (gộp các dòng "rows" của API invoice-stats/products).</summary>
/// <param name="Kind">"DICH_VU" hoặc "LOAI_PHONG".</param>
/// <param name="ByPeriod">Doanh thu theo nhãn kỳ (vd "03/2026").</param>
public sealed record ProductTotal(string Kind, long Id, string Name, string Unit, decimal Quantity, decimal Total, IReadOnlyDictionary<string, double> ByPeriod);

/// <summary>Các khối dựng giao diện dùng chung cho 2 hộp thoại.</summary>
internal static class ReportDetailUi
{
    /// <summary>Ô số liệu: chú thích nhỏ, giá trị đậm, ghi chú.</summary>
    public static Control Box(string caption, string value, string note, bool highlight = false)
    {
        var box = new RoundedPanel
        {
            Dock = DockStyle.Fill, Margin = new Padding(0, 0, 10, 10), Padding = new Padding(14, 10, 14, 10),
            FillColor = highlight ? AppTheme.Mint : AppTheme.Background, BorderColor = Color.Transparent
        };
        box.Controls.Add(new Label { Text = note, Dock = DockStyle.Top, Height = 20, Font = AppTheme.Small, ForeColor = AppTheme.TextSoft, BackColor = Color.Transparent, AutoEllipsis = true });
        box.Controls.Add(new Label { Text = value, Dock = DockStyle.Top, Height = 30, Font = AppTheme.KpiSmall, ForeColor = AppTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true });
        box.Controls.Add(new Label { Text = caption, Dock = DockStyle.Top, Height = 20, Font = AppTheme.Small, ForeColor = AppTheme.TextSoft, BackColor = Color.Transparent, AutoEllipsis = true });
        return box;
    }

    /// <summary>Lưới n cột x m hàng các ô bằng nhau.</summary>
    public static TableLayoutPanel Grid(int columns, int rows, int rowHeight)
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = columns, RowCount = rows, Height = rows * rowHeight, BackColor = Color.Transparent };
        for (var i = 0; i < columns; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        for (var i = 0; i < rows; i++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
        return grid;
    }

    public static Label Heading(string text) => new()
    {
        Text = text, Dock = DockStyle.Top, Height = 30, Font = AppTheme.BodyBold, ForeColor = AppTheme.Text,
        BackColor = Color.Transparent, TextAlign = ContentAlignment.BottomLeft
    };

    public static string Percent(decimal part, decimal whole) => whole == 0 ? "0%" : (part * 100 / whole).ToString("0.#") + "%";
}

/// <summary>Chi tiết nhân viên dẫn đầu: hồ sơ ngắn, số liệu trong kỳ, so sánh với 4 người tiếp theo.</summary>
public sealed class StaffLeaderDialog : DialogBase
{
    private readonly Label profile = new() { Dock = DockStyle.Top, Height = 26, Font = AppTheme.Body, ForeColor = AppTheme.TextSoft, BackColor = Color.Transparent };

    /// <param name="staff">Danh sách nhân viên đã sắp xếp giảm dần theo tổng tiền (phần tử đầu = người dẫn đầu).</param>
    /// <param name="scope">Mô tả kỳ đang xem, vd "năm 2026".</param>
    public StaffLeaderDialog(ApiClient api, IReadOnlyList<StaffTotal> staff, string scope)
        : base(staff[0].Name, 760, 640, $"Nhân viên dẫn đầu · {scope} · hạng 1 / {staff.Count}")
    {
        var top = staff[0];
        var all = staff.Sum(x => x.Total);
        var second = staff.Count > 1 ? staff[1] : null;

        // B1. Hồ sơ: mã NV có sẵn; chức vụ + trạng thái đọc thêm từ v1/staff/{id} nếu tài khoản có quyền xem nhân viên
        profile.Text = $"Mã nhân viên: {top.Code}";
        _ = LoadProfileAsync(api, top);

        // B2. 6 ô số liệu
        var boxes = ReportDetailUi.Grid(3, 2, 86);
        boxes.Controls.Add(ReportDetailUi.Box("Tổng tiền hóa đơn đã lập", J.MoneyVnd(top.Total), $"{ReportDetailUi.Percent(top.Total, all)} tổng của {staff.Count} nhân viên", true), 0, 0);
        boxes.Controls.Add(ReportDetailUi.Box("Số hóa đơn", top.InvoiceCount.ToString("#,0"),
            top.InvoiceCount == 0 ? "" : $"bình quân {J.MoneyVnd(decimal.Round(top.Total / top.InvoiceCount))} / HĐ"), 1, 0);
        boxes.Controls.Add(second is null
            ? ReportDetailUi.Box("Hơn người thứ 2", "—", "chỉ có 1 nhân viên")
            : ReportDetailUi.Box("Hơn người thứ 2", J.MoneyVnd(top.Total - second.Total), $"so với {second.Name}"), 2, 0);
        boxes.Controls.Add(ReportDetailUi.Box("Hóa đơn phòng", J.MoneyVnd(top.Room), $"{ReportDetailUi.Percent(top.Room, top.Total)} của nhân viên này"), 0, 1);
        boxes.Controls.Add(ReportDetailUi.Box("Hóa đơn dịch vụ", J.MoneyVnd(top.Service), $"{ReportDetailUi.Percent(top.Service, top.Total)} của nhân viên này"), 1, 1);
        boxes.Controls.Add(ReportDetailUi.Box("Kỳ thống kê", scope, "theo ngày lập hóa đơn"), 2, 1);

        // B3. So sánh với 4 người tiếp theo
        var chart = new HBarChart { Dock = DockStyle.Top, Height = 190, Format = v => J.Money((decimal)v) };
        chart.SetData(staff.Take(5).Select(x => (x.Name, (double)x.Total)));

        // Dock = Top xếp từ dưới lên: thêm theo thứ tự ngược
        Body.Controls.Add(chart);
        Body.Controls.Add(ReportDetailUi.Heading(staff.Count > 1 ? $"So với {Math.Min(4, staff.Count - 1)} nhân viên tiếp theo" : "Tổng tiền hóa đơn"));
        Body.Controls.Add(boxes);
        Body.Controls.Add(profile);

        AddCancelButton("Đóng");
    }

    private async Task LoadProfileAsync(ApiClient api, StaffTotal top)
    {
        if (top.Id is null) return;
        try
        {
            var s = await api.GetJsonAsync($"v1/staff/{top.Id}");
            if (IsDisposed) return;
            var role = J.Str(s, "role_name");
            var status = J.Str(s, "status") == "DANG_LAM" ? "Đang làm" : J.Str(s, "status");
            profile.Text = $"Mã nhân viên: {top.Code}   ·   Chức vụ: {(role == "" ? "—" : role)}   ·   Trạng thái: {(status == "" ? "—" : status)}";
        }
        catch (ApiException)
        {
            // Tài khoản không có quyền xem hồ sơ nhân viên (STAFF_READ): chỉ hiện mã nhân viên.
        }
    }
}

/// <summary>
/// Chi tiết sản phẩm dẫn đầu, có 2 nút chuyển: "Sản phẩm dẫn đầu" (dịch vụ + loại phòng)
/// và "Loại phòng doanh thu cao nhất" (chỉ loại phòng).
/// </summary>
public sealed class ProductLeaderDialog : DialogBase
{
    private readonly IReadOnlyList<ProductTotal> products;
    private readonly string[] labels;
    private readonly string scope;
    private readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Color.Transparent };
    private readonly FlatButton allButton;
    private readonly FlatButton roomButton;

    /// <param name="products">Mọi sản phẩm có doanh thu trong kỳ, đã sắp xếp giảm dần theo doanh thu.</param>
    /// <param name="labels">Nhãn các kỳ (trục ngang biểu đồ).</param>
    /// <param name="roomsOnly">true = mở ở nút "Loại phòng doanh thu cao nhất".</param>
    public ProductLeaderDialog(IReadOnlyList<ProductTotal> products, string[] labels, string scope, bool roomsOnly)
        : base("Chi tiết doanh thu sản phẩm", 800, 720, scope)
    {
        this.products = products;
        this.labels = labels;
        this.scope = scope;

        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 6) };
        allButton = TabButton("Sản phẩm dẫn đầu", false);
        roomButton = TabButton("Loại phòng doanh thu cao nhất", true);
        tabs.Controls.Add(allButton);
        tabs.Controls.Add(roomButton);

        Body.Controls.Add(content);
        Body.Controls.Add(tabs);
        AddCancelButton("Đóng");
        ShowTab(roomsOnly);
    }

    private FlatButton TabButton(string text, bool roomsOnly)
    {
        var b = new FlatButton
        {
            Text = text, Size = new Size(TextRenderer.MeasureText(text, AppTheme.BodyBold).Width + 36, 34),
            Margin = new Padding(0, 0, 8, 0), BorderColor = AppTheme.Border
        };
        b.Click += (_, _) => ShowTab(roomsOnly);
        return b;
    }

    /// <summary>Vẽ lại nội dung theo nút đang chọn.</summary>
    private void ShowTab(bool roomsOnly)
    {
        allButton.FillColor = roomsOnly ? AppTheme.Surface : AppTheme.Lime;
        roomButton.FillColor = roomsOnly ? AppTheme.Lime : AppTheme.Surface;
        allButton.Invalidate();
        roomButton.Invalidate();

        foreach (Control old in content.Controls.Cast<Control>().ToList()) old.Dispose();
        content.Controls.Clear();
        var list = roomsOnly ? products.Where(p => p.Kind == "LOAI_PHONG").ToList() : products.ToList();
        if (list.Count == 0)
        {
            content.Controls.Add(new Label { Text = "Không có doanh thu trong kỳ.", Dock = DockStyle.Top, Height = 40, ForeColor = AppTheme.TextMuted });
            return;
        }

        // B1. Sản phẩm dẫn đầu của danh sách đang xem
        var top = list[0];
        var baseTotal = list.Sum(p => p.Total);
        var kindText = top.Kind == "LOAI_PHONG" ? "loại phòng" : "dịch vụ";

        // B2. 3 ô số liệu
        var boxes = ReportDetailUi.Grid(3, 1, 86);
        boxes.Controls.Add(ReportDetailUi.Box($"Doanh thu · {top.Name} ({kindText})", J.MoneyVnd(top.Total), scope, true), 0, 0);
        boxes.Controls.Add(ReportDetailUi.Box(roomsOnly ? "Tỷ trọng trong tiền phòng" : "Tỷ trọng trong tổng doanh thu",
            ReportDetailUi.Percent(top.Total, baseTotal), $"trên {J.MoneyVnd(baseTotal)}"), 1, 0);
        boxes.Controls.Add(ReportDetailUi.Box("Số lượng đã bán", $"{J.Qty(top.Quantity)} {top.Unit}".Trim(),
            top.Quantity == 0 ? "" : $"bình quân {J.MoneyVnd(decimal.Round(top.Total / top.Quantity))} / {(top.Unit == "" ? "đơn vị" : top.Unit)}"), 2, 0);

        // B3. Doanh thu theo kỳ của riêng sản phẩm này
        var byPeriod = new BarChart { Dock = DockStyle.Top, Height = 170, Format = v => J.Money((decimal)v) };
        byPeriod.SetData(labels, new BarSeries(top.Name, AppTheme.LimeDark, labels.Select(l => top.ByPeriod.GetValueOrDefault(l)).ToArray()));

        // B4. Xếp hạng
        var ranking = new HBarChart { Dock = DockStyle.Top, Height = 170, Format = v => J.Money((decimal)v) };
        ranking.SetData(list.Take(5).Select(p => (p.Name, (double)p.Total)));

        // Dock = Top xếp từ dưới lên: thêm theo thứ tự ngược
        content.Controls.Add(ranking);
        content.Controls.Add(ReportDetailUi.Heading(roomsOnly ? "Xếp hạng các loại phòng" : "Top 5 sản phẩm (dịch vụ + loại phòng)"));
        content.Controls.Add(byPeriod);
        content.Controls.Add(ReportDetailUi.Heading($"Doanh thu theo kỳ · {top.Name}"));
        content.Controls.Add(boxes);
    }
}
