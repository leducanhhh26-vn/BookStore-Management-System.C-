using BookStore.Data;
using BookStore.Domain;
using Microsoft.EntityFrameworkCore;

namespace BookStore.Business.Services;

public record RevenuePoint(string Label, DateTime Start, int OrderCount, decimal BookRevenue, decimal ShippingFee)
{
    public decimal Total => BookRevenue + ShippingFee;
}

public record TopBookItem(int BookId, string Title, int Quantity, decimal Revenue);
public record StatusCount(OrderStatus Status, int Count)
{
    public string StatusText => Status.ToVietnamese();
}
public record CategoryStockItem(string CategoryName, int BookCount, int TotalStock, decimal StockValue, int LowStockCount);
/// <summary>Số lượng bán và doanh thu sách của một thể loại (UC9.3).</summary>
public record CategoryRevenueItem(string CategoryName, int Quantity, decimal Revenue, decimal Percent);
/// <summary>Kết quả xử lý đơn của một nhân viên (UC9.4). StaffId = null là nhóm đơn chưa phân công.</summary>
public record StaffPerformanceItem(int? StaffId, string StaffName, int CompletedCount, int CancelledCount, decimal BookRevenue);

public class DashboardDto
{
    public int TotalBooks { get; set; }
    public int TotalCustomers { get; set; }
    public int TotalOrders { get; set; }
    public int PendingOrders { get; set; }
    public int LowStockBooks { get; set; }
    public decimal RevenueToday { get; set; }
    public decimal RevenueThisMonth { get; set; }
    public int OrdersThisMonth { get; set; }
    public List<RevenuePoint> Last7Days { get; set; } = new();
    public List<TopBookItem> TopBooks { get; set; } = new();
    public List<OrderListItem> RecentOrders { get; set; } = new();
}

public enum RevenueGrouping { Day, Month }

/// <summary>
/// Thống kê – báo cáo. Quy ước doanh thu:
///  - Chỉ tính đơn HOÀN TẤT, theo ngày hoàn tất (CompletedAt).
///  - Doanh thu sách = Tiền sách − Giảm giá; phí vận chuyển trình bày riêng.
/// </summary>
public class ReportService
{
    private readonly BookStoreDbContext _db;
    public ReportService(BookStoreDbContext db) => _db = db;

    private record CompletedRow(DateTime CompletedAt, decimal BookRevenue, decimal ShippingFee);

