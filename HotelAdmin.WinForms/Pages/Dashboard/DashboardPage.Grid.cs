using System.Globalization;
using HotelAdmin.Controls;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// [TQ-G4] Trang Tổng quan – phần LƯỚI BOOKING: lọc, tìm kiếm, dòng hiển thị.
public sealed partial class DashboardPage
{
    // ======================================================================
    // Lưới booking
    // ======================================================================
    private void BindGrid()
    {
        IEnumerable<BookingListItem> rows = bookings.OrderByDescending(b => b.Id);
        var q = search.Text.Trim();
        if (q.Length > 0) rows = rows.Where(b => b.BookingCode.Contains(q, StringComparison.OrdinalIgnoreCase));
        if (statusFilter.SelectedItem is StatusOption opt) rows = rows.Where(b => b.Status == opt.Code);
        grid.DataSource = rows.Take(200).Select(b => new BookingRow(b.BookingCode, b.CheckIn, b.CheckOut, Nights(b), b.Total, b.Status)).ToList();
    }

    private static int Nights(BookingListItem b) => Math.Max(1, (b.CheckOut.Date - b.CheckIn.Date).Days);

    private static string Short(string text) => text.Length > 60 ? text[..57] + "..." : text;

    /// <summary>Dòng hiển thị trên lưới (DataPropertyName khớp tên property).</summary>
    public sealed record BookingRow(string BookingCode, DateTime CheckIn, DateTime CheckOut, int Nights, decimal Total, string Status);

    private sealed record StatusOption(string Code)
    {
        public override string ToString() => StatusStyles.ForBooking(Code).Label;
    }
}
