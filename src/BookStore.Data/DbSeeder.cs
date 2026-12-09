using BookStore.Domain;
using Microsoft.EntityFrameworkCore;

namespace BookStore.Data;

/// <summary>
/// Nạp dữ liệu mẫu ban đầu (chỉ chạy khi bảng Users còn trống).
/// Tồn kho được tính đúng theo nghiệp vụ: nhập hàng → bán → hoàn kho, và mọi biến động
/// đều có dòng StockTransactions tương ứng, để số liệu trên Dashboard/Thống kê nhất quán.
///
/// Tài khoản mẫu:
///   admin      / Admin@123     (Quản trị viên – Desktop)
///   nhanvien   / Nhanvien@123  (Nhân viên – Desktop)
///   khachhang1 / Khach@123     (Khách hàng – Web)
/// </summary>
public static class DbSeeder
{
    private record BookSeed(string Title, string[] Authors, string Category, string Publisher,
        int Year, int Pages, decimal Price, string Cover, string Description);

    public static async Task SeedAsync(BookStoreDbContext db)
    {
        // Database đã có dữ liệu: chỉ bổ sung các đầu sách mẫu còn thiếu (không đụng tới đơn hàng, tài khoản)
        if (await db.Users.AnyAsync())
        {
            await TopUpCatalogAsync(db);
            return;
        }

        var rnd = new Random(2026);
        var now = DateTime.Now;

        // ---------------- Tài khoản ----------------
        var admin = NewUser("admin", "Admin@123", "Lê Đức Anh", "admin@bookstore.vn", "0901000001", UserRole.Admin);
        var staff1 = NewUser("nhanvien", "Nhanvien@123", "Nguyễn Vĩnh Thịnh", "thinh.nv@bookstore.vn", "0901000002", UserRole.Staff);
        var staff2 = NewUser("nhanvien2", "Nhanvien@123", "Tạ Văn Đức Khanh", "khanh.tvd@bookstore.vn", "0901000003", UserRole.Staff);
        var customers = new List<User>
        {
            NewUser("khachhang1", "Khach@123", "Lê Đức Anh", "anh.le@gmail.com", "0912345678", UserRole.Customer),
            NewUser("khachhang2", "Khach@123", "Nguyễn Vĩnh Thịnh", "thinh.nguyen@gmail.com", "0987654321", UserRole.Customer),
            NewUser("khachhang3", "Khach@123", "Tạ Văn Đức Khanh", "khanh.ta@gmail.com", "0934567890", UserRole.Customer),
            NewUser("khachhang4", "Khach@123", "Nguyễn An Nhung", "nhung.nguyen@gmail.com", "0978123456", UserRole.Customer),
        };
        var addressSeeds = new[]
        {
            ("273 An Dương Vương", "Phường 3", "Quận 5", "TP. Hồ Chí Minh"),
            ("12 Nguyễn Trãi", "Phường Bến Thành", "Quận 1", "TP. Hồ Chí Minh"),
            ("45 Lê Lợi", "Phường Thạch Thang", "Quận Hải Châu", "Đà Nẵng"),
            ("88 Cầu Giấy", "Phường Quan Hoa", "Quận Cầu Giấy", "Hà Nội"),
        };
        for (int i = 0; i < customers.Count; i++)
        {
            var a = addressSeeds[i];
            customers[i].Addresses.Add(new CustomerAddress
            {
                ReceiverName = customers[i].FullName, Phone = customers[i].Phone,
                AddressLine = a.Item1, Ward = a.Item2, District = a.Item3, Province = a.Item4, IsDefault = true
            });
            customers[i].CreatedAt = now.AddDays(-60 + i * 5);
        }
        db.Users.AddRange(admin, staff1, staff2);
        db.Users.AddRange(customers);

        // ---------------- Danh mục, NXB ----------------
        var categories = CategorySeeds.Select(c => new Category { Name = c.Name, Description = c.Description })
            .ToDictionary(c => c.Name);
        db.Categories.AddRange(categories.Values);

        var publishers = PublisherSeeds.Select(p => new Publisher { Name = p.Name, Address = p.Address, Phone = p.Phone })
            .ToDictionary(p => p.Name);
        db.Publishers.AddRange(publishers.Values);

        // ---------------- Sách ----------------
        var seeds = BookSeeds;

        var authors = seeds.SelectMany(s => s.Authors).Distinct()
            .Select(n => new Author { Name = n }).ToDictionary(a => a.Name);
        db.Authors.AddRange(authors.Values);

        var books = new List<Book>();
        for (int i = 0; i < seeds.Count; i++)
        {
            var s = seeds[i];
            var book = new Book
            {
                Title = s.Title,
                Isbn = MakeIsbn(i + 1),
                Category = categories[s.Category],
                Publisher = publishers[s.Publisher],
                PublishYear = s.Year,
                Pages = s.Pages,
                Price = s.Price,
                CoverType = s.Cover,
                Description = s.Description,
                LowStockThreshold = 10,
                IsFeatured = i % 4 == 0,
                CreatedAt = now.AddDays(-110 + i),
            };
            foreach (var a in s.Authors) book.BookAuthors.Add(new BookAuthor { Author = authors[a] });
            books.Add(book);
        }
        db.Books.AddRange(books);

        await SeedStockAndOrdersAsync(db, rnd, now, books, staff1, staff2, customers);
    }

    // =====================================================================
    //  DỮ LIỆU DANH MỤC (dùng chung cho nạp mới và nạp bổ sung)
    // =====================================================================

    private static readonly (string Name, string Description)[] CategorySeeds =
    {
        ("Văn học", "Tiểu thuyết, truyện ngắn, tác phẩm kinh điển trong và ngoài nước"),
        ("Kinh tế", "Quản trị, đầu tư, khởi nghiệp, tài chính cá nhân"),
        ("Kỹ năng sống", "Phát triển bản thân, tư duy, thói quen"),
        ("Công nghệ thông tin", "Lập trình, kỹ thuật phần mềm, khoa học máy tính"),
        ("Ngoại ngữ", "Sách học tiếng Anh, tiếng Nhật, tiếng Hàn, tiếng Trung"),
        ("Thiếu nhi", "Truyện tranh, truyện thiếu nhi"),
        ("Lịch sử – Văn hóa", "Lịch sử Việt Nam và thế giới, phong tục, văn hóa"),
        ("Khoa học", "Khoa học phổ thông: vũ trụ, sinh học, vật lý, bộ não"),
    };

