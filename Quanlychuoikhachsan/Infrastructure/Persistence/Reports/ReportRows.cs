namespace Quanlychuoikhachsan.Infrastructure.Persistence.Reports;

// =====================================================================================================
// LỚP DỮ LIỆU (DAL) – CÁC DÒNG DỮ LIỆU THÔ ĐỌC TỪ DATABASE CHO BÁO CÁO
// Repository chỉ ĐỌC database rồi trả về các dòng dưới đây (thời gian giữ nguyên giờ UTC như trong database).
// Lớp nghiệp vụ (BLL – các ...Service) mới đổi sang giờ Việt Nam, chia kỳ, nhóm, cộng, tính phần trăm.
// =====================================================================================================

/// <summary>Một khoản tiền tại một thời điểm (UTC): thanh toán, cọc, hoàn tiền, phiếu nhập…</summary>
public sealed record MoneyRow(DateTime Time, decimal Amount);

/// <summary>Một hóa đơn (phòng hoặc dịch vụ) đã lập: ngày lập (UTC), tổng tiền, nhân viên lập.</summary>
public sealed record InvoiceRow(DateTime NgayLap, decimal TongTien, long? NhanVienLapId);

/// <summary>Tiền phòng (dòng TIEN_PHONG) của một loại phòng trong một hóa đơn.</summary>
public sealed record RoomTypeAmountRow(string RoomTypeName, DateTime NgayLap, decimal Amount);

/// <summary>Một dòng hóa đơn dịch vụ: dịch vụ nào, số lượng, thành tiền.</summary>
public sealed record ServiceLineRow(DateTime NgayLap, long ServiceId, string ServiceName, string Unit, decimal Quantity, decimal Amount);

/// <summary>Một dòng tiền phòng (1 đêm) của hóa đơn: loại phòng nào, số lượng, thành tiền.</summary>
public sealed record RoomLineRow(DateTime NgayLap, long RoomTypeId, string RoomTypeName, decimal Quantity, decimal Amount);

/// <summary>Booking đã hủy / không đến: dùng tính phí hủy, cọc giữ.</summary>
public sealed record ClosedBookingRow(long Id, string TrangThai, DateTime DuKienNhan);

/// <summary>Phiếu cọc đã thanh toán của một booking.</summary>
public sealed record DepositRow(long Id, long DatPhongId, decimal SoTien);

/// <summary>[KH-B2] Một hóa đơn (phòng hoặc dịch vụ) đã lập kèm khách hàng của booking.</summary>
public sealed record CustomerInvoiceRow(DateTime NgayLap, decimal TongTien, long KhachHangId, bool IsRoom);

/// <summary>Mã + họ tên khách hàng.</summary>
public sealed record CustomerNameRow(string Code, string Name);

/// <summary>Mã + họ tên nhân viên.</summary>
public sealed record StaffNameRow(string Code, string Name);

/// <summary>Số lượng + tổng tiền theo một mã trạng thái.</summary>
public sealed record StatusTotalRow(string Status, int Count, decimal Total);

/// <summary>Tiền thanh toán theo phương thức.</summary>
public sealed record PaymentRow(long PaymentMethodId, decimal Amount);

/// <summary>Một đêm phòng đã bán: ngày lưu trú + giá sau điều chỉnh.</summary>
public sealed record SoldNightRow(DateOnly Night, decimal Price);

/// <summary>Tổng tiền phòng theo loại phòng (id).</summary>
public sealed record RoomTypeRevenueDataRow(long RoomTypeId, decimal Revenue);

/// <summary>Phiếu nhập cộng theo nhà cung cấp.</summary>
public sealed record SupplierPurchaseDataRow(long SupplierId, int Orders, decimal Goods, decimal Discount, decimal Tax, decimal Total);

/// <summary>Tiền khách chi (một hóa đơn) gắn với khách + booking.</summary>
public sealed record CustomerSpendRow(long CustomerId, long BookingId, decimal Amount);

/// <summary>Tổng giao dịch kho của một mặt hàng: tồn đầu, nhập, xuất, tồn cuối.</summary>
public sealed record StockTotalRow(long ItemId, decimal Opening, decimal Received, decimal Issued, decimal Closing);

/// <summary>Giá trị (tiền) theo mặt hàng.</summary>
public sealed record ItemValueRow(long ItemId, decimal Value);

/// <summary>Một giao dịch kho của mặt hàng.</summary>
public sealed record StockMoveRow(string Code, string? Type, decimal Quantity, DateTime Time, string? Reference, string? Note, long? LotId);

/// <summary>Một lần nhập hàng: nhà cung cấp, số lượng, thành tiền.</summary>
public sealed record ItemPurchaseRow(string SupplierName, decimal Quantity, decimal Amount);

/// <summary>Số lượng theo trạng thái (vd số phòng theo trạng thái).</summary>
public sealed record StatusCountRow(string Status, int Count);

/// <summary>Doanh thu một dịch vụ: số lượt, số lượng, thành tiền.</summary>
public sealed record ServiceUsageDataRow(long ServiceId, string Name, int Requests, decimal Quantity, decimal Amount);
