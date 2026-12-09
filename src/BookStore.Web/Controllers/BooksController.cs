using System.Net;
using System.Text;
using BookStore.Business.Services;
using BookStore.Web.Infrastructure;
using BookStore.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace BookStore.Web.Controllers;

public class BooksController : Controller
{
    private readonly BookService _books;
    private readonly CategoryService _categories;
    private readonly PublisherService _publishers;
    private readonly ReviewService _reviews;
    private readonly CartService _cart;

    public BooksController(BookService books, CategoryService categories, PublisherService publishers,
        ReviewService reviews, CartService cart)
    {
        _books = books;
        _categories = categories;
        _publishers = publishers;
        _reviews = reviews;
        _cart = cart;
    }

    /// <summary>Danh sách sách: duyệt theo thể loại, tìm kiếm, lọc giá/NXB, sắp xếp, phân trang.</summary>
    public async Task<IActionResult> Index(string? q, int? categoryId, int? publisherId, int? authorId,
        decimal? minPrice, decimal? maxPrice, bool inStock = false, BookSort sort = BookSort.Newest, int page = 1)
    {
        var result = await _books.SearchAsync(new BookQuery
        {
            Keyword = q, CategoryId = categoryId, PublisherId = publisherId, AuthorId = authorId,
            MinPrice = minPrice, MaxPrice = maxPrice, InStockOnly = inStock, Sort = sort, Page = page, PageSize = 12
        });

        var categories = await _categories.GetAllAsync(includeHidden: false);
        var heading = !string.IsNullOrWhiteSpace(q) ? $"Kết quả tìm kiếm cho \"{q}\""
            : categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "Tất cả sách";

        return View(new BookListViewModel
        {
            Result = result, Categories = categories, Publishers = await _publishers.GetLookupAsync(),
            Q = q, CategoryId = categoryId, PublisherId = publisherId, AuthorId = authorId,
            MinPrice = minPrice, MaxPrice = maxPrice, InStock = inStock, Sort = sort, Heading = heading
        });
    }

    public async Task<IActionResult> Details(int id)
    {
        var book = await _books.GetDetailAsync(id);
        if (book == null)
        {
            this.Toast("Sản phẩm không còn tồn tại.", false);
            return RedirectToAction("Index", "Home");
        }

        var vm = new BookDetailViewModel { Book = book };
        var userId = User.GetUserId();
        if (userId != null)
        {
            vm.CanReview = await _reviews.CanReviewAsync(userId.Value, id);
            vm.MyReview = await _reviews.GetMyReviewAsync(userId.Value, id);
            vm.InCart = (await _cart.GetCartAsync(userId.Value)).Lines.FirstOrDefault(l => l.BookId == id)?.Quantity ?? 0;
        }
        else
        {
            vm.InCart = GuestCart.Get(HttpContext.Session).GetValueOrDefault(id);
        }
        return View(vm);
    }

    /// <summary>
    /// Ảnh bìa lấy từ bảng BookImages (do Desktop tải lên). Chưa có ảnh thì sinh ảnh bìa SVG tạm từ tên sách.
    /// </summary>
    [ResponseCache(Duration = 60)]
    public async Task<IActionResult> Cover(int id)
    {
        var image = await _books.GetImageAsync(id);
        if (image != null) return File(image.Value.Data, image.Value.ContentType);

        var book = await _books.GetDetailAsync(id, includeHidden: true);
        var svg = PlaceholderSvg(book?.Title ?? "BookStore", book?.Authors ?? "", book?.CategoryName ?? "",
            book?.PublisherName ?? "", id);
        return Content(svg, "image/svg+xml", Encoding.UTF8);
    }

    // ===================== Ảnh bìa thay thế (SVG) =====================

