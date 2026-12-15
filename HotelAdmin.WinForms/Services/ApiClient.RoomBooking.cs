using System.Net.Http.Json;
using HotelAdmin.Models;

namespace HotelAdmin.Services;

/// <summary>Các hàm gọi API phòng, đặt phòng tại quầy, nhận/trả phòng.</summary>
public sealed partial class ApiClient
{
    // ---------------- Phòng (RoomAdminController + RoomsController/RoomTypesController) ----------------
    public Task<List<RoomBoardItem>> GetRoomBoardAsync(CancellationToken ct = default)
        => SendJsonAsync<List<RoomBoardItem>>(HttpMethod.Get, "v1/room-board", null, ct);

    public Task<List<RoomTypeSummary>> GetRoomTypeSummariesAsync(CancellationToken ct = default)
        => SendJsonAsync<List<RoomTypeSummary>>(HttpMethod.Get, "v1/room-board/types", null, ct);

    public Task<RoomCalendar> GetRoomCalendarAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
        => SendJsonAsync<RoomCalendar>(HttpMethod.Get, $"v1/room-calendar?from={D(from)}&to={D(to)}", null, ct);

    public Task<RoomBoardItem> UpdateRoomAsync(long roomId, UpdateRoomRequest request, CancellationToken ct = default)
        => SendJsonAsync<RoomBoardItem>(HttpMethod.Patch, $"v1/rooms/{roomId}", request, ct);

    public Task<RoomBoardItem> SetRoomStatusAsync(long roomId, string status, string? note, CancellationToken ct = default)
        => SetRoomStatusAsync(roomId, status, note, false, ct);

    public Task<RoomBoardItem> SetRoomStatusAsync(long roomId, string status, string? note, bool force, CancellationToken ct = default)
        => SendJsonAsync<RoomBoardItem>(HttpMethod.Post, $"v1/rooms/{roomId}:set-status", new SetRoomStatusRequest(status, note, force), ct);

    public Task<List<FutureRoomBooking>> GetRoomFutureBookingsAsync(long roomId, CancellationToken ct = default)
        => SendJsonAsync<List<FutureRoomBooking>>(HttpMethod.Get, $"v1/rooms/{roomId}/future-bookings", null, ct);

    public Task<RoomTypeSummary> UpdateRoomTypeAsync(long roomTypeId, UpdateRoomTypeRequest request, CancellationToken ct = default)
        => SendJsonAsync<RoomTypeSummary>(HttpMethod.Patch, $"v1/room-types/{roomTypeId}", request, ct);

    public async Task<RoomTypeSummaryLite> CreateRoomTypeAsync(CreateRoomTypeRequest request, CancellationToken ct = default)
        => (await SendJsonAsync<ApiEnvelope<RoomTypeSummaryLite>>(HttpMethod.Post, "v1/room-types", request, ct)).Data;

    public async Task CreateRoomAsync(CreateRoomRequest request, CancellationToken ct = default)
        => await SendJsonAsync<ApiEnvelope<RoomResponse>>(HttpMethod.Post, "v1/rooms", request, ct);

    /// <param name="voucherCode">Mã voucher khách đưa (mục Khuyến mãi); null = không dùng.</param>
    /// <param name="roomCount">Số phòng trong booking – để tính giảm giá đơn nhóm.</param>
    /// <param name="promotionId">Hình thức Ưu đãi / Đơn nhóm khách chọn (không dùng cùng voucherCode).</param>
    /// <param name="customerId">Khách của booking: để báo đúng giá hợp đồng riêng (công ty tour / đối tác).</param>
    public Task<PricePreview> PreviewPriceAsync(long roomId, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default, string? voucherCode = null, int roomCount = 1,
        long? promotionId = null, long? customerId = null)
        => SendJsonAsync<PricePreview>(HttpMethod.Get, $"v1/rooms/{roomId}/price?checkInDate={D(checkIn)}&checkOutDate={D(checkOut)}&roomCount={roomCount}"
            + (string.IsNullOrWhiteSpace(voucherCode) ? "" : $"&voucherCode={Uri.EscapeDataString(voucherCode.Trim())}")
            + (promotionId is { } p ? $"&promotionId={p}" : "")
            + (customerId is { } c ? $"&customerId={c}" : ""), null, ct);

