using BookStore.Admin.Forms;
using BookStore.Admin.Infrastructure;
using BookStore.Business.Services;
using BookStore.Domain;

namespace BookStore.Admin.Views;

/// <summary>
/// Tổng quan (UC 18.1): số liệu chính, doanh thu 7 ngày, sách bán chạy, đơn hàng gần đây.
/// Các ô chỉ số là liên kết mở màn hình chức năng tương ứng; nháy đúp đơn gần đây để xem chi tiết đơn.
/// </summary>
public class DashboardView : ViewBase
{
    public override string Title => "Dashboard";

    private readonly StatTile _books = new("Đầu sách đang bán", Ui.Primary, "📚");
    private readonly StatTile _customers = new("Khách hàng", Ui.Success, "👥");
    private readonly StatTile _orders = new("Tổng đơn hàng", Ui.Purple, "🧾");
    private readonly StatTile _pending = new("Đơn chờ xác nhận", Ui.Warning, "⏳");
    private readonly StatTile _revenueMonth = new("Doanh thu tháng này", Ui.Accent, "📈");
    private readonly StatTile _revenueToday = new("Doanh thu hôm nay", Color.FromArgb(14, 150, 160), "💰");
    private readonly StatTile _lowStock = new("Sách sắp hết hàng", Ui.Danger, "⚠");
    private readonly BarChart _chart = new() { Dock = DockStyle.Fill, ChartTitle = "Doanh thu 7 ngày gần nhất (đơn hoàn tất)", BarColor = Ui.Primary };
    private readonly DataGridView _topBooks = Ui.Grid();
    private readonly DataGridView _recent = Ui.Grid();

    public DashboardView(ServiceRunner services, AppSession session) : base(services, session)
    {
        var toolbar = Ui.Toolbar();
        toolbar.Controls.Add(Ui.Button("↻ Làm mới", async (_, _) => await Safe(LoadDataAsync)));
        toolbar.Controls.Add(Ui.Label($"Xin chào {session.User.FullName}! Bấm vào ô chỉ số để mở màn hình tương ứng.", Ui.BaseFont, Ui.Muted));

        var tiles = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = Ui.Background };
        tiles.Controls.AddRange(new Control[] { _books, _customers, _orders, _pending, _revenueToday, _revenueMonth, _lowStock });
        // Chia đều độ rộng để 7 ô luôn nằm trên một hàng (tối thiểu 170px, màn hình hẹp thì tự xuống dòng)
        tiles.SizeChanged += (_, _) =>
        {
            var all = tiles.Controls.OfType<StatTile>().ToList();
            int w = Math.Max(170, (tiles.ClientSize.Width - 14 * all.Count - 2) / all.Count);
            foreach (var t in all) t.Width = w;
        };

        // Liên kết từ Dashboard tới màn hình chức năng
        _books.LinkTo(() => Open<BooksView>());
        _customers.LinkTo(() => Open<CustomersView>());
        _orders.LinkTo(() => Open<OrdersView>(v => v.FilterStatus(null)));                  // tất cả đơn
        _pending.LinkTo(() => Open<OrdersView>(v => v.FilterStatus(OrderStatus.Pending)));  // chỉ đơn chờ xác nhận
        _revenueToday.LinkTo(() => Open<ReportsView>());
        _revenueMonth.LinkTo(() => Open<ReportsView>());
        _lowStock.LinkTo(() => Open<InventoryView>(v => v.ShowLowStockOnly()));            // chỉ sách sắp hết

        _topBooks.Col("Title", "Sách bán chạy (30 ngày)", 200);
        _topBooks.Col("Quantity", "SL bán", 60, "int");
        _topBooks.Col("Revenue", "Doanh thu", 90, "money");

        _recent.Col("Id", "Mã đơn", 50, "int");
        _recent.Col("OrderDate", "Ngày đặt", 90, "date");
        _recent.Col("CustomerName", "Khách hàng", 120);
        _recent.Col("Total", "Tổng tiền", 90, "money");
        _recent.Col("StatusText", "Trạng thái", 90);
        _recent.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex < 0 || _recent.Selected<OrderListItem>() is not { } o) return;
            await Safe(async () =>
            {
                if (await OrderDetailForm.ShowAsync(this, Services, Session, o.Id)) await LoadDataAsync();
            });
        };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = Ui.Background };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
        grid.Controls.Add(Card(_chart, null), 0, 0);
        grid.Controls.Add(Card(_topBooks, null), 1, 0);
        grid.Controls.Add(Card(_recent, "Đơn hàng gần đây (nháy đúp để xem chi tiết)"), 0, 1);
        grid.SetColumnSpan(grid.GetControlFromPosition(0, 1)!, 2);

        Controls.Add(grid);
        Controls.Add(tiles);
        Controls.Add(toolbar);
    }

    /// <summary>
    /// Mở màn hình chức năng trong MainForm. Dùng BeginInvoke để chuyển màn hình sau khi sự kiện click kết thúc,
    /// vì ShowView sẽ giải phóng chính Dashboard này.
    /// </summary>
    private Task Open<TView>(Action<TView>? configure = null) where TView : ViewBase
    {
        if (FindForm() is MainForm main) main.BeginInvoke(new Action(() => _ = main.ShowView(configure)));
        return Task.CompletedTask;
    }

    /// <summary>Thẻ bo góc chứa biểu đồ / bảng.</summary>
    private static Control Card(Control inner, string? title)
    {
        var panel = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 14, 16), Margin = new Padding(0, 0, 14, 14) };
        panel.Controls.Add(inner);
        if (title != null)
            panel.Controls.Add(new Label
            {
                Text = title, Dock = DockStyle.Top, Height = 32, Font = Ui.HeaderFont, ForeColor = Ui.PrimaryDark,
                BackColor = Ui.Surface, UseMnemonic = false
            });
        return panel;
    }

    public override async Task LoadDataAsync()
    {
        var d = await Run<ReportService, DashboardDto>(s => s.GetDashboardAsync());
        _books.Value = d.TotalBooks.ToString("N0");
        _customers.Value = d.TotalCustomers.ToString("N0");
        _orders.Value = d.TotalOrders.ToString("N0");
        _pending.Value = d.PendingOrders.ToString("N0");
        _revenueMonth.Value = Ui.Money(d.RevenueThisMonth);
        _revenueToday.Value = Ui.Money(d.RevenueToday);
        _lowStock.Value = d.LowStockBooks.ToString("N0");
        _chart.ValueFormatter = Ui.Money;
        _chart.SetData(d.Last7Days.Select(p => (p.Label, p.BookRevenue)));
        _topBooks.Bind(d.TopBooks);
        _recent.Bind(d.RecentOrders);
    }
}
