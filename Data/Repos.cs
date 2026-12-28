namespace DokkanPOS.Data;

public static class UserRepo
{
    const string Cols = "Id,Username,FullName,PasswordHash,Salt,IsAdmin,Permissions,IsActive,MustChangePassword,CreatedAt";

    static User Map(SqliteDataReader r) => new()
    {
        Id = r.Long("Id"),
        Username = r.Str("Username"),
        FullName = r.Str("FullName"),
        PasswordHash = r.Str("PasswordHash"),
        Salt = r.Str("Salt"),
        IsAdmin = r.Bool("IsAdmin"),
        Permissions = (Perm)r.Long("Permissions"),
        IsActive = r.Bool("IsActive"),
        MustChangePassword = r.Bool("MustChangePassword"),
        CreatedAt = r.Str("CreatedAt"),
    };

    public static List<User> GetAll()
    {
        using var c = Db.Open();
        return c.Query($"SELECT {Cols} FROM Users ORDER BY IsAdmin DESC, Username", Map);
    }

    public static User GetById(long id)
    {
        using var c = Db.Open();
        return c.Query($"SELECT {Cols} FROM Users WHERE Id=$id", Map, ("$id", id)).FirstOrDefault();
    }

    /// <summary>يحذف المسافات الزائدة والتطويل (ـ) حتى يُكتب الاسم العربي بأكثر من شكل ويُقبل.</summary>
    public static string CleanUsername(string s) =>
        System.Text.RegularExpressions.Regex.Replace((s ?? "").Replace("ـ", ""), @"\s+", " ").Trim();

    public static User GetByUsername(string username)
    {
        using var c = Db.Open();
        return c.Query($"SELECT {Cols} FROM Users WHERE Username=$u", Map, ("$u", username)).FirstOrDefault();
    }

    public static User Authenticate(string username, string password)
    {
        var user = GetByUsername(CleanUsername(username));
        if (user == null || !user.IsActive) return null;
        return PasswordHasher.Verify(password, user.PasswordHash, user.Salt) ? user : null;
    }

    public static bool UsernameExists(string username, long exceptId)
    {
        using var c = Db.Open();
        return c.Scalar<long>("SELECT COUNT(*) FROM Users WHERE Username=$u AND Id<>$id", ("$u", username), ("$id", exceptId)) > 0;
    }

    public static long CountActiveAdmins(long exceptId)
    {
        using var c = Db.Open();
        return c.Scalar<long>("SELECT COUNT(*) FROM Users WHERE IsAdmin=1 AND IsActive=1 AND Id<>$id", ("$id", exceptId));
    }

    public static long Insert(User u, string password)
    {
        var (hash, salt) = PasswordHasher.Hash(password);
        using var c = Db.Open();
        c.Exec(@"INSERT INTO Users(Username,FullName,PasswordHash,Salt,IsAdmin,Permissions,IsActive,MustChangePassword,CreatedAt)
                 VALUES($u,$n,$h,$s,$a,$p,$act,$m,$d)",
            ("$u", u.Username), ("$n", u.FullName), ("$h", hash), ("$s", salt), ("$a", u.IsAdmin),
            ("$p", (long)u.Permissions), ("$act", u.IsActive), ("$m", u.MustChangePassword), ("$d", Db.Now()));
        return c.Scalar<long>("SELECT last_insert_rowid()");
    }

    public static void Update(User u)
    {
        using var c = Db.Open();
        c.Exec("UPDATE Users SET Username=$u, FullName=$n, IsAdmin=$a, Permissions=$p, IsActive=$act WHERE Id=$id",
            ("$u", u.Username), ("$n", u.FullName), ("$a", u.IsAdmin), ("$p", (long)u.Permissions), ("$act", u.IsActive), ("$id", u.Id));
    }

    public static void SetPassword(long id, string password, bool mustChange)
    {
        var (hash, salt) = PasswordHasher.Hash(password);
        using var c = Db.Open();
        c.Exec("UPDATE Users SET PasswordHash=$h, Salt=$s, MustChangePassword=$m WHERE Id=$id",
            ("$h", hash), ("$s", salt), ("$m", mustChange), ("$id", id));
    }
}

public static class CategoryRepo
{
    public static List<Category> GetAll()
    {
        using var c = Db.Open();
        return c.Query("SELECT Id, Name FROM Categories ORDER BY Name", r => new Category { Id = r.Long("Id"), Name = r.Str("Name") });
    }

    public static bool Exists(string name, long exceptId)
    {
        using var c = Db.Open();
        return c.Scalar<long>("SELECT COUNT(*) FROM Categories WHERE Name=$n AND Id<>$id", ("$n", name), ("$id", exceptId)) > 0;
    }

    public static void Insert(string name)
    {
        using var c = Db.Open();
        c.Exec("INSERT INTO Categories(Name) VALUES($n)", ("$n", name));
    }

    public static void Rename(long id, string name)
    {
        using var c = Db.Open();
        c.Exec("UPDATE Categories SET Name=$n WHERE Id=$id", ("$n", name), ("$id", id));
    }