    // ---------------- Đặt phòng (FrontDeskController) ----------------
    /// <param name="sortBy">"booked" = theo thời điểm đặt (mặc định, mới đặt lên trước); "arrival" = theo ngày nhận phòng.</param>
    public Task<FrontDeskBookingPage> SearchBookingsAsync(string? q, string? status, DateOnly? from, DateOnly? to, int page, int pageSize, CancellationToken ct = default,
        string sortBy = "booked", bool descending = true)
    {
        var url = $"v1/front-desk/bookings?page={page}&pageSize={pageSize}&sortBy={sortBy}&descending={descending.ToString().ToLowerInvariant()}";
        if (!string.IsNullOrWhiteSpace(q)) url += $"&q={Uri.EscapeDataString(q.Trim())}";
        if (!string.IsNullOrWhiteSpace(status)) url += $"&status={Uri.EscapeDataString(status)}";
        if (from is { } f) url += $"&from={D(f)}";
        if (to is { } t) url += $"&to={D(t)}";
        return SendJsonAsync<FrontDeskBookingPage>(HttpMethod.Get, url, null, ct);
    }

    public Task<FrontDeskBookingDetail> GetBookingDetailAsync(long bookingId, CancellationToken ct = default)
        => SendJsonAsync<FrontDeskBookingDetail>(HttpMethod.Get, $"v1/front-desk/bookings/{bookingId}", null, ct);

    /// <param name="readyOnly">14/12/2026: true = chỉ phòng đang Sẵn sàng (nhận phòng ngay hôm nay / đổi phòng khi khách đang ở).</param>
    public Task<List<AvailableRoom>> GetAvailableRoomsAsync(DateOnly checkIn, DateOnly checkOut, long? excludeBookingId = null, CancellationToken ct = default, bool readyOnly = false)
    {
        var url = $"v1/front-desk/available-rooms?checkIn={D(checkIn)}&checkOut={D(checkOut)}";
        if (excludeBookingId is { } id) url += $"&excludeBookingId={id}";
        if (readyOnly) url += "&readyOnly=true";
        return SendJsonAsync<List<AvailableRoom>>(HttpMethod.Get, url, null, ct);
    }

    public Task<List<FrontDeskCustomer>> FindCustomersAsync(string? q, CancellationToken ct = default)
        => SendJsonAsync<List<FrontDeskCustomer>>(HttpMethod.Get, $"v1/front-desk/customers?q={Uri.EscapeDataString(q ?? "")}", null, ct);

    /// <summary>A2: người đăng nhập có ca thu ngân đang mở không (khoản thu chỉ vào đối soát khi có ca).</summary>
    public async Task<bool> HasOpenShiftAsync(CancellationToken ct = default)
        => J.Bool(await GetJsonAsync("v1/shifts/mine", ct), "open");

    public Task<List<PaymentMethodItem>> GetPaymentMethodsAsync(CancellationToken ct = default)
        => SendJsonAsync<List<PaymentMethodItem>>(HttpMethod.Get, "v1/front-desk/payment-methods", null, ct);

    public Task<FrontDeskBookingDetail> CreateDeskBookingAsync(CreateDeskBookingRequest request, CancellationToken ct = default)
        => SendJsonAsync<FrontDeskBookingDetail>(HttpMethod.Post, "v1/front-desk/bookings", request, ct);

    public Task<FrontDeskBookingDetail> ConfirmDepositAsync(long bookingId, DeskDepositRequest request, CancellationToken ct = default)
        => SendJsonAsync<FrontDeskBookingDetail>(HttpMethod.Post, $"v1/front-desk/bookings/{bookingId}:confirm-deposit", request, ct);

    public Task<ChangeResult> ChangeDatesAsync(long bookingId, ChangeDatesRequest request, CancellationToken ct = default)
        => SendJsonAsync<ChangeResult>(HttpMethod.Post, $"v1/front-desk/bookings/{bookingId}:change-dates", request, ct);

    public Task<ChangeResult> ChangeRoomAsync(long bookingId, ChangeRoomRequest request, CancellationToken ct = default)
        => SendJsonAsync<ChangeResult>(HttpMethod.Post, $"v1/front-desk/bookings/{bookingId}:change-room", request, ct);

    public Task<ChangeResult> CancelBookingAsync(long bookingId, string reason, CancellationToken ct = default)
        => SendJsonAsync<ChangeResult>(HttpMethod.Post, $"v1/front-desk/bookings/{bookingId}:cancel", new DeskCancelRequest(reason), ct);

    /// <summary>Hủy bớt một phòng của booking nhiều phòng (trước khi nhận phòng).</summary>
    public Task<ChangeResult> CancelRoomAsync(long bookingId, long detailId, string reason, CancellationToken ct = default)
        => SendJsonAsync<ChangeResult>(HttpMethod.Post, $"v1/front-desk/bookings/{bookingId}:cancel-room", new CancelRoomRequest(detailId, reason), ct);

