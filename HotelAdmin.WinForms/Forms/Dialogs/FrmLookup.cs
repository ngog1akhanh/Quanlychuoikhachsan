using System.Text.Json;
using HotelAdmin.Controls;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Forms.Dialogs;

// =====================================================================================================
// TRA CỨU NÂNG CAO + NÚT "…" (07/12/2026)
//  - LookupSpec    : mô tả một loại tra cứu (nguồn API, cột kết quả, các điều kiện lọc).
//  - LookupPanel   : vùng điều kiện (nhiều tiêu chí cùng lúc) + bảng kết quả. Dùng chung cho:
//      * FrmLookup         : hộp thoại mở từ nút "…", bấm đúp / "Chọn" để trả bản ghi về form gọi (tự điền dữ liệu);
//      * AdvancedSearchPage: trang "Tìm kiếm nâng cao" (chỉ xem).
//  - LookupSpecs   : các tra cứu dựng sẵn (khách hàng, mặt hàng, nhà cung cấp, hóa đơn phòng, hóa đơn dịch vụ).
// Điều kiện "Từ khóa" gửi lên API (search=…); các điều kiện còn lại lọc tại máy trên kết quả (tối đa 500 dòng),
// không phân biệt dấu ("nguyen" khớp "Nguyễn").
// =====================================================================================================

/// <summary>Một điều kiện lọc: tự dựng control nhập, kiểm tra một dòng, xóa giá trị.</summary>
public abstract class LookupCriterion(string label)
{
    public string Label { get; } = label;
    public abstract Control Build();
    public abstract bool Match(JsonElement row);
    public abstract void Clear();
}

/// <summary>Chứa chuỗi (không phân biệt dấu) ở một hoặc nhiều trường.</summary>
public sealed class TextCriterion(string label, params Func<JsonElement, string?>[] fields) : LookupCriterion(label)
{
    private readonly TextBox box = Inputs.Text();
    public override Control Build() { box.Width = 170; return box; }
    public override bool Match(JsonElement row)
    {
        var s = DataView.Fold(box.Text.Trim());
        return s.Length == 0 || fields.Any(f => DataView.Fold(f(row)).Contains(s, StringComparison.Ordinal));
    }
    public override void Clear() => box.Text = "";
}

/// <summary>Chọn một trong các lựa chọn (mục đầu = "Tất cả").</summary>
public sealed class ChoiceCriterion(string label, params (string Text, Func<JsonElement, bool>? Test)[] options) : LookupCriterion(label)
{
    private readonly ComboBox combo = Inputs.Combo([]);
    public override Control Build()
    {
        foreach (var (text, test) in options) combo.Items.Add(new Choice<Func<JsonElement, bool>?>(text, test));
        combo.SelectedIndex = 0;
        combo.Width = 150;
        return combo;
    }
    public override bool Match(JsonElement row) => (combo.SelectedItem as Choice<Func<JsonElement, bool>?>)?.Value is not { } test || test(row);
    public override void Clear() { if (combo.Items.Count > 0) combo.SelectedIndex = 0; }
}

/// <summary>Số tiền / số lượng trong khoảng [từ, đến]; để 0 = không giới hạn.</summary>
public sealed class RangeCriterion(string label, Func<JsonElement, decimal> value) : LookupCriterion(label)
{
    private readonly NumericUpDown from = Inputs.Number(0, 0, 100_000_000_000);
    private readonly NumericUpDown to = Inputs.Number(0, 0, 100_000_000_000);
    public override Control Build()
    {
        from.Width = to.Width = 110;
        from.ThousandsSeparator = to.ThousandsSeparator = true;
        return Row(from, Inputs.Caption("–", AppTheme.Body, AppTheme.TextSoft), to);
    }
    public override bool Match(JsonElement row)
    {
        var v = value(row);
        return (from.Value == 0 || v >= from.Value) && (to.Value == 0 || v <= to.Value);
    }
    public override void Clear() { from.Value = 0; to.Value = 0; }

    internal static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), BackColor = Color.Transparent };
        foreach (var c in controls) { c.Margin = new Padding(0, 0, 6, 0); row.Controls.Add(c); }
        return row;
    }
}

/// <summary>Ngày trong khoảng; tick ô để bật điều kiện.</summary>
public sealed class DateCriterion(string label, Func<JsonElement, DateTime?> value) : LookupCriterion(label)
{
    private readonly CheckBox on = new() { AutoSize = true, Text = "", Margin = new Padding(0, 8, 0, 0) };
    private readonly DateTimePicker from = Inputs.Date(DateTime.Today.AddMonths(-1));
    private readonly DateTimePicker to = Inputs.Date(DateTime.Today);
    public override Control Build()
    {
        from.Width = to.Width = 120;
        from.ValueChanged += (_, _) => on.Checked = true;
        to.ValueChanged += (_, _) => on.Checked = true;
        return RangeCriterion.Row(on, from, Inputs.Caption("–", AppTheme.Body, AppTheme.TextSoft), to);
    }
    public override bool Match(JsonElement row)
    {
        if (!on.Checked) return true;
        return value(row) is { } d && d.Date >= from.Value.Date && d.Date <= to.Value.Date;
    }
    public override void Clear() => on.Checked = false;
}

