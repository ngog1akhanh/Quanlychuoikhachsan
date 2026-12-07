using System.ComponentModel.DataAnnotations;
using Quanlychuoikhachsan.Application.Promotions;

namespace Quanlychuoikhachsan.Application.FrontDesk;

// DTO cho nghiệp vụ lễ tân (Giai đoạn 1). JSON body/response tự chuyển sang snake_case.
// Adapter nhận giờ địa phương của khách sạn và chuyển sang UTC để lưu;
// client gửi lên dạng "2026-10-20T14:00:00" không kèm múi giờ.

// ---------------- Tra cứu booking ----------------
public sealed record FrontDeskBookingQuery(
    string? Q = null,
    string? Status = null,
    DateOnly? From = null,
    DateOnly? To = null,
    int Page = 1,
    int PageSize = 50,
    // Tham số cũ: client gửi arrivalDescending thì vẫn sắp theo ngày nhận phòng như trước.
    bool? ArrivalDescending = null,
    // "booked" (mặc định) = theo thời điểm khách đặt; "arrival" = theo ngày nhận phòng.
    string? SortBy = null,
    bool Descending = true);

public sealed record FrontDeskBookingItem(
    long Id,
    string BookingCode,
    string Status,
    string Channel,
    long CustomerId,
    string CustomerName,
    string? CustomerPhone,
    string Rooms,
    DateTime CheckIn,
    DateTime CheckOut,
    int Nights,
    int Adults,
    int Children,
    decimal Total,
    decimal DepositPaid,
    DateTime BookedAt);

public sealed record FrontDeskBookingPage(IReadOnlyList<FrontDeskBookingItem> Items, int Total, int Page, int PageSize);

// ---------------- Chi tiết booking ----------------
public sealed record BookingRoomLine(
    long DetailId,
    long RoomId,
    string RoomNumber,
    string RoomTypeName,
    string RoomStatus,
    string DetailStatus,
    decimal Amount,
    DateTime? CheckedInAt,
    DateTime? CheckedOutAt,
    int Adults = 0,      // 17/11 đơn nhóm: số người theo từng phòng
    int Children = 0);

public sealed record BookingNightLine(long DetailId, string RoomNumber, DateOnly StayDate, decimal BasePrice, decimal Surcharge, decimal Adjustment, decimal FinalPrice);

public sealed record StayGuestDto(
    long? Id,
    long DetailId,
    [param: Required, StringLength(120)] string FullName,
    DateOnly? BirthDate,
    string? Gender,
    string? DocumentType,
    string? DocumentNumber,
    string? Nationality,
    bool IsRepresentative);

public sealed record DepositLine(long Id, string Code, decimal Amount, string MethodName, DateTime PaidAt, string Status);

public sealed record InvoiceLine(long Id, string Code, DateTime IssuedAt, decimal RoomAmount, decimal Surcharge, decimal Compensation, decimal Vat, decimal Total, decimal DepositApplied, decimal Paid, decimal Due, string Status);

public sealed record StatusHistoryLine(DateTime At, string? From, string To, string? By, string? Reason);

public sealed record CancellationLine(long Id, string Code, string Reason, DateTime RequestedAt, decimal ExpectedRefund, decimal ApprovedRefund, string Status, string? Note);

public sealed record FrontDeskCustomer(long Id, string Code, string FullName, string? Phone, string? Email, string? IdentityNumber, string? Address, int Stays);

public sealed record FrontDeskBookingDetail(
    FrontDeskBookingItem Summary,
    FrontDeskCustomer Customer,
    string? SpecialRequest,
    DateTime? HoldExpiresAt,
    IReadOnlyList<BookingRoomLine> Rooms,
    IReadOnlyList<BookingNightLine> Nights,
    IReadOnlyList<StayGuestDto> Guests,
    IReadOnlyList<DepositLine> Deposits,
    IReadOnlyList<InvoiceLine> Invoices,
    IReadOnlyList<CancellationLine> Cancellations,
    IReadOnlyList<StatusHistoryLine> History,
    // A1: số cọc tối thiểu theo chính sách cọc của booking (app điền sẵn số này).
    decimal RequiredDeposit = 0,
    // A1: API có nhận "Xác nhận cọc" lúc này không (HOLD còn hạn giữ chỗ) + lý do nếu không.
    bool CanConfirmDeposit = false,
    string? DepositBlockedReason = null,
    // Khuyến mãi khách đã chọn cho booking (đợt, hình thức, mức giảm, quà tặng đã dùng / còn lại).
    BookingPromotionInfo? Promotion = null);

