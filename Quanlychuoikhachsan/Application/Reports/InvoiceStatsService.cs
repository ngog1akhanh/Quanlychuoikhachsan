using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Reports;

// Thống kê hóa đơn (yêu cầu của giảng viên):
//  1. Tổng tiền hóa đơn theo tháng / quý / năm / các năm
//  2. Tổng tiền hóa đơn theo nhân viên lập, theo quý / năm
//  3. Doanh thu theo sản phẩm (dịch vụ + loại phòng) theo năm
//  4. Doanh thu – chi theo kỳ (chi = phiếu nhập hàng đã xác nhận + phiếu hoàn tiền đã chi cho khách)
// Cả 4 báo cáo dùng chung bộ chọn kỳ: N tháng gần nhất, hoặc từ năm … đến năm … gộp theo tháng / quý / năm.
// Quy ước:
//  - "Tổng tiền hóa đơn" = tong_tien của hóa đơn phòng + hóa đơn dịch vụ đã lập (bỏ NHAP và DA_HUY).
//  - Nhóm theo ngày lập tính bằng giờ Việt Nam (ngay_lap lưu UTC).

public sealed record InvoicePeriodRow(string Period, string Label, int Year, int InvoiceCount, decimal RoomTotal, decimal ServiceTotal, decimal Total);
public sealed record InvoicePeriodStats(string GroupBy, int FromYear, int ToYear, int InvoiceCount, decimal RoomTotal, decimal ServiceTotal, decimal Total, IReadOnlyList<InvoicePeriodRow> Periods,
    // 17/11: tổng tiền CHI và loại phòng có doanh thu cao nhất trong cùng khoảng thời gian.
    // 05/12: CHI = phiếu nhập hàng đã xác nhận + phiếu hoàn tiền đã chi (khớp tab Doanh thu).
    decimal ExpenseTotal = 0, string? TopRoomType = null, decimal TopRoomTypeRevenue = 0, int Months = 0);

public sealed record StaffPeriodRow(long? EmployeeId, string EmployeeCode, string EmployeeName, string Period, string Label, int InvoiceCount, decimal RoomTotal, decimal ServiceTotal, decimal Total);
public sealed record StaffTotalRow(long? EmployeeId, string EmployeeCode, string EmployeeName, int InvoiceCount, decimal Total,
    decimal RoomTotal = 0, decimal ServiceTotal = 0);
public sealed record StaffStats(string GroupBy, int FromYear, int ToYear, IReadOnlyList<string> Periods, IReadOnlyList<StaffTotalRow> Staff, IReadOnlyList<StaffPeriodRow> Rows,
    int Months = 0);

// Period/Label: kỳ gộp (tháng / quý / năm). Mặc định gộp theo năm nên Period = Label = năm như trước.
public sealed record ProductYearRow(int Year, string Kind, long ProductId, string Name, string Unit, decimal Quantity, decimal Amount,
    string Period = "", string Label = "");
public sealed record ProductStats(int FromYear, int ToYear, IReadOnlyList<int> Years, decimal ServiceTotal, decimal RoomTotal, IReadOnlyList<ProductYearRow> Rows,
    string GroupBy = "year", IReadOnlyList<string>? Periods = null, int Months = 0);

// Doanh thu & chi (tab "Doanh thu"):
//  - Thu: tổng tiền hóa đơn phòng + hóa đơn dịch vụ đã lập (giống "HĐ theo thời gian").
//  - Chi: phiếu nhập hàng đã xác nhận (theo ngày xác nhận) + phiếu hoàn tiền đã chi cho khách (THANH_CONG, theo thời gian hoàn).
public sealed record RevenuePeriodRow(string Period, string Label, int Year, decimal RoomRevenue, decimal ServiceRevenue, decimal Revenue, decimal Collected,
    decimal PurchaseExpense, decimal RefundExpense, decimal Expense, decimal Profit);
public sealed record RevenueStats(string GroupBy, int FromYear, int ToYear, int Months,
    decimal RoomRevenue, decimal ServiceRevenue, decimal Revenue, decimal Collected,
    decimal PurchaseExpense, int PurchaseCount, decimal RefundExpense, int RefundCount, decimal Expense, decimal Profit,
    IReadOnlyList<RevenuePeriodRow> Periods);

