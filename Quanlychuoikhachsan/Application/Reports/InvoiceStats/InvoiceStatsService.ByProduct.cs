using Quanlychuoikhachsan.Application.Common;

namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class InvoiceStatsService
{
    /// <summary>
    /// [SP] Doanh thu theo sản phẩm: từng dịch vụ và từng loại phòng, theo năm (hoặc quý / tháng).
    /// Loại phòng tính từ dòng TIEN_PHONG của hóa đơn phòng (1 dòng = 1 đêm, đơn vị "đêm").
    /// </summary>
    public async Task<ProductStats> ByProductAsync(int fromYear, int toYear, CancellationToken ct, string groupBy = "year", int months = 0, PeriodOptions? options = null)
    {
        // [SP-B1] Kỳ thống kê (mặc định gộp theo năm)
        var scope = ReportPeriods.Resolve(fromYear, toYear, groupBy, months, options, "year", "quarter", "month");
        var labels = scope.Periods.ToDictionary(x => x.Key, x => x.Label);
        var order = scope.Periods.Select((p, i) => (p.Key, i)).ToDictionary(x => x.Key, x => x.i);

        // [SP-B2] Đọc dữ liệu (DAL): dòng hóa đơn dịch vụ, dòng tiền phòng
        var serviceLines = await data.LoadServiceLinesAsync(scope.Start, scope.End, ct);
        var roomLines = await data.LoadRoomLinesAsync(scope.Start, scope.End, ct);

        // [SP-B3] Nhóm: dịch vụ theo (kỳ, dịch vụ); loại phòng theo (kỳ, loại phòng)
        var services = serviceLines
            .Select(x => new { Local = HotelTime.Local(x.NgayLap), x.ServiceId, x.ServiceName, x.Unit, x.Quantity, x.Amount })
            .Where(x => scope.Keep(x.Local))
            .GroupBy(x => (Period: ReportPeriods.Key(x.Local, scope.GroupBy), Year: x.Local.Year, x.ServiceId, x.ServiceName, x.Unit))
            .Select(g => (g.Key.Period, Row: new ProductYearRow(
                g.Key.Year, ReportStatus.ProductService, g.Key.ServiceId, g.Key.ServiceName, g.Key.Unit,
                g.Sum(x => x.Quantity), g.Sum(x => x.Amount))));
        var rooms = roomLines
            .Select(x => new { Local = HotelTime.Local(x.NgayLap), x.RoomTypeId, x.RoomTypeName, x.Quantity, x.Amount })
            .Where(x => scope.Keep(x.Local))
            .GroupBy(x => (Period: ReportPeriods.Key(x.Local, scope.GroupBy), Year: x.Local.Year, x.RoomTypeId, x.RoomTypeName))
            .Select(g => (g.Key.Period, Row: new ProductYearRow(
                g.Key.Year, ReportStatus.ProductRoomType, g.Key.RoomTypeId, g.Key.RoomTypeName, "đêm",
                g.Sum(x => x.Quantity), g.Sum(x => x.Amount))));

        // [SP-B4] Ghép 2 danh sách, gắn nhãn kỳ, sắp xếp (kỳ mới trước -> loại -> tiền giảm dần); cộng tổng
        var rows = services.Concat(rooms)
            .Where(x => labels.ContainsKey(x.Period))
            .Select(x => x.Row with { Period = x.Period, Label = labels[x.Period] })
            .OrderByDescending(x => order[x.Period])
            .ThenBy(x => x.Kind)
            .ThenByDescending(x => x.Amount)
            .ToList();
        var serviceTotal = rows.Where(x => x.Kind == ReportStatus.ProductService).Sum(x => x.Amount);
        var roomTotal = rows.Where(x => x.Kind == ReportStatus.ProductRoomType).Sum(x => x.Amount);

        // [SP-B5] Trả kết quả
        var years = Enumerable.Range(scope.FromYear, scope.ToYear - scope.FromYear + 1).ToList();
        var periodLabels = scope.Periods.Select(x => x.Label).ToList();
        return new ProductStats(scope.FromYear, scope.ToYear, years, serviceTotal, roomTotal, rows,
            scope.GroupBy, periodLabels, scope.Months);
    }
}