    private static readonly (string Name, string Address, string Phone)[] PublisherSeeds =
    {
        ("NXB Trẻ", "161B Lý Chính Thắng, Quận 3, TP.HCM", "02839316289"),
        ("NXB Kim Đồng", "55 Quang Trung, Hai Bà Trưng, Hà Nội", "02439434730"),
        ("NXB Tổng hợp TP.HCM", "62 Nguyễn Thị Minh Khai, Quận 1, TP.HCM", "02838225340"),
        ("NXB Lao Động", "175 Giảng Võ, Đống Đa, Hà Nội", "02438515380"),
        ("NXB Thế Giới", "46 Trần Hưng Đạo, Hoàn Kiếm, Hà Nội", "02438253841"),
        ("NXB Hội Nhà Văn", "65 Nguyễn Du, Hai Bà Trưng, Hà Nội", "02438222135"),
        ("NXB ĐHQG Hà Nội", "16 Hàng Chuối, Hai Bà Trưng, Hà Nội", "02439714896"),
        ("NXB Văn Học", "18 Nguyễn Trường Tộ, Ba Đình, Hà Nội", "02437161518"),
        ("NXB Dân Trí", "9 Ngõ 26 Hoàng Cầu, Đống Đa, Hà Nội", "02466860751"),
        ("NXB Khoa Học Xã Hội", "26 Lý Thường Kiệt, Hoàn Kiếm, Hà Nội", "02439719073"),
    };

