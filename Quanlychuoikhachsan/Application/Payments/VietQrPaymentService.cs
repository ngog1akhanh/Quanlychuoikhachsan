using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Payments;

/// <summary>Tạo yêu cầu thanh toán hóa đơn và chỉ xác nhận PAID sau khi đối soát Inquiry VietQR.</summary>
public sealed class VietQrPaymentService(
    HotelDbContext dbContext,
    IVietQrGateway vietQrGateway,
    IOptions<VietQrSettings> settings,
    ILogger<VietQrPaymentService> logger) : IVietQrPaymentService
{
    private const string VietQrPaymentMethodCode = "VIETQR";

    // Tính số dư phía server, kiểm tra chủ hóa đơn và lưu QR VietQR vào đơn PENDING.
    public async Task<VietQrPaymentResponse> CreateInvoicePaymentAsync(
        long accountId,
        long invoiceId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var invoice = await dbContext.HoaDonPhongs.SingleOrDefaultAsync(
            item => item.Id == invoiceId, cancellationToken)
            ?? throw new ResourceNotFoundException("Không tìm thấy hóa đơn phòng.");
        if (!await dbContext.DatPhongs.AnyAsync(
            booking => booking.Id == invoice.DatPhongId && booking.KhachHang.TaiKhoanId == accountId,
            cancellationToken))
            throw new ResourceNotFoundException("Không tìm thấy hóa đơn phòng.");
        if (invoice.TrangThai is not ("DA_PHAT_HANH" or "TT_MOT_PHAN"))
            throw new InvalidArgumentException("Hóa đơn ở trạng thái hiện tại không thanh toán được.");

        // Không tạo QR khác nếu QR cũ chưa được đối soát; trạng thái hủy cục bộ không hủy QR phía VietQR.
        var pendingOrder = await dbContext.YeuCauThanhToanVietQrs
            .Where(order => order.HoaDonPhongId == invoiceId &&
                order.TrangThai != "PAID" && order.TrangThai != "REFUNDED")
            .OrderByDescending(order => order.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (pendingOrder is not null)
        {
            if (pendingOrder.TrangThai != "PENDING")
                throw new InvalidArgumentException("Hóa đơn đang có lệnh VietQR chưa xử lý; hãy kiểm tra lệnh đó trước khi tạo mã QR mới.");
            await transaction.CommitAsync(cancellationToken);
            return ToResponse(pendingOrder);
        }

        var amount = await GetRemainingBalanceAsync(invoice, cancellationToken);
        if (amount <= 0)
            throw new InvalidArgumentException("Hóa đơn đã thu đủ tiền.");
        if (amount != decimal.Truncate(amount) || amount > long.MaxValue)
            throw new InvalidArgumentException("Số tiền còn lại của hóa đơn phải là số đồng chẵn.");

        var orderId = Guid.NewGuid().ToString("N");
        var description = $"HD{invoiceId} {orderId}";
        var qr = await vietQrGateway.CreateCustomerQrAsync(
            new VietQrCreateCustomerQrRequest(
                decimal.ToInt64(amount),
                description,
                settings.Value.BankAccount,
                settings.Value.BankCode,
                settings.Value.UserBankName,
                "C",
                orderId,
                0),
            cancellationToken);

        var now = DateTime.UtcNow;
        var paymentOrder = new YeuCauThanhToanVietQr
        {
            OrderId = orderId,
            HoaDonPhongId = invoiceId,
            SoTien = amount,
            NoiDung = description,
            QrCode = qr.QrCode,
            QrDataUrl = qr.QrDataUrl,
            TrangThai = "PENDING",
            TaiKhoanTaoId = accountId,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.YeuCauThanhToanVietQrs.Add(paymentOrder);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(paymentOrder);
    }

    // Chỉ cho chủ đơn gọi Inquiry; đối chiếu order/amount/transaction trước khi ghi sổ một lần.
    public async Task<VietQrPaymentResponse> InquirePaymentAsync(
        long accountId,
        string orderId,
        CancellationToken cancellationToken)
    {
        var paymentOrder = await dbContext.YeuCauThanhToanVietQrs.SingleOrDefaultAsync(
            order => order.OrderId == orderId && order.TaiKhoanTaoId == accountId,
            cancellationToken)
            ?? throw new ResourceNotFoundException("Không tìm thấy lệnh thanh toán VietQR.");

        if (paymentOrder.TrangThai == "PAID")
            return ToResponse(paymentOrder);
        if (paymentOrder.TrangThai == "REFUNDED")
            throw new InvalidArgumentException("Lệnh này cần đối soát hoàn tiền thủ công.");

        var inquiry = await vietQrGateway.InquireAsync(paymentOrder.OrderId, cancellationToken);
        if (!string.Equals(inquiry.Code, "00", StringComparison.Ordinal) ||
            !string.Equals(inquiry.OrderId, paymentOrder.OrderId, StringComparison.Ordinal) ||
            inquiry.Amount != paymentOrder.SoTien)
        {
            logger.LogWarning("VietQR inquiry did not match local order {OrderId}.", paymentOrder.OrderId);
            throw new ServiceUnavailableException("Kết quả kiểm tra VietQR không khớp với lệnh thanh toán.");
        }

        if (!string.Equals(inquiry.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(inquiry.Status, "PAID", StringComparison.OrdinalIgnoreCase))
            return ToResponse(paymentOrder);
        if (string.IsNullOrWhiteSpace(inquiry.TransactionId))
            throw new ServiceUnavailableException("VietQR báo thanh toán thành công nhưng không có mã giao dịch.");

        // Đọc lại trạng thái trong transaction để các lần Inquiry đồng thời không ghi nhận trùng.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        paymentOrder = await dbContext.YeuCauThanhToanVietQrs.SingleOrDefaultAsync(
            order => order.OrderId == orderId, cancellationToken)
            ?? throw new ResourceNotFoundException("Không tìm thấy lệnh thanh toán VietQR.");

        if (paymentOrder.TrangThai == "PAID")
        {
            if (!string.Equals(paymentOrder.MaGiaoDich, inquiry.TransactionId, StringComparison.Ordinal))
                throw new InvalidArgumentException("Lệnh đã thanh toán nhưng ngân hàng báo mã giao dịch khác.");
            await transaction.CommitAsync(cancellationToken);
            return ToResponse(paymentOrder);
        }
        if (paymentOrder.TrangThai == "REFUNDED")
            throw new InvalidArgumentException("Lệnh này cần đối soát hoàn tiền thủ công.");
        if (await dbContext.ThanhToanHoaDonPhongs.AnyAsync(
            payment => payment.CongThanhToan == "VietQR" && payment.MaGiaoDich == inquiry.TransactionId,
            cancellationToken))
            throw new InvalidArgumentException("Giao dịch VietQR này đã được ghi nhận cho một lệnh thanh toán khác.");

        var invoice = await dbContext.HoaDonPhongs.SingleOrDefaultAsync(
            item => item.Id == paymentOrder.HoaDonPhongId, cancellationToken)
            ?? throw new ResourceNotFoundException("Không tìm thấy hóa đơn phòng.");
        if (invoice.TrangThai is "DA_HUY" or "DA_THANH_TOAN")
            throw new InvalidArgumentException("Hóa đơn không còn thu tiền được; hãy đối soát khoản VietQR đã nhận bằng tay.");

        var method = await dbContext.PhuongThucThanhToans.SingleOrDefaultAsync(
            item => item.MaPhuongThuc == VietQrPaymentMethodCode && item.TrangThai == "HOAT_DONG",
            cancellationToken)
            ?? throw new InvalidOperationException("Chưa có phương thức thanh toán VietQR trong database.");

        var paid = await dbContext.ThanhToanHoaDonPhongs
            .Where(item => item.HoaDonPhongId == invoice.Id && item.TrangThai == "THANH_CONG")
            .SumAsync(item => (decimal?)item.SoTien, cancellationToken) ?? 0;
        var deposits = await dbContext.ApDungCocHoaDons
            .Where(item => item.HoaDonPhongId == invoice.Id)
            .SumAsync(item => (decimal?)item.SoTienApDung, cancellationToken) ?? 0;
        if (paid + deposits + paymentOrder.SoTien > invoice.TongTien)
            throw new InvalidArgumentException("Số tiền đã nhận vượt số tiền còn lại của hóa đơn; hãy đối soát bằng tay.");

        var paidAt = DateTime.UtcNow;
        dbContext.ThanhToanHoaDonPhongs.Add(new ThanhToanHoaDonPhong
        {
            MaThanhToan = $"TT{Guid.NewGuid():N}",
            HoaDonPhongId = invoice.Id,
            PhuongThucId = method.Id,
            SoTien = paymentOrder.SoTien,
            ThoiGianThanhToan = ParseTransactionDate(inquiry.TransactionDateTime) ?? paidAt,
            CongThanhToan = "VietQR",
            MaGiaoDich = inquiry.TransactionId,
            TrangThai = "THANH_CONG"
        });

        paymentOrder.TrangThai = "PAID";
        paymentOrder.MaGiaoDich = inquiry.TransactionId;
        paymentOrder.TransactionDateTime = inquiry.TransactionDateTime;
        paymentOrder.PaidAt = paidAt;
        paymentOrder.UpdatedAt = paidAt;
        invoice.TrangThai = paid + deposits + paymentOrder.SoTien >= invoice.TongTien
            ? "DA_THANH_TOAN"
            : "TT_MOT_PHAN";

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(paymentOrder);
    }

    // Trả tối đa 100 đơn theo trạng thái cho người có quyền quản lý thanh toán.
    public async Task<IReadOnlyList<VietQrPaymentListResponse>> ListPaymentOrdersAsync(
        string? status,
        CancellationToken cancellationToken)
    {
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToUpperInvariant();
        if (normalizedStatus is not null && normalizedStatus is not ("PENDING" or "PAID" or "CANCELLED" or "FAILED" or "REFUNDED"))
            throw new InvalidArgumentException("Trạng thái phải là một trong: PENDING, PAID, CANCELLED, FAILED, REFUNDED.");

        var query = dbContext.YeuCauThanhToanVietQrs.AsNoTracking();
        if (normalizedStatus is not null)
            query = query.Where(order => order.TrangThai == normalizedStatus);
        var orders = await query.OrderByDescending(order => order.CreatedAt).Take(100).ToListAsync(cancellationToken);
        return orders.Select(ToListResponse).ToArray();
    }

    // Cho phép cập nhật ghi chú quản trị mà không tác động trạng thái thanh toán.
    public async Task<VietQrPaymentListResponse> UpdatePaymentNoteAsync(
        string orderId,
        string? note,
        CancellationToken cancellationToken)
    {
        if (note?.Length > 1000)
            throw new InvalidArgumentException("Ghi chú tối đa 1000 ký tự.");
        var order = await dbContext.YeuCauThanhToanVietQrs.SingleOrDefaultAsync(
            item => item.OrderId == orderId, cancellationToken)
            ?? throw new ResourceNotFoundException("Không tìm thấy lệnh thanh toán VietQR.");
        order.GhiChu = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        order.UpdatedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToListResponse(order);
    }

    // Chỉ cho phép đổi trạng thái cục bộ chưa thanh toán; không thể xác nhận PAID/REFUNDED thủ công.
    public async Task<VietQrPaymentListResponse> UpdatePaymentStatusAsync(
        string orderId,
        string status,
        CancellationToken cancellationToken)
    {
        var normalizedStatus = status.Trim().ToUpperInvariant();
        if (normalizedStatus is not ("PENDING" or "CANCELLED" or "FAILED"))
            throw new InvalidArgumentException("Không được tự đặt lệnh thanh toán sang Đã thanh toán / Đã hoàn bằng tay.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var order = await dbContext.YeuCauThanhToanVietQrs.SingleOrDefaultAsync(
            item => item.OrderId == orderId, cancellationToken)
            ?? throw new ResourceNotFoundException("Không tìm thấy lệnh thanh toán VietQR.");
        if (order.TrangThai is "PAID" or "REFUNDED")
            throw new InvalidArgumentException("Lệnh đã thanh toán hoặc đã hoàn không sửa tay được.");
        if (order.TrangThai != "PENDING" && normalizedStatus != order.TrangThai)
            throw new InvalidArgumentException("Chỉ sửa tay được lệnh đang chờ thanh toán.");

        order.TrangThai = normalizedStatus;
        order.UpdatedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToListResponse(order);
    }

    // Tính phần còn phải thu sau các thanh toán thành công và tiền cọc đã áp dụng.
    private async Task<decimal> GetRemainingBalanceAsync(HoaDonPhong invoice, CancellationToken cancellationToken)
    {
        var paid = await dbContext.ThanhToanHoaDonPhongs
            .Where(item => item.HoaDonPhongId == invoice.Id && item.TrangThai == "THANH_CONG")
            .SumAsync(item => (decimal?)item.SoTien, cancellationToken) ?? 0;
        var deposits = await dbContext.ApDungCocHoaDons
            .Where(item => item.HoaDonPhongId == invoice.Id)
            .SumAsync(item => (decimal?)item.SoTienApDung, cancellationToken) ?? 0;
        return invoice.TongTien - paid - deposits;
    }

    // Chuyển thời gian giao dịch provider thành UTC; nếu định dạng không hợp lệ thì dùng thời điểm đối soát.
    private static DateTime? ParseTransactionDate(string? value)
        => DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dateTime)
            ? DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)
            : null;

    private static VietQrPaymentResponse ToResponse(YeuCauThanhToanVietQr order)
        => new(order.OrderId, order.HoaDonPhongId, order.SoTien, order.NoiDung,
            order.QrCode, order.QrDataUrl, order.TrangThai, order.CreatedAt, order.PaidAt,
            order.MaGiaoDich, order.TransactionDateTime);

    // Chuyển entity thành DTO danh sách, không để lộ thông tin cấu hình VietQR.
    private static VietQrPaymentListResponse ToListResponse(YeuCauThanhToanVietQr order)
        => new(order.Id, order.OrderId, order.HoaDonPhongId, order.SoTien, order.NoiDung,
            order.QrCode, order.QrDataUrl, order.TrangThai, order.MaGiaoDich,
            order.GhiChu, order.CreatedAt, order.PaidAt, order.TransactionDateTime);
}