/// <summary>Mô tả một loại tra cứu.</summary>
/// <param name="Load">Tải danh sách (ApiClient, từ khóa gửi lên API hoặc null).</param>
public sealed record LookupSpec(
    string Title,
    string KeywordHint,
    Func<ApiClient, string?, Task<List<JsonElement>>> Load,
    Col[] Columns,
    Func<LookupCriterion[]> Criteria);

/// <summary>Vùng điều kiện + bảng kết quả của một tra cứu.</summary>
public sealed class LookupPanel : UserControl, IReloadable
{
    private readonly ApiClient api;
    private readonly LookupSpec spec;
    private readonly LookupCriterion[] criteria;
    private readonly TextBox keyword = Inputs.Text();
    private readonly Label count = Inputs.Caption("", AppTheme.Small, AppTheme.TextMuted);

    public LookupPanel(ApiClient api, UserSession? session, LookupSpec spec)
    {
        this.api = api;
        this.spec = spec;
        criteria = spec.Criteria();
        Dock = DockStyle.Fill;
        BackColor = AppTheme.Surface;

        // [TC-1] Vùng điều kiện: Từ khóa + các tiêu chí riêng, nút Tìm / Xóa điều kiện
        var box = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 4, 0, 8), BackColor = AppTheme.Surface };
        keyword.Width = 230;
        keyword.PlaceholderText = spec.KeywordHint;
        keyword.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await View.ReloadAsync(); } };
        box.Controls.Add(Field("Từ khóa", keyword));
        foreach (var c in criteria) box.Controls.Add(Field(c.Label, c.Build()));
        var find = new FlatButton { Text = "Tìm", IconGlyph = Glyph.Search, Size = new Size(90, 34), Margin = new Padding(0, 22, 8, 0) };
        find.Click += async (_, _) => await View.ReloadAsync();
        var clear = new FlatButton { Text = "Xóa điều kiện", Size = new Size(120, 34), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border, Margin = new Padding(0, 22, 8, 0) };
        clear.Click += async (_, _) => { keyword.Text = ""; foreach (var c in criteria) c.Clear(); await View.ReloadAsync(); };
        box.Controls.Add(find);
        box.Controls.Add(clear);
        count.Margin = new Padding(4, 30, 0, 0);
        box.Controls.Add(count);

        // [TC-2] Bảng kết quả (DataView dùng chung của App, không phân trang: đã lọc xong tại máy)
        View = new DataView(session!, spec.Title) { ServerSearch = true, Loader = LoadAsync };
        View.Columns(spec.Columns);
        Controls.Add(View);
        Controls.Add(box);
    }

    public DataView View { get; }

    public JsonElement? Selected => View.Selected;

    public Task ReloadAsync() => View.ReloadAsync();

    private static Control Field(string label, Control input)
    {
        var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 14, 4), BackColor = Color.Transparent };
        p.Controls.Add(new Label { Text = label, AutoSize = true, Font = AppTheme.SmallBold, ForeColor = AppTheme.TextSoft, Margin = new Padding(0, 0, 0, 3) });
        input.Margin = new Padding(0);
        p.Controls.Add(input);
        return p;
    }

    private async Task<JsonElement> LoadAsync(DataQuery _)
    {
        var text = keyword.Text.Trim();
        var list = await spec.Load(api, text.Length == 0 ? null : text);
        var rows = list.Where(r => criteria.All(c => c.Match(r))).ToList();
        count.Text = $"{rows.Count:#,0} kết quả" + (list.Count >= LookupSpecs.MaxRows ? $" (trong {LookupSpecs.MaxRows} dòng đầu – thêm từ khóa để thu hẹp)" : "");
        return JsonSerializer.SerializeToElement(rows);
    }
}

/// <summary>Hộp thoại tra cứu mở từ nút "…": chọn một dòng rồi trả về form gọi.</summary>
public sealed class FrmLookup : DialogBase
{
    private readonly LookupPanel panel;

