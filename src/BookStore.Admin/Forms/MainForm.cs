using System.Media;
using BookStore.Admin.Infrastructure;
using BookStore.Admin.Views;
using BookStore.Business.Services;
using BookStore.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace BookStore.Admin.Forms;

/// <summary>
/// Cửa sổ chính: menu bên trái, thanh tiêu đề, vùng nội dung hiển thị từng màn hình chức năng.
/// Có bộ hẹn giờ kiểm tra đơn hàng mới từ website mỗi 15 giây.
/// </summary>
public class MainForm : Form
{
    private readonly IServiceProvider _provider;
    private readonly ServiceRunner _services;
    private readonly AppSession _session;
    private readonly Panel _content;
    private readonly Label _title;
    private readonly Label _newOrderBanner;
    private readonly Dictionary<Type, Button> _navButtons = new();
    private readonly System.Windows.Forms.Timer _orderTimer;
    private ViewBase? _current;
    private Button? _ordersButton;
    private int _lastOrderId;
    private static readonly Font NavFont = new("Segoe UI", 10.5F);
    private static readonly Font NavFontActive = new("Segoe UI Semibold", 10.5F);

    public bool LoggedOut { get; private set; }

    public MainForm(IServiceProvider provider, ServiceRunner services, AppSession session)
    {
        _provider = provider;
        _services = services;
        _session = session;

        Text = "BookStore – Quản trị nhà sách";
        Font = Ui.BaseFont;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1150, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Ui.Background;
        AutoScaleMode = AutoScaleMode.Font;

        // ---------------- Menu bên trái ----------------
        var sidebar = new FlowLayoutPanel
        {
            Dock = DockStyle.Left, Width = 230, BackColor = Ui.PrimaryDark, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(0, 0, 0, 12)
        };
        // Logo: "Book" trắng + "Store" cam, nền đậm hơn menu một chút
        var brand = new Panel { Width = 230, Height = 70, Margin = new Padding(0), BackColor = Color.FromArgb(12, 27, 47) };
        brand.Paint += (_, e) =>
        {
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using var iconFont = new Font("Segoe UI Emoji", 17F);
            using var bookFont = new Font("Segoe UI", 17F, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, "📚", iconFont, new Point(28, 20), Color.White);
            var bookSize = TextRenderer.MeasureText(e.Graphics, "Book", bookFont, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, "Book", bookFont, new Point(68, 19), Color.White, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, "Store", bookFont, new Point(68 + bookSize.Width, 19), Ui.Accent, TextFormatFlags.NoPadding);
            using var line = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 67, 230, 3), Ui.Primary, Ui.Accent, 0f);
            e.Graphics.FillRectangle(line, 0, 67, 230, 3);
        };
        sidebar.Controls.Add(brand);

        AddSection(sidebar, "TỔNG QUAN");
        AddNav<DashboardView>(sidebar, "📊  Dashboard");
        AddSection(sidebar, "BÁN HÀNG");
        _ordersButton = AddNav<OrdersView>(sidebar, "🧾  Đơn hàng");
        AddNav<CustomersView>(sidebar, "👥  Khách hàng");
        AddSection(sidebar, "SẢN PHẨM");
        AddNav<BooksView>(sidebar, "📖  Sách");
        AddNav<CategoriesView>(sidebar, "🗂  Danh mục");
        AddNav<AuthorsView>(sidebar, "✍  Tác giả");
        AddNav<PublishersView>(sidebar, "🏢  Nhà xuất bản");
        AddSection(sidebar, "KHO HÀNG");
        AddNav<InventoryView>(sidebar, "📦  Quản lý kho");
        AddNav<SuppliersView>(sidebar, "🚚  Nhà cung cấp");
        AddSection(sidebar, "BÁO CÁO");
        AddNav<ReportsView>(sidebar, "📈  Thống kê");
        // Chức năng chỉ dành cho Quản trị viên: ẩn menu với Nhân viên (Service cũng kiểm tra quyền lần nữa)
        if (_session.IsAdmin)
        {
            AddSection(sidebar, "QUẢN TRỊ");
            AddNav<CouponsView>(sidebar, "🏷  Mã giảm giá");
            AddNav<AccountsView>(sidebar, "🔐  Tài khoản & phân quyền");
        }

        // ---------------- Thanh tiêu đề ----------------
        var header = new Panel { Dock = DockStyle.Top, Height = 60, BackColor = Ui.Surface, Padding = new Padding(20, 0, 16, 0) };
        _title = new Label { Dock = DockStyle.Left, AutoSize = false, Width = 420, Font = Ui.TitleFont, ForeColor = Ui.PrimaryDark, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        var user = _session.User;
        var userPanel = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, 12, 0, 0), WrapContents = false };
        // Ô tròn chữ cái đầu tên người dùng
        var initial = user.FullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Substring(0, 1).ToUpper() ?? "?";
        var avatar = new Panel { Width = 36, Height = 36, Margin = new Padding(0, 0, 8, 0) };
        avatar.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var fill = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 36, 36), Ui.Accent, Color.FromArgb(240, 163, 94), 45f);
            e.Graphics.FillEllipse(fill, 0, 0, 35, 35);
            TextRenderer.DrawText(e.Graphics, initial, Ui.BoldFont, new Rectangle(0, 0, 36, 36), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
        userPanel.Controls.Add(avatar);
        userPanel.Controls.Add(new Label
        {
            Text = $"{user.FullName}  ·  {user.Role.ToVietnamese()}", AutoSize = true, ForeColor = Ui.PrimaryDark,
            Font = Ui.BoldFont, Margin = new Padding(0, 8, 14, 0), UseMnemonic = false
        });
        userPanel.Controls.Add(Ui.Button("Đổi mật khẩu", (_, _) => ChangePassword()));
        userPanel.Controls.Add(Ui.Button("Đăng xuất", (_, _) => Logout(), ButtonKind.Default));
        _newOrderBanner = new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, BackColor = Ui.Accent,
            Font = Ui.BoldFont, Visible = false, Cursor = Cursors.Hand, Margin = new Padding(10)
        };
        _newOrderBanner.Click += (_, _) =>
        {
            _newOrderBanner.Visible = false;
            _ = ShowView<OrdersView>(v => v.FilterStatus(OrderStatus.Pending));
        };
        header.Controls.Add(_newOrderBanner);
        header.Controls.Add(userPanel);
        header.Controls.Add(_title);
        // Dải màu thương hiệu xanh → cam dưới thanh tiêu đề (giống website)
        var headerLine = new Panel { Dock = DockStyle.Top, Height = 3 };
        headerLine.Paint += (_, e) =>
        {
            if (headerLine.Width <= 0) return;
            using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(headerLine.ClientRectangle, Ui.Primary, Ui.Accent, 0f);
            e.Graphics.FillRectangle(brush, headerLine.ClientRectangle);
        };
        headerLine.Resize += (_, _) => headerLine.Invalidate();

        _content = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Background };

        Controls.Add(_content);
        Controls.Add(headerLine);
        Controls.Add(header);
        Controls.Add(sidebar);

        _orderTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        _orderTimer.Tick += async (_, _) => await CheckNewOrdersAsync(notify: true);

        Load += async (_, _) =>
        {
            await CheckNewOrdersAsync(notify: false);
            _orderTimer.Start();
            await ShowView<DashboardView>();
        };
        FormClosed += (_, _) => _orderTimer.Stop();
    }

    private static void AddSection(FlowLayoutPanel sidebar, string text) =>
        sidebar.Controls.Add(new Label
        {
            Text = text, ForeColor = Color.FromArgb(130, 150, 170), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            Width = 230, Height = 30, Padding = new Padding(22, 12, 0, 0),
            Margin = new Padding(0) // rộng đúng bằng menu, không sinh thanh cuộn ngang
        });

    private Button AddNav<TView>(FlowLayoutPanel sidebar, string text) where TView : ViewBase
    {
        var b = new Button
        {
            Text = text, Width = 230, Height = 42, FlatStyle = FlatStyle.Flat, ForeColor = Color.FromArgb(220, 228, 236),
            BackColor = Ui.PrimaryDark, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(18, 0, 0, 0),
            Font = NavFont, Cursor = Cursors.Hand, Margin = new Padding(0),
            UseMnemonic = false // hiển thị đúng ký tự "&" (vd: "Tài khoản & phân quyền")
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(30, 56, 90);
        // Mục đang chọn: vạch cam bên trái
        b.Paint += (_, e) =>
        {
            if (Equals(b.Tag, "active"))
                using (var bar = new SolidBrush(Ui.Accent)) e.Graphics.FillRectangle(bar, 0, 6, 4, b.Height - 12);
        };
        b.Click += async (_, _) => await ShowView<TView>();
        _navButtons[typeof(TView)] = b;
        sidebar.Controls.Add(b);
        return b;
    }

    /// <summary>
    /// Tạo màn hình mới qua DI rồi hiển thị trong vùng nội dung.
    /// <paramref name="configure"/> (tùy chọn) cho phép đặt sẵn bộ lọc trước khi tải dữ liệu, ví dụ mở Đơn hàng lọc "Chờ xác nhận".
    /// </summary>
    public async Task ShowView<TView>(Action<TView>? configure = null) where TView : ViewBase
    {
        foreach (var (type, button) in _navButtons)
        {
            bool active = type == typeof(TView);
            button.BackColor = active ? Color.FromArgb(37, 72, 115) : Ui.PrimaryDark;
            button.ForeColor = active ? Color.White : Color.FromArgb(200, 212, 228);
            button.Font = active ? NavFontActive : NavFont;
            button.Tag = active ? "active" : null;
            button.Invalidate();
        }

        _content.SuspendLayout();
        _current?.Dispose();
        _content.Controls.Clear();
        var view = _provider.GetRequiredService<TView>();
        configure?.Invoke(view);
        _current = view;
        _title.Text = _current.Title;
        _content.Controls.Add(_current);
        _content.ResumeLayout();
        if (typeof(TView) == typeof(OrdersView)) _newOrderBanner.Visible = false;

        try
        {
            UseWaitCursor = true;
            await _current.LoadDataAsync();
        }
        catch (Exception ex)
        {
            Ui.ShowException(ex);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    /// <summary>Đếm đơn chờ xử lý và phát hiện đơn mới khách vừa đặt trên website.</summary>
    private async Task CheckNewOrdersAsync(bool notify)
    {
        try
        {
            var pending = await _services.Run<OrderService, int>(s => s.CountPendingAsync());
            var latest = await _services.Run<OrderService, int>(s => s.GetLatestOrderIdAsync());
            if (_ordersButton != null) _ordersButton.Text = pending > 0 ? $"🧾  Đơn hàng  ({pending} chờ)" : "🧾  Đơn hàng";

            if (notify && latest > _lastOrderId && _lastOrderId > 0)
            {
                _newOrderBanner.Text = $"🔔 Có đơn hàng mới #{latest} từ website – bấm để xem";
                _newOrderBanner.Visible = true;
                SystemSounds.Asterisk.Play();
                if (_current is OrdersView orders) await orders.LoadDataAsync();
            }
            _lastOrderId = latest;
        }
        catch
        {
            // Mất kết nối tạm thời: bỏ qua, lần kiểm tra sau sẽ thử lại
        }
    }

    private async void ChangePassword()
    {
        var current = InputDialog.Ask(this, "Đổi mật khẩu", "Mật khẩu hiện tại:", password: true);
        if (current == null) return;
        var newPw = InputDialog.Ask(this, "Đổi mật khẩu", "Mật khẩu mới:", password: true);
        if (newPw == null) return;
        var confirm = InputDialog.Ask(this, "Đổi mật khẩu", "Nhập lại mật khẩu mới:", password: true);
        if (confirm == null) return;
        try
        {
            Ui.Show(await _services.Run<AuthService, Business.Common.Result>(
                s => s.ChangePasswordAsync(_session.User.Id, current, newPw, confirm)));
        }
        catch (Exception ex)
        {
            Ui.ShowException(ex);
        }
    }

    private void Logout()
    {
        if (!Ui.Confirm("Bạn muốn đăng xuất khỏi hệ thống?")) return;
        LoggedOut = true;
        Close();
    }
}
