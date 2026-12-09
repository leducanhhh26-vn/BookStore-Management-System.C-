using System.Drawing.Drawing2D;

namespace BookStore.Admin.Infrastructure;

/// <summary>
/// Biểu đồ cột đơn giản tự vẽ bằng GDI+ (không cần thư viện ngoài).
/// Dùng cho Dashboard và màn hình Thống kê.
/// </summary>
public class BarChart : Control
{
    private IReadOnlyList<(string Label, decimal Value)> _data = Array.Empty<(string, decimal)>();

    public string ChartTitle { get; set; } = "";
    public Func<decimal, string> ValueFormatter { get; set; } = v => v.ToString("#,##0");
    public Color BarColor { get; set; } = Ui.Primary;

    public BarChart()
    {
        DoubleBuffered = true;
        BackColor = Ui.Surface;
        Font = Ui.SmallFont;
        MinimumSize = new Size(200, 180);
        ResizeRedraw = true;
    }

    public void SetData(IEnumerable<(string Label, decimal Value)> data)
    {
        _data = data.ToList();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        int top = 12;
        if (!string.IsNullOrEmpty(ChartTitle))
        {
            using var titleFont = new Font("Segoe UI Semibold", 11F);
            using var titleBrush = new SolidBrush(Ui.PrimaryDark);
            g.DrawString(ChartTitle, titleFont, titleBrush, 12, 8);
            top = 36;
        }

        if (_data.Count == 0 || _data.All(d => d.Value <= 0))
        {
            // Không vẽ trục rỗng (tránh nhãn 0/0/1/1): hiện thông báo rõ ràng
            using var emptyFont = new Font("Segoe UI", 10F);
            TextRenderer.DrawText(g, _data.Count == 0 ? "Chưa có dữ liệu" : "Chưa có số liệu trong khoảng thời gian này",
                emptyFont, ClientRectangle, Ui.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var plot = new Rectangle(64, top + 18, Width - 80, Height - top - 18 - 34);
        if (plot.Width < 20 || plot.Height < 20) return;

        // Tối thiểu 4 để 4 vạch chia trục luôn là số nguyên khác nhau
        decimal max = Math.Max(_data.Max(d => d.Value), 4);
        // Làm tròn giá trị lớn nhất cho trục dọc dễ đọc
        decimal magnitude = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)max)));
        max = Math.Ceiling(max / magnitude) * magnitude;

        using var gridPen = new Pen(Color.FromArgb(235, 231, 224));
        using var axisBrush = new SolidBrush(Ui.Muted);
        for (int i = 0; i <= 4; i++)
        {
            int y = plot.Bottom - plot.Height * i / 4;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            var label = ShortNumber(max * i / 4);
            var size = g.MeasureString(label, Font);
            g.DrawString(label, Font, axisBrush, plot.Left - size.Width - 6, y - size.Height / 2);
        }

        float slot = plot.Width / (float)_data.Count;
        float barWidth = Math.Min(48, slot * 0.6f);
        // Cột chuyển sắc: sáng ở đỉnh, đậm ở chân
        using var barBrush = new LinearGradientBrush(new Rectangle(0, plot.Top, 1, plot.Height + 1),
            ControlPaint.Light(BarColor, 0.6f), BarColor, LinearGradientMode.Vertical);
        using var valueBrush = new SolidBrush(Color.FromArgb(55, 60, 70));
        int labelEvery = Math.Max(1, (int)Math.Ceiling(_data.Count / (plot.Width / 46f)));

        for (int i = 0; i < _data.Count; i++)
        {
            var (label, value) = _data[i];
            float h = (float)(value / max) * plot.Height;
            float x = plot.Left + slot * i + (slot - barWidth) / 2;
            var rect = new RectangleF(x, plot.Bottom - h, barWidth, h);
            if (h > 0)
            {
                using var path = RoundedTop(rect, Math.Min(5, barWidth / 3));
                g.FillPath(barBrush, path);
            }

            if (value > 0 && _data.Count <= 12)
            {
                var text = ShortNumber(value);
                var size = g.MeasureString(text, Font);
                g.DrawString(text, Font, valueBrush, x + barWidth / 2 - size.Width / 2, rect.Top - size.Height - 1);
            }
            if (i % labelEvery == 0)
            {
                var size = g.MeasureString(label, Font);
                g.DrawString(label, Font, axisBrush, x + barWidth / 2 - size.Width / 2, plot.Bottom + 6);
            }
        }
    }

    private static string ShortNumber(decimal v) => v switch
    {
        >= 1_000_000_000 => (v / 1_000_000_000m).ToString("0.#") + " tỷ",
        >= 1_000_000 => (v / 1_000_000m).ToString("0.#") + "tr",
        >= 1_000 => (v / 1_000m).ToString("0.#") + "k",
        _ => v.ToString("0")
    };

    private static GraphicsPath RoundedTop(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        if (r.Height < radius * 2) radius = r.Height / 2;
        if (radius <= 0)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.Left, r.Top, radius * 2, radius * 2, 180, 90);
        path.AddArc(r.Right - radius * 2, r.Top, radius * 2, radius * 2, 270, 90);
        path.AddLine(r.Right, r.Bottom, r.Left, r.Bottom);
        path.CloseFigure();
        return path;
    }
}