/// <summary>Khuyến mãi của booking. MinRooms: đơn nhóm – app cảnh báo khi hủy bớt phòng làm booking không còn đủ số phòng.</summary>
public sealed record BookingPromotionInfo(long PolicyId, string Type, string TypeName, string CampaignCode, string CampaignName,
    int? MinRooms, string? VoucherCode, string Discount, IReadOnlyList<GiftStatus> Gifts);

/// <summary>Hủy bớt một phòng (chi tiết đặt phòng) của booking nhiều phòng, trước khi nhận phòng.</summary>
public sealed record CancelRoomRequest(long DetailId, [param: Required, StringLength(1000)] string Reason);

// ---------------- Tạo booking tại quầy ----------------
public sealed record NewCustomerRequest(
    [param: Required, StringLength(120)] string FullName,
    [param: StringLength(20)] string? Phone,
    [param: StringLength(150)] string? Email,
    [param: StringLength(40)] string? IdentityNumber,
    [param: StringLength(255)] string? Address);

public sealed record DeskDepositRequest(long PaymentMethodId, decimal Amount, string? Note = null, string? Reference = null);

public sealed record CreateDeskBookingRequest(
    long? CustomerId,
    NewCustomerRequest? NewCustomer,
    [param: Required, MinLength(1)] IReadOnlyList<long> RoomIds,
    DateTime CheckIn,
    DateTime CheckOut,
    int Adults = 1,
    int Children = 0,
    string Channel = "QUAY",
    string? SpecialRequest = null,
    DeskDepositRequest? Deposit = null,
    // Mã voucher khách đưa tại quầy (mục Khuyến mãi). Giảm giá đơn nhóm tự áp dụng.
    [param: StringLength(60)] string? VoucherCode = null,
    // Hình thức Ưu đãi / Đơn nhóm khách chọn tại quầy (không dùng cùng VoucherCode).
    long? PromotionId = null);

// ---------------- Thay đổi booking ----------------
/// <summary>ExtensionRoomId (D2): phòng trống cho các đêm gia hạn khi phòng hiện tại đã có người đặt.</summary>
public sealed record ChangeDatesRequest(DateTime CheckIn, DateTime CheckOut, string? Reason, long? ExtensionRoomId = null);

public sealed record ChangeRoomRequest(long DetailId, long NewRoomId, string? Reason);

public sealed record DeskCancelRequest([param: Required, StringLength(1500)] string Reason);

public sealed record DeskNoteRequest(string? Note);

public sealed record DecideCancellationRequest(decimal ApprovedRefund, string? Note);

public sealed record ChangeResult(FrontDeskBookingDetail Booking, decimal OldTotal, decimal NewTotal, string Message);

// ---------------- Phòng trống ----------------
public sealed record AvailableRoom(
    long Id,
    string RoomNumber,
    string? Floor,
    string? View,
    long RoomTypeId,
    string RoomTypeName,
    int MaxAdults,
    int MaxChildren,
    decimal BaseNightlyPrice,
    decimal NightSurcharge,
    string Status);

// ---------------- Lễ tân trong ngày ----------------
public sealed record FrontDeskDay(
    DateOnly Date,
    IReadOnlyList<FrontDeskBookingItem> Arrivals,
    IReadOnlyList<FrontDeskBookingItem> Departures,
    IReadOnlyList<FrontDeskBookingItem> InHouse);

// ---------------- Nhận / trả phòng ----------------
public sealed record DeskCheckInRequest(IReadOnlyList<StayGuestDto>? Guests, bool AllowNotReadyRooms = false);

public sealed record CheckOutPreview(
    long BookingId,
    string BookingCode,
    DateTime PlannedCheckIn,
    DateTime PlannedCheckOut,
    DateTime? ActualCheckIn,
    DateTime Now,
    decimal RoomAmount,
    decimal EarlyCheckInSurcharge,
    decimal LateCheckOutSurcharge,
    decimal Compensation,
    decimal VatRate,
    decimal Deposit,
    decimal EstimatedTotal,
    decimal EstimatedDue,
    IReadOnlyList<string> Notes);

public sealed record DeskCheckOutRequest(decimal Surcharge, decimal VatRate = 0.1m);

public sealed record DeskCheckOutResult(InvoiceLine Invoice, IReadOnlyList<string> RoomsToClean, string Message);

public sealed record PaymentMethodItem(long Id, string Code, string Name);