    /// <summary>يحذف التصنيف إذا لم يكن عليه أصناف. يرجع false إذا كان مستخدماً.</summary>
    public static bool Delete(long id)
    {
        using var c = Db.Open();
        if (c.Scalar<long>("SELECT COUNT(*) FROM Products WHERE CategoryId=$id", ("$id", id)) > 0) return false;
        c.Exec("DELETE FROM Categories WHERE Id=$id", ("$id", id));
        return true;
    }
}

public static class ProductRepo
{
    const string Select = @"SELECT p.Id, p.Barcode, p.Name, p.Grade, p.CategoryId, c.Name AS CategoryName, p.BuyPrice, p.SellPrice,
                                   p.Quantity, p.MinQuantity, p.ExpiryDate, p.IsActive
                            FROM Products p LEFT JOIN Categories c ON c.Id = p.CategoryId";

    static Product Map(SqliteDataReader r) => new()
    {
        Id = r.Long("Id"),
        Barcode = r.Str("Barcode"),
        Name = r.Str("Name"),
        Grade = r.Str("Grade"),
        CategoryId = r.LongN("CategoryId"),
        CategoryName = r.Str("CategoryName"),
        BuyPrice = r.Dec("BuyPrice"),
        SellPrice = r.Dec("SellPrice"),
        Quantity = r.Dec("Quantity"),
        MinQuantity = r.Dec("MinQuantity"),
        ExpiryDate = r.DateOnlyN("ExpiryDate"),
        IsActive = r.Bool("IsActive"),
    };

    /// <param name="grade">null = كل الصفوف، Grades.NoGrade = الأصناف التي ليس لها صف.</param>
    public static List<Product> Search(string text, long? categoryId, bool includeInactive, string grade = null)
    {
        text = (text ?? "").Trim();
        using var c = Db.Open();
        var list = c.Query(Select + @"
            WHERE (p.IsActive = 1 OR $inc = 1)
              AND ($cat IS NULL OR p.CategoryId = $cat)
              AND ($g IS NULL OR ($g = $none AND IFNULL(p.Grade,'') = '') OR p.Grade = $g)
              AND ($t = '' OR p.Name LIKE $like OR p.Barcode LIKE $like OR p.Grade LIKE $like
                   OR (p.Name || ' - ' || p.Grade) LIKE $like)
            ORDER BY p.Name", Map,
            ("$inc", includeInactive), ("$cat", categoryId), ("$t", text), ("$like", "%" + text + "%"),
            ("$g", grade), ("$none", Grades.NoGrade));
        // نفس الكتاب بصفوفه المختلفة يظهر مرتباً من الأصغر للأكبر
        return list.OrderBy(p => p.Name, StringComparer.CurrentCulture).ThenBy(p => Grades.Order(p.Grade)).ToList();
    }

    public static Product GetByBarcode(string barcode)
    {
        using var c = Db.Open();
        return c.Query(Select + " WHERE p.Barcode = $b AND p.IsActive = 1", Map, ("$b", barcode)).FirstOrDefault();
    }

    public static Product GetById(long id)
    {
        using var c = Db.Open();
        return c.Query(Select + " WHERE p.Id = $id", Map, ("$id", id)).FirstOrDefault();
    }

    public static bool BarcodeExists(string barcode, long exceptId)
    {
        using var c = Db.Open();
        return c.Scalar<long>("SELECT COUNT(*) FROM Products WHERE Barcode=$b AND Id<>$id", ("$b", barcode), ("$id", exceptId)) > 0;
    }

    static (string, object)[] Params(Product p) => new (string, object)[]
    {
        ("$b", string.IsNullOrWhiteSpace(p.Barcode) ? null : p.Barcode.Trim()),
        ("$n", p.Name.Trim()),
        ("$g", Grades.Clean(p.Grade)),
        ("$cat", p.CategoryId),
        ("$buy", p.BuyPrice),
        ("$sell", p.SellPrice),
        ("$q", p.Quantity),
        ("$min", p.MinQuantity),
        ("$exp", p.ExpiryDate.HasValue ? Db.ToDbDate(p.ExpiryDate.Value) : null),
        ("$act", p.IsActive),
        ("$id", p.Id),
    };