    /// <summary>Bảng màu (nền đậm, nền sáng, màu nhấn) và họa tiết theo thể loại.</summary>
    private static readonly Dictionary<string, (string[][] Palettes, string Motif)> CoverStyles = new()
    {
        ["Văn học"] = (new[] { new[] { "#5a1f2b", "#8e3446", "#f2c879" }, new[] { "#3b2a4a", "#6b4a7e", "#f0b8c0" }, new[] { "#2b3a55", "#4b628c", "#f3d58b" } }, "frame"),
        ["Kinh tế"] = (new[] { new[] { "#0f3b4c", "#16697a", "#ffc857" }, new[] { "#1d2d50", "#2f4b85", "#7ee0c3" }, new[] { "#123524", "#2a6b4b", "#f6d365" } }, "bars"),
        ["Kỹ năng sống"] = (new[] { new[] { "#b34a1d", "#e8833a", "#fff1c1" }, new[] { "#8f2d56", "#d81159", "#ffd6a5" }, new[] { "#c06014", "#f2a541", "#fff3e0" } }, "sun"),
        ["Công nghệ thông tin"] = (new[] { new[] { "#0b1d2e", "#1b3a57", "#4ade80" }, new[] { "#111827", "#1f2937", "#38bdf8" }, new[] { "#14213d", "#22355e", "#fca311" } }, "code"),
        ["Ngoại ngữ"] = (new[] { new[] { "#0d4f8b", "#1f7fd1", "#ffe066" }, new[] { "#0b6e4f", "#16a085", "#ffffff" }, new[] { "#6a1b9a", "#9c4dcc", "#ffd54f" } }, "bubbles"),
        ["Thiếu nhi"] = (new[] { new[] { "#ff7a59", "#ffb347", "#fff7d6" }, new[] { "#2ec4b6", "#7fd8be", "#fffbe6" }, new[] { "#ef476f", "#ff8fab", "#fff0b3" } }, "stars"),
        ["Lịch sử – Văn hóa"] = (new[] { new[] { "#4a2c17", "#8b5a2b", "#e9c46a" }, new[] { "#3d3020", "#6f5b3e", "#f4e3b1" }, new[] { "#5e2b1d", "#9c4f2e", "#ffd28a" } }, "frame"),
        ["Khoa học"] = (new[] { new[] { "#140f3d", "#2e2a7a", "#7dd3fc" }, new[] { "#0b132b", "#1c2541", "#5bc0be" }, new[] { "#22113f", "#4c2a85", "#f9a8d4" } }, "orbit"),
    };

    private static string Esc(string s) => System.Security.SecurityElement.Escape(s) ?? "";

