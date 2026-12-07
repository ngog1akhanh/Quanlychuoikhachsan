namespace Quanlychuoikhachsan.Application.Bookings;

public interface IBookingService
{
    Task<IReadOnlyList<RoomSummaryResponse>> FindAvailableRoomsAsync(RoomAvailabilityQuery query, CancellationToken cancellationToken);
    Task<PricePreviewResponse> PreviewPriceAsync(long roomId, DateOnly checkIn, DateOnly checkOut, CancellationToken cancellationToken);
    /// <summary>Báo giá khi khách chọn một ưu đãi (chính sách giá giảm). promotionId = null → giá không ưu đãi.</summary>
    Task<PricePreviewResponse> PreviewPriceAsync(long roomId, DateOnly checkIn, DateOnly checkOut, long? promotionId, CancellationToken cancellationToken);
    /// <summary>Báo giá có ưu đãi (promotionId) hoặc voucher (voucherCode), và số phòng định đặt (giảm giá đơn nhóm).</summary>
    /// <param name="customerId">Báo giá tại quầy: khách của booking (đợt hợp đồng riêng). internalAllowed: nhân viên được dùng đợt nội bộ.</param>
    Task<PricePreviewResponse> PreviewPriceAsync(long roomId, DateOnly checkIn, DateOnly checkOut, long? promotionId, string? voucherCode, int roomCount, CancellationToken cancellationToken,
        long? customerId = null, bool internalAllowed = false);
    Task<BookingResponse> CreateBookingAsync(long accountId, CreateBookingRequest request, CancellationToken cancellationToken);
    Task<BookingResponse> UpdateBookingAsync(long accountId, long bookingId, PatchBookingRequest request, CancellationToken cancellationToken);
    Task<BookingResponse> ConfirmDepositAsync(long accountId, long bookingId, ConfirmDepositRequest request, CancellationToken cancellationToken);
    Task<InvoiceResponse> CheckInAsync(long bookingId, CheckInRequest request, CancellationToken cancellationToken);
    Task<InvoiceResponse> CheckOutAsync(long bookingId, CheckOutRequest request, CancellationToken cancellationToken);
    Task<InvoiceResponse> AddInvoicePaymentAsync(long invoiceId, AddInvoicePaymentRequest request, CancellationToken cancellationToken);
    Task<CancellationRequestResponse> CancelAsync(long accountId, long bookingId, CancelBookingRequest request, CancellationToken cancellationToken);
    Task<CancellationRequestResponse> ApproveCancellationAsync(long requestId, ApproveCancellationRequest request, CancellationToken cancellationToken);
    Task<BookingResponse> MarkNoShowAsync(long bookingId, MarkNoShowRequest request, CancellationToken cancellationToken);
}
