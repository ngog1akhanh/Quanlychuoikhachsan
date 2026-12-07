using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Infrastructure.Persistence;
using Quanlychuoikhachsan.Infrastructure.Persistence.Reports;

namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>
/// LỚP NGHIỆP VỤ (BLL) của 4 thống kê hóa đơn. Class chia nhiều file (partial), mỗi file một thống kê:
///  - InvoiceStatsService.cs          : phần dùng chung (file này)
///  - InvoiceStatsService.ByPeriod.cs : [HD] hóa đơn theo thời gian
///  - InvoiceStatsService.ByStaff.cs  : [NV] hóa đơn theo nhân viên
///  - InvoiceStatsService.ByCustomer.cs: [KH] hóa đơn theo khách hàng
///  - InvoiceStatsService.ByProduct.cs: [SP] doanh thu theo sản phẩm
///  - InvoiceStatsService.Revenue.cs  : [DT] doanh thu – chi
/// Mọi hàm viết theo KHUÔN 5 BƯỚC: B1 kỳ → B2 đọc dữ liệu (DAL) → B3 nhóm theo kỳ → B4 tính → B5 trả kết quả.
/// Đọc database: chỉ qua <see cref="InvoiceStatsRepository"/> (lớp DAL), biến <c>data</c>.
/// Quy ước: "Tổng tiền hóa đơn" = tong_tien của hóa đơn phòng + dịch vụ đã lập (bỏ NHAP, DA_HUY); nhóm theo giờ Việt Nam.
/// </summary>
public sealed partial class InvoiceStatsService(HotelDbContext db) : IInvoiceStatsService
{
    /// <summary>Lớp dữ liệu (DAL): mọi truy vấn database của thống kê hóa đơn.</summary>
    private readonly InvoiceStatsRepository data = new(db);

    /// <summary>Một hóa đơn (phòng hoặc dịch vụ) đã đổi sang giờ Việt Nam.</summary>
    /// <param name="Local">Ngày lập (giờ Việt Nam).</param>
    /// <param name="Total">Tổng tiền hóa đơn.</param>
    /// <param name="EmployeeId">Nhân viên lập (null = hệ thống / website).</param>
    /// <param name="IsRoom">true = hóa đơn phòng, false = hóa đơn dịch vụ.</param>
    private sealed record InvoiceItem(DateTime Local, decimal Total, long? EmployeeId, bool IsRoom);

    /// <summary>[CHUNG] Hóa đơn phòng + dịch vụ trong kỳ, đổi sang giờ Việt Nam, chỉ giữ ngày thuộc kỳ.</summary>
    private async Task<List<InvoiceItem>> LoadInvoicesAsync(ReportScope scope, CancellationToken ct)
    {
        var rooms = await data.LoadRoomInvoicesAsync(scope.Start, scope.End, ct);
        var services = await data.LoadServiceInvoicesAsync(scope.Start, scope.End, ct);
        return rooms.Select(x => new InvoiceItem(HotelTime.Local(x.NgayLap), x.TongTien, x.NhanVienLapId, true))
            .Concat(services.Select(x => new InvoiceItem(HotelTime.Local(x.NgayLap), x.TongTien, x.NhanVienLapId, false)))
            .Where(x => scope.Keep(x.Local))
            .ToList();
    }

    /// <summary>[CHUNG] Đổi các khoản tiền (giờ UTC) sang giờ Việt Nam và chỉ giữ ngày thuộc kỳ.</summary>
    private static List<(DateTime Local, decimal Amount)> InScope(IEnumerable<MoneyRow> rows, ReportScope scope)
        => rows.Select(x => (Local: HotelTime.Local(x.Time), x.Amount))
            .Where(x => scope.Keep(x.Local))
            .ToList();
}