    /// <summary>100 đầu sách mẫu. 30 cuốn đầu giữ nguyên thứ tự để mã ISBN không đổi giữa các phiên bản dữ liệu.</summary>
    private static readonly List<BookSeed> BookSeeds = new()
    {
            new("Mắt Biếc", new[] { "Nguyễn Nhật Ánh" }, "Văn học", "NXB Trẻ", 2019, 300, 110000, "Bìa mềm",
                "Câu chuyện tình đơn phương của Ngạn dành cho Hà Lan – cô bạn có đôi mắt biếc – từ thuở ấu thơ ở làng Đo Đo đến khi trưởng thành nơi thành phố."),
            new("Tôi Thấy Hoa Vàng Trên Cỏ Xanh", new[] { "Nguyễn Nhật Ánh" }, "Văn học", "NXB Trẻ", 2018, 378, 125000, "Bìa mềm",
                "Những trang viết trong trẻo về tuổi thơ nghèo khó nhưng đầy tình thương của hai anh em Thiều và Tường ở một làng quê miền Trung."),
            new("Cho Tôi Xin Một Vé Đi Tuổi Thơ", new[] { "Nguyễn Nhật Ánh" }, "Văn học", "NXB Trẻ", 2018, 216, 80000, "Bìa mềm",
                "Một chuyến tàu đưa người đọc trở về thế giới tuổi thơ với những trò nghịch ngợm và suy nghĩ ngây ngô mà sâu sắc."),
            new("Nhà Giả Kim", new[] { "Paulo Coelho" }, "Văn học", "NXB Hội Nhà Văn", 2020, 228, 79000, "Bìa mềm",
                "Hành trình của chàng chăn cừu Santiago đi tìm kho báu và khám phá ý nghĩa của việc theo đuổi ước mơ."),
            new("Rừng Na Uy", new[] { "Haruki Murakami" }, "Văn học", "NXB Hội Nhà Văn", 2021, 556, 155000, "Bìa cứng",
                "Tiểu thuyết về tuổi trẻ, tình yêu và mất mát ở Tokyo cuối thập niên 1960."),
            new("Số Đỏ", new[] { "Vũ Trọng Phụng" }, "Văn học", "NXB Hội Nhà Văn", 2020, 260, 72000, "Bìa mềm",
                "Tiểu thuyết trào phúng kinh điển về xã hội thành thị Việt Nam thời Pháp thuộc qua nhân vật Xuân Tóc Đỏ."),
            new("Cha Giàu Cha Nghèo", new[] { "Robert T. Kiyosaki" }, "Kinh tế", "NXB Trẻ", 2022, 344, 115000, "Bìa mềm",
                "Những bài học về tư duy tài chính, tài sản và tiêu sản qua câu chuyện về hai người cha."),
            new("Nhà Đầu Tư Thông Minh", new[] { "Benjamin Graham" }, "Kinh tế", "NXB Lao Động", 2020, 664, 239000, "Bìa cứng",
                "Cuốn sách nền tảng của trường phái đầu tư giá trị."),
            new("Từ Tốt Đến Vĩ Đại", new[] { "Jim Collins" }, "Kinh tế", "NXB Trẻ", 2019, 452, 165000, "Bìa mềm",
                "Nghiên cứu về những yếu tố giúp một công ty tốt trở thành công ty vĩ đại."),
            new("Khởi Nghiệp Tinh Gọn", new[] { "Eric Ries" }, "Kinh tế", "NXB Lao Động", 2021, 376, 139000, "Bìa mềm",
                "Phương pháp xây dựng sản phẩm và doanh nghiệp bằng vòng lặp Xây dựng – Đo lường – Học hỏi."),
            new("Chiến Lược Đại Dương Xanh", new[] { "W. Chan Kim", "Renée Mauborgne" }, "Kinh tế", "NXB Lao Động", 2020, 412, 179000, "Bìa mềm",
                "Cách tạo ra khoảng thị trường mới thay vì cạnh tranh trong đại dương đỏ."),
            new("Đắc Nhân Tâm", new[] { "Dale Carnegie" }, "Kỹ năng sống", "NXB Tổng hợp TP.HCM", 2021, 320, 86000, "Bìa mềm",
                "Nghệ thuật giao tiếp, thu phục lòng người và tạo ảnh hưởng tích cực."),
            new("Thói Quen Nguyên Tử", new[] { "James Clear" }, "Kỹ năng sống", "NXB Thế Giới", 2022, 380, 189000, "Bìa mềm",
                "Những thay đổi nhỏ tạo nên kết quả lớn: phương pháp xây dựng thói quen tốt và loại bỏ thói quen xấu."),
            new("Tuổi Trẻ Đáng Giá Bao Nhiêu", new[] { "Rosie Nguyễn" }, "Kỹ năng sống", "NXB Hội Nhà Văn", 2020, 292, 90000, "Bìa mềm",
                "Những chia sẻ về học tập, đi và trải nghiệm dành cho người trẻ."),
            new("Sức Mạnh Của Thói Quen", new[] { "Charles Duhigg" }, "Kỹ năng sống", "NXB Lao Động", 2021, 408, 149000, "Bìa mềm",
                "Giải thích cơ chế hình thành thói quen ở cá nhân, tổ chức và xã hội."),
            new("Tư Duy Nhanh Và Chậm", new[] { "Daniel Kahneman" }, "Kỹ năng sống", "NXB Thế Giới", 2021, 612, 249000, "Bìa cứng",
                "Hai hệ thống tư duy chi phối cách con người ra quyết định."),
            new("Clean Code – Mã Sạch", new[] { "Robert C. Martin" }, "Công nghệ thông tin", "NXB Thế Giới", 2022, 464, 299000, "Bìa mềm",
                "Nguyên tắc viết mã dễ đọc, dễ bảo trì dành cho lập trình viên chuyên nghiệp."),
            new("Design Patterns", new[] { "Erich Gamma", "Richard Helm", "Ralph Johnson", "John Vlissides" }, "Công nghệ thông tin", "NXB Thế Giới", 2021, 395, 320000, "Bìa cứng",
                "23 mẫu thiết kế hướng đối tượng kinh điển."),
            new("The Pragmatic Programmer", new[] { "Andrew Hunt", "David Thomas" }, "Công nghệ thông tin", "NXB Thế Giới", 2023, 352, 280000, "Bìa mềm",
                "Những lời khuyên thực tiễn để trở thành lập trình viên giỏi."),
            new("Refactoring – Cải Tiến Mã Nguồn", new[] { "Martin Fowler" }, "Công nghệ thông tin", "NXB Thế Giới", 2022, 448, 310000, "Bìa mềm",
                "Kỹ thuật cải tiến cấu trúc mã nguồn mà không thay đổi hành vi."),
            new("Cấu Trúc Dữ Liệu Và Giải Thuật", new[] { "Đỗ Xuân Lôi" }, "Công nghệ thông tin", "NXB ĐHQG Hà Nội", 2019, 400, 95000, "Bìa mềm",
                "Giáo trình nền tảng về cấu trúc dữ liệu và thuật toán."),
            new("English Grammar In Use", new[] { "Raymond Murphy" }, "Ngoại ngữ", "NXB Tổng hợp TP.HCM", 2020, 380, 168000, "Bìa mềm",
                "Sách ngữ pháp tiếng Anh tự học trình độ trung cấp."),
            new("Minna No Nihongo Sơ Cấp 1", new[] { "3A Corporation" }, "Ngoại ngữ", "NXB Trẻ", 2021, 300, 98000, "Bìa mềm",
                "Giáo trình tiếng Nhật sơ cấp phổ biến nhất."),
            new("Destination B1", new[] { "Malcolm Mann", "Steve Taylore-Knowles" }, "Ngoại ngữ", "NXB Tổng hợp TP.HCM", 2020, 256, 145000, "Bìa mềm",
                "Ngữ pháp và từ vựng tiếng Anh trình độ B1."),
            new("Dế Mèn Phiêu Lưu Ký", new[] { "Tô Hoài" }, "Thiếu nhi", "NXB Kim Đồng", 2021, 144, 45000, "Bìa mềm",
                "Cuộc phiêu lưu của chú Dế Mèn – tác phẩm thiếu nhi kinh điển của văn học Việt Nam."),
            new("Hoàng Tử Bé", new[] { "Antoine de Saint-Exupéry" }, "Thiếu nhi", "NXB Hội Nhà Văn", 2019, 112, 65000, "Bìa mềm",
                "Câu chuyện triết lý nhẹ nhàng về tình bạn, tình yêu và cách nhìn thế giới của trẻ thơ."),
            new("Doraemon Tập 1", new[] { "Fujiko F. Fujio" }, "Thiếu nhi", "NXB Kim Đồng", 2022, 192, 25000, "Bìa mềm",
                "Chú mèo máy đến từ thế kỷ 22 cùng những bảo bối thần kỳ."),
            new("Kính Vạn Hoa Tập 1", new[] { "Nguyễn Nhật Ánh" }, "Thiếu nhi", "NXB Kim Đồng", 2020, 230, 60000, "Bìa mềm",
                "Những câu chuyện học trò của nhóm bạn Quý ròm, Tiểu Long và nhỏ Hạnh."),
            new("Harry Potter Và Hòn Đá Phù Thủy", new[] { "J.K. Rowling" }, "Thiếu nhi", "NXB Trẻ", 2022, 366, 145000, "Bìa mềm",
                "Tập đầu tiên trong loạt truyện về cậu bé phù thủy Harry Potter."),
            new("Hai Số Phận", new[] { "Jeffrey Archer" }, "Văn học", "NXB Hội Nhà Văn", 2019, 774, 175000, "Bìa cứng",
                "Cuộc đời song song của hai người đàn ông sinh cùng ngày nhưng ở hai thế giới khác biệt."),

            // ---------- Văn học ----------
            new("Nỗi Buồn Chiến Tranh", new[] { "Bảo Ninh" }, "Văn học", "NXB Trẻ", 2020, 340, 120000, "Bìa mềm",
                "Tiểu thuyết nổi tiếng về chiến tranh qua ký ức của người lính Kiên, ám ảnh và đầy chất thơ."),
            new("Tắt Đèn", new[] { "Ngô Tất Tố" }, "Văn học", "NXB Văn Học", 2019, 180, 55000, "Bìa mềm",
                "Bức tranh nông thôn Việt Nam trước Cách mạng qua số phận chị Dậu trong mùa sưu thuế."),
            new("Chí Phèo", new[] { "Nam Cao" }, "Văn học", "NXB Văn Học", 2020, 210, 60000, "Bìa mềm",
                "Tuyển tập truyện ngắn hiện thực xuất sắc của Nam Cao, mở đầu bằng thiên truyện Chí Phèo."),
            new("Truyện Kiều", new[] { "Nguyễn Du" }, "Văn học", "NXB Văn Học", 2021, 260, 85000, "Bìa cứng",
                "Kiệt tác thơ lục bát kể về cuộc đời mười lăm năm lưu lạc của Thúy Kiều."),
            new("Đất Rừng Phương Nam", new[] { "Đoàn Giỏi" }, "Văn học", "NXB Kim Đồng", 2020, 300, 98000, "Bìa mềm",
                "Hành trình phiêu bạt của cậu bé An giữa thiên nhiên và con người miền Tây Nam Bộ."),
            new("Cánh Đồng Bất Tận", new[] { "Nguyễn Ngọc Tư" }, "Văn học", "NXB Trẻ", 2019, 220, 78000, "Bìa mềm",
                "Tập truyện ngắn về những phận người lênh đênh trên những cánh đồng miền sông nước."),
            new("Ông Già Và Biển Cả", new[] { "Ernest Hemingway" }, "Văn học", "NXB Văn Học", 2020, 140, 58000, "Bìa mềm",
                "Cuộc chiến đấu bền bỉ của ông lão Santiago với con cá kiếm khổng lồ giữa biển khơi."),
            new("Trăm Năm Cô Đơn", new[] { "Gabriel García Márquez" }, "Văn học", "NXB Văn Học", 2021, 520, 185000, "Bìa cứng",
                "Bảy thế hệ dòng họ Buendía ở thị trấn Macondo – đỉnh cao của chủ nghĩa hiện thực huyền ảo."),
            new("Kafka Bên Bờ Biển", new[] { "Haruki Murakami" }, "Văn học", "NXB Hội Nhà Văn", 2020, 620, 198000, "Bìa mềm",
                "Hai câu chuyện song song đan xen giữa thực và mộng của cậu thiếu niên Kafka và ông lão Nakata."),
            new("Bố Già", new[] { "Mario Puzo" }, "Văn học", "NXB Văn Học", 2021, 600, 168000, "Bìa cứng",
                "Câu chuyện về gia đình mafia Corleone, quyền lực, danh dự và lòng trung thành."),
            new("Cây Cam Ngọt Của Tôi", new[] { "José Mauro de Vasconcelos" }, "Văn học", "NXB Hội Nhà Văn", 2020, 244, 108000, "Bìa mềm",
                "Tuổi thơ nghèo khó nhưng giàu tưởng tượng của cậu bé Zezé và người bạn là cây cam ngọt."),
            new("Những Người Khốn Khổ", new[] { "Victor Hugo" }, "Văn học", "NXB Văn Học", 2019, 1200, 350000, "Bìa cứng",
                "Bản anh hùng ca về lòng nhân ái qua cuộc đời Jean Valjean trong xã hội Pháp thế kỷ 19."),

            // ---------- Kinh tế ----------
            new("Người Giàu Có Nhất Thành Babylon", new[] { "George S. Clason" }, "Kinh tế", "NXB Lao Động", 2021, 220, 89000, "Bìa mềm",
                "Những nguyên tắc quản lý tiền bạc vượt thời gian qua các câu chuyện ngụ ngôn ở thành Babylon."),
            new("Tâm Lý Học Về Tiền", new[] { "Morgan Housel" }, "Kinh tế", "NXB Dân Trí", 2022, 300, 159000, "Bìa mềm",
                "Vì sao hành vi quan trọng hơn kiến thức khi nói đến tiền bạc và đầu tư."),
            new("Bí Mật Tư Duy Triệu Phú", new[] { "T. Harv Eker" }, "Kinh tế", "NXB Tổng hợp TP.HCM", 2021, 260, 108000, "Bìa mềm",
                "Khám phá \"kế hoạch tài chính\" trong tiềm thức và cách thay đổi nó để thịnh vượng."),
            new("Từ Số 0 Đến 1", new[] { "Peter Thiel", "Blake Masters" }, "Kinh tế", "NXB Trẻ", 2020, 236, 118000, "Bìa mềm",
                "Bài học khởi nghiệp: tạo ra điều hoàn toàn mới thay vì sao chép điều đã có."),
            new("Kinh Tế Học Hài Hước", new[] { "Steven D. Levitt", "Stephen J. Dubner" }, "Kinh tế", "NXB Trẻ", 2019, 344, 135000, "Bìa mềm",
                "Dùng tư duy kinh tế học để giải thích những hiện tượng bất ngờ trong đời sống."),
            new("Quốc Gia Khởi Nghiệp", new[] { "Dan Senor", "Saul Singer" }, "Kinh tế", "NXB Thế Giới", 2020, 400, 149000, "Bìa mềm",
                "Câu chuyện về nền kinh tế đổi mới sáng tạo của Israel."),
            new("Đừng Bao Giờ Đi Ăn Một Mình", new[] { "Keith Ferrazzi" }, "Kinh tế", "NXB Trẻ", 2021, 400, 128000, "Bìa mềm",
                "Bí quyết xây dựng mạng lưới quan hệ chân thành để thành công trong sự nghiệp."),
            new("Thiên Nga Đen", new[] { "Nassim Nicholas Taleb" }, "Kinh tế", "NXB Thế Giới", 2020, 520, 219000, "Bìa cứng",
                "Tác động của những sự kiện hiếm gặp, khó dự đoán lên thị trường và cuộc sống."),
            new("Không Bao Giờ Là Thất Bại", new[] { "Chung Ju Yung" }, "Kinh tế", "NXB Trẻ", 2020, 280, 98000, "Bìa mềm",
                "Tự truyện của nhà sáng lập Hyundai – từ cậu bé nông thôn đến ông chủ tập đoàn toàn cầu."),

            // ---------- Kỹ năng sống ----------
            new("Đời Thay Đổi Khi Chúng Ta Thay Đổi", new[] { "Andrew Matthews" }, "Kỹ năng sống", "NXB Tổng hợp TP.HCM", 2020, 180, 72000, "Bìa mềm",
                "Những lời khuyên hài hước, giản dị để sống vui vẻ và tích cực hơn."),
            new("Quẳng Gánh Lo Đi Và Vui Sống", new[] { "Dale Carnegie" }, "Kỹ năng sống", "NXB Tổng hợp TP.HCM", 2021, 320, 88000, "Bìa mềm",
                "Phương pháp thực tiễn để kiểm soát lo âu và tận hưởng cuộc sống."),
            new("7 Thói Quen Hiệu Quả", new[] { "Stephen R. Covey" }, "Kỹ năng sống", "NXB Tổng hợp TP.HCM", 2022, 480, 199000, "Bìa cứng",
                "Bảy thói quen nền tảng giúp cá nhân phát triển toàn diện và làm việc hiệu quả."),
            new("Hiểu Về Trái Tim", new[] { "Minh Niệm" }, "Kỹ năng sống", "NXB Tổng hợp TP.HCM", 2020, 480, 138000, "Bìa mềm",
                "Những trang viết giúp người đọc thấu hiểu cảm xúc và chữa lành tâm hồn."),
            new("Dám Bị Ghét", new[] { "Kishimi Ichiro", "Koga Fumitake" }, "Kỹ năng sống", "NXB Lao Động", 2021, 336, 109000, "Bìa mềm",
                "Cuộc đối thoại giữa triết gia và chàng thanh niên về tâm lý học Adler và sự tự do."),
            new("Đi Tìm Lẽ Sống", new[] { "Viktor E. Frankl" }, "Kỹ năng sống", "NXB Tổng hợp TP.HCM", 2021, 224, 88000, "Bìa mềm",
                "Trải nghiệm trong trại tập trung và hành trình tìm ý nghĩa cuộc sống."),
            new("Tâm Lý Học Thành Công", new[] { "Carol S. Dweck" }, "Kỹ năng sống", "NXB Thế Giới", 2021, 360, 139000, "Bìa mềm",
                "Sức mạnh của tư duy phát triển so với tư duy cố định trong học tập và công việc."),
            new("Trí Tuệ Cảm Xúc", new[] { "Daniel Goleman" }, "Kỹ năng sống", "NXB Lao Động", 2020, 560, 189000, "Bìa mềm",
                "Vì sao chỉ số cảm xúc (EQ) có thể quan trọng hơn chỉ số thông minh (IQ)."),
            new("Làm Ra Làm Chơi Ra Chơi", new[] { "Cal Newport" }, "Kỹ năng sống", "NXB Lao Động", 2021, 320, 129000, "Bìa mềm",
                "Rèn luyện khả năng tập trung sâu để tạo ra kết quả vượt trội trong thời đại xao nhãng."),

            // ---------- Công nghệ thông tin ----------
            new("Code Complete", new[] { "Steve McConnell" }, "Công nghệ thông tin", "NXB Thế Giới", 2021, 960, 420000, "Bìa cứng",
                "Cẩm nang toàn diện về xây dựng phần mềm: thiết kế, viết mã, kiểm thử và gỡ lỗi."),
            new("Clean Architecture", new[] { "Robert C. Martin" }, "Công nghệ thông tin", "NXB Thế Giới", 2022, 432, 315000, "Bìa mềm",
                "Nguyên tắc thiết kế kiến trúc phần mềm bền vững, dễ kiểm thử và dễ mở rộng."),
            new("Giải Thuật Và Lập Trình", new[] { "Lê Minh Hoàng" }, "Công nghệ thông tin", "NXB ĐHQG Hà Nội", 2020, 450, 120000, "Bìa mềm",
                "Tài liệu kinh điển về thuật toán dành cho học sinh, sinh viên yêu thích lập trình thi đấu."),
            new("Lập Trình C# Từ Cơ Bản Đến Nâng Cao", new[] { "Phạm Hữu Khang" }, "Công nghệ thông tin", "NXB Lao Động", 2021, 520, 185000, "Bìa mềm",
                "Ngôn ngữ C#, lập trình hướng đối tượng, Windows Forms và truy cập cơ sở dữ liệu."),
            new("Head First Design Patterns", new[] { "Eric Freeman", "Elisabeth Robson" }, "Công nghệ thông tin", "NXB Thế Giới", 2022, 694, 365000, "Bìa mềm",
                "Học mẫu thiết kế hướng đối tượng một cách trực quan, sinh động."),
            new("Introduction To Algorithms", new[] { "Thomas H. Cormen", "Charles E. Leiserson", "Ronald L. Rivest", "Clifford Stein" }, "Công nghệ thông tin", "NXB Thế Giới", 2020, 1312, 650000, "Bìa cứng",
                "Giáo trình thuật toán toàn diện được giảng dạy tại nhiều trường đại học trên thế giới."),
            new("Giáo Trình Cơ Sở Dữ Liệu", new[] { "Đỗ Trung Tuấn" }, "Công nghệ thông tin", "NXB ĐHQG Hà Nội", 2019, 320, 85000, "Bìa mềm",
                "Mô hình quan hệ, đại số quan hệ, SQL và lý thuyết chuẩn hóa cơ sở dữ liệu."),
            new("Automate The Boring Stuff With Python", new[] { "Al Sweigart" }, "Công nghệ thông tin", "NXB Thế Giới", 2021, 592, 290000, "Bìa mềm",
                "Dùng Python để tự động hóa những công việc lặp lại trên máy tính."),
            new("Domain-Driven Design", new[] { "Eric Evans" }, "Công nghệ thông tin", "NXB Thế Giới", 2022, 560, 380000, "Bìa cứng",
                "Phương pháp thiết kế phần mềm xoay quanh nghiệp vụ cốt lõi của doanh nghiệp."),

            // ---------- Ngoại ngữ ----------
            new("Hackers IELTS Reading", new[] { "Hackers Academia" }, "Ngoại ngữ", "NXB Tổng hợp TP.HCM", 2021, 420, 225000, "Bìa mềm",
                "Chiến lược và bài luyện kỹ năng Reading cho kỳ thi IELTS."),
            new("Cambridge IELTS 17", new[] { "Cambridge University Press" }, "Ngoại ngữ", "NXB Tổng hợp TP.HCM", 2022, 140, 155000, "Bìa mềm",
                "Bốn đề thi IELTS Academic chính thức kèm đáp án."),
            new("3000 Từ Vựng Tiếng Anh Thông Dụng", new[] { "The Windy" }, "Ngoại ngữ", "NXB ĐHQG Hà Nội", 2020, 280, 89000, "Bìa mềm",
                "Từ vựng tiếng Anh thông dụng nhất theo chủ đề, có phiên âm và ví dụ."),
            new("Tiếng Hàn Tổng Hợp Sơ Cấp 1", new[] { "Đại học Quốc gia Seoul" }, "Ngoại ngữ", "NXB Tổng hợp TP.HCM", 2021, 300, 128000, "Bìa mềm",
                "Giáo trình tiếng Hàn sơ cấp dành cho người Việt mới bắt đầu."),
            new("Minna No Nihongo Sơ Cấp 2", new[] { "3A Corporation" }, "Ngoại ngữ", "NXB Trẻ", 2021, 300, 98000, "Bìa mềm",
                "Phần tiếp theo của giáo trình tiếng Nhật sơ cấp Minna No Nihongo."),
            new("Oxford Word Skills Basic", new[] { "Ruth Gairns", "Stuart Redman" }, "Ngoại ngữ", "NXB Tổng hợp TP.HCM", 2020, 264, 175000, "Bìa mềm",
                "Học và luyện từ vựng tiếng Anh trình độ cơ bản qua bài tập."),
            new("Giáo Trình Hán Ngữ Quyển 1", new[] { "Dương Ký Châu" }, "Ngoại ngữ", "NXB ĐHQG Hà Nội", 2020, 220, 79000, "Bìa mềm",
                "Giáo trình tiếng Trung phổ biến dành cho người mới học."),

            // ---------- Thiếu nhi ----------
            new("Doraemon Tập 2", new[] { "Fujiko F. Fujio" }, "Thiếu nhi", "NXB Kim Đồng", 2022, 192, 25000, "Bìa mềm",
                "Tiếp tục những chuyến phiêu lưu của Nobita cùng chú mèo máy Doraemon."),
            new("Thám Tử Lừng Danh Conan Tập 1", new[] { "Gosho Aoyama" }, "Thiếu nhi", "NXB Kim Đồng", 2022, 184, 25000, "Bìa mềm",
                "Cậu thám tử trung học Kudo Shinichi bị teo nhỏ và bắt đầu cuộc đời mới với tên Conan."),
            new("Hai Vạn Dặm Dưới Đáy Biển", new[] { "Jules Verne" }, "Thiếu nhi", "NXB Kim Đồng", 2020, 420, 115000, "Bìa mềm",
                "Cuộc thám hiểm đại dương trên tàu ngầm Nautilus của thuyền trưởng Nemo."),
            new("Charlie Và Nhà Máy Sôcôla", new[] { "Roald Dahl" }, "Thiếu nhi", "NXB Trẻ", 2020, 200, 72000, "Bìa mềm",
                "Cậu bé Charlie nghèo khó may mắn bước vào nhà máy sôcôla kỳ diệu của ông Wonka."),
            new("Totto-chan Bên Cửa Sổ", new[] { "Kuroyanagi Tetsuko" }, "Thiếu nhi", "NXB Hội Nhà Văn", 2021, 340, 98000, "Bìa mềm",
                "Tuổi thơ hồn nhiên của cô bé Totto-chan ở ngôi trường Tomoe đặc biệt."),
            new("Không Gia Đình", new[] { "Hector Malot" }, "Thiếu nhi", "NXB Kim Đồng", 2020, 520, 125000, "Bìa cứng",
                "Hành trình lưu lạc đầy nghị lực của cậu bé Rémi đi tìm gia đình."),
            new("Những Cuộc Phiêu Lưu Của Tom Sawyer", new[] { "Mark Twain" }, "Thiếu nhi", "NXB Kim Đồng", 2019, 320, 89000, "Bìa mềm",
                "Những trò tinh nghịch và chuyến phiêu lưu của cậu bé Tom bên dòng Mississippi."),
            new("Kính Vạn Hoa Tập 2", new[] { "Nguyễn Nhật Ánh" }, "Thiếu nhi", "NXB Kim Đồng", 2020, 230, 60000, "Bìa mềm",
                "Tiếp tục những câu chuyện học trò vui nhộn của Quý ròm, Tiểu Long và nhỏ Hạnh."),
            new("Shin – Cậu Bé Bút Chì Tập 1", new[] { "Yoshito Usui" }, "Thiếu nhi", "NXB Kim Đồng", 2021, 120, 22000, "Bìa mềm",
                "Những tình huống dở khóc dở cười của cậu bé 5 tuổi Shinnosuke."),

            // ---------- Lịch sử – Văn hóa ----------
            new("Sapiens: Lược Sử Loài Người", new[] { "Yuval Noah Harari" }, "Lịch sử – Văn hóa", "NXB Thế Giới", 2021, 560, 239000, "Bìa mềm",
                "Hành trình của loài người từ thời đồ đá đến kỷ nguyên công nghệ."),
            new("Việt Nam Sử Lược", new[] { "Trần Trọng Kim" }, "Lịch sử – Văn hóa", "NXB Văn Học", 2020, 640, 158000, "Bìa cứng",
                "Bộ thông sử Việt Nam viết bằng chữ quốc ngữ đầu tiên, từ thời thượng cổ đến thời Pháp thuộc."),
            new("Súng, Vi Trùng Và Thép", new[] { "Jared Diamond" }, "Lịch sử – Văn hóa", "NXB Thế Giới", 2020, 620, 229000, "Bìa mềm",
                "Lý giải vì sao các nền văn minh phát triển không đồng đều trên thế giới."),
            new("Đại Việt Sử Ký Toàn Thư", new[] { "Ngô Sĩ Liên" }, "Lịch sử – Văn hóa", "NXB Khoa Học Xã Hội", 2019, 1100, 450000, "Bìa cứng",
                "Bộ quốc sử chính thống của Việt Nam thời phong kiến."),
            new("Homo Deus: Lược Sử Tương Lai", new[] { "Yuval Noah Harari" }, "Lịch sử – Văn hóa", "NXB Thế Giới", 2021, 520, 219000, "Bìa mềm",
                "Những thách thức và khả năng của nhân loại trong thế kỷ 21."),
            new("Việt Nam Phong Tục", new[] { "Phan Kế Bính" }, "Lịch sử – Văn hóa", "NXB Văn Học", 2020, 340, 95000, "Bìa mềm",
                "Khảo cứu phong tục gia tộc, hương đảng và xã hội của người Việt xưa."),
            new("Lược Sử Thế Giới", new[] { "E. H. Gombrich" }, "Lịch sử – Văn hóa", "NXB Dân Trí", 2021, 380, 145000, "Bìa mềm",
                "Lịch sử thế giới được kể lại sinh động, dễ hiểu cho mọi lứa tuổi."),
            new("Đường Xưa Mây Trắng", new[] { "Thích Nhất Hạnh" }, "Lịch sử – Văn hóa", "NXB Hội Nhà Văn", 2020, 640, 168000, "Bìa mềm",
                "Cuộc đời Bụt Thích Ca được kể lại bằng lối văn trong sáng, nhẹ nhàng."),

            // ---------- Khoa học ----------
            new("Lược Sử Thời Gian", new[] { "Stephen Hawking" }, "Khoa học", "NXB Trẻ", 2021, 260, 115000, "Bìa mềm",
                "Từ Vụ Nổ Lớn đến lỗ đen – vũ trụ học được giải thích cho người đọc phổ thông."),
            new("Vũ Trụ", new[] { "Carl Sagan" }, "Khoa học", "NXB Thế Giới", 2020, 480, 199000, "Bìa cứng",
                "Hành trình khám phá vũ trụ và vị trí của con người trong đó."),
            new("Gen: Lịch Sử Và Tương Lai Của Nhân Loại", new[] { "Siddhartha Mukherjee" }, "Khoa học", "NXB Dân Trí", 2021, 720, 289000, "Bìa cứng",
                "Lịch sử ngành di truyền học và những câu hỏi đạo đức về tương lai."),
            new("Vật Lý Của Tương Lai", new[] { "Michio Kaku" }, "Khoa học", "NXB Trẻ", 2020, 520, 175000, "Bìa mềm",
                "Khoa học sẽ thay đổi đời sống con người như thế nào đến năm 2100."),
            new("Gen Vị Kỷ", new[] { "Richard Dawkins" }, "Khoa học", "NXB Dân Trí", 2020, 480, 179000, "Bìa mềm",
                "Góc nhìn tiến hóa lấy gen làm trung tâm – một trong những cuốn sách khoa học có ảnh hưởng nhất."),
            new("Bộ Não Kể Gì Về Bạn", new[] { "David Eagleman" }, "Khoa học", "NXB Thế Giới", 2021, 260, 129000, "Bìa mềm",
                "Khám phá cách bộ não tạo nên nhận thức, ký ức và con người chúng ta."),
            new("Vũ Trụ Trong Vỏ Hạt Dẻ", new[] { "Stephen Hawking" }, "Khoa học", "NXB Trẻ", 2020, 230, 125000, "Bìa mềm",
                "Những khám phá mới nhất của vật lý hiện đại được minh họa sinh động."),
    };