    public Task<FrontDeskBookingDetail> MarkNoShowAsync(long bookingId, string? note, CancellationToken ct = default)
        => SendJsonAsync<FrontDeskBookingDetail>(HttpMethod.Post, $"v1/front-desk/bookings/{bookingId}:mark-no-show", new DeskNoteRequest(note), ct);

    public Task<List<CancellationRequestItem>> GetCancellationRequestsAsync(string? status, CancellationToken ct = default)
        => SendJsonAsync<List<CancellationRequestItem>>(HttpMethod.Get,
            "v1/front-desk/cancellation-requests" + (string.IsNullOrEmpty(status) ? "" : $"?status={status}"), null, ct);

    public Task<CancellationRequestItem> ApproveCancellationAsync(long requestId, decimal refund, string? note, CancellationToken ct = default)
        => SendJsonAsync<CancellationRequestItem>(HttpMethod.Post, $"v1/front-desk/cancellation-requests/{requestId}:approve",
            new DecideCancellationRequest(refund, note), ct);

    public Task<CancellationRequestItem> RejectCancellationAsync(long requestId, string? note, CancellationToken ct = default)
        => SendJsonAsync<CancellationRequestItem>(HttpMethod.Post, $"v1/front-desk/cancellation-requests/{requestId}:reject",
            new DeskNoteRequest(note), ct);

    // ---------------- Lễ tân ----------------
    public Task<FrontDeskDay> GetFrontDeskDayAsync(DateOnly date, CancellationToken ct = default)
        => SendJsonAsync<FrontDeskDay>(HttpMethod.Get, $"v1/front-desk/day?date={D(date)}", null, ct);

    public Task<FrontDeskBookingDetail> SaveGuestsAsync(long bookingId, List<StayGuestDto> guests, CancellationToken ct = default)
        => SendJsonAsync<FrontDeskBookingDetail>(HttpMethod.Put, $"v1/front-desk/bookings/{bookingId}/guests", guests, ct);

    public Task<FrontDeskBookingDetail> CheckInAsync(long bookingId, DeskCheckInRequest request, CancellationToken ct = default)
        => SendJsonAsync<FrontDeskBookingDetail>(HttpMethod.Post, $"v1/front-desk/bookings/{bookingId}:check-in", request, ct);

    public Task<CheckOutPreview> GetCheckOutPreviewAsync(long bookingId, CancellationToken ct = default)
        => SendJsonAsync<CheckOutPreview>(HttpMethod.Get, $"v1/front-desk/bookings/{bookingId}/checkout-preview", null, ct);

    public Task<DeskCheckOutResult> CheckOutAsync(long bookingId, DeskCheckOutRequest request, CancellationToken ct = default)
        => SendJsonAsync<DeskCheckOutResult>(HttpMethod.Post, $"v1/front-desk/bookings/{bookingId}:check-out", request, ct);

    // Chốt và thu tiền riêng biệt để nhân viên xác nhận đúng số tiền đã nhận.
    public Task<RoomInvoice> PrepareInvoiceAsync(long bookingId, decimal additionalSurcharge, decimal vatRate, CancellationToken ct = default)
        => SendJsonAsync<RoomInvoice>(HttpMethod.Post, $"v1/bookings/{bookingId}/invoice:prepare",
            new { employee_id = 0, early_or_late_surcharge = additionalSurcharge, vat_rate = vatRate }, ct);

    public Task<RoomInvoice> PayInvoiceAsync(long invoiceId, InvoicePayment request, CancellationToken ct = default)
        => SendJsonAsync<RoomInvoice>(HttpMethod.Post, $"v1/invoices/{invoiceId}:pay", request, ct);

    // ---------------- Hạ tầng: gửi JSON với mọi phương thức HTTP ----------------
    private async Task<T> SendJsonAsync<T>(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        using var response = await SendSafeAsync(async () =>
        {
            // Tạo request mới mỗi lần gửi (cần khi phải gửi lại sau redirect).
            using var request = new HttpRequestMessage(method, new Uri(baseUri, url));
            if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), null, Json);
            return await http.SendAsync(request, ct);
        });
        return await ReadAsync<T>(response, ct);
    }
}

/// <summary>Kết quả tối thiểu của POST /v1/room-types (chỉ cần biết đã tạo).</summary>
public sealed record RoomTypeSummaryLite(long Id, string Code, string Name);