    /// <summary>Ngắt dòng theo từ, mỗi dòng tối đa <paramref name="maxChars"/> ký tự.</summary>
    private static List<string> Wrap(string text, int maxChars)
    {
        var lines = new List<string>();
        var current = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = current.Length == 0 ? word : current + " " + word;
            if (candidate.Length > maxChars && current.Length > 0)
            {
                lines.Add(current);
                current = word;
            }
            else current = candidate;
        }
        if (current.Length > 0) lines.Add(current);
        return lines;
    }

    /// <summary>
    /// Sinh bìa sách SVG khi sách chưa có ảnh bìa trong BookImages: màu và họa tiết theo thể loại,
    /// font hệ thống hỗ trợ đầy đủ tiếng Việt (chuỗi được chuẩn hóa Unicode NFC để dấu không bị tách).
    /// </summary>
    private static string PlaceholderSvg(string title, string author, string category, string publisher, int seed)
    {
        title = title.Normalize(NormalizationForm.FormC);
        author = author.Normalize(NormalizationForm.FormC);
        category = category.Normalize(NormalizationForm.FormC);
        publisher = publisher.Normalize(NormalizationForm.FormC);

        var style = CoverStyles.TryGetValue(category, out var st) ? st : CoverStyles["Văn học"];
        var p = style.Palettes[seed % style.Palettes.Length];
        string dark = p[0], light = p[1], accent = p[2];
        bool brightBg = category == "Thiếu nhi";
        string ink = brightBg ? "#3a1d0f" : "#ffffff";

        // Cỡ chữ tự co theo độ dài tên sách để tối đa 5 dòng
        int fontSize = 34;
        List<string> lines;
        while (true)
        {
            int maxChars = (int)(230 / (fontSize * 0.56));
            lines = Wrap(title, maxChars);
            if (lines.Count <= 4 || fontSize <= 20) break;
            fontSize -= 2;
        }
        if (lines.Count > 5) lines = lines.Take(5).ToList();

        const string font = "'Segoe UI','Be Vietnam Pro',Arial,sans-serif";
        var sb = new StringBuilder();
        sb.Append("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 300 450" width="300" height="450">""");
        sb.Append($"""<defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="{light}"/><stop offset="1" stop-color="{dark}"/></linearGradient>""");
        sb.Append("""<linearGradient id="sh" x1="0" x2="1"><stop offset="0" stop-color="#000" stop-opacity=".35"/><stop offset=".6" stop-color="#000" stop-opacity=".05"/><stop offset="1" stop-color="#fff" stop-opacity=".12"/></linearGradient></defs>""");
        sb.Append("""<rect width="300" height="450" fill="url(#g)"/>""");
        sb.Append(Motif(style.Motif, accent, seed));

        // Nhãn thể loại
        sb.Append($"""<text x="34" y="46" font-family="{font}" font-size="11" font-weight="700" letter-spacing="2.5" fill="{ink}" opacity=".75">{Esc(category.ToUpperInvariant())}</text>""");
        sb.Append($"""<rect x="34" y="56" width="36" height="3" rx="1.5" fill="{accent}"/>""");

        // Tên sách
        int y = 112;
        foreach (var line in lines)
        {
            sb.Append($"""<text x="34" y="{y}" font-family="{font}" font-size="{fontSize}" font-weight="800" fill="{ink}">{Esc(line)}</text>""");
            y += (int)(fontSize * 1.18);
        }

        // Tác giả + NXB ở chân bìa
        var authorText = author.Length > 34 ? author[..33] + "…" : author;
        sb.Append($"""<rect x="34" y="372" width="232" height="1" fill="{ink}" opacity=".35"/>""");
        sb.Append($"""<text x="34" y="398" font-family="{font}" font-size="16" font-weight="600" fill="{ink}">{Esc(authorText)}</text>""");
        sb.Append($"""<text x="34" y="420" font-family="{font}" font-size="11" fill="{ink}" opacity=".7">{Esc(publisher)}</text>""");

        // Gáy sách + ánh sáng
        sb.Append("""<rect width="16" height="450" fill="url(#sh)"/>""");
        sb.Append("""<rect x="16" width="1.5" height="450" fill="#fff" opacity=".18"/>""");
        sb.Append("</svg>");
        return sb.ToString();
    }

    /// <summary>Họa tiết trang trí ở nửa dưới bìa.</summary>
    private static string Motif(string motif, string accent, int seed)
    {
        var sb = new StringBuilder();
        var rnd = new Random(seed);
        switch (motif)
        {
            case "bars": // biểu đồ cột đi lên
                for (int i = 0; i < 6; i++)
                {
                    int h = 30 + i * 18 + rnd.Next(0, 14);
                    sb.Append($"""<rect x="{150 + i * 22}" y="{350 - h}" width="14" height="{h}" rx="2" fill="{accent}" opacity="{0.25 + i * 0.08:0.##}"/>""");
                }
                break;
            case "sun": // mặt trời và tia sáng
                sb.Append($"""<circle cx="230" cy="290" r="62" fill="{accent}" opacity=".35"/><circle cx="230" cy="290" r="40" fill="{accent}" opacity=".45"/>""");
                for (int i = 0; i < 12; i++)
                {
                    double a = i * Math.PI / 6;
                    sb.Append($"""<line x1="{230 + 72 * Math.Cos(a):0}" y1="{290 + 72 * Math.Sin(a):0}" x2="{230 + 92 * Math.Cos(a):0}" y2="{290 + 92 * Math.Sin(a):0}" stroke="{accent}" stroke-width="4" stroke-linecap="round" opacity=".4"/>""");
                }
                break;
            case "code": // lưới chấm + ký hiệu mã
                for (int r = 0; r < 6; r++)
                    for (int c = 0; c < 9; c++)
                        sb.Append($"""<circle cx="{34 + c * 28}" cy="{230 + r * 22}" r="1.6" fill="{accent}" opacity=".35"/>""");
                sb.Append($"""<text x="262" y="335" text-anchor="end" font-family="Consolas,monospace" font-size="64" font-weight="700" fill="{accent}" opacity=".55">&lt;/&gt;</text>""");
                break;
            case "bubbles": // khung hội thoại chồng nhau
                sb.Append($"""<rect x="140" y="236" width="120" height="70" rx="18" fill="{accent}" opacity=".35"/><path d="M170 306 l-10 22 l28 -22z" fill="{accent}" opacity=".35"/>""");
                sb.Append($"""<rect x="96" y="276" width="110" height="62" rx="16" fill="#fff" opacity=".18"/>""");
                sb.Append($"""<text x="200" y="282" text-anchor="middle" font-family="Georgia,serif" font-size="30" font-weight="700" fill="#fff" opacity=".8">Aa</text>""");
                break;
            case "stars": // sao và chấm tròn
                for (int i = 0; i < 9; i++)
                {
                    int cx = 60 + rnd.Next(0, 200), cy = 230 + rnd.Next(0, 120), r = 5 + rnd.Next(0, 12);
                    sb.Append(i % 2 == 0
                        ? $"""<circle cx="{cx}" cy="{cy}" r="{r}" fill="{accent}" opacity=".7"/>"""
                        : $"""<path d="M{cx} {cy - r} L{cx + r / 3} {cy - r / 3} L{cx + r} {cy} L{cx + r / 3} {cy + r / 3} L{cx} {cy + r} L{cx - r / 3} {cy + r / 3} L{cx - r} {cy} L{cx - r / 3} {cy - r / 3}Z" fill="#fff" opacity=".8"/>""");
                }
                break;
            case "orbit": // quỹ đạo hành tinh
                sb.Append($"""<ellipse cx="200" cy="290" rx="90" ry="34" fill="none" stroke="{accent}" stroke-width="1.5" opacity=".55" transform="rotate(-18 200 290)"/>""");
                sb.Append($"""<ellipse cx="200" cy="290" rx="60" ry="22" fill="none" stroke="#fff" stroke-width="1" opacity=".35" transform="rotate(24 200 290)"/>""");
                sb.Append($"""<circle cx="200" cy="290" r="20" fill="{accent}" opacity=".8"/><circle cx="118" cy="300" r="5" fill="#fff" opacity=".8"/>""");
                for (int i = 0; i < 14; i++)
                    sb.Append($"""<circle cx="{30 + rnd.Next(0, 240)}" cy="{200 + rnd.Next(0, 150)}" r="1.2" fill="#fff" opacity=".7"/>""");
                break;
            default: // "frame": khung viền cổ điển
                sb.Append($"""<rect x="24" y="22" width="252" height="406" rx="4" fill="none" stroke="{accent}" stroke-width="1.2" opacity=".55"/>""");
                sb.Append($"""<rect x="30" y="28" width="240" height="394" rx="3" fill="none" stroke="{accent}" stroke-width=".6" opacity=".4"/>""");
                sb.Append($"""<path d="M150 300 c-30 -36 -70 -10 -40 16 c20 18 40 0 40 -16 c0 16 20 34 40 16 c30 -26 -10 -52 -40 -16z" fill="{accent}" opacity=".3"/>""");
                break;
        }
        return sb.ToString();
    }
}