    public FrmLookup(ApiClient api, UserSession? session, LookupSpec spec)
        : base("Tra cứu – " + spec.Title, 1080, 700, "Nhập nhiều điều kiện cùng lúc rồi bấm Tìm; bấm đúp một dòng hoặc nút Chọn để điền vào form.")
    {
        panel = new LookupPanel(api, session, spec);
        Body.AutoScroll = false;
        Body.Controls.Add(panel);
        panel.View.DefaultAction = _ => { Pick(); return Task.FromResult(false); };
        AddButton("Chọn", true, (_, _) => Pick());
        AddCancelButton();
        Shown += async (_, _) => await panel.View.ReloadAsync();
    }

    /// <summary>Dòng đã chọn (sau khi DialogResult = OK).</summary>
    public JsonElement? Result { get; private set; }

    private void Pick()
    {
        if (panel.Selected is not { } row) { Ui.Error(this, "Chọn một dòng trong bảng kết quả."); return; }
        Result = row.Clone();
        CloseOk();
    }

    /// <summary>Mở tra cứu và trả về dòng đã chọn (null nếu bỏ qua).</summary>
    public static JsonElement? Pick(IWin32Window? owner, ApiClient api, UserSession? session, LookupSpec spec)
    {
        using var dlg = new FrmLookup(api, session, spec);
        return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.Result : null;
    }

    /// <summary>Nút "…" nhỏ đặt cạnh ô nhập.</summary>
    public static FlatButton DotsButton(string tooltip)
    {
        var b = new FlatButton { Text = "…", Size = new Size(40, 32), FillColor = AppTheme.Surface, BorderColor = AppTheme.Border, Font = AppTheme.BodyBold };
        new ToolTip().SetToolTip(b, tooltip);
        return b;
    }
}

/// <summary>Các tra cứu dựng sẵn.</summary>
public static class LookupSpecs
{
    /// <summary>Số dòng tối đa tải về cho một lần tra cứu (5 trang × 100).</summary>
    public const int MaxRows = 500;

    /// <summary>Tải nhiều trang của API phân trang (pageSize tối đa 100) đến khi hết hoặc đủ MaxRows.</summary>
    public static async Task<List<JsonElement>> LoadPaged(ApiClient api, string path, string? search, params (string, object?)[] extra)
    {
        var all = new List<JsonElement>();
        for (var page = 1; all.Count < MaxRows; page++)
        {
            var data = await api.GetJsonAsync(ApiClient.Url(path, [("page", page), ("pageSize", 100), ("search", search), .. extra]));
            var items = J.Items(data);
            all.AddRange(items.Select(x => x.Clone()));
            var total = J.Total(data);
            if (items.Count < 100 || (total >= 0 && all.Count >= total)) break;
        }
        return all;
    }

    private static async Task<List<JsonElement>> LoadAll(ApiClient api, string url)
        => J.Items(await api.GetJsonAsync(url)).Select(x => x.Clone()).ToList();

    private static bool Has(string? s) => !string.IsNullOrWhiteSpace(s);

    public static LookupSpec Customers => new(
        "Khách hàng", "Tên, SĐT, email, CCCD, mã khách…",
        (api, q) => LoadPaged(api, "v1/app/customers", q),
        [
            Col.Text("Mã khách", "customer_code", 70), Col.Text("Họ tên", "full_name", 130), Col.Text("Điện thoại", "phone_number", 85),
            Col.Text("Email", "email", 130), Col.Text("CCCD/Hộ chiếu", "identity_number", 90),
            Col.Custom("Loại", e => J.Bool(e, "has_account") ? "Tài khoản web" : "Vãng lai", 70),
            Col.Custom("Lần ở", e => J.Int(e, "stays"), 40), Col.Day("Lần ở gần nhất", "last_stay", 80), Col.Money("Tổng chi tiêu", "total_spent", 85)
        ],
        () =>
        [
            new TextCriterion("Họ tên", e => J.Str(e, "full_name")),
            new TextCriterion("Số điện thoại", e => J.Str(e, "phone_number")),
            new TextCriterion("CCCD / Hộ chiếu", e => J.Str(e, "identity_number")),
            new ChoiceCriterion("Loại khách", ("Tất cả", null), ("Có tài khoản web", e => J.Bool(e, "has_account")), ("Vãng lai", e => !J.Bool(e, "has_account")),
                ("Đã từng ở", e => J.Int(e, "stays") > 0), ("Chưa ở lần nào", e => J.Int(e, "stays") == 0)),
            new RangeCriterion("Tổng chi tiêu (đ)", e => J.Dec(e, "total_spent")),
            new DateCriterion("Lần ở gần nhất", e => J.Day(e, "last_stay") ?? J.Time(e, "last_stay"))
        ]);