/// <summary>
/// Tuỳ chọn kỳ (26/11):
///  - FromDate/ToDate: khoảng ngày tự chọn (bỏ qua fromYear/toYear/months), tối đa 10 năm.
///  - IncludeCurrent = false: bỏ kỳ đang chạy (tháng/quý/năm hiện tại chưa kết thúc) để không bị "cột thấp" cuối biểu đồ.
///  - SameSpan (chỉ khi gộp theo năm): so sánh cùng kỳ – mỗi năm chỉ tính từ 1/1 đến cùng ngày/tháng của hôm qua.
/// </summary>
public sealed record PeriodOptions(DateOnly? FromDate = null, DateOnly? ToDate = null, bool IncludeCurrent = true, bool SameSpan = false);

public interface IInvoiceStatsService
{
    /// <param name="months">&gt; 0: chỉ xem N tháng gần nhất (tính đến tháng hiện tại), bỏ qua fromYear/toYear.</param>
    Task<InvoicePeriodStats> ByPeriodAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null);
    Task<StaffStats> ByStaffAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null);
    Task<ProductStats> ByProductAsync(int fromYear, int toYear, CancellationToken ct, string groupBy = "year", int months = 0, PeriodOptions? options = null);
    Task<RevenueStats> RevenueAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null);
}

public sealed class InvoiceStatsService(HotelDbContext db) : IInvoiceStatsService
{
    private const int MaxYears = 10;

    // Một hóa đơn (phòng hoặc dịch vụ) đã quy về giờ VN
    private sealed record Inv(DateTime Local, decimal Total, long? EmployeeId, bool IsRoom);

    /// <summary>Khoảng thống kê đã chuẩn hóa: dùng chung cho mọi báo cáo theo kỳ.</summary>
    private sealed record Scope(string GroupBy, int FromYear, int ToYear, int Months, DateTime Start, DateTime End, IReadOnlyList<(string Key, string Label, int Year)> Periods)
    {
        /// <summary>So sánh cùng kỳ: chỉ giữ ngày (giờ VN) có ngày/tháng trước hôm nay. null = giữ tất cả.</summary>
        public (int Month, int Day)? SpanLimit { get; init; }
        public bool Keep(DateTime local) => SpanLimit is not { } l || local.Month < l.Month || (local.Month == l.Month && local.Day < l.Day);
    }

    /// <summary>
    /// months &gt; 0: N tháng gần nhất (tháng hiện tại là tháng cuối), luôn gộp theo tháng.
    /// months = 0: từ năm … đến năm …, gộp theo groupBy.
    /// </summary>
    private static Scope Resolve(int fromYear, int toYear, string groupBy, int months, PeriodOptions? options, params string[] allowed)
    {
        groupBy = Normalize(groupBy, allowed);
        options ??= new PeriodOptions();
        var today = HotelTime.Local(DateTime.UtcNow).Date;

        // 1) Khoảng ngày tự chọn: giữ nguyên khoảng người dùng chọn (không cắt kỳ hiện tại).
        if (options.FromDate is { } fd && options.ToDate is { } td)
        {
            if (td < fd) throw new InvalidArgumentException("Ngày kết thúc phải sau ngày bắt đầu.");
            if (td.DayNumber - fd.DayNumber > MaxYears * 366) throw new InvalidArgumentException($"Chỉ thống kê tối đa {MaxYears} năm.");
            var startL = fd.ToDateTime(TimeOnly.MinValue); var endL = td.AddDays(1).ToDateTime(TimeOnly.MinValue);
            var list = new List<(string Key, string Label, int Year)>();
            for (var p = PeriodStart(startL, groupBy); p < endL; p = NextPeriod(p, groupBy)) list.Add(Describe(p, groupBy));
            return new Scope(groupBy, fd.Year, td.Year, 0, HotelTime.ToUtc(startL), HotelTime.ToUtc(endL), list);
        }

        if (months < 0 || months > 120) throw new InvalidArgumentException("Số tháng phải từ 1 đến 120.");
        // 2) N tháng gần nhất: bỏ kỳ hiện tại thì lùi 1 tháng (= N tháng đã kết thúc).
        if (months > 0)
        {
            var last = new DateTime(today.Year, today.Month, 1);
            if (!options.IncludeCurrent) last = last.AddMonths(-1);
            var first = last.AddMonths(1 - months);
            var periods = Enumerable.Range(0, months).Select(i => first.AddMonths(i)).Select(m => Describe(m, "month")).ToList();
            return new Scope("month", first.Year, last.Year, months, HotelTime.ToUtc(first), HotelTime.ToUtc(last.AddMonths(1)), periods);
        }

        // 3) Từ năm … đến năm …
        var (start, end) = Range(fromYear, toYear);
        var all = AllPeriods(fromYear, toYear, groupBy).ToList();
        if (options.SameSpan && groupBy == "year")
            // So sánh cùng kỳ: mọi năm cắt ở cùng ngày/tháng (hôm qua) nên năm hiện tại vẫn được giữ.
            return new Scope(groupBy, fromYear, toYear, 0, start, end, all) { SpanLimit = (today.Month, today.Day) };
        if (!options.IncludeCurrent)
        {
            var idx = all.FindIndex(x => x.Key == Key(today, groupBy));
            if (idx > 0)
            {
                all = all.Take(idx).ToList();
                end = HotelTime.ToUtc(PeriodStart(today, groupBy));
            }
        }
        return new Scope(groupBy, fromYear, toYear, 0, start, end, all);
    }