    public static void Insert(Product p)
    {
        using var c = Db.Open();
        c.Exec(@"INSERT INTO Products(Barcode,Name,Grade,CategoryId,BuyPrice,SellPrice,Quantity,MinQuantity,ExpiryDate,IsActive)
                 VALUES($b,$n,$g,$cat,$buy,$sell,$q,$min,$exp,$act)", Params(p));
    }

    public static void Update(Product p)
    {
        using var c = Db.Open();
        c.Exec(@"UPDATE Products SET Barcode=$b, Name=$n, Grade=$g, CategoryId=$cat, BuyPrice=$buy, SellPrice=$sell,
                 Quantity=$q, MinQuantity=$min, ExpiryDate=$exp, IsActive=$act WHERE Id=$id", Params(p));
    }

    public static void SetActive(long id, bool active)
    {
        using var c = Db.Open();
        c.Exec("UPDATE Products SET IsActive=$a WHERE Id=$id", ("$a", active), ("$id", id));
    }

    public static int CountLowStock()
    {
        using var c = Db.Open();
        return (int)c.Scalar<long>("SELECT COUNT(*) FROM Products WHERE IsActive=1 AND Quantity <= MinQuantity");
    }

    public static int CountNearExpiry(int days)
    {
        using var c = Db.Open();
        return (int)c.Scalar<long>("SELECT COUNT(*) FROM Products WHERE IsActive=1 AND ExpiryDate IS NOT NULL AND ExpiryDate <= $d",
            ("$d", Db.ToDbDate(DateTime.Today.AddDays(days))));
    }

    /// <summary>يولّد باركود داخلي EAN-13 يبدأ بـ 200 (مخصص للاستخدام داخل المحل).</summary>
    public static string GenerateBarcode()
    {
        while (true)
        {
            var digits = "200" + Random.Shared.NextInt64(0, 1_000_000_000).ToString("D9", CultureInfo.InvariantCulture);
            int sum = 0;
            for (int i = 0; i < 12; i++) sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
            var code = digits + ((10 - sum % 10) % 10).ToString(CultureInfo.InvariantCulture);
            if (!BarcodeExists(code, 0)) return code;
        }
    }
}

public static class InvoiceRepo
{
    const string Select = @"SELECT v.*, u.FullName AS UserName FROM Invoices v LEFT JOIN Users u ON u.Id = v.UserId";

    static Invoice Map(SqliteDataReader r) => new()
    {
        Id = r.Long("Id"),
        CreatedAt = r.Date("CreatedAt"),
        UserId = r.Long("UserId"),
        UserName = r.Str("UserName"),
        SubTotal = r.Dec("SubTotal"),
        Discount = r.Dec("Discount"),
        TaxPercent = r.Dec("TaxPercent"),
        TaxAmount = r.Dec("TaxAmount"),
        Total = r.Dec("Total"),
        Paid = r.Dec("Paid"),
        ChangeDue = r.Dec("ChangeDue"),
        PaymentMethod = r.Str("PaymentMethod"),
        IsCancelled = r.Bool("IsCancelled"),
    };

    /// <summary>يحفظ الفاتورة ويخصم الكميات من المخزون في عملية واحدة.</summary>
    public static long Save(Invoice inv)
    {
        using var c = Db.Open();
        using var tx = c.BeginTransaction();

        tx.Exec(@"INSERT INTO Invoices(CreatedAt,UserId,SubTotal,Discount,TaxPercent,TaxAmount,Total,Paid,ChangeDue,PaymentMethod)
                  VALUES($d,$u,$sub,$disc,$tp,$ta,$tot,$paid,$chg,$pm)",
            ("$d", Db.ToDb(inv.CreatedAt)), ("$u", inv.UserId), ("$sub", inv.SubTotal), ("$disc", inv.Discount),
            ("$tp", inv.TaxPercent), ("$ta", inv.TaxAmount), ("$tot", inv.Total), ("$paid", inv.Paid),
            ("$chg", inv.ChangeDue), ("$pm", inv.PaymentMethod));
        var id = tx.Scalar<long>("SELECT last_insert_rowid()");

        foreach (var item in inv.Items)
        {
            tx.Exec(@"INSERT INTO InvoiceItems(InvoiceId,ProductId,ProductName,Quantity,UnitPrice,BuyPrice,LineTotal)
                      VALUES($inv,$p,$n,$q,$price,$buy,$line)",
                ("$inv", id), ("$p", item.ProductId), ("$n", item.ProductName), ("$q", item.Quantity),
                ("$price", item.UnitPrice), ("$buy", item.BuyPrice), ("$line", item.LineTotal));

            if (item.ProductId.HasValue)
                tx.Exec("UPDATE Products SET Quantity = Quantity - $q WHERE Id = $p", ("$q", item.Quantity), ("$p", item.ProductId));
        }

        tx.Commit();
        return id;
    }

    public static Invoice Get(long id)
    {
        using var c = Db.Open();
        var inv = c.Query(Select + " WHERE v.Id = $id", Map, ("$id", id)).FirstOrDefault();
        if (inv == null) return null;
        inv.Items = c.Query("SELECT * FROM InvoiceItems WHERE InvoiceId = $id ORDER BY Id", r => new InvoiceItem
        {
            ProductId = r.LongN("ProductId"),
            ProductName = r.Str("ProductName"),
            Quantity = r.Dec("Quantity"),
            UnitPrice = r.Dec("UnitPrice"),
            BuyPrice = r.Dec("BuyPrice"),
            LineTotal = r.Dec("LineTotal"),
        }, ("$id", id));
        return inv;
    }

    public static List<Invoice> List(DateTime from, DateTime to, long? userId)
    {
        using var c = Db.Open();
        return c.Query(Select + @"
            WHERE v.CreatedAt BETWEEN $f AND $t AND ($u IS NULL OR v.UserId = $u)
            ORDER BY v.Id DESC", Map,
            ("$f", Db.ToDb(from.Date)), ("$t", Db.ToDb(to.Date.AddDays(1).AddSeconds(-1))), ("$u", userId));
    }

    /// <summary>يلغي الفاتورة ويرجع الكميات إلى المخزون.</summary>
    public static void Cancel(long id, long byUserId)
    {
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        if (tx.Scalar<long>("SELECT IsCancelled FROM Invoices WHERE Id=$id", ("$id", id)) == 1)
            throw new InvalidOperationException("الفاتورة ملغاة بالفعل.");
        if (tx.Scalar<long>("SELECT COUNT(*) FROM Returns WHERE InvoiceId=$id", ("$id", id)) > 0)
            throw new InvalidOperationException("لا يمكن إلغاء فاتورة عليها مرتجع.\nلإرجاع باقي الأصناف استخدم زر \"مرتجع\".");

        tx.Exec("UPDATE Invoices SET IsCancelled=1, CancelledBy=$u, CancelledAt=$d WHERE Id=$id",
            ("$u", byUserId), ("$d", Db.Now()), ("$id", id));
        tx.Exec(@"UPDATE Products SET Quantity = Quantity +
                    (SELECT IFNULL(SUM(i.Quantity),0) FROM InvoiceItems i WHERE i.InvoiceId=$id AND i.ProductId=Products.Id)
                  WHERE Id IN (SELECT ProductId FROM InvoiceItems WHERE InvoiceId=$id AND ProductId IS NOT NULL)", ("$id", id));
        tx.Commit();
    }
}

public class SalesSummary
{
    public long InvoiceCount { get; set; }
    public decimal SubTotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public decimal Cost { get; set; }

    // المرتجعات تُحسب في يوم حدوثها
    public long ReturnCount { get; set; }
    public decimal ReturnSub { get; set; }
    public decimal ReturnDiscount { get; set; }
    public decimal ReturnTax { get; set; }
    /// <summary>المبالغ المردودة للعملاء.</summary>
    public decimal ReturnTotal { get; set; }
    /// <summary>تكلفة الأصناف المرتجعة السليمة (رجعت للمخزون).</summary>
    public decimal ReturnRestockedCost { get; set; }
    /// <summary>تكلفة الأصناف المرتجعة التالفة (خسارة).</summary>
    public decimal DamagedCost { get; set; }

    /// <summary>صافي المبيعات بعد الخصم والمرتجعات (بدون ضريبة).</summary>
    public decimal NetSales => SubTotal - Discount - (ReturnSub - ReturnDiscount);
    public decimal NetTax => Tax - ReturnTax;
    /// <summary>صافي المحصّل بعد رد مبالغ المرتجعات.</summary>
    public decimal NetTotal => Total - ReturnTotal;
    /// <summary>تكلفة البضاعة المباعة فعلاً (التالف يبقى ضمن التكلفة كخسارة).</summary>
    public decimal NetCost => Cost - ReturnRestockedCost;
    public decimal Profit => NetSales - NetCost;
    public decimal Expenses { get; set; }
    /// <summary>صافي الربح بعد خصم المصروفات.</summary>
    public decimal NetProfit => Profit - Expenses;
}

public static class ReportRepo
{
    static (string, object)[] Range(DateTime from, DateTime to) => new (string, object)[]
    {
        ("$f", Db.ToDb(from.Date)), ("$t", Db.ToDb(to.Date.AddDays(1).AddSeconds(-1))),
    };

    const string InRange = "v.IsCancelled = 0 AND v.CreatedAt BETWEEN $f AND $t";

    /// <summary>
    /// أسطر المبيعات في الفترة، والمرتجعات بالسالب في يوم حدوثها.
    /// المرتجع السليم يلغي الربح، والتالف يلغي المبيعات وتبقى تكلفته خسارة.
    /// </summary>
    const string SalesAndReturnLines = @"
        SELECT i.ProductId AS pid, i.ProductName AS name, i.Quantity AS q, i.LineTotal AS sales,
               i.LineTotal - i.BuyPrice * i.Quantity AS profit
        FROM InvoiceItems i JOIN Invoices v ON v.Id = i.InvoiceId
        WHERE " + InRange + @"
        UNION ALL
        SELECT ri.ProductId, ri.ProductName, -ri.Quantity, -ri.LineTotal,
               -(ri.LineTotal - CASE WHEN ri.Restock = 1 THEN ri.BuyPrice * ri.Quantity ELSE 0 END)
        FROM ReturnItems ri JOIN Returns rt ON rt.Id = ri.ReturnId
        WHERE rt.CreatedAt BETWEEN $f AND $t";

    public static SalesSummary Summary(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        var s = c.Query($@"SELECT COUNT(*) AS Cnt, IFNULL(SUM(SubTotal),0) AS Sub, IFNULL(SUM(Discount),0) AS Disc,
                                  IFNULL(SUM(TaxAmount),0) AS Tax, IFNULL(SUM(Total),0) AS Tot
                           FROM Invoices v WHERE {InRange}", r => new SalesSummary
        {
            InvoiceCount = r.Long("Cnt"),
            SubTotal = r.Dec("Sub"),
            Discount = r.Dec("Disc"),
            Tax = r.Dec("Tax"),
            Total = r.Dec("Tot"),
        }, Range(from, to)).First();

        s.Cost = c.Scalar<decimal>($@"SELECT IFNULL(SUM(i.BuyPrice * i.Quantity),0)
                                      FROM InvoiceItems i JOIN Invoices v ON v.Id = i.InvoiceId WHERE {InRange}", Range(from, to));
        c.Query(@"SELECT COUNT(*) AS Cnt, IFNULL(SUM(SubTotal),0) AS Sub, IFNULL(SUM(Discount),0) AS Disc,
                         IFNULL(SUM(TaxAmount),0) AS Tax, IFNULL(SUM(Total),0) AS Tot
                  FROM Returns WHERE CreatedAt BETWEEN $f AND $t", r =>
        {
            s.ReturnCount = r.Long("Cnt");
            s.ReturnSub = r.Dec("Sub");
            s.ReturnDiscount = r.Dec("Disc");
            s.ReturnTax = r.Dec("Tax");
            s.ReturnTotal = r.Dec("Tot");
            return 0;
        }, Range(from, to));
        c.Query(@"SELECT IFNULL(SUM(CASE WHEN ri.Restock = 1 THEN ri.BuyPrice * ri.Quantity END),0) AS Back,
                         IFNULL(SUM(CASE WHEN ri.Restock = 0 THEN ri.BuyPrice * ri.Quantity END),0) AS Lost
                  FROM ReturnItems ri JOIN Returns rt ON rt.Id = ri.ReturnId
                  WHERE rt.CreatedAt BETWEEN $f AND $t", r =>
        {
            s.ReturnRestockedCost = r.Dec("Back");
            s.DamagedCost = r.Dec("Lost");
            return 0;
        }, Range(from, to));

        s.Expenses = ExpenseRepo.Total(from, to);
        return s;
    }

    public static DataTable TopProducts(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Table($@"SELECT name AS ""الصنف"", SUM(q) * 1.0 AS ""الكمية المباعة"", SUM(sales) * 1.0 AS ""المبيعات"", SUM(profit) * 1.0 AS ""الربح""
                          FROM ({SalesAndReturnLines})
                          GROUP BY name ORDER BY 3 DESC LIMIT 100", Range(from, to));
    }

    public static DataTable ByCategory(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Table($@"SELECT IFNULL(cat.Name, 'بدون تصنيف') AS ""التصنيف"", SUM(x.q) * 1.0 AS ""الكمية المباعة"",
                                 SUM(x.sales) * 1.0 AS ""المبيعات"", SUM(x.profit) * 1.0 AS ""الربح""
                          FROM ({SalesAndReturnLines}) x
                          LEFT JOIN Products p ON p.Id = x.pid
                          LEFT JOIN Categories cat ON cat.Id = p.CategoryId
                          GROUP BY 1 ORDER BY 3 DESC", Range(from, to));
    }

    public static DataTable ByUser(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Table($@"SELECT u.FullName AS ""الكاشير"", COUNT(*) AS ""عدد الفواتير"", SUM(v.Total) * 1.0 AS ""الإجمالي""
                          FROM Invoices v LEFT JOIN Users u ON u.Id = v.UserId
                          WHERE {InRange}
                          GROUP BY v.UserId ORDER BY 3 DESC", Range(from, to));
    }

    public static DataTable ByPayment(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Table($@"SELECT m AS ""طريقة الدفع"", SUM(cnt) AS ""عدد الفواتير"", SUM(sales) * 1.0 AS ""المبيعات"",
                                 SUM(refund) * 1.0 AS ""المرتجعات"", SUM(sales - refund) * 1.0 AS ""الصافي""
                          FROM (SELECT v.PaymentMethod AS m, 1 AS cnt, v.Total AS sales, 0 AS refund FROM Invoices v WHERE {InRange}
                                UNION ALL
                                SELECT r.PaymentMethod, 0, 0, r.Total FROM Returns r WHERE r.CreatedAt BETWEEN $f AND $t)
                          GROUP BY m ORDER BY 5 DESC", Range(from, to));
    }

    public static DataTable Returns(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Table(@"SELECT r.Id AS ""رقم المرتجع"", r.InvoiceId AS ""رقم الفاتورة"", substr(r.CreatedAt,1,16) AS ""التاريخ"",
                                IFNULL(u.FullName,'') AS ""بواسطة"",
                                (SELECT group_concat(ri.ProductName || ' × ' || printf('%g', ri.Quantity) || CASE WHEN ri.Restock = 0 THEN ' (تالف)' ELSE '' END, '، ')
                                   FROM ReturnItems ri WHERE ri.ReturnId = r.Id) AS ""الأصناف"",
                                r.Total * 1.0 AS ""المبلغ المردود"", IFNULL(r.PaymentMethod,'') AS ""طريقة الرد"", IFNULL(r.Reason,'') AS ""السبب""
                         FROM Returns r LEFT JOIN Users u ON u.Id = r.UserId
                         WHERE r.CreatedAt BETWEEN $f AND $t ORDER BY r.Id DESC", Range(from, to));
    }

    public static DataTable ExpensesByCategory(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Table(@"SELECT Category AS ""نوع المصروف"", COUNT(*) AS ""عدد المرات"", SUM(Amount) * 1.0 AS ""الإجمالي""
                         FROM Expenses WHERE ExpenseDate BETWEEN $f AND $t
                         GROUP BY Category ORDER BY 3 DESC",
            ("$f", Db.ToDbDate(from.Date)), ("$t", Db.ToDbDate(to.Date)));
    }

    public static DataTable LowStock()
    {
        using var c = Db.Open();
        return c.Table(@"SELECT p.Barcode AS ""الباركود"", p.Name AS ""الصنف"", IFNULL(p.Grade,'') AS ""الصف"", IFNULL(cat.Name,'') AS ""التصنيف"",
                                p.Quantity * 1.0 AS ""الكمية الحالية"", p.MinQuantity * 1.0 AS ""الحد الأدنى""
                         FROM Products p LEFT JOIN Categories cat ON cat.Id = p.CategoryId
                         WHERE p.IsActive = 1 AND p.Quantity <= p.MinQuantity
                         ORDER BY p.Quantity");
    }

    public static DataTable NearExpiry(int days)
    {
        using var c = Db.Open();
        return c.Table(@"SELECT p.Barcode AS ""الباركود"", p.Name AS ""الصنف"", p.ExpiryDate AS ""تاريخ الانتهاء"",
                                p.Quantity * 1.0 AS ""الكمية"",
                                CASE WHEN p.ExpiryDate < $today THEN 'منتهي' ELSE 'قريب الانتهاء' END AS ""الحالة""
                         FROM Products p
                         WHERE p.IsActive = 1 AND p.ExpiryDate IS NOT NULL AND p.ExpiryDate <= $d
                         ORDER BY p.ExpiryDate",
            ("$today", Db.ToDbDate(DateTime.Today)), ("$d", Db.ToDbDate(DateTime.Today.AddDays(days))));
    }
}

public static class ExpenseRepo
{
    const string Select = @"SELECT e.Id, e.ExpenseDate, e.Category, e.Amount, e.Notes, e.UserId, IFNULL(u.FullName,'') AS UserName
                            FROM Expenses e LEFT JOIN Users u ON u.Id = e.UserId";

    static Expense Map(SqliteDataReader r) => new()
    {
        Id = r.Long("Id"),
        Date = r.DateOnlyN("ExpenseDate") ?? DateTime.Today,
        Category = r.Str("Category"),
        Amount = r.Dec("Amount"),
        Notes = r.Str("Notes"),
        UserId = r.LongN("UserId"),
        UserName = r.Str("UserName"),
    };

    static (string, object)[] Range(DateTime from, DateTime to) => new (string, object)[]
    {
        ("$f", Db.ToDbDate(from.Date)), ("$t", Db.ToDbDate(to.Date)),
    };

    public static List<Expense> List(DateTime from, DateTime to, string category = null)
    {
        using var c = Db.Open();
        var ps = Range(from, to).Append(("$cat", (object)(string.IsNullOrEmpty(category) ? null : category))).ToArray();
        return c.Query(Select + @" WHERE e.ExpenseDate BETWEEN $f AND $t AND ($cat IS NULL OR e.Category = $cat)
                                   ORDER BY e.ExpenseDate DESC, e.Id DESC", Map, ps);
    }

    public static decimal Total(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Scalar<decimal>("SELECT IFNULL(SUM(Amount),0) FROM Expenses WHERE ExpenseDate BETWEEN $f AND $t", Range(from, to));
    }

    /// <summary>الأنواع المقترحة + أي نوع استُخدم سابقاً.</summary>
    public static List<string> Categories()
    {
        using var c = Db.Open();
        var used = c.Query("SELECT DISTINCT Category FROM Expenses ORDER BY Category", r => r.Str("Category"));
        return Expense.SuggestedCategories.Concat(used).Distinct().ToList();
    }

    static (string, object)[] Params(Expense e) => new (string, object)[]
    {
        ("$id", e.Id), ("$d", Db.ToDbDate(e.Date)), ("$cat", e.Category), ("$amt", e.Amount),
        ("$notes", string.IsNullOrWhiteSpace(e.Notes) ? null : e.Notes.Trim()), ("$u", e.UserId), ("$now", Db.Now()),
    };

    public static void Insert(Expense e)
    {
        using var c = Db.Open();
        c.Exec(@"INSERT INTO Expenses(ExpenseDate,Category,Amount,Notes,UserId,CreatedAt)
                 VALUES($d,$cat,$amt,$notes,$u,$now)", Params(e));
    }

    public static void Update(Expense e)
    {
        using var c = Db.Open();
        c.Exec("UPDATE Expenses SET ExpenseDate=$d, Category=$cat, Amount=$amt, Notes=$notes WHERE Id=$id", Params(e));
    }

    public static void Delete(long id)
    {
        using var c = Db.Open();
        c.Exec("DELETE FROM Expenses WHERE Id=$id", ("$id", id));
    }
}

public static class ReturnRepo
{
    /// <summary>أصناف الفاتورة مع ما أُرجع منها سابقاً.</summary>
    public static List<ReturnLine> GetLines(long invoiceId)
    {
        using var c = Db.Open();
        return c.Query(@"SELECT i.Id, i.ProductId, i.ProductName, i.UnitPrice, i.BuyPrice, i.Quantity,
                                IFNULL((SELECT SUM(ri.Quantity) FROM ReturnItems ri WHERE ri.InvoiceItemId = i.Id),0) AS Returned
                         FROM InvoiceItems i WHERE i.InvoiceId = $id ORDER BY i.Id", r => new ReturnLine
        {
            InvoiceItemId = r.Long("Id"),
            ProductId = r.LongN("ProductId"),
            ProductName = r.Str("ProductName"),
            UnitPrice = r.Dec("UnitPrice"),
            BuyPrice = r.Dec("BuyPrice"),
            SoldQty = r.Dec("Quantity"),
            ReturnedQty = r.Dec("Returned"),
        }, ("$id", invoiceId));
    }

    /// <summary>قراءة مرتجع محفوظ بأصنافه (للطباعة).</summary>
    public static SaleReturn Get(long returnId)
    {
        using var c = Db.Open();
        var ret = c.Query(@"SELECT r.*, IFNULL(u.FullName,'') AS UserName, v.CreatedAt AS InvoiceDate
                            FROM Returns r LEFT JOIN Users u ON u.Id = r.UserId LEFT JOIN Invoices v ON v.Id = r.InvoiceId
                            WHERE r.Id = $id", r => new SaleReturn
        {
            Id = r.Long("Id"),
            InvoiceId = r.Long("InvoiceId"),
            CreatedAt = r.Date("CreatedAt"),
            UserId = r.LongN("UserId") ?? 0,
            UserName = r.Str("UserName"),
            InvoiceDate = r.Date("InvoiceDate"),
            SubTotal = r.Dec("SubTotal"),
            Discount = r.Dec("Discount"),
            TaxAmount = r.Dec("TaxAmount"),
            Total = r.Dec("Total"),
            PaymentMethod = r.Str("PaymentMethod"),
            Reason = r.Str("Reason"),
        }, ("$id", returnId)).FirstOrDefault();
        if (ret == null) return null;

        ret.Lines = c.Query("SELECT * FROM ReturnItems WHERE ReturnId = $id ORDER BY Id", r => new ReturnLine
        {
            InvoiceItemId = r.Long("InvoiceItemId"),
            ProductId = r.LongN("ProductId"),
            ProductName = r.Str("ProductName"),
            UnitPrice = r.Dec("UnitPrice"),
            BuyPrice = r.Dec("BuyPrice"),
            ReturnQty = r.Dec("Quantity"),
            Damaged = !r.Bool("Restock"),
        }, ("$id", returnId));
        return ret;
    }

    /// <summary>أرقام مرتجعات فاتورة معينة.</summary>
    public static List<long> IdsForInvoice(long invoiceId)
    {
        using var c = Db.Open();
        return c.Query("SELECT Id FROM Returns WHERE InvoiceId=$id ORDER BY Id", r => r.Long("Id"), ("$id", invoiceId));
    }

    public static decimal ReturnedTotal(long invoiceId)
    {
        using var c = Db.Open();
        return c.Scalar<decimal>("SELECT IFNULL(SUM(Total),0) FROM Returns WHERE InvoiceId=$id", ("$id", invoiceId));
    }

    /// <summary>
    /// يحسب قيمة المرتجع بنفس نسبة الخصم والضريبة في الفاتورة الأصلية.
    /// عند إرجاع آخر ما تبقى من الفاتورة يُرد الباقي بالضبط حتى لا تظهر فروق قروش.
    /// </summary>
    public static SaleReturn Calculate(Invoice inv, List<ReturnLine> lines, (decimal Sub, decimal Disc, decimal Tax, decimal Total) previous)
    {
        var picked = lines.Where(l => l.ReturnQty > 0).ToList();
        var r = new SaleReturn { InvoiceId = inv.Id, PaymentMethod = inv.PaymentMethod, Lines = picked };
        if (picked.Count == 0) return r;

        bool final = lines.All(l => l.ReturnedQty + l.ReturnQty >= l.SoldQty);
        if (final)
        {
            r.SubTotal = inv.SubTotal - previous.Sub;
            r.Discount = inv.Discount - previous.Disc;
            r.TaxAmount = inv.TaxAmount - previous.Tax;
            r.Total = inv.Total - previous.Total;
        }
        else
        {
            r.SubTotal = picked.Sum(l => l.LineTotal);
            var ratio = inv.SubTotal > 0 ? r.SubTotal / inv.SubTotal : 0m;
            r.Discount = Math.Round(inv.Discount * ratio, 2);
            r.TaxAmount = Math.Round(inv.TaxAmount * ratio, 2);
            r.Total = Math.Min(r.SubTotal - r.Discount + r.TaxAmount, inv.Total - previous.Total);
        }
        return r;
    }

    static (decimal, decimal, decimal, decimal) Previous(SqliteTransaction tx, long invoiceId) =>
        tx.Query(@"SELECT IFNULL(SUM(SubTotal),0) AS S, IFNULL(SUM(Discount),0) AS D, IFNULL(SUM(TaxAmount),0) AS T, IFNULL(SUM(Total),0) AS V
                   FROM Returns WHERE InvoiceId=$id", r => (r.Dec("S"), r.Dec("D"), r.Dec("T"), r.Dec("V")), ("$id", invoiceId)).First();

    public static SaleReturn Preview(Invoice inv, List<ReturnLine> lines)
    {
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        return Calculate(inv, lines, Previous(tx, inv.Id));
    }

    /// <summary>يحفظ المرتجع ويرجع الأصناف السليمة للمخزون في عملية واحدة.</summary>
    public static SaleReturn Save(long invoiceId, List<ReturnLine> requested, string reason, long userId)
    {
        using var c = Db.Open();
        using var tx = c.BeginTransaction();

        var inv = tx.Query("SELECT * FROM Invoices WHERE Id=$id", r => new Invoice
        {
            Id = r.Long("Id"), SubTotal = r.Dec("SubTotal"), Discount = r.Dec("Discount"), TaxAmount = r.Dec("TaxAmount"),
            Total = r.Dec("Total"), PaymentMethod = r.Str("PaymentMethod"), IsCancelled = r.Bool("IsCancelled"),
        }, ("$id", invoiceId)).FirstOrDefault() ?? throw new InvalidOperationException("الفاتورة غير موجودة.");
        if (inv.IsCancelled) throw new InvalidOperationException("لا يمكن عمل مرتجع من فاتورة ملغاة.");

        // إعادة قراءة الكميات من قاعدة البيانات (لا نعتمد على ما في الشاشة)
        var lines = tx.Query(@"SELECT i.Id, i.ProductId, i.ProductName, i.UnitPrice, i.BuyPrice, i.Quantity,
                                      IFNULL((SELECT SUM(ri.Quantity) FROM ReturnItems ri WHERE ri.InvoiceItemId = i.Id),0) AS Returned
                               FROM InvoiceItems i WHERE i.InvoiceId = $id ORDER BY i.Id", r => new ReturnLine
        {
            InvoiceItemId = r.Long("Id"), ProductId = r.LongN("ProductId"), ProductName = r.Str("ProductName"),
            UnitPrice = r.Dec("UnitPrice"), BuyPrice = r.Dec("BuyPrice"), SoldQty = r.Dec("Quantity"), ReturnedQty = r.Dec("Returned"),
        }, ("$id", invoiceId));

        foreach (var req in requested.Where(l => l.ReturnQty > 0))
        {
            var line = lines.FirstOrDefault(l => l.InvoiceItemId == req.InvoiceItemId)
                       ?? throw new InvalidOperationException("صنف غير موجود في الفاتورة.");
            if (req.ReturnQty > line.Available)
                throw new InvalidOperationException($"لا يمكن إرجاع {Ui.Qty(req.ReturnQty)} من \"{line.ProductName}\". المتاح للإرجاع {Ui.Qty(line.Available)} فقط.");
            line.ReturnQty = req.ReturnQty;
            line.Damaged = req.Damaged;
        }

        var ret = Calculate(inv, lines, Previous(tx, invoiceId));
        if (ret.Lines.Count == 0) throw new InvalidOperationException("لم تحدد أي كمية للإرجاع.");

        ret.CreatedAt = DateTime.Now;
        ret.UserId = userId;
        ret.Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        tx.Exec(@"INSERT INTO Returns(InvoiceId,CreatedAt,UserId,SubTotal,Discount,TaxAmount,Total,PaymentMethod,Reason)
                  VALUES($inv,$d,$u,$sub,$disc,$tax,$tot,$pm,$reason)",
            ("$inv", invoiceId), ("$d", Db.ToDb(ret.CreatedAt)), ("$u", userId), ("$sub", ret.SubTotal), ("$disc", ret.Discount),
            ("$tax", ret.TaxAmount), ("$tot", ret.Total), ("$pm", ret.PaymentMethod), ("$reason", ret.Reason));
        ret.Id = tx.Scalar<long>("SELECT last_insert_rowid()");

        foreach (var l in ret.Lines)
        {
            tx.Exec(@"INSERT INTO ReturnItems(ReturnId,InvoiceItemId,ProductId,ProductName,Quantity,UnitPrice,BuyPrice,LineTotal,Restock)
                      VALUES($r,$ii,$p,$n,$q,$price,$buy,$line,$restock)",
                ("$r", ret.Id), ("$ii", l.InvoiceItemId), ("$p", l.ProductId), ("$n", l.ProductName), ("$q", l.ReturnQty),
                ("$price", l.UnitPrice), ("$buy", l.BuyPrice), ("$line", l.LineTotal), ("$restock", !l.Damaged));
            if (!l.Damaged && l.ProductId.HasValue)
                tx.Exec("UPDATE Products SET Quantity = Quantity + $q WHERE Id = $p", ("$q", l.ReturnQty), ("$p", l.ProductId));
        }

        tx.Commit();
        return ret;
    }
}
