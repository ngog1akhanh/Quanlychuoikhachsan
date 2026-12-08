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

// Tab "Nhập – xuất – tồn". API: v1/reports/inventory, v1/reports/inventory/item, v1/reports/purchases.
public sealed partial class ReportsPage
{
    // =====================================================================
    // Nhập – xuất – tồn: trái = bảng mặt hàng + chi phí nhập theo NCC; phải = chi tiết mặt hàng đang chọn.
    private ReportView Inventory()
    {
        var r = new ReportView(2);
        // [KHO-G1] Bộ lọc (kỳ / ngày / lựa chọn riêng của tab)
        var f = AddPeriodFilter(r, 0);
        var warehouse = Inputs.Combo([]);
        warehouse.Width = 220;
        r.AddFilter(Inputs.Caption("Kho", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(warehouse);
        r.MoveActionsToEnd();
        warehouse.SelectionChangeCommitted += async (_, _) => await r.ReloadAsync();
        // [KHO-G2] Thẻ số (KPI) phía trên
        var items = r.Kpi("Mặt hàng", Glyph.Package, true);
        var below = r.Kpi("Dưới mức tối thiểu", Glyph.Warning);
        var received = r.Kpi("Tổng nhập trong kỳ", Glyph.ArrowIn);
        var issued = r.Kpi("Tổng xuất trong kỳ", Glyph.ArrowOut);
        // Tiền khách sạn chi ra để nhập hàng – tách khỏi doanh thu, không đi qua ca thu ngân.
        var cost = r.Kpi("Chi phí nhập hàng", Glyph.Card);
        // [KHO-G4] Bảng chi tiết
        var grid = r.Grid("Nhập – xuất – tồn theo mặt hàng (chọn một dòng để xem chi tiết)", 0, 0,
            ("Mặt hàng", 150, false), ("Nhập", 55, true), ("Xuất", 55, true), ("Tồn", 55, true), ("Cảnh báo", 70, false));
        r.SpanLastRows(2);
        var suppliers = r.Grid("Chi phí nhập theo nhà cung cấp (phiếu đã xác nhận trong kỳ)", 0, 2,
            ("Nhà cung cấp", 150, false), ("Số phiếu", 50, true), ("Tiền hàng", 80, true), ("Chiết khấu", 65, true), ("Thuế", 65, true), ("Tổng TT", 85, true));
        var info = r.Grid("Chi tiết mặt hàng", 1, 0, ("Chỉ tiêu", 110, false), ("Giá trị", 150, true));
        var moves = r.Grid("Giao dịch trong kỳ (50 gần nhất)", 1, 1, ("Thời gian", 95, false), ("Loại", 80, false), ("SL", 55, true), ("Tham chiếu", 100, false));
        var lots = r.Grid("Lô còn tồn", 1, 2, ("Mã lô", 90, false), ("Hạn dùng", 80, false), ("Còn lại", 60, true), ("Đơn giá nhập", 80, true));
        var ids = new List<long>();
        var version = 0;

        async Task ShowItemAsync()
        {
            if (r.IsDisposed || grid.CurrentRow is not { Index: var index } || index < 0 || index >= ids.Count) return;
            if (warehouse.SelectedItem is not Choice<long> w) return;
            var v = ++version;
            var (from, to) = f.Dates;
            try
            {
                var d = await Api.GetJsonAsync(ApiClient.Url("v1/reports/inventory/item", ("from", from), ("to", to), ("warehouseId", w.Value), ("itemId", ids[index])));
                if (r.IsDisposed || v != version) return;
                var unit = J.Str(d, "unit");
                string Q(string key) => $"{J.Qty(J.Dec(d, key))} {unit}".Trim();
                var need = J.Dec(d, "need_to_order");
                ReportView.SetTitle(info, $"Chi tiết: {J.Str(d, "ma_hang")} · {J.Str(d, "ten_hang")}");
                ReportView.Fill(info, [
                    ["Kho / ĐVT", $"{J.Str(d, "warehouse_name")} · {unit}"],
                    ["Tồn đầu kỳ", Q("opening")],
                    ["Nhập trong kỳ", Q("received")],
                    ["Xuất trong kỳ", Q("issued")],
                    ["Tồn cuối kỳ", Q("closing")],
                    ["Mức tối thiểu", Q("minimum") + (need > 0 ? $" · cần nhập {J.Qty(need)}" : "")],
                    ["Giá trị nhập", J.MoneyVnd(J.Dec(d, "purchase_value"))],
                    ["Nhà cung cấp", string.Join(", ", J.Items(d, "suppliers").Select(e => J.Str(e, "name"))) is { Length: > 0 } s ? s : "—"],
                    ["Số giao dịch", J.Qty(J.Int(d, "transaction_count"))]]);
                ReportView.Fill(moves, J.Items(d, "transactions").Select(e => new object?[]
                {
                    J.Time(e, "time") is { } t ? t.ToString("dd/MM/yy HH:mm") : "",
                    Labels.Of(J.Str(e, "type")), J.Qty(J.Dec(e, "quantity")), J.Str(e, "reference")
                }));
                ReportView.Fill(lots, J.Items(d, "lots").Select(e => new object?[]
                {
                    J.Str(e, "code"), J.Day(e, "expiry") is { } exp ? exp.ToString("dd/MM/yyyy") : "—",
                    J.Qty(J.Dec(e, "remaining")), J.Money(J.Dec(e, "unit_price"))
                }));
            }
            catch (ApiException ex) { if (!ex.IsUnauthorized && !r.IsDisposed) Ui.Error(r.FindForm(), ex.Message); }
        }
        grid.SelectionChanged += async (_, _) => await ShowItemAsync();

        // [KHO-G5] Tải dữ liệu khi bấm Xem: G5.1 gọi API → G5.2 đổ thẻ → G5.3 vẽ biểu đồ → G5.4 đổ bảng
        r.Loader = async () =>
        {
            if (!ValidRange(f)) return;
            if (warehouse.Items.Count == 0)
            {
                foreach (var (text, value) in await lookups.WarehousesAsync(false)) warehouse.Items.Add(new Choice<long>(text, value));
                if (r.IsDisposed) return;
                if (warehouse.Items.Count > 0) warehouse.SelectedIndex = 0;
            }
            if (warehouse.SelectedItem is not Choice<long> w) { Ui.Info(FindForm(), "Chưa có kho nào."); return; }
            // [KHO-G5.1] Gọi API (API → lớp BLL → lớp DAL)
            var rows = J.Items(await Report(f, "inventory", ("warehouseId", w.Value)));
            var purchases = await Report(f, "purchases", ("warehouseId", w.Value));
            if (r.IsDisposed) return;
            // [KHO-G5.2] Đổ số vào thẻ
            items.Value = rows.Count.ToString();
            below.Value = rows.Count(e => J.Bool(e, "below_minimum")).ToString();
            received.Value = J.Qty(rows.Sum(e => J.Dec(e, "received")));
            issued.Value = J.Qty(rows.Sum(e => J.Dec(e, "issued")));
            cost.Value = J.MoneyVnd(J.Dec(purchases, "total"));
            cost.Note = f.DateScope;
            var ordered = rows.OrderByDescending(e => J.Bool(e, "below_minimum")).ThenByDescending(e => J.Dec(e, "purchase_value")).ToList();
            ids.Clear();
            ids.AddRange(ordered.Select(e => J.Long(e, "item_id")));
            // [KHO-G5.4] Đổ bảng
            ReportView.Fill(grid, ordered.Select(e => new object?[]
            {
                $"{J.Str(e, "ma_hang")} · {J.Str(e, "ten_hang")}", J.Qty(J.Dec(e, "received")), J.Qty(J.Dec(e, "issued")),
                J.Qty(J.Dec(e, "closing")), J.Bool(e, "below_minimum") ? "⚠ Cần nhập" : ""
            }));
            var supplierRows = J.Items(purchases, "suppliers").Select(e => new object?[]
            {
                J.Str(e, "supplier_name"), J.Qty(J.Dec(e, "orders")), J.Money(J.Dec(e, "goods")), J.Money(J.Dec(e, "discount")),
                J.Money(J.Dec(e, "tax")), J.Money(J.Dec(e, "total"))
            }).ToList();
            // Dòng tổng = ô "Chi phí nhập hàng" → hai số kiểm tra chéo được.
            if (supplierRows.Count > 0)
                supplierRows.Add(["TỔNG CỘNG", J.Qty(J.Dec(purchases, "orders")), J.Money(J.Dec(purchases, "goods")), J.Money(J.Dec(purchases, "discount")),
                    J.Money(J.Dec(purchases, "tax")), J.Money(J.Dec(purchases, "total"))]);
            ReportView.Fill(suppliers, supplierRows);
            r.ExportTitle = $"Nhập – xuất – tồn kho {w.Text}, {f.DateScope}";
            await ShowItemAsync();
        };
        return r;
    }
}