    /// <summary>Nạp tồn kho đầu kỳ, nhà cung cấp, mã giảm giá, đơn hàng mẫu và đánh giá cho dữ liệu mới.</summary>
    private static async Task SeedStockAndOrdersAsync(BookStoreDbContext db, Random rnd, DateTime now, List<Book> books,
        User staff1, User staff2, List<User> customers)
    {
        // ---------------- Nhà cung cấp, mã giảm giá ----------------
        var suppliers = new[]
        {
            new Supplier { Name = "Công ty Phát hành sách Fahasa", Phone = "02838225798", Email = "kinhdoanh@fahasa.com", Address = "60-62 Lê Lợi, Quận 1, TP.HCM" },
            new Supplier { Name = "Công ty Văn hóa Phương Nam", Phone = "02838663447", Email = "info@phuongnam.vn", Address = "940 Ba Tháng Hai, Quận 11, TP.HCM" },
            new Supplier { Name = "Nhà sách Kim Đồng – Chi nhánh phía Nam", Phone = "02839303832", Email = "cnkimdong@nxbkimdong.com.vn", Address = "268 Nguyễn Đình Chiểu, Quận 3, TP.HCM" },
        };
        db.Suppliers.AddRange(suppliers);

        db.Coupons.AddRange(
            new Coupon { Code = "GIAM10", DiscountType = DiscountType.Percent, Value = 10, MaxDiscount = 50000, MinOrder = 150000,
                StartAt = now.AddMonths(-1), EndAt = now.AddMonths(6), UsageLimit = 100 },
            new Coupon { Code = "SACH30K", DiscountType = DiscountType.Amount, Value = 30000, MinOrder = 200000,
                StartAt = now.AddMonths(-1), EndAt = now.AddMonths(6), UsageLimit = 50 },
            new Coupon { Code = "HETHAN", DiscountType = DiscountType.Percent, Value = 20, MinOrder = 0,
                StartAt = now.AddMonths(-3), EndAt = now.AddMonths(-2), UsageLimit = 10 });

        await db.SaveChangesAsync();

        // ---------------- Nhập hàng đầu kỳ (45 ngày trước) ----------------
        var stock = books.ToDictionary(b => b.Id, _ => 0);
        var lowStockBooks = new HashSet<int> { books[5].Id, books[20].Id, books[23].Id };
        var receipts = new List<ImportReceipt>();
        for (int r = 0; r < 2; r++)
        {
            var receipt = new ImportReceipt
            {
                Supplier = suppliers[r], StaffId = staff1.Id,
                ImportDate = now.Date.AddDays(-45 + r).AddHours(9),
                Note = r == 0 ? "Nhập hàng đầu kỳ – đợt 1" : "Nhập hàng đầu kỳ – đợt 2"
            };
            foreach (var b in books.Where((_, idx) => idx % 2 == r))
            {
                int qty = lowStockBooks.Contains(b.Id) ? 12 : rnd.Next(6, 16) * 10;
                receipt.Details.Add(new ImportReceiptDetail
                {
                    BookId = b.Id, Quantity = qty, UnitCost = Math.Round(b.Price * 0.6m / 1000) * 1000
                });
            }
            receipts.Add(receipt);
        }
        db.ImportReceipts.AddRange(receipts);
        await db.SaveChangesAsync();

        var transactions = new List<StockTransaction>();
        foreach (var receipt in receipts)
            foreach (var d in receipt.Details)
            {
                stock[d.BookId] += d.Quantity;
                transactions.Add(new StockTransaction
                {
                    BookId = d.BookId, StaffId = receipt.StaffId, Type = StockTransactionType.Import,
                    QuantityChange = d.Quantity, StockAfter = stock[d.BookId], RefId = receipt.Id,
                    Reason = $"Phiếu nhập #{receipt.Id}", CreatedAt = receipt.ImportDate
                });
            }

        // ---------------- Đơn hàng mẫu trong 30 ngày qua ----------------
        var orders = new List<Order>();
        for (int i = 0; i < 36; i++)
        {
            var customer = customers[rnd.Next(customers.Count)];
            var address = customer.Addresses.First();
            int daysAgo = 30 - (int)(i * 30.0 / 36);
            var orderDate = now.Date.AddDays(-daysAgo).AddHours(rnd.Next(8, 22)).AddMinutes(rnd.Next(60));
            if (orderDate > now) orderDate = now.AddMinutes(-rnd.Next(30, 300));

            var status = daysAgo switch
            {
                > 4 => rnd.Next(10) == 0 ? OrderStatus.Cancelled : OrderStatus.Completed,
                > 2 => rnd.Next(2) == 0 ? OrderStatus.Shipping : OrderStatus.Completed,
                > 1 => OrderStatus.Confirmed,
                _ => OrderStatus.Pending
            };

            var order = new Order
            {
                CustomerId = customer.Id, OrderDate = orderDate,
                ReceiverName = address.ReceiverName, ReceiverPhone = address.Phone, ShippingAddress = address.FullAddress,
                PaymentMethod = rnd.Next(3) == 0 ? PaymentMethod.BankTransfer : PaymentMethod.COD,
                Status = status, ShippingFee = 25000,
                HandledById = status == OrderStatus.Pending ? null : (rnd.Next(2) == 0 ? staff1.Id : staff2.Id)
            };

            var picked = books.OrderBy(_ => rnd.Next()).Take(rnd.Next(1, 4));
            foreach (var b in picked)
            {
                int qty = rnd.Next(1, 4);
                if (stock[b.Id] - qty < 2) continue;
                stock[b.Id] -= qty;
                order.Details.Add(new OrderDetail { BookId = b.Id, Quantity = qty, UnitPrice = b.Price });
            }
            if (order.Details.Count == 0) continue;

            order.Subtotal = order.Details.Sum(d => d.UnitPrice * d.Quantity);
            if (order.Subtotal >= 300000) order.ShippingFee = 0; // miễn phí vận chuyển đơn từ 300.000đ
            if (status == OrderStatus.Completed) order.CompletedAt = orderDate.AddDays(rnd.Next(2, 4));
            if (status == OrderStatus.Cancelled)
            {
                order.CancelReason = "Khách hàng yêu cầu hủy";
                foreach (var d in order.Details) stock[d.BookId] += d.Quantity; // hoàn kho
            }

            bool paid = status == OrderStatus.Completed || order.PaymentMethod == PaymentMethod.BankTransfer && status != OrderStatus.Cancelled;
            order.Payments.Add(new Payment
            {
                Amount = order.Total,
                Status = paid ? PaymentStatus.Paid : (status == OrderStatus.Cancelled ? PaymentStatus.Failed : PaymentStatus.Pending),
                PaidAt = paid ? (order.PaymentMethod == PaymentMethod.BankTransfer ? orderDate.AddMinutes(10) : order.CompletedAt) : null,
                ReferenceCode = paid && order.PaymentMethod == PaymentMethod.BankTransfer ? $"FT{orderDate:yyMMddHHmm}{i:00}" : null
            });
            orders.Add(order);
        }
        db.Orders.AddRange(orders);
        await db.SaveChangesAsync();

        // Ghi sổ kho cho các đơn mẫu theo đúng thứ tự thời gian
        var running = books.ToDictionary(b => b.Id, b => transactions.Where(t => t.BookId == b.Id).Sum(t => t.QuantityChange));
        foreach (var order in orders.OrderBy(o => o.OrderDate))
        {
            foreach (var d in order.Details)
            {
                running[d.BookId] -= d.Quantity;
                transactions.Add(new StockTransaction
                {
                    BookId = d.BookId, Type = StockTransactionType.Sale, QuantityChange = -d.Quantity,
                    StockAfter = running[d.BookId], RefId = order.Id, Reason = $"Đơn hàng #{order.Id}", CreatedAt = order.OrderDate
                });
            }
            if (order.Status == OrderStatus.Cancelled)
                foreach (var d in order.Details)
                {
                    running[d.BookId] += d.Quantity;
                    transactions.Add(new StockTransaction
                    {
                        BookId = d.BookId, StaffId = order.HandledById, Type = StockTransactionType.Cancel, QuantityChange = d.Quantity,
                        StockAfter = running[d.BookId], RefId = order.Id, Reason = $"Hủy đơn #{order.Id}", CreatedAt = order.OrderDate.AddHours(2)
                    });
                }
        }
        db.StockTransactions.AddRange(transactions);

        foreach (var b in books) b.Stock = stock[b.Id];

        // ---------------- Đánh giá từ các đơn đã hoàn tất ----------------
        var comments = new[]
        {
            (5, "Sách rất hay, giao hàng nhanh, đóng gói cẩn thận."),
            (4, "Nội dung tốt, giấy in đẹp."),
            (5, "Đáng đọc, mình sẽ giới thiệu cho bạn bè."),
            (3, "Nội dung ổn nhưng bìa hơi bị cong khi nhận."),
            (4, "Giá hợp lý, sẽ ủng hộ shop tiếp."),
        };
        var reviewed = new HashSet<(int, int)>();
        foreach (var order in orders.Where(o => o.Status == OrderStatus.Completed))
            foreach (var d in order.Details)
            {
                if (rnd.Next(3) == 0 || !reviewed.Add((order.CustomerId, d.BookId))) continue;
                var c = comments[rnd.Next(comments.Length)];
                db.Reviews.Add(new Review
                {
                    UserId = order.CustomerId, BookId = d.BookId, Rating = c.Item1, Comment = c.Item2,
                    CreatedAt = order.CompletedAt!.Value.AddDays(1)
                });
            }

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Bổ sung các đầu sách mẫu còn thiếu vào database đã có dữ liệu (so khớp theo tên sách).
    /// Sách mới được nhập kho bằng một phiếu nhập và ghi nhật ký Import, nên tồn kho luôn khớp sổ kho.
    /// </summary>
    private static async Task TopUpCatalogAsync(BookStoreDbContext db)
    {
        var existingTitles = (await db.Books.Select(b => b.Title).ToListAsync()).ToHashSet();
        var missing = BookSeeds.Select((s, i) => (Seed: s, Index: i)).Where(x => !existingTitles.Contains(x.Seed.Title)).ToList();
        if (missing.Count == 0) return;

        var staff = await db.Users.Where(u => u.Role != UserRole.Customer).OrderBy(u => u.Role == UserRole.Staff ? 0 : 1)
            .ThenBy(u => u.Id).FirstOrDefaultAsync();
        if (staff == null) return; // không có người lập phiếu nhập → bỏ qua

        await using var tx = await db.Database.BeginTransactionAsync();
        var now = DateTime.Now;
        var rnd = new Random(2027);

        // Danh mục, NXB, tác giả còn thiếu
        var categories = await db.Categories.ToDictionaryAsync(c => c.Name);
        foreach (var (name, description) in CategorySeeds.Where(c => !categories.ContainsKey(c.Name)))
        {
            var category = new Category { Name = name, Description = description };
            db.Categories.Add(category);
            categories[name] = category;
        }
        var publishers = await db.Publishers.ToDictionaryAsync(p => p.Name);
        foreach (var (name, address, phone) in PublisherSeeds.Where(p => !publishers.ContainsKey(p.Name)))
        {
            var publisher = new Publisher { Name = name, Address = address, Phone = phone };
            db.Publishers.Add(publisher);
            publishers[name] = publisher;
        }
        var authors = (await db.Authors.ToListAsync()).GroupBy(a => a.Name).ToDictionary(g => g.Key, g => g.First());
        foreach (var name in missing.SelectMany(m => m.Seed.Authors).Distinct().Where(n => !authors.ContainsKey(n)))
        {
            var author = new Author { Name = name };
            db.Authors.Add(author);
            authors[name] = author;
        }

        // Nhà cung cấp cho phiếu nhập bổ sung
        var supplier = await db.Suppliers.OrderBy(s => s.Id).FirstOrDefaultAsync();
        if (supplier == null)
        {
            supplier = new Supplier { Name = "Công ty Phát hành sách Fahasa", Phone = "02838225798", Email = "kinhdoanh@fahasa.com", Address = "60-62 Lê Lợi, Quận 1, TP.HCM" };
            db.Suppliers.Add(supplier);
        }

        var usedIsbns = (await db.Books.Select(b => b.Isbn).ToListAsync()).ToHashSet();
        var books = new List<Book>();
        foreach (var (s, index) in missing)
        {
            int n = index + 1;
            var isbn = MakeIsbn(n);
            while (usedIsbns.Contains(isbn)) isbn = MakeIsbn(n += 1000);
            usedIsbns.Add(isbn);

            var book = new Book
            {
                Title = s.Title, Isbn = isbn, Category = categories[s.Category], Publisher = publishers[s.Publisher],
                PublishYear = s.Year, Pages = s.Pages, Price = s.Price, CoverType = s.Cover, Description = s.Description,
                LowStockThreshold = 10, IsFeatured = index % 4 == 0, CreatedAt = now.AddDays(-110 + index)
            };
            foreach (var a in s.Authors) book.BookAuthors.Add(new BookAuthor { Author = authors[a] });
            books.Add(book);
        }
        db.Books.AddRange(books);
        await db.SaveChangesAsync();

        var receipt = new ImportReceipt
        {
            SupplierId = supplier.Id, StaffId = staff.Id, ImportDate = now, Note = "Nhập bổ sung đầu sách mới"
        };
        foreach (var b in books)
            receipt.Details.Add(new ImportReceiptDetail
            {
                BookId = b.Id, Quantity = rnd.Next(4, 13) * 10, UnitCost = Math.Round(b.Price * 0.6m / 1000) * 1000
            });
        db.ImportReceipts.Add(receipt);
        await db.SaveChangesAsync();

        foreach (var d in receipt.Details)
        {
            var book = books.First(b => b.Id == d.BookId);
            book.Stock = d.Quantity;
            db.StockTransactions.Add(new StockTransaction
            {
                BookId = d.BookId, StaffId = staff.Id, Type = StockTransactionType.Import, QuantityChange = d.Quantity,
                StockAfter = d.Quantity, RefId = receipt.Id, Reason = $"Phiếu nhập #{receipt.Id}", CreatedAt = now
            });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private static User NewUser(string username, string password, string fullName, string email, string phone, UserRole role) => new()
    {
        Username = username,
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
        FullName = fullName,
        Email = email,
        Phone = phone,
        Role = role,
        IsActive = true,
        CreatedAt = DateTime.Now.AddDays(-90)
    };

    /// <summary>Sinh mã ISBN-13 hợp lệ (đúng chữ số kiểm tra) cho dữ liệu mẫu.</summary>
    private static string MakeIsbn(int n)
    {
        var digits = $"978604{n:000000}";
        int sum = 0;
        for (int i = 0; i < 12; i++) sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
        int check = (10 - sum % 10) % 10;
        return digits + check;
    }
}
