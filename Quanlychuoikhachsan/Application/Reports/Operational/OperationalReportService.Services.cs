namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>
    /// [DV] Doanh thu từng dịch vụ: các lượt sử dụng đã phục vụ xong trong kỳ, sắp xếp theo thành tiền giảm dần.
    /// Bỏ lượt dùng thuộc hóa đơn dịch vụ đã hủy – khớp với báo cáo doanh thu (cũng loại hóa đơn DA_HUY).
    /// </summary>
    public async Task<IReadOnlyList<ServiceUsageRow>> ServicesAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        // [DV-B1] Khoảng ngày -> UTC
        var (start, end) = UtcRange(from, to);

        // [DV-B2] Đọc dữ liệu (DAL): lượt dùng dịch vụ đã cộng theo dịch vụ, tiền giảm dần
        var rows = await data.LoadServiceUsageAsync(start, end, ct);

        // [DV-B3] (DAL đã nhóm theo dịch vụ)  [DV-B4] (không cần tính thêm)

        // [DV-B5] Trả kết quả
        return rows.Select(x => new ServiceUsageRow(x.ServiceId, x.Name, x.Requests, x.Quantity, x.Amount)).ToList();
    }
}