/// <summary>Khung nền trắng bo góc, có bóng nhẹ – dùng làm "thẻ" chứa biểu đồ, bảng trên Dashboard.</summary>
public class RoundedPanel : Panel
{
    public int Radius { get; set; } = 14;
    public Color CardColor { get; set; } = Ui.Surface;

    public RoundedPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Ui.Background;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 3);
        using (var shadowPath = RoundRect(new Rectangle(1, 3, Width - 3, Height - 4), Radius))
        using (var shadow = new SolidBrush(Color.FromArgb(18, 17, 36, 61)))
            e.Graphics.FillPath(shadow, shadowPath);
        using var path = RoundRect(rect, Radius);
        using var fill = new SolidBrush(CardColor);
        using var pen = new Pen(Ui.Border);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }

    internal static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        int d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>Ô thống kê nhanh (KPI) trên Dashboard: bo góc, biểu tượng trong vòng tròn màu, số liệu nổi bật.</summary>
public class StatTile : Panel
{
    private readonly Label _value;
    private readonly Label _caption;
    private readonly Color _accent;
    private readonly string _icon;
    private bool _hover;

    public StatTile(string caption, Color accent, string icon = "")
    {
        _accent = accent;
        _icon = icon;
        Width = 236;
        Height = 104;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Ui.Background;
        Margin = new Padding(0, 0, 14, 14);
        Padding = new Padding(22, 14, 10, 10);

        // Dòng tiêu đề chừa chỗ bên phải cho biểu tượng; dòng số liệu dùng toàn bộ chiều ngang
        _caption = new Label
        {
            Text = caption, Dock = DockStyle.Top, Height = 30, ForeColor = Ui.Muted, Font = Ui.BaseFont,
            BackColor = Color.Transparent, UseMnemonic = false, Padding = new Padding(0, 0, 44, 0), AutoEllipsis = true
        };
        _value = new Label
        {
            Text = "—", Dock = DockStyle.Fill, Font = new Font("Segoe UI", 18F, FontStyle.Bold), ForeColor = accent,
            BackColor = Color.Transparent, UseMnemonic = false
        };
        Controls.Add(_value);
        Controls.Add(_caption);
    }

    public string Value
    {
        set => _value.Text = value;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 4);

        // Bóng đổ + nền trắng bo góc
        using (var shadowPath = RoundedPanel.RoundRect(new Rectangle(1, 4, Width - 3, Height - 5), 14))
        using (var shadow = new SolidBrush(Color.FromArgb(_hover ? 40 : 20, 17, 36, 61)))
            g.FillPath(shadow, shadowPath);
        using var path = RoundedPanel.RoundRect(rect, 14);
        using (var fill = new SolidBrush(Ui.Surface)) g.FillPath(fill, path);
        using (var pen = new Pen(_hover ? _accent : Ui.Border, _hover ? 1.6f : 1f)) g.DrawPath(pen, path);

        // Vạch màu bên trái
        using (var bar = new SolidBrush(_accent))
        using (var barPath = RoundedPanel.RoundRect(new Rectangle(0, 14, 5, rect.Height - 28), 2))
            g.FillPath(bar, barPath);

        // Biểu tượng trong vòng tròn màu nhạt ở góc phải
        if (_icon.Length > 0)
        {
            var circle = new Rectangle(Width - 50, 12, 36, 36);
            using (var tint = new SolidBrush(Color.FromArgb(34, _accent))) g.FillEllipse(tint, circle);
            using var iconFont = new Font("Segoe UI Emoji", 13F);
            TextRenderer.DrawText(g, _icon, iconFont, circle, _accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>Biến ô thành liên kết: bấm vào bất kỳ đâu trên ô sẽ gọi <paramref name="open"/>.</summary>
    public void LinkTo(Func<Task> open)
    {
        Cursor = Cursors.Hand;
        foreach (var c in new Control[] { this, _value, _caption })
        {
            c.Cursor = Cursors.Hand;
            c.Click += async (_, _) => await open();
            c.MouseEnter += (_, _) => { _hover = true; Invalidate(); };
            c.MouseLeave += (_, _) => { _hover = ClientRectangle.Contains(PointToClient(MousePosition)); Invalidate(); };
        }
    }
}