    private async Task<List<CompletedRow>> CompletedOrdersAsync(DateTime from, DateTime toExclusive) =>
        await _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Completed && o.CompletedAt >= from && o.CompletedAt < toExclusive)
            .Select(o => new CompletedRow(o.CompletedAt!.Value, o.Subtotal - o.DiscountAmount, o.ShippingFee))
            .ToListAsync();

    public async Task<DashboardDto> GetDashboardAsync()
    {
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);

        var monthRows = await CompletedOrdersAsync(monthStart, today.AddDays(1));
        return new DashboardDto
        {
            TotalBooks = await _db.Books.CountAsync(b => !b.IsHidden),
            TotalCustomers = await _db.Users.CountAsync(u => u.Role == UserRole.Customer),
            TotalOrders = await _db.Orders.CountAsync(),
            PendingOrders = await _db.Orders.CountAsync(o => o.Status == OrderStatus.Pending),
            LowStockBooks = await _db.Books.CountAsync(b => !b.IsHidden && b.Stock <= b.LowStockThreshold),
            RevenueToday = monthRows.Where(r => r.CompletedAt >= today).Sum(r => r.BookRevenue),
            RevenueThisMonth = monthRows.Sum(r => r.BookRevenue),
            OrdersThisMonth = monthRows.Count,
            Last7Days = await GetRevenueAsync(today.AddDays(-6), today, RevenueGrouping.Day),
            TopBooks = await GetTopBooksAsync(today.AddDays(-29), today, 5),
            RecentOrders = await _db.Orders.AsNoTracking().OrderByDescending(o => o.OrderDate).Take(8)
                .Select(OrderService.ToListItem).ToListAsync()
        };
    }

    /// <summary>Doanh thu theo ngày hoặc tháng trong khoảng [from, to] (bao gồm cả ngày to). Mốc không có đơn vẫn hiển thị 0.</summary>
    public async Task<List<RevenuePoint>> GetRevenueAsync(DateTime from, DateTime to, RevenueGrouping grouping)
    {
        from = from.Date;
        to = to.Date;
        if (grouping == RevenueGrouping.Month)
        {
            from = new DateTime(from.Year, from.Month, 1);
            to = new DateTime(to.Year, to.Month, 1).AddMonths(1).AddDays(-1);
        }
        var rows = await CompletedOrdersAsync(from, to.AddDays(1));

        var points = new List<RevenuePoint>();
        if (grouping == RevenueGrouping.Day)
        {
            for (var d = from; d <= to; d = d.AddDays(1))
            {
                var day = rows.Where(r => r.CompletedAt.Date == d).ToList();
                points.Add(new RevenuePoint(d.ToString("dd/MM"), d, day.Count, day.Sum(r => r.BookRevenue), day.Sum(r => r.ShippingFee)));
            }
        }
        else
        {
            for (var m = from; m <= to; m = m.AddMonths(1))
            {
                var month = rows.Where(r => r.CompletedAt.Year == m.Year && r.CompletedAt.Month == m.Month).ToList();
                points.Add(new RevenuePoint(m.ToString("MM/yyyy"), m, month.Count, month.Sum(r => r.BookRevenue), month.Sum(r => r.ShippingFee)));
            }
        }
        return points;
    }

    /// <summary>Sách bán chạy theo đơn hoàn tất trong khoảng thời gian.</summary>
    public async Task<List<TopBookItem>> GetTopBooksAsync(DateTime from, DateTime to, int top = 10)
    {
        var end = to.Date.AddDays(1);
        var rows = await _db.OrderDetails.AsNoTracking()
            .Where(d => d.Order!.Status == OrderStatus.Completed && d.Order.CompletedAt >= from.Date && d.Order.CompletedAt < end)
            .Select(d => new { d.BookId, d.Book!.Title, d.Quantity, d.UnitPrice })
            .ToListAsync();
        return rows.GroupBy(r => new { r.BookId, r.Title })
            .Select(g => new TopBookItem(g.Key.BookId, g.Key.Title, g.Sum(x => x.Quantity), g.Sum(x => x.Quantity * x.UnitPrice)))
            .OrderByDescending(x => x.Quantity).ThenByDescending(x => x.Revenue)
            .Take(top).ToList();
    }

    /// <summary>Số đơn theo trạng thái (theo ngày đặt).</summary>
    public async Task<List<StatusCount>> GetOrderStatusStatsAsync(DateTime from, DateTime to)
    {
        var end = to.Date.AddDays(1);
        var statuses = await _db.Orders.AsNoTracking()
            .Where(o => o.OrderDate >= from.Date && o.OrderDate < end)
            .Select(o => o.Status).ToListAsync();
        return Enum.GetValues<OrderStatus>()
            .Select(s => new StatusCount(s, statuses.Count(x => x == s))).ToList();
    }

    /// <summary>
    /// Doanh thu theo thể loại (UC9.3): đơn hoàn tất theo ngày hoàn tất.
    /// Doanh thu tính theo giá chốt trong chi tiết đơn (tiền sách, chưa trừ mã giảm giá của cả đơn).
    /// </summary>
    public async Task<List<CategoryRevenueItem>> GetRevenueByCategoryAsync(DateTime from, DateTime to)
    {
        var end = to.Date.AddDays(1);
        var rows = await _db.OrderDetails.AsNoTracking()
            .Where(d => d.Order!.Status == OrderStatus.Completed && d.Order.CompletedAt >= from.Date && d.Order.CompletedAt < end)
            .Select(d => new { Category = d.Book!.Category!.Name, d.Quantity, d.UnitPrice })
            .ToListAsync();
        var total = rows.Sum(r => r.Quantity * r.UnitPrice);
        return rows.GroupBy(r => r.Category)
            .Select(g =>
            {
                var revenue = g.Sum(x => x.Quantity * x.UnitPrice);
                return new CategoryRevenueItem(g.Key, g.Sum(x => x.Quantity), revenue,
                    total == 0 ? 0 : Math.Round(revenue * 100 / total, 1));
            })
            .OrderByDescending(x => x.Revenue).ToList();
    }

    /// <summary>
    /// Thống kê theo nhân viên xử lý (UC9.4): đơn hoàn tất (theo ngày hoàn tất) và đơn hủy (theo ngày đặt)
    /// gắn với HandledById. Đơn chưa có nhân viên xử lý được gom vào nhóm "Chưa phân công".
    /// </summary>
    public async Task<List<StaffPerformanceItem>> GetStaffPerformanceAsync(DateTime from, DateTime to, int? staffId = null)
    {
        var start = from.Date;
        var end = to.Date.AddDays(1);
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => (o.Status == OrderStatus.Completed && o.CompletedAt >= start && o.CompletedAt < end)
                     || (o.Status == OrderStatus.Cancelled && o.OrderDate >= start && o.OrderDate < end))
            .Where(o => staffId == null || o.HandledById == staffId)
            .Select(o => new { o.HandledById, o.Status, Revenue = o.Subtotal - o.DiscountAmount })
            .ToListAsync();

        // Liệt kê đủ nhân viên nội bộ để người chưa xử lý đơn nào vẫn hiện 0 đơn / 0 đ
        var staff = await _db.Users.AsNoTracking()
            .Where(u => u.Role != UserRole.Customer && (staffId == null || u.Id == staffId))
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName }).ToListAsync();

        var result = staff.Select(s =>
        {
            var mine = orders.Where(o => o.HandledById == s.Id).ToList();
            return new StaffPerformanceItem(s.Id, s.FullName,
                mine.Count(o => o.Status == OrderStatus.Completed),
                mine.Count(o => o.Status == OrderStatus.Cancelled),
                mine.Where(o => o.Status == OrderStatus.Completed).Sum(o => o.Revenue));
        }).ToList();

        var unassigned = orders.Where(o => o.HandledById == null).ToList();
        if (staffId == null && unassigned.Count > 0)
            result.Add(new StaffPerformanceItem(null, "(Chưa phân công)",
                unassigned.Count(o => o.Status == OrderStatus.Completed),
                unassigned.Count(o => o.Status == OrderStatus.Cancelled),
                unassigned.Where(o => o.Status == OrderStatus.Completed).Sum(o => o.Revenue)));
        return result;
    }

    public async Task<List<CategoryStockItem>> GetStockByCategoryAsync()
    {
        var rows = await _db.Books.AsNoTracking().Where(b => !b.IsHidden)
            .Select(b => new { Category = b.Category!.Name, b.Stock, b.Price, b.LowStockThreshold }).ToListAsync();
        return rows.GroupBy(r => r.Category)
            .Select(g => new CategoryStockItem(g.Key, g.Count(), g.Sum(x => x.Stock), g.Sum(x => x.Stock * x.Price),
                g.Count(x => x.Stock <= x.LowStockThreshold)))
            .OrderBy(x => x.CategoryName).ToList();
    }
}
