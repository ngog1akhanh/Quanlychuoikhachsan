using System.Globalization;
using HotelAdmin.Controls;
using HotelAdmin.Models;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// [TQ-G1..G4] Trang Tổng quan – phần BỐ CỤC: dựng các thẻ KPI, biểu đồ, bảng booking.
public sealed partial class DashboardPage
{
    // ======================================================================
    // Bố cục
    // ======================================================================
    private void BuildUi()
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = AppTheme.Background };
        Controls.Add(scroll);

        // Lưới ngoài: trái 75% (nội dung chính) | phải 25% (cột phụ)
        var outer = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 144 + 330 + 330 + 470,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = AppTheme.Background,
            Margin = new Padding(0)
        };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 75));
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        scroll.Controls.Add(outer);

        // ---- Cột trái ----
        var left = NewTable(1, [144, 330, 330, 470]);
        outer.Controls.Add(left, 0, 0);

        var kpiRow = NewTable(4, [100], horizontal: true);
        foreach (var c in new[] { cardArrivals, cardDepartures, cardRevenue, cardOccupancy })
        {
            c.Dock = DockStyle.Fill;
            c.Margin = new Padding(8);
            kpiRow.Controls.Add(c);
        }
        left.Controls.Add(kpiRow, 0, 0);

        var chartRow1 = NewTable(2, [100], horizontal: true, weights: [36, 64]);
        var (roomCard, roomBody, _) = CreateCard("Tình trạng phòng");
        roomBody.Controls.Add(roomBar);
        chartRow1.Controls.Add(roomCard, 0, 0);
        var (revCard, revBody, revHeader) = CreateCard("Doanh thu 6 tháng gần nhất");
        revHeader.Controls.Add(Chip("6 tháng"));
        revBody.Controls.Add(revenueChart);
        chartRow1.Controls.Add(revCard, 1, 0);
        left.Controls.Add(chartRow1, 0, 1);

        var chartRow2 = NewTable(2, [100], horizontal: true, weights: [55, 45]);
        var (arrCard, arrBody, arrHeader) = CreateCard("Lượt nhận phòng ±3 ngày");
        arrHeader.Controls.Add(Chip("7 ngày"));
        arrBody.Controls.Add(arrivalsChart);
        chartRow2.Controls.Add(arrCard, 0, 0);
        var (donutCard, donutBody, _) = CreateCard("Booking theo trạng thái");
        donutBody.Controls.Add(statusDonut);
        chartRow2.Controls.Add(donutCard, 1, 0);
        left.Controls.Add(chartRow2, 0, 2);

        var (listCard, listBody, listHeader) = CreateCard("Danh sách đặt phòng");
        statusFilter.Items.Add("Tất cả trạng thái");
        foreach (var code in new[] { "CHO_COC", "BOOKED", "DANG_O", "DA_TRA", "DA_HUY", "NO_SHOW" })
            statusFilter.Items.Add(new StatusOption(code));
        statusFilter.SelectedIndex = 0;
        statusFilter.SelectedIndexChanged += (_, _) => BindGrid();
        search.Inner.TextChanged += (_, _) => BindGrid();
        listHeader.Controls.Add(statusFilter);
        listHeader.Controls.Add(search);
        listHeader.Height = 44;
        BuildGridColumns();
        listBody.Controls.Add(grid);
        left.Controls.Add(listCard, 0, 3);

        // ---- Cột phải ----
        var right = NewTable(1, [474, 800]);
        outer.Controls.Add(right, 1, 0);

        var (monthCard, monthBody, _) = CreateCard("Hiệu quả tháng này");
        monthTitle.Dock = DockStyle.Top;
        monthTitle.Height = 70;
        monthTitle.Font = AppTheme.Kpi;
        monthTitle.ForeColor = AppTheme.Text;
        monthTitle.BackColor = Color.Transparent;
        monthTitle.TextAlign = ContentAlignment.MiddleLeft;
        monthBody.Controls.Add(monthMetrics);
        monthBody.Controls.Add(monthTitle);
        right.Controls.Add(monthCard, 0, 0);

        var (todayCard, todayBody, _) = CreateCard("Lịch hôm nay");
        todayTitle.Dock = DockStyle.Top;
        todayTitle.Height = 30;
        todayTitle.Font = AppTheme.Small;
        todayTitle.ForeColor = AppTheme.TextMuted;
        todayTitle.BackColor = Color.Transparent;
        todayBody.Controls.Add(todayList);
        todayBody.Controls.Add(todayTitle);
        right.Controls.Add(todayCard, 0, 1);

        // Chiều cao lưới ngoài = tổng 2 cột lớn hơn
        outer.Height = Math.Max(144 + 330 + 330 + 470, 474 + 800);
    }

    private static TableLayoutPanel NewTable(int count, int[] sizes, bool horizontal = false, int[]? weights = null)
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = AppTheme.Background,
            ColumnCount = horizontal ? count : 1,
            RowCount = horizontal ? 1 : count
        };
        if (horizontal)
        {
            for (var i = 0; i < count; i++)
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, weights is null ? 100f / count : weights[i]));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        }
        else
        {
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var s in sizes) table.RowStyles.Add(new RowStyle(SizeType.Absolute, s));
        }
        return table;
    }

    private static PillLabel Chip(string text)
    {
        var chip = new PillLabel { Text = text, FillColor = AppTheme.Lime, ForeColor = AppTheme.Text, Height = 28, Margin = new Padding(0, 4, 0, 0) };
        chip.AutoFit();
        return chip;
    }

    private void BuildGridColumns()
    {
        grid.AutoGenerateColumns = false;
        grid.AddText(nameof(BookingRow.BookingCode), "Mã booking", 120);
        grid.AddText(nameof(BookingRow.CheckIn), "Nhận phòng", 110, "dd/MM/yyyy HH:mm");
        grid.AddText(nameof(BookingRow.CheckOut), "Trả phòng", 110, "dd/MM/yyyy HH:mm");
        grid.AddText(nameof(BookingRow.Nights), "Số đêm", 60, null, DataGridViewContentAlignment.MiddleCenter);
        grid.AddText(nameof(BookingRow.Total), "Tổng tiền", 100, "#,0 đ", DataGridViewContentAlignment.MiddleRight);
        grid.AddStatus(nameof(BookingRow.Status), "Trạng thái", v => StatusStyles.ForBooking(v as string), 110);
    }
}
