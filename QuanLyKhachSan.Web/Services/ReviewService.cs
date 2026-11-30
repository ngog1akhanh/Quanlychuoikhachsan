using QuanLyKhachSan.Web.Models.Review;

namespace QuanLyKhachSan.Web.Services;

/// <summary>Đánh giá sau lưu trú (chỉ booking đã trả phòng, mỗi booking một đánh giá).</summary>
public sealed class ReviewService
{
    private readonly ApiClient _api;

    public ReviewService(ApiClient api) => _api = api;

    // API trả thẳng bản ghi danh_gia nên tên trường là tiếng Việt (snake_case).
    private sealed record ReviewRow(long Id, long DatPhongId, byte DiemTong, byte? DiemPhong, byte? DiemDichVu,
        string? NoiDung, DateTime NgayDanhGia, string? PhanHoiKhachSan);
    private sealed record ReviewPage(List<ReviewRow>? Items);

    private static ReviewResponse Map(ReviewRow r) => new(
        r.Id, r.DatPhongId, (int)r.DiemTong, (int?)r.DiemPhong, (int?)r.DiemDichVu,
        r.NoiDung, r.NgayDanhGia, r.PhanHoiKhachSan);

    /// <summary>POST /v1/reviews</summary>
    public async Task<ReviewResponse> CreateAsync(CreateReviewRequest r)
    {
        if (_api.UseMock)
        {
            await Task.Delay(400);
            lock (MockData.Reviews)
            {
                if (MockData.Reviews.Any(x => x.BookingId == r.BookingId))
                    throw new ApiException("Mỗi booking chỉ được đánh giá một lần.");
                var review = new ReviewResponse(MockData.Reviews.Count + 1, r.BookingId, r.OverallScore,
                    r.RoomScore, r.ServiceScore, r.Content, DateTime.UtcNow, null);
                MockData.Reviews.Add(review);
                return review;
            }
        }

        var row = await _api.PostAsync<ReviewRow>("v1/reviews", new
        {
            booking_id = r.BookingId,
            rating = r.OverallScore,
            room_rating = r.RoomScore,
            service_rating = r.ServiceScore,
            content = r.Content
        });
        return Map(row);
    }

    private sealed record PublicRow(long Id, byte Rating, byte? RoomRating, byte? ServiceRating, string? Content, DateTime CreatedAt,
        string? Reply, string? CustomerName, string? RoomTypes);
    private sealed record PublicRows(List<PublicRow>? Items, int Total, double Average);

    /// <summary>GET /v1/reviews (công khai) – đánh giá đang hiển thị, mới nhất trước.</summary>
    public async Task<PublicReviewPage> GetPublicAsync(int page = 1, int pageSize = 10, CancellationToken ct = default)
    {
        if (_api.UseMock)
        {
            await Task.Delay(100, ct);
            List<ReviewResponse> mine;
            lock (MockData.Reviews) mine = MockData.Reviews.OrderByDescending(x => x.CreatedAt).ToList();
            var items = mine.Skip((page - 1) * pageSize).Take(pageSize)
                .Select(r => new PublicReview(r.Id, r.OverallScore, r.RoomScore, r.ServiceScore, r.Content, r.CreatedAt, r.HotelReply, "Khách", null)).ToList();
            return new PublicReviewPage(items, mine.Count, mine.Count == 0 ? 0 : Math.Round(mine.Average(x => x.OverallScore), 1));
        }
        var res = await _api.GetAsync<PublicRows>($"v1/reviews?page={page}&pageSize={pageSize}", ct);
        return new PublicReviewPage(
            (res?.Items ?? []).Select(x => new PublicReview(x.Id, x.Rating, x.RoomRating, x.ServiceRating, x.Content, x.CreatedAt, x.Reply,
                x.CustomerName ?? "Khách", x.RoomTypes)).ToList(),
            res?.Total ?? 0, res?.Average ?? 0);
    }

    /// <summary>GET /v1/reviews/mine – tìm đánh giá của booking (kèm phản hồi của khách sạn).</summary>
    public async Task<ReviewResponse?> GetByBookingAsync(long bookingId)
    {
        if (_api.UseMock)
        {
            await Task.Delay(150);
            lock (MockData.Reviews) return MockData.Reviews.FirstOrDefault(x => x.BookingId == bookingId);
        }
        var page = await _api.GetAsync<ReviewPage>("v1/reviews/mine?page=1&pageSize=100");
        var row = page?.Items?.FirstOrDefault(x => x.DatPhongId == bookingId);
        return row is null ? null : Map(row);
    }
}
