using HotelAdmin.Controls;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Pages;

// Bố cục "xếp hạng" dùng chung cho 3 tab: Sản phẩm, HĐ theo nhân viên, HĐ theo khách hàng (07/12/2026).
//  - Hàng bộ lọc có thêm ô "Hiển thị: Top 5 / Top 10 / Tất cả" (đổi là vẽ lại ngay, không gọi lại API).
//  - Trái: biểu đồ cột top 5 theo kỳ, chú thích nằm dưới; bấm "Xem biểu đồ" ở một dòng để làm nổi đối tượng đó.
//  - Phải: bảng PivotGrid (mỗi dòng một đối tượng, mỗi cột một kỳ, tiêu đề 2 tầng theo năm, dòng tổng cuối bảng),
//    dưới bảng có ghi chú "Đang hiển thị …" và nút "Xem thêm · Top N+10".
public sealed partial class ReportsPage
{
    /// <summary>Một đối tượng được xếp hạng: Values[i] = số tiền ở kỳ thứ i (cùng thứ tự với nhãn kỳ).</summary>
    private sealed record RankItem(object Key, string Name, string Sub, decimal[] Values, decimal Total);

    /// <summary>Phần biểu đồ + bảng xếp hạng của một tab; giữ dữ liệu lần tải gần nhất để vẽ lại khi đổi Top.</summary>
    private sealed class Ranking
    {
        public required BarChart Chart { get; init; }
        public required PivotGrid Grid { get; init; }
        public required ComboBox Top { get; init; }
        public required Label Note { get; init; }
        public required FlatButton More { get; init; }
        /// <summary>Danh từ của đối tượng: "sản phẩm", "nhân viên", "khách hàng".</summary>
        public required string Noun { get; init; }

        private IReadOnlyList<string> labels = [];
        private List<RankItem> items = [];
        private int extra;
        private object? focus;

        private int TopN => ((Choice<int>)Top.SelectedItem!).Value;

        /// <summary>Đổ dữ liệu mới (sau khi bấm Xem): items đã sắp giảm dần theo tổng.</summary>
        public void SetData(IReadOnlyList<string> periodLabels, List<RankItem> ranked)
        {
            labels = periodLabels;
            items = ranked;
            extra = 0;
            focus = null;
            Render();
        }

        public void ResetMore() { extra = 0; Render(); }

        public void ShowMore() { extra += 10; Render(); }

        public void ToggleFocus(object? key) { focus = Equals(focus, key) ? null : key; Render(); }

        private void Render()
        {
            var n = TopN;
            var count = n == 0 ? items.Count : Math.Min(items.Count, n + extra);
            var shown = items.Take(count).ToList();

            // [XH-1] Bảng: các dòng đang hiện + dòng "Tổng trong kỳ"
            var lines = shown.Select((x, i) => new PivotGrid.Line($"{i + 1}. {x.Name}", x.Sub, x.Values, x.Total, x.Key)).ToList();
            lines.Add(new PivotGrid.Line("Tổng trong kỳ", null,
                Enumerable.Range(0, labels.Count).Select(j => shown.Sum(x => j < x.Values.Length ? x.Values[j] : 0)).ToArray(),
                shown.Sum(x => x.Total), null, true));
            Grid.FocusKey = focus;
            Grid.SetData(n == 0 ? $"Tất cả {Noun}" : $"Top {count} {Noun}", labels, lines);
            Note.Text = items.Count == 0 ? "Không có dữ liệu trong kỳ."
                : $"Đang hiển thị {count}/{items.Count} {Noun}" + (n == 0 ? "" : $" dẫn đầu theo bộ lọc Top {n}");
            More.Visible = n != 0 && count < items.Count;
            More.Text = $"Xem thêm · Top {count + 10}";

            // [XH-2] Biểu đồ: 5 đối tượng dẫn đầu (+ đối tượng đang chọn nếu nằm ngoài top 5).
            // Màu theo thứ hạng trong toàn bộ kết quả; đang chọn một đối tượng thì các cột khác chuyển xám.
            var series = items.Take(5).ToList();
            if (focus is not null && series.All(x => !Equals(x.Key, focus)) && items.FirstOrDefault(x => Equals(x.Key, focus)) is { } f) series.Add(f);
            Chart.SetData(labels.ToArray(), series.Select(x =>
            {
                var rank = items.IndexOf(x);
                var color = focus is not null && !Equals(focus, x.Key) ? AppTheme.Border : SeriesPalette[rank % SeriesPalette.Length];
                return new BarSeries(x.Name, color, x.Values.Select(v => (double)v).ToArray());
            }).ToArray());
        }
    }

    /// <summary>
    /// Thêm ô "Hiển thị" vào hàng lọc, thẻ biểu đồ (trái) và thẻ bảng xếp hạng (phải) vào tab. noun: "sản phẩm" / "nhân viên"…
    /// </summary>
    private static Ranking AddRanking(ReportView r, string chartTitle, string gridTitle, string noun)
    {
        // [XH-G1] Ô "Hiển thị" (Top 5 / Top 10 / Tất cả), đặt trước nút Xem / Xuất Excel
        var top = Inputs.Combo([new Choice<int>("Top 5", 5), new Choice<int>("Top 10", 10), new Choice<int>("Tất cả", 0)]);
        top.Width = 110;
        r.AddFilter(Inputs.Caption("Hiển thị", AppTheme.SmallBold, AppTheme.TextSoft));
        r.AddFilter(top);
        r.MoveActionsToEnd();

        // [XH-G3] Biểu đồ bên trái
        var chart = MoneyChart();
        chart.LegendBottom = true;
        chart.FadeCurrent = false;
        r.Card(chartTitle, chart, 0, 0);

        // [XH-G4] Bảng bên phải + chân bảng (ghi chú, nút Xem thêm)
        var grid = new PivotGrid { Dock = DockStyle.Fill };
        var note = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = AppTheme.Small, ForeColor = AppTheme.TextMuted, BackColor = Color.Transparent };
        var more = new FlatButton { Text = "Xem thêm", Size = new Size(160, 32), Dock = DockStyle.Right, FillColor = AppTheme.Surface, BorderColor = AppTheme.Border, Visible = false };
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 8, 0, 2), BackColor = Color.Transparent };
        footer.Controls.Add(note);
        footer.Controls.Add(more);
        var host = new Panel { BackColor = Color.Transparent };
        host.Controls.Add(grid);
        host.Controls.Add(footer);
        r.Card(gridTitle, host, 1, 0);
        r.Grids.Add((gridTitle, grid));
        r.SetColumnWidths(42, 58);

        var ranking = new Ranking { Chart = chart, Grid = grid, Top = top, Note = note, More = more, Noun = noun };
        top.SelectionChangeCommitted += (_, _) => ranking.ResetMore();
        more.Click += (_, _) => ranking.ShowMore();
        grid.FocusToggled += ranking.ToggleFocus;
        return ranking;
    }

    /// <summary>Cột số tiền theo kỳ của một đối tượng từ các dòng (nhãn kỳ, số tiền) của API.</summary>
    private static decimal[] ByLabel(IReadOnlyList<string> labels, IEnumerable<(string Label, decimal Amount)> rows)
    {
        var map = rows.GroupBy(x => x.Label).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        return labels.Select(l => map.GetValueOrDefault(l)).ToArray();
    }
}