    public static LookupSpec InventoryItems => new(
        "Mặt hàng", "Mã hoặc tên hàng…",
        (api, q) => LoadAll(api, ApiClient.Url("v1/app/inventory-items", ("search", q), ("status", "HOAT_DONG"))),
        [
            Col.Text("Mã hàng", "code", 70), Col.Text("Tên hàng", "name", 160), Col.Label("Loại", "type", 80), Col.Text("Nhóm", "group_name", 90),
            Col.Text("ĐVT", "unit_name", 50), Col.Qty("Tồn", "balance", 55), Col.Qty("Tối thiểu", "minimum_stock", 60), Col.Money("Giá vốn TC", "reference_cost", 75)
        ],
        () =>
        [
            new TextCriterion("Nhóm hàng", e => J.Str(e, "group_name")),
            new ChoiceCriterion("Tình trạng tồn", ("Tất cả", null), ("Dưới mức tối thiểu", e => J.Bool(e, "below_minimum")),
                ("Còn hàng", e => J.Dec(e, "balance") > 0), ("Hết hàng", e => J.Dec(e, "balance") <= 0)),
            new RangeCriterion("Giá vốn (đ)", e => J.Dec(e, "reference_cost"))
        ]);

    public static LookupSpec Suppliers => new(
        "Nhà cung cấp", "Mã, tên nhà cung cấp…",
        async (api, q) => (await LoadAll(api, Lookups.SuppliersUrl))
            .Where(e => !Has(q) || DataView.Fold(J.Str(e, "ten_nha_cung_cap") + " " + J.Str(e, "ma_nha_cung_cap")).Contains(DataView.Fold(q), StringComparison.Ordinal)).ToList(),
        [
            Col.Text("Mã NCC", "ma_nha_cung_cap", 80), Col.Text("Tên nhà cung cấp", "ten_nha_cung_cap", 180), Col.Text("Người liên hệ", "nguoi_lien_he", 100),
            Col.Text("Điện thoại", "so_dien_thoai", 90), Col.Text("Email", "email", 130), Col.Status("Trạng thái", "trang_thai", 80)
        ],
        () =>
        [
            new TextCriterion("Người liên hệ / SĐT", e => J.Str(e, "nguoi_lien_he"), e => J.Str(e, "so_dien_thoai")),
            new ChoiceCriterion("Trạng thái", ("Đang hợp tác", e => J.Str(e, "trang_thai") == "HOAT_DONG"), ("Tất cả", null))
        ]);

    public static LookupSpec RoomInvoices => new(
        "Hóa đơn tiền phòng", "Mã hóa đơn, mã booking, tên khách…",
        (api, q) => LoadPaged(api, "v1/app/invoices", q),
        [
            Col.Text("Mã hóa đơn", "invoice_code", 95), Col.Text("Booking", "booking_code", 80), Col.Text("Khách", "customer_name", 120),
            Col.Text("Phòng", "rooms", 55), Col.Time("Ngày lập", "issued_at", 85), Col.Money("Tổng", "total"), Col.Money("Đã thu", "paid", 70),
            Col.Money("Còn nợ", "due", 70), Col.Status("Trạng thái", "status", 95)
        ],
        () =>
        [
            new TextCriterion("Khách hàng", e => J.Str(e, "customer_name")),
            new TextCriterion("Phòng", e => J.Str(e, "rooms")),
            new ChoiceCriterion("Thanh toán", ("Tất cả", null), ("Còn nợ", e => J.Dec(e, "due") > 0), ("Đã thu đủ", e => J.Dec(e, "due") <= 0)),
            new RangeCriterion("Tổng tiền (đ)", e => J.Dec(e, "total")),
            new DateCriterion("Ngày lập", e => J.Time(e, "issued_at"))
        ]);

    public static LookupSpec ServiceInvoices => new(
        "Hóa đơn dịch vụ", "Mã hóa đơn, mã booking, tên khách…",
        (api, q) => LoadPaged(api, "v1/app/service-invoices", q),
        [
            Col.Text("Mã hóa đơn", "invoice_code", 95), Col.Text("Booking", "booking_code", 80), Col.Text("Khách", "customer_name", 120),
            Col.Text("Dịch vụ", "services", 140), Col.Time("Ngày lập", "issued_at", 85), Col.Money("Tổng", "total"), Col.Money("Đã thu", "paid", 70),
            Col.Money("Còn nợ", "due", 70), Col.Status("Trạng thái", "status", 95)
        ],
        () =>
        [
            new TextCriterion("Khách hàng", e => J.Str(e, "customer_name")),
            new TextCriterion("Dịch vụ", e => J.Str(e, "services")),
            new ChoiceCriterion("Thanh toán", ("Tất cả", null), ("Còn nợ", e => J.Dec(e, "due") > 0), ("Đã thu đủ", e => J.Dec(e, "due") <= 0)),
            new RangeCriterion("Tổng tiền (đ)", e => J.Dec(e, "total")),
            new DateCriterion("Ngày lập", e => J.Time(e, "issued_at"))
        ]);
}
