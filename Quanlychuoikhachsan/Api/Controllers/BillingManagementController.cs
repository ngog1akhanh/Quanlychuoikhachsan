using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Bookings;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Authentication;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Api.Controllers;
public sealed record RefundRequest(long? DepositId, long? RoomPaymentId, long? ServicePaymentId, long PaymentMethodId, decimal Amount, [param: Required, StringLength(1000)] string Reason);
public sealed record RefundConfirmRequest([param: Required, StringLength(150)] string Reference, long? PaymentMethodId = null);
public sealed record OpenShiftRequest(decimal OpeningCash);
public sealed record ReconcileLine(long PaymentMethodId, decimal ActualTotal, [param: StringLength(500)] string? Note);
public sealed record CloseShiftRequest([param: Required, MaxLength(100)] IReadOnlyList<ReconcileLine> Lines);

[ApiController, Authorize, Route("v1")]
public sealed class BillingManagementController(HotelDbContext db, CurrentActor actor, BookingService bookings, NotificationWriter notifications) : ControllerBase
{
    [HttpGet("payment-methods")]
    public async Task<IActionResult> Methods(CancellationToken ct) => Ok(await db.PhuongThucThanhToans.AsNoTracking().Where(x => x.TrangThai == "HOAT_DONG").ToListAsync(ct));
    [HttpGet("invoices/{id:long}")]
    public async Task<IActionResult> Invoice(long id, CancellationToken ct)
    {
        var x = await db.HoaDonPhongs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy hóa đơn."); await actor.BookingAsync(x.DatPhongId, "BILLING_READ", ct);
        return Ok(new { Invoice = await bookings.InvoiceResponseAsync(x, ct), Lines = await db.ChiTietHoaDonPhongs.AsNoTracking().Where(l => l.HoaDonPhongId == id).ToListAsync(ct), Payments = await db.ThanhToanHoaDonPhongs.AsNoTracking().Where(p => p.HoaDonPhongId == id).ToListAsync(ct) });
    }
    [HttpGet("invoices/{id:long}/print")]
    public async Task<IActionResult> Print(long id, CancellationToken ct)
    {
        var x = await db.HoaDonPhongs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy hóa đơn."); await actor.BookingAsync(x.DatPhongId, "BILLING_READ", ct);
        var lines = await db.ChiTietHoaDonPhongs.AsNoTracking().Where(l => l.HoaDonPhongId == id).OrderBy(l => l.Id).ToListAsync(ct); var summary = await bookings.InvoiceResponseAsync(x, ct);
        var booking = await db.DatPhongs.AsNoTracking().Where(b => b.Id == x.DatPhongId)
            .Select(b => new { b.MaDatPhong, Name = b.ContactName ?? b.KhachHang.HoTen, Phone = b.ContactPhone ?? b.KhachHang.SoDienThoai, b.DuKienNhan, b.DuKienTra }).SingleAsync(ct);
        var vi = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
        string Money(decimal v) => v.ToString("#,0", vi) + " đ";
        string E(string? v) => WebUtility.HtmlEncode(v ?? "");
        var status = x.TrangThai switch { "NHAP" => "Nháp (chưa phát hành)", "DA_PHAT_HANH" => "Đã phát hành", "TT_MOT_PHAN" => "Thanh toán một phần", "DA_THANH_TOAN" => "Đã thanh toán", "DA_HUY" => "Đã hủy", var o => o };
        var html = new StringBuilder("<!doctype html><html lang='vi'><meta charset='utf-8'><title>Hóa đơn tiền phòng</title><style>body{font:15px sans-serif;max-width:860px;margin:40px auto;color:#222}h1{margin-bottom:4px}.meta{color:#555;margin:2px 0}table{width:100%;border-collapse:collapse;margin-top:16px}td,th{border-bottom:1px solid #ddd;padding:10px;text-align:left}td.n,th.n{text-align:right}.sum{margin-top:16px;width:340px;margin-left:auto}.sum div{display:flex;justify-content:space-between;padding:4px 0}.sum .due{font-weight:700;border-top:2px solid #222;margin-top:6px;padding-top:8px}@media print{body{margin:0}}</style>");
        html.Append($"<h1>Hóa đơn tiền phòng</h1><p class='meta'>Số hóa đơn: {E(x.MaHoaDon)} · Trạng thái: {E(status)}</p>");
        html.Append($"<p class='meta'>Ngày lập: {HotelTime.Local(x.NgayLap):dd/MM/yyyy HH:mm} · Booking: {E(booking.MaDatPhong)}</p>");
        html.Append($"<p class='meta'>Khách hàng: {E(booking.Name)}{(string.IsNullOrWhiteSpace(booking.Phone) ? "" : " · " + E(booking.Phone))} · Lưu trú: {HotelTime.Local(booking.DuKienNhan):dd/MM/yyyy} → {HotelTime.Local(booking.DuKienTra):dd/MM/yyyy}</p>");
        if (x.TrangThai == "DA_HUY" && !string.IsNullOrWhiteSpace(x.LyDoHuy)) html.Append($"<p class='meta'>Lý do hủy: {E(x.LyDoHuy)}</p>");
        html.Append("<table><tr><th>Nội dung</th><th class='n'>SL</th><th class='n'>Đơn giá</th><th class='n'>Thành tiền</th></tr>");
        foreach (var l in lines) html.Append($"<tr><td>{E(l.NoiDung)}</td><td class='n'>{l.SoLuong.ToString("0.##", vi)}</td><td class='n'>{Money(l.DonGia)}</td><td class='n'>{Money(l.ThanhTien)}</td></tr>");
        html.Append($"</table><div class='sum'><div><span>Tổng cộng</span><b>{Money(summary.Total)}</b></div><div><span>Tiền cọc đã trừ</span><span>− {Money(summary.DepositApplied)}</span></div>");
        html.Append($"<div><span>Đã thanh toán</span><span>− {Money(summary.Paid)}</span></div><div class='due'><span>Còn phải thu</span><span>{Money(summary.Due)}</span></div></div></html>");
        return Content(html.ToString(), "text/html; charset=utf-8");
    }
    [HttpPost("invoices/{id:long}:send"), RequirePermission("BILLING_WRITE")]
    public async Task<IActionResult> Send(long id, CancellationToken ct)
    {
        var x = await db.HoaDonPhongs.SingleOrDefaultAsync(x => x.Id == id && x.TrangThai != "NHAP", ct) ?? throw new ResourceNotFoundException("Không tìm thấy hóa đơn đã phát hành.");
        var booking = await db.DatPhongs.Include(b => b.KhachHang).SingleAsync(b => b.Id == x.DatPhongId, ct);
        if (!booking.KhachHang.TaiKhoanId.HasValue) throw new InvalidArgumentException("Khách vãng lai không có tài khoản website.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await notifications.SendAsync("PAYMENT", "Hóa đơn tiền phòng", $"Hóa đơn {x.MaHoaDon}: /v1/invoices/{id}/print", [booking.KhachHang.TaiKhoanId.Value], actor.AccountId, booking, ct); await tx.CommitAsync(ct); return NoContent();
    }
    [HttpPost("invoices/{id:long}:void"), RequirePermission("BILLING_WRITE")]
    public async Task<IActionResult> Void(long id, ReasonRequest r, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (db.Database.IsRelational()) await db.HoaDonPhongs.FromSqlInterpolated($"SELECT * FROM hoa_don_phong WHERE id = {id} FOR UPDATE").ToListAsync(ct);
        var x = await db.HoaDonPhongs.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy hóa đơn.");
        if (x.TrangThai == "DA_HUY") throw new InvalidArgumentException("Hóa đơn đã bị hủy trước đó.");
        // Hóa đơn thay thế chỉ lập được khi khách còn đang ở (invoice:prepare yêu cầu DANG_O).
        // Hủy sau khi trả phòng sẽ làm booking mất hóa đơn và mất doanh thu → chặn; thu thừa thì lập phiếu hoàn cho khoản thu.
        if (await db.DatPhongs.AnyAsync(b => b.Id == x.DatPhongId && b.TrangThai == "DA_TRA", ct))
            throw new InvalidArgumentException("Booking đã trả phòng nên không hủy được hóa đơn (không lập lại được hóa đơn thay thế). Nếu thu thừa, hãy lập phiếu hoàn cho khoản thu.");
        if (await db.YeuCauThanhToanVietQrs.AnyAsync(p => p.HoaDonPhongId == id && p.TrangThai != "PAID" && p.TrangThai != "REFUNDED", ct)) throw new InvalidArgumentException("Hãy xử lý xong các lệnh VietQR đang chờ trước khi hủy hóa đơn.");
        x.TrangThai = "DA_HUY"; x.LyDoHuy = r.Reason; await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return NoContent();
    }
    [HttpGet("deposits")]
    public async Task<IActionResult> Deposits([FromQuery] ListQuery q, long? bookingId, CancellationToken ct)
    {
        var staff = await actor.HasPermissionAsync("BILLING_READ", ct);
        return Ok(await db.PhieuCocs.AsNoTracking().Where(x => (!bookingId.HasValue || x.DatPhongId == bookingId) && (staff || db.DatPhongs.Any(b => b.Id == x.DatPhongId && b.KhachHang.TaiKhoanId == actor.AccountId))).OrderByDescending(x => x.Id).PageAsync(q, ct));
    }
    [HttpGet("refunds"), RequirePermission("BILLING_READ")]
    public async Task<IActionResult> Refunds([FromQuery] ListQuery q, CancellationToken ct) => Ok(await db.Set<PhieuHoanTien>().AsNoTracking().Where(x => q.Status == null || x.TrangThai == q.Status).OrderByDescending(x => x.Id).PageAsync(q, ct));
    [HttpPost("refunds"), RequirePermission("REFUND_WRITE")]
    public async Task<IActionResult> CreateRefund(RefundRequest r, CancellationToken ct)
    {
        Input.Money(r.Amount, "amount"); if (r.Amount <= 0 || (r.DepositId.HasValue ? 1 : 0) + (r.RoomPaymentId.HasValue ? 1 : 0) + (r.ServicePaymentId.HasValue ? 1 : 0) != 1) throw new InvalidArgumentException("Cần số tiền lớn hơn 0 và chọn đúng một khoản thanh toán / cọc gốc.");
        if (!await db.PhuongThucThanhToans.AnyAsync(x => x.Id == r.PaymentMethodId && x.TrangThai == "HOAT_DONG", ct)) throw new ResourceNotFoundException("Không tìm thấy phương thức thanh toán.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct); decimal available;
        if (r.DepositId.HasValue)
        {
            var source = await db.PhieuCocs.SingleOrDefaultAsync(x => x.Id == r.DepositId && x.TrangThai == "DA_THANH_TOAN", ct) ?? throw new ResourceNotFoundException("Không tìm thấy phiếu cọc.");
            var booking = await db.DatPhongs.SingleAsync(x => x.Id == source.DatPhongId, ct);
            if (booking.TrangThai is not ("DA_HUY" or "DA_TRA")) throw new InvalidArgumentException("Chỉ hoàn cọc cho booking đã hủy hoặc đã trả phòng.");
            var applied = await db.ApDungCocHoaDons.Where(a => a.PhieuCocId == source.Id && db.HoaDonPhongs.Any(i => i.Id == a.HoaDonPhongId && i.TrangThai != "DA_HUY")).SumAsync(a => (decimal?)a.SoTienApDung, ct) ?? 0;
            var reserved = await db.Set<PhieuHoanTien>().Where(x => x.PhieuCocId == source.Id && x.TrangThai != "DA_HUY").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
            available = source.SoTien - applied - reserved;
            if (booking.TrangThai == "DA_HUY")
            {
                var approved = await db.YeuCauHuyDatPhongs.Where(x => x.DatPhongId == booking.Id && x.TrangThai == "DA_DUYET").SumAsync(x => (decimal?)x.SoTienHoanDuyet, ct) ?? 0;
                var allReserved = await db.Set<PhieuHoanTien>().Where(x => x.PhieuCocId.HasValue && db.PhieuCocs.Any(d => d.Id == x.PhieuCocId && d.DatPhongId == booking.Id) && x.TrangThai != "DA_HUY").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0;
                available = Math.Min(available, approved - allReserved);
            }
        }
        else if (r.RoomPaymentId.HasValue)
        {
            var source = await db.ThanhToanHoaDonPhongs.SingleOrDefaultAsync(x => x.Id == r.RoomPaymentId && x.TrangThai == "THANH_CONG", ct) ?? throw new ResourceNotFoundException("Không tìm thấy khoản thanh toán.");
            if (!await db.HoaDonPhongs.AnyAsync(x => x.Id == source.HoaDonPhongId && x.TrangThai == "DA_HUY", ct)) throw new InvalidArgumentException("Hãy hủy hóa đơn gốc trước khi hoàn tiền khoản thanh toán của nó.");
            available = source.SoTien - (await db.Set<PhieuHoanTien>().Where(x => x.ThanhToanHdpId == source.Id && x.TrangThai != "DA_HUY").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0);
        }
        else
        {
            var source = await db.Set<ThanhToanDichVu>().SingleOrDefaultAsync(x => x.Id == r.ServicePaymentId && x.TrangThai == "THANH_CONG", ct) ?? throw new ResourceNotFoundException("Không tìm thấy khoản thanh toán.");
            if (!await db.Set<HoaDonDichVu>().AnyAsync(x => x.Id == source.HoaDonDichVuId && x.TrangThai == "DA_HUY", ct)) throw new InvalidArgumentException("Hãy hủy hóa đơn dịch vụ gốc trước khi hoàn tiền.");
            available = source.SoTien - (await db.Set<PhieuHoanTien>().Where(x => x.ThanhToanDvId == source.Id && x.TrangThai != "DA_HUY").SumAsync(x => (decimal?)x.SoTien, ct) ?? 0);
        }
        if (r.Amount > available) throw new InvalidArgumentException("Số tiền hoàn vượt quá số tiền còn được hoàn.");
        var row = new PhieuHoanTien { MaPhieuHoan = $"HT{Guid.NewGuid():N}", PhieuCocId = r.DepositId, ThanhToanHdpId = r.RoomPaymentId, ThanhToanDvId = r.ServicePaymentId, PhuongThucId = r.PaymentMethodId, NhanVienId = await actor.EmployeeIdAsync(ct), SoTien = r.Amount, LyDo = r.Reason, TrangThai = "CHO_XU_LY", ThoiGianHoan = DateTime.UtcNow };
        db.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Created($"/v1/refunds/{row.Id}", row);
    }
    [HttpPost("refunds/{id:long}:confirm"), RequirePermission("REFUND_CONFIRM")]
    public async Task<IActionResult> ConfirmRefund(long id, RefundConfirmRequest r, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (db.Database.IsRelational()) await db.Set<PhieuHoanTien>().FromSqlInterpolated($"SELECT * FROM phieu_hoan_tien WHERE id = {id} FOR UPDATE").ToListAsync(ct);
        var x = await db.Set<PhieuHoanTien>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy phiếu hoàn tiền.");
        Input.Text(r.Reference, 150, "reference");
        if (x.TrangThai == "THANH_CONG" && x.MaGiaoDich == r.Reference && (!r.PaymentMethodId.HasValue || r.PaymentMethodId == x.PhuongThucId)) return Ok(x);
        if (x.TrangThai != "CHO_XU_LY") throw new InvalidArgumentException("Phiếu hoàn này không xác nhận được (đã xử lý hoặc đã hủy).");
        // A QR receipt can be refunded by a separately verified bank transfer.
        // This endpoint records a refund already performed by the cashier.
        if (r.PaymentMethodId.HasValue) x.PhuongThucId = r.PaymentMethodId.Value;
        var method = await db.PhuongThucThanhToans.SingleOrDefaultAsync(m => m.Id == x.PhuongThucId && m.TrangThai == "HOAT_DONG", ct) ?? throw new ResourceNotFoundException("Không tìm thấy phương thức hoàn tiền đang hoạt động.");
        if (string.Equals(method.MaPhuongThuc, "VIETQR", StringComparison.OrdinalIgnoreCase))
            throw new InvalidArgumentException("Không hoàn tiền qua VietQR được. Hãy chọn phương thức thực tế đã dùng để trả khách (Chuyển khoản / Tiền mặt).");
        Input.OneOf(method.MaPhuongThuc, "TIEN_MAT", "CHUYEN_KHOAN", "THE", "CASH", "BANK_TRANSFER", "CARD");
        if (await db.Set<PhieuHoanTien>().AnyAsync(p => p.Id != id && p.MaGiaoDich == r.Reference && p.PhuongThucId == x.PhuongThucId, ct)) throw new AlreadyExistsException("Mã giao dịch hoàn tiền này đã được dùng.");
        x.TrangThai = "THANH_CONG"; x.MaGiaoDich = r.Reference; x.ThoiGianHoan = DateTime.UtcNow; x.NhanVienId = await actor.EmployeeIdAsync(ct);
        await db.SaveChangesAsync(ct);
        if (x.PhieuCocId.HasValue)
        {
            var deposit = await db.PhieuCocs.SingleAsync(p => p.Id == x.PhieuCocId, ct);
            var refunded = await db.Set<PhieuHoanTien>().Where(p => p.PhieuCocId == deposit.Id && p.TrangThai == "THANH_CONG").SumAsync(p => p.SoTien, ct);
            if (refunded >= deposit.SoTien)
            {
                var order = await db.Set<DepositPaymentOrder>().SingleOrDefaultAsync(p => p.BookingId == deposit.DatPhongId && p.TransactionId == deposit.MaGiaoDich, ct);
                if (order is not null) order.Status = "REFUNDED";
            }
            var booking = await db.DatPhongs.Include(b => b.KhachHang).SingleAsync(b => b.Id == deposit.DatPhongId, ct);
            if (booking.KhachHang.TaiKhoanId.HasValue)
                await notifications.SendAsync("PAYMENT", "Đã hoàn tiền cọc", $"Phiếu hoàn {x.MaPhieuHoan}: {Money.Vnd(x.SoTien)}.", [booking.KhachHang.TaiKhoanId.Value], actor.AccountId, booking, ct);
        }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Ok(x);
    }
    [HttpGet("shifts"), RequirePermission("BILLING_READ")]
    public async Task<IActionResult> Shifts([FromQuery] ListQuery q, CancellationToken ct) => Ok(await db.CaLamViecs.AsNoTracking().Where(x => q.Status == null || x.TrangThai == q.Status).OrderByDescending(x => x.Id).PageAsync(q, ct));
    /// <summary>A2: ca thu ngân đang mở của chính người đăng nhập (app cảnh báo khi thu tiền mà chưa mở ca).</summary>
    [HttpGet("shifts/mine")]
    public async Task<IActionResult> MyShift(CancellationToken ct)
    {
        long? employee = null;
        try { employee = await actor.EmployeeIdAsync(ct); } catch (PermissionDeniedException) { }
        var open = employee is null ? null : await db.CaLamViecs.AsNoTracking().Where(x => x.NhanVienId == employee && x.TrangThai == "DANG_MO")
            .OrderByDescending(x => x.BatDauLuc).Select(x => new { x.Id, x.BatDauLuc }).FirstOrDefaultAsync(ct);
        return Ok(new { Open = open is not null, ShiftId = open?.Id, StartedAt = open is null ? (DateTime?)null : HotelTime.Local(open.BatDauLuc) });
    }
    [HttpPost("shifts"), RequirePermission("BILLING_PAYMENT_WRITE")]
    public async Task<IActionResult> Open(OpenShiftRequest r, CancellationToken ct)
    {
        Input.Money(r.OpeningCash, "opening_cash"); var employee = await actor.EmployeeIdAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (await db.CaLamViecs.AnyAsync(x => x.NhanVienId == employee && x.TrangThai == "DANG_MO", ct)) throw new AlreadyExistsException("Nhân viên đang có một ca chưa đóng.");
        var x = new CaLamViec { NhanVienId = employee, BatDauLuc = DateTime.UtcNow, TienDauCa = r.OpeningCash, TrangThai = "DANG_MO" }; db.Add(x); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Created($"/v1/shifts/{x.Id}", x);
    }
    [HttpGet("shifts/{id:long}/reconciliation"), RequirePermission("BILLING_READ")]
    public async Task<IActionResult> Reconciliation(long id, CancellationToken ct) => Ok(new { Totals = await ShiftTotals(id, ct), Reconciliations = await db.Set<DoiSoatCa>().AsNoTracking().Where(x => x.CaLamViecId == id).ToListAsync(ct) });
    private async Task<Dictionary<long, decimal>> ShiftTotals(long id, CancellationToken ct)
    {
        var shift = await db.CaLamViecs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy ca làm việc.");
        var room = await db.ThanhToanHoaDonPhongs.Where(x => x.CaLamViecId == id && x.TrangThai == "THANH_CONG").Select(x => new { x.PhuongThucId, x.SoTien }).ToListAsync(ct);
        var service = await db.Set<ThanhToanDichVu>().Where(x => x.CaLamViecId == id && x.TrangThai == "THANH_CONG").Select(x => new { x.PhuongThucId, x.SoTien }).ToListAsync(ct);
        var deposits = await db.PhieuCocs.Where(x => x.CaLamViecId == id && x.TrangThai == "DA_THANH_TOAN").Select(x => new { x.PhuongThucId, x.SoTien }).ToListAsync(ct);
        // Tiền thu ngân trả lại cho khách trong ca (phiếu hoàn đã chi) làm giảm số tiền phải có trong ca.
        var end = shift.KetThucLuc ?? DateTime.UtcNow;
        var refunds = await db.Set<PhieuHoanTien>().Where(x => x.NhanVienId == shift.NhanVienId && x.TrangThai == "THANH_CONG"
                && x.ThoiGianHoan >= shift.BatDauLuc && x.ThoiGianHoan <= end)
            .Select(x => new { x.PhuongThucId, SoTien = -x.SoTien }).ToListAsync(ct);
        return room.Concat(service).Concat(deposits).Concat(refunds).GroupBy(x => x.PhuongThucId).ToDictionary(g => g.Key, g => g.Sum(x => x.SoTien));
    }
    [HttpPost("shifts/{id:long}:close"), RequirePermission("BILLING_PAYMENT_WRITE")]
    public async Task<IActionResult> Close(long id, CloseShiftRequest r, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (db.Database.IsRelational()) await db.CaLamViecs.FromSqlInterpolated($"SELECT * FROM ca_lam_viec WHERE id = {id} FOR UPDATE").ToListAsync(ct);
        var x = await db.CaLamViecs.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException("Không tìm thấy ca làm việc.");
        if (x.NhanVienId != await actor.EmployeeIdAsync(ct) || x.TrangThai != "DANG_MO") throw new InvalidArgumentException("Chỉ người mở ca mới đóng được ca.");
        var totals = await ShiftTotals(id, ct);
        if (r.Lines.Select(l => l.PaymentMethodId).Distinct().Count() != r.Lines.Count || totals.Keys.Except(r.Lines.Select(l => l.PaymentMethodId)).Any()) throw new InvalidArgumentException("Mỗi phương thức thanh toán chỉ nhập một lần khi đối soát.");
        foreach (var line in r.Lines)
        {
            Input.Money(line.ActualTotal, "actual_total"); if (!await db.PhuongThucThanhToans.AnyAsync(m => m.Id == line.PaymentMethodId, ct)) throw new InvalidArgumentException("Unknown payment method.");
            var total = totals.GetValueOrDefault(line.PaymentMethodId); db.Add(new DoiSoatCa { CaLamViecId = id, PhuongThucId = line.PaymentMethodId, TongHeThong = total, TongThucTe = line.ActualTotal, ChenhLech = line.ActualTotal - total, GhiChu = line.Note, DoiSoatLuc = DateTime.UtcNow });
        }
        x.TrangThai = "DA_DONG"; x.KetThucLuc = DateTime.UtcNow; await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Ok(x);
    }
}
