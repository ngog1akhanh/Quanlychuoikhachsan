namespace Quanlychuoikhachsan.Application.Reports;

public sealed partial class OperationalReportService
{
    /// <summary>[KH] Báo cáo khách hàng: số khách, khách quay lại, đánh giá, khách nước ngoài, voucher bồi thường, top 5 chi tiêu.</summary>
    public async Task<CustomerReport> CustomersAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        // [KH-B1] Khoảng ngày -> UTC
        var (start, end) = UtcRange(from, to);

        // [KH-B2] Đọc dữ liệu (DAL)
        var customerIds = await data.LoadStayingCustomerIdsAsync(start, end, ct);           // khách có lượt ở trong kỳ
        var returning = await data.CountReturningAsync(customerIds, start, ct);             // đã từng trả phòng trước kỳ
        var ratings = await data.LoadRatingsAsync(start, end, ct);                          // điểm đánh giá
        var foreign = await data.CountForeignCustomersAsync(start, end, ct);                // khách nước ngoài
        var compensation = await data.CountCompensationVouchersAsync(start, end, ct);       // voucher bồi thường
        var newProfiles = await data.CountNewProfilesAsync(start, end, ct);                 // hồ sơ tạo mới
        var spends = (await data.LoadRoomSpendAsync(start, end, ct))
            .Concat(await data.LoadServiceSpendAsync(start, end, ct));                       // tiền hóa đơn theo khách

        // [KH-B3] Nhóm tiền chi tiêu theo khách, lấy 5 khách cao nhất
        var top = spends
            .GroupBy(x => x.CustomerId)
            .Select(g => new { CustomerId = g.Key, Bookings = g.Select(x => x.BookingId).Distinct().Count(), Amount = g.Sum(x => x.Amount) })
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToList();
        var names = await data.LoadCustomerNamesAsync(top.Select(x => x.CustomerId).ToList(), ct);
        var topSpenders = top.Select(x =>
        {
            var found = names.TryGetValue(x.CustomerId, out var n);
            return new TopSpenderRow(x.CustomerId, found ? n.Code : "", found ? n.Name : $"KH #{x.CustomerId}", x.Bookings, x.Amount);
        }).ToList();

        // [KH-B4] Tính: khách lần đầu, điểm trung bình, số đánh giá thấp (≤ 3)
        var firstTime = customerIds.Count - returning;
        var average = ratings.Count == 0 ? 0 : ratings.Average();
        var lowRatings = ratings.Count(x => x <= 3);

        // [KH-B5] Trả kết quả
        return new CustomerReport(
            Guests: customerIds.Count,
            Returning: returning,
            FirstTime: firstTime,
            NewProfiles: newProfiles,
            Reviews: ratings.Count,
            AverageRating: average,
            Foreign: foreign,
            LowRatings: lowRatings,
            CompensationVouchers: compensation,
            TopSpenders: topSpenders);
    }
}