    private static DateTime PeriodStart(DateTime d, string groupBy) => groupBy switch
    {
        "month" => new DateTime(d.Year, d.Month, 1),
        "quarter" => new DateTime(d.Year, (d.Month - 1) / 3 * 3 + 1, 1),
        _ => new DateTime(d.Year, 1, 1)
    };
    private static DateTime NextPeriod(DateTime p, string groupBy) => groupBy switch { "month" => p.AddMonths(1), "quarter" => p.AddMonths(3), _ => p.AddYears(1) };
    private static (string Key, string Label, int Year) Describe(DateTime p, string groupBy) => groupBy switch
    {
        "month" => ($"{p.Year}-{p.Month:00}", $"{p.Month:00}/{p.Year}", p.Year),
        "quarter" => ($"{p.Year}-Q{(p.Month - 1) / 3 + 1}", $"Q{(p.Month - 1) / 3 + 1}/{p.Year}", p.Year),
        _ => (p.Year.ToString(), p.Year.ToString(), p.Year)
    };

    public async Task<InvoicePeriodStats> ByPeriodAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        var scope = Resolve(fromYear, toYear, groupBy, months, options, "month", "quarter", "year");
        DateTime start = scope.Start, end = scope.End;
        var invoices = (await LoadInvoicesAsync(start, end, ct)).Where(x => scope.Keep(x.Local)).ToList();
        var groups = invoices.ToLookup(x => Key(x.Local, scope.GroupBy));
        var periods = scope.Periods.Select(p =>
        {
            var g = groups[p.Key].ToList();
            var room = g.Where(x => x.IsRoom).Sum(x => x.Total);
            var service = g.Where(x => !x.IsRoom).Sum(x => x.Total);
            return new InvoicePeriodRow(p.Key, p.Label, p.Year, g.Count, room, service, room + service);
        }).ToList();
        var expense = (await db.PhieuNhaps.AsNoTracking()
            .Where(x => x.TrangThai == "DA_XAC_NHAN" && x.XacNhanLuc >= start && x.XacNhanLuc < end)
            .Select(x => new { x.XacNhanLuc, x.TongThanhToan }).ToListAsync(ct))
            .Where(x => scope.Keep(HotelTime.Local(x.XacNhanLuc!.Value))).Sum(x => x.TongThanhToan);
        // 05/12 (R-02): "Tổng tiền chi" dùng CÙNG cách tính với tab Doanh thu = phiếu nhập hàng + phiếu hoàn tiền đã chi cho khách.
        expense += (await db.Set<PhieuHoanTien>().AsNoTracking()
            .Where(x => x.TrangThai == "THANH_CONG" && x.ThoiGianHoan >= start && x.ThoiGianHoan < end)
            .Select(x => new { x.ThoiGianHoan, x.SoTien }).ToListAsync(ct))
            .Where(x => scope.Keep(HotelTime.Local(x.ThoiGianHoan))).Sum(x => x.SoTien);
        // 05/12 (R-03): loại phòng doanh thu cao nhất cũng áp dụng "so sánh cùng kỳ" như các số khác trên màn hình.
        var roomLines = await (
            from line in db.ChiTietHoaDonPhongs
            join inv in db.HoaDonPhongs on line.HoaDonPhongId equals inv.Id
            join detail in db.ChiTietDatPhongs on line.ChiTietDatPhongId equals (long?)detail.Id
            join room in db.Phongs on detail.PhongId equals room.Id
            join type in db.LoaiPhongs on room.LoaiPhongId equals type.Id
            where line.LoaiDong == "TIEN_PHONG" && inv.TrangThai != "NHAP" && inv.TrangThai != "DA_HUY" && inv.NgayLap >= start && inv.NgayLap < end
            group line by new { type.TenLoaiPhong, inv.NgayLap } into g
            select new { Name = g.Key.TenLoaiPhong, g.Key.NgayLap, Amount = g.Sum(x => x.ThanhTien) }).AsNoTracking().ToListAsync(ct);
        var best = roomLines.Where(x => scope.Keep(HotelTime.Local(x.NgayLap)))
            .GroupBy(x => x.Name).Select(g => new { Name = g.Key, Amount = g.Sum(x => x.Amount) })
            .OrderByDescending(x => x.Amount).FirstOrDefault();
        return new InvoicePeriodStats(scope.GroupBy, scope.FromYear, scope.ToYear, invoices.Count,
            periods.Sum(x => x.RoomTotal), periods.Sum(x => x.ServiceTotal), periods.Sum(x => x.Total), periods,
            expense, best?.Name, best?.Amount ?? 0, scope.Months);
    }

    public async Task<StaffStats> ByStaffAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        // C3: thêm gộp theo tháng. Báo cáo tính theo người LẬP hóa đơn nên chỉ hiện nhân viên có lập hóa đơn trong kỳ.
        var scope = Resolve(fromYear, toYear, groupBy, months, options, "quarter", "month", "year");
        var invoices = (await LoadInvoicesAsync(scope.Start, scope.End, ct)).Where(x => scope.Keep(x.Local)).ToList();
        var staff = await db.NhanViens.AsNoTracking().Select(x => new { x.Id, x.MaNhanVien, x.HoTen }).ToDictionaryAsync(x => x.Id, ct);
        (string Code, string Name) Who(long? id) => id is { } v && staff.TryGetValue(v, out var s) ? (s.MaNhanVien, s.HoTen) : ("—", "Không xác định (hệ thống/website)");

        var labels = scope.Periods.ToDictionary(x => x.Key, x => x.Label);
        var order = scope.Periods.Select((p, i) => (p.Key, i)).ToDictionary(x => x.Key, x => x.i);

        var rows = invoices.GroupBy(x => (x.EmployeeId, Period: Key(x.Local, scope.GroupBy)))
            .Where(g => labels.ContainsKey(g.Key.Period))
            .Select(g =>
            {
                var (code, name) = Who(g.Key.EmployeeId);
                var room = g.Where(x => x.IsRoom).Sum(x => x.Total);
                var service = g.Where(x => !x.IsRoom).Sum(x => x.Total);
                return new StaffPeriodRow(g.Key.EmployeeId, code, name, g.Key.Period, labels[g.Key.Period], g.Count(), room, service, room + service);
            })
            .OrderBy(x => order[x.Period]).ThenByDescending(x => x.Total)
            .ToList();
        var totals = rows.GroupBy(x => x.EmployeeId)
            .Select(g => new StaffTotalRow(g.Key, g.First().EmployeeCode, g.First().EmployeeName, g.Sum(x => x.InvoiceCount), g.Sum(x => x.Total),
                g.Sum(x => x.RoomTotal), g.Sum(x => x.ServiceTotal)))
            .OrderByDescending(x => x.Total).ToList();
        return new StaffStats(scope.GroupBy, scope.FromYear, scope.ToYear, scope.Periods.Select(x => x.Label).ToList(), totals, rows, scope.Months);
    }

    public async Task<ProductStats> ByProductAsync(int fromYear, int toYear, CancellationToken ct, string groupBy = "year", int months = 0, PeriodOptions? options = null)
    {
        var scope = Resolve(fromYear, toYear, groupBy, months, options, "year", "quarter", "month");
        DateTime start = scope.Start, end = scope.End;
        var labels = scope.Periods.ToDictionary(x => x.Key, x => x.Label);
        var order = scope.Periods.Select((p, i) => (p.Key, i)).ToDictionary(x => x.Key, x => x.i);

        // Dịch vụ: dòng hóa đơn dịch vụ -> lần sử dụng -> danh mục dịch vụ
        var serviceLines = await (
            from line in db.Set<ChiTietHoaDonDichVu>()
            join inv in db.Set<HoaDonDichVu>() on line.HoaDonDichVuId equals inv.Id
            join use in db.Set<SuDungDichVu>() on line.SuDungDichVuId equals use.Id
            join svc in db.Set<DichVu>() on use.DichVuId equals svc.Id
            where inv.TrangThai != "NHAP" && inv.TrangThai != "DA_HUY" && inv.NgayLap >= start && inv.NgayLap < end
            select new { inv.NgayLap, svc.Id, svc.TenDichVu, svc.DonViTinh, use.SoLuong, line.ThanhTien }).AsNoTracking().ToListAsync(ct);

        // Loại phòng: dòng TIEN_PHONG của hóa đơn phòng -> chi tiết đặt phòng -> phòng -> loại phòng (1 dòng = 1 đêm)
        var roomLines = await (
            from line in db.ChiTietHoaDonPhongs
            join inv in db.HoaDonPhongs on line.HoaDonPhongId equals inv.Id
            join detail in db.ChiTietDatPhongs on line.ChiTietDatPhongId equals (long?)detail.Id
            join room in db.Phongs on detail.PhongId equals room.Id
            join type in db.LoaiPhongs on room.LoaiPhongId equals type.Id
            where line.LoaiDong == "TIEN_PHONG" && inv.TrangThai != "NHAP" && inv.TrangThai != "DA_HUY" && inv.NgayLap >= start && inv.NgayLap < end
            select new { inv.NgayLap, type.Id, type.TenLoaiPhong, line.SoLuong, line.ThanhTien }).AsNoTracking().ToListAsync(ct);

        var services = serviceLines
            .Select(x => new { Local = HotelTime.Local(x.NgayLap), x.Id, x.TenDichVu, x.DonViTinh, x.SoLuong, x.ThanhTien })
            .Where(x => scope.Keep(x.Local))
            .GroupBy(x => (Period: Key(x.Local, scope.GroupBy), Year: x.Local.Year, x.Id, x.TenDichVu, x.DonViTinh))
            .Select(g => (g.Key.Period, Row: new ProductYearRow(g.Key.Year, "DICH_VU", g.Key.Id, g.Key.TenDichVu, g.Key.DonViTinh, g.Sum(x => x.SoLuong), g.Sum(x => x.ThanhTien))));
        var rooms = roomLines
            .Select(x => new { Local = HotelTime.Local(x.NgayLap), x.Id, x.TenLoaiPhong, x.SoLuong, x.ThanhTien })
            .Where(x => scope.Keep(x.Local))
            .GroupBy(x => (Period: Key(x.Local, scope.GroupBy), Year: x.Local.Year, x.Id, x.TenLoaiPhong))
            .Select(g => (g.Key.Period, Row: new ProductYearRow(g.Key.Year, "LOAI_PHONG", g.Key.Id, g.Key.TenLoaiPhong, "đêm", g.Sum(x => x.SoLuong), g.Sum(x => x.ThanhTien))));
        var rows = services.Concat(rooms)
            .Where(x => labels.ContainsKey(x.Period))
            .Select(x => x.Row with { Period = x.Period, Label = labels[x.Period] })
            .OrderByDescending(x => order[x.Period]).ThenBy(x => x.Kind).ThenByDescending(x => x.Amount).ToList();
        return new ProductStats(scope.FromYear, scope.ToYear, Enumerable.Range(scope.FromYear, scope.ToYear - scope.FromYear + 1).ToList(),
            rows.Where(x => x.Kind == "DICH_VU").Sum(x => x.Amount), rows.Where(x => x.Kind == "LOAI_PHONG").Sum(x => x.Amount), rows,
            scope.GroupBy, scope.Periods.Select(x => x.Label).ToList(), scope.Months);
    }

    public async Task<RevenueStats> RevenueAsync(int fromYear, int toYear, string groupBy, CancellationToken ct, int months = 0, PeriodOptions? options = null)
    {
        var scope = Resolve(fromYear, toYear, groupBy, months, options, "month", "quarter", "year");
        DateTime start = scope.Start, end = scope.End;
        var invoices = (await LoadInvoicesAsync(start, end, ct)).Where(x => scope.Keep(x.Local)).ToList();

        // Tiền thực thu (thanh toán thành công) – để đối chiếu với doanh thu theo hóa đơn.
        var roomPaid = await db.ThanhToanHoaDonPhongs.AsNoTracking()
            .Where(x => x.TrangThai == "THANH_CONG" && x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end)
            .Select(x => new { x.ThoiGianThanhToan, x.SoTien }).ToListAsync(ct);
        var servicePaid = await db.Set<ThanhToanDichVu>().AsNoTracking()
            .Where(x => x.TrangThai == "THANH_CONG" && x.ThoiGianThanhToan >= start && x.ThoiGianThanhToan < end)
            .Select(x => new { x.ThoiGianThanhToan, x.SoTien }).ToListAsync(ct);
        var collected = roomPaid.Select(x => (Local: HotelTime.Local(x.ThoiGianThanhToan), x.SoTien))
            .Concat(servicePaid.Select(x => (Local: HotelTime.Local(x.ThoiGianThanhToan), x.SoTien)))
            .Where(x => scope.Keep(x.Local))
            .ToLookup(x => Key(x.Local, scope.GroupBy), x => x.SoTien);

        // Chi 1: phiếu nhập hàng đã xác nhận (tiền trả nhà cung cấp).
        var purchases = await db.PhieuNhaps.AsNoTracking()
            .Where(x => x.TrangThai == "DA_XAC_NHAN" && x.XacNhanLuc >= start && x.XacNhanLuc < end)
            .Select(x => new { x.XacNhanLuc, x.TongThanhToan }).ToListAsync(ct);
        purchases = purchases.Where(x => scope.Keep(HotelTime.Local(x.XacNhanLuc!.Value))).ToList();
        var purchaseBy = purchases.ToLookup(x => Key(HotelTime.Local(x.XacNhanLuc!.Value), scope.GroupBy), x => x.TongThanhToan);

        // Chi 2: phiếu hoàn tiền đã chi trả cho khách (hoàn cọc, hoàn thanh toán hóa đơn phòng / dịch vụ).
        var refunds = await db.Set<PhieuHoanTien>().AsNoTracking()
            .Where(x => x.TrangThai == "THANH_CONG" && x.ThoiGianHoan >= start && x.ThoiGianHoan < end)
            .Select(x => new { x.ThoiGianHoan, x.SoTien }).ToListAsync(ct);
        refunds = refunds.Where(x => scope.Keep(HotelTime.Local(x.ThoiGianHoan))).ToList();
        var refundBy = refunds.ToLookup(x => Key(HotelTime.Local(x.ThoiGianHoan), scope.GroupBy), x => x.SoTien);

        var invoiceBy = invoices.ToLookup(x => Key(x.Local, scope.GroupBy));
        var periods = scope.Periods.Select(p =>
        {
            var g = invoiceBy[p.Key].ToList();
            var room = g.Where(x => x.IsRoom).Sum(x => x.Total);
            var service = g.Where(x => !x.IsRoom).Sum(x => x.Total);
            var purchase = purchaseBy[p.Key].Sum();
            var refund = refundBy[p.Key].Sum();
            return new RevenuePeriodRow(p.Key, p.Label, p.Year, room, service, room + service, collected[p.Key].Sum(),
                purchase, refund, purchase + refund, room + service - purchase - refund);
        }).ToList();

        decimal Total(Func<RevenuePeriodRow, decimal> f) => periods.Sum(f);
        return new RevenueStats(scope.GroupBy, scope.FromYear, scope.ToYear, scope.Months,
            Total(x => x.RoomRevenue), Total(x => x.ServiceRevenue), Total(x => x.Revenue), Total(x => x.Collected),
            Total(x => x.PurchaseExpense), purchases.Count, Total(x => x.RefundExpense), refunds.Count, Total(x => x.Expense), Total(x => x.Profit),
            periods);
    }

    // ------------------------------------------------------------------
    private async Task<List<Inv>> LoadInvoicesAsync(DateTime start, DateTime end, CancellationToken ct)
    {
        var rooms = await db.HoaDonPhongs.AsNoTracking()
            .Where(x => x.TrangThai != "NHAP" && x.TrangThai != "DA_HUY" && x.NgayLap >= start && x.NgayLap < end)
            .Select(x => new { x.NgayLap, x.TongTien, x.NhanVienLapId }).ToListAsync(ct);
        var services = await db.Set<HoaDonDichVu>().AsNoTracking()
            .Where(x => x.TrangThai != "NHAP" && x.TrangThai != "DA_HUY" && x.NgayLap >= start && x.NgayLap < end)
            .Select(x => new { x.NgayLap, x.TongTien, x.NhanVienLapId }).ToListAsync(ct);
        return rooms.Select(x => new Inv(HotelTime.Local(x.NgayLap), x.TongTien, x.NhanVienLapId, true))
            .Concat(services.Select(x => new Inv(HotelTime.Local(x.NgayLap), x.TongTien, x.NhanVienLapId, false)))
            .ToList();
    }

    /// <summary>Khoảng UTC tương ứng 00:00 ngày 1/1/fromYear đến 00:00 ngày 1/1/(toYear+1) giờ VN.</summary>
    private static (DateTime Start, DateTime End) Range(int fromYear, int toYear)
    {
        if (fromYear < 2000 || toYear > 2100) throw new InvalidArgumentException("Năm thống kê phải trong khoảng 2000–2100.");
        if (toYear < fromYear) throw new InvalidArgumentException("Năm kết thúc phải lớn hơn hoặc bằng năm bắt đầu.");
        if (toYear - fromYear + 1 > MaxYears) throw new InvalidArgumentException($"Chỉ thống kê tối đa {MaxYears} năm.");
        return (HotelTime.ToUtc(new DateTime(fromYear, 1, 1)), HotelTime.ToUtc(new DateTime(toYear + 1, 1, 1)));
    }

    private static string Normalize(string? value, params string[] allowed)
    {
        var v = (value ?? allowed[0]).Trim().ToLowerInvariant();
        return allowed.Contains(v) ? v : throw new InvalidArgumentException($"group_by phải là một trong: {string.Join(", ", allowed)}.");
    }

    private static string Key(DateTime local, string groupBy) => groupBy switch
    {
        "month" => $"{local.Year}-{local.Month:00}",
        "quarter" => $"{local.Year}-Q{(local.Month - 1) / 3 + 1}",
        _ => local.Year.ToString()
    };

    /// <summary>Mọi kỳ trong khoảng năm (kể cả kỳ không có hóa đơn) để biểu đồ liền mạch.</summary>
    private static IEnumerable<(string Key, string Label, int Year)> AllPeriods(int fromYear, int toYear, string groupBy)
    {
        for (var y = fromYear; y <= toYear; y++)
        {
            if (groupBy == "month") for (var m = 1; m <= 12; m++) yield return ($"{y}-{m:00}", $"{m:00}/{y}", y);
            else if (groupBy == "quarter") for (var q = 1; q <= 4; q++) yield return ($"{y}-Q{q}", $"Q{q}/{y}", y);
            else yield return (y.ToString(), y.ToString(), y);
        }
    }
}
