using Microsoft.EntityFrameworkCore;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Domain.Entities;
using Quanlychuoikhachsan.Infrastructure.Persistence;

namespace Quanlychuoikhachsan.Application.Reports;

/// <summary>Lớp nghiệp vụ (BLL): tổng hợp doanh thu, công suất phòng và các chỉ số trang Tổng quan.</summary>
public sealed class ReportService(HotelDbContext db) : IReportService
{
    /// <inheritdoc />
    public async Task<DashboardResponse> DashboardAsync(ReportRange range, CancellationToken ct)
    {
        // B1. Doanh thu và công suất dùng lại 2 hàm bên dưới
        var revenue = await RevenueAsync(range, ct);
        var occupancy = await OccupancyAsync(range, ct);

        // B2. Số đặt phòng được tạo trong kỳ (theo ngày đặt)
        var from = HotelTime.StartOfDayUtc(range.From);
        var to = HotelTime.StartOfDayUtc(range.To.AddDays(1));
        var bookings = await db.DatPhongs.CountAsync(x => x.NgayDat >= from && x.NgayDat < to, ct);

        // B3. Công nợ = Σ (tổng hóa đơn − cọc đã trừ − tiền đã thanh toán) của hóa đơn phòng chưa thanh toán xong
        var outstanding = await OutstandingAsync(ct);

        // B4. Trả kết quả
        return new DashboardResponse(range.From, range.To,
            revenue.RoomRevenue, revenue.ServiceRevenue, revenue.Compensation, outstanding,
            bookings, occupancy.OccupiedRoomNights, occupancy.AvailableRoomNights,
            occupancy.Occupancy, occupancy.Adr, occupancy.RevPar);
    }

    /// <inheritdoc />
    public async Task<RevenueReportResponse> RevenueAsync(ReportRange range, CancellationToken ct)
    {
        var from = HotelTime.StartOfDayUtc(range.From);
        var to = HotelTime.StartOfDayUtc(range.To.AddDays(1));

        // B1. Hóa đơn phòng đã lập trong kỳ (bỏ nháp, đã hủy)
        var invoices = await db.HoaDonPhongs
            .Where(x => x.NgayLap >= from && x.NgayLap < to)
            .Where(x => x.TrangThai != ReportStatus.InvoiceCancelled && x.TrangThai != ReportStatus.InvoiceDraft)
            .ToListAsync(ct);

        // B2. Tổng hóa đơn dịch vụ đã lập trong kỳ
        var service = await db.Set<HoaDonDichVu>()
            .Where(x => x.NgayLap >= from && x.NgayLap < to)
            .Where(x => x.TrangThai != ReportStatus.InvoiceCancelled && x.TrangThai != ReportStatus.InvoiceDraft)
            .SumAsync(x => (decimal?)x.TongTien, ct) ?? 0;

        // B3. Tách các khoản của hóa đơn phòng
        var room = invoices.Sum(x => x.TienPhong + x.TienPhuThu);
        var compensation = invoices.Sum(x => x.TienBoiThuong);
        var vat = invoices.Sum(x => x.TienThue);

        // B4. Tổng doanh thu
        var total = room + service + compensation + vat;
        return new RevenueReportResponse(range.From, range.To, room, service, compensation, vat, total);
    }

    /// <summary>
    /// Công suất phòng:
    ///  - Phòng-đêm sẵn có (Available) = số phòng đang hoạt động × số ngày trong kỳ.
    ///  - Phòng-đêm có khách (Occupied) = số đêm lưu trú của khách đang ở / đã trả trong kỳ.
    ///  - Công suất (%) = Occupied × 100 ÷ Available.
    ///  - ADR = doanh thu phòng ÷ Occupied (giá bình quân mỗi đêm bán được).
    ///  - RevPAR = doanh thu phòng ÷ Available.
    /// </summary>
    public async Task<OccupancyReportResponse> OccupancyAsync(ReportRange range, CancellationToken ct)
    {
        // B1. Phòng-đêm sẵn có
        var days = Math.Max(1, range.To.DayNumber - range.From.DayNumber + 1);
        var rooms = await db.Phongs.CountAsync(x => x.TrangThai != ReportStatus.RoomOutOfService, ct);
        var available = rooms * days;

        // B2. Giá từng đêm đã bán (khách đang ở hoặc đã trả phòng)
        var sold = await (
            from night in db.GiaDemDatPhongs
            join detail in db.ChiTietDatPhongs on night.ChiTietDatPhongId equals detail.Id
            where night.NgayLuuTru >= range.From && night.NgayLuuTru <= range.To
                && (detail.TrangThai == ReportStatus.StayInHouse || detail.TrangThai == ReportStatus.StayCheckedOut)
            select night.GiaSauDieuChinh)
            .ToListAsync(ct);
        var occupied = sold.Count;
        var roomRevenue = sold.Sum();

        // B3. Các chỉ số (làm tròn 2 chữ số, tránh chia cho 0)
        var occupancy = available == 0 ? 0 : decimal.Round(occupied * 100m / available, 2);
        var adr = occupied == 0 ? 0 : decimal.Round(roomRevenue / occupied, 2);
        var revPar = available == 0 ? 0 : decimal.Round(roomRevenue / available, 2);

        return new OccupancyReportResponse(range.From, range.To, available, occupied, occupancy, adr, revPar);
    }

    /// <summary>Công nợ hiện tại: số tiền còn phải thu của các hóa đơn phòng đã phát hành nhưng chưa thanh toán xong.</summary>
    private async Task<decimal> OutstandingAsync(CancellationToken ct)
    {
        // Mỗi hóa đơn: còn nợ = tổng tiền − cọc đã áp dụng − thanh toán thành công
        var dues = await db.HoaDonPhongs
            .Where(x => x.TrangThai != ReportStatus.InvoicePaid
                && x.TrangThai != ReportStatus.InvoiceCancelled
                && x.TrangThai != ReportStatus.InvoiceDraft)
            .Select(x => x.TongTien
                - (db.ApDungCocHoaDons.Where(d => d.HoaDonPhongId == x.Id).Sum(d => (decimal?)d.SoTienApDung) ?? 0)
                - (db.ThanhToanHoaDonPhongs.Where(p => p.HoaDonPhongId == x.Id && p.TrangThai == ReportStatus.PaymentSuccess).Sum(p => (decimal?)p.SoTien) ?? 0))
            .ToListAsync(ct);

        // Hóa đơn trả dư (số âm) không làm giảm công nợ của hóa đơn khác
        return dues.Sum(x => Math.Max(0, x));
    }
}
