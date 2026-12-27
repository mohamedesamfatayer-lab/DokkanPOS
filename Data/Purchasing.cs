namespace DokkanPOS.Data;

// ======================= النماذج =======================

/// <summary>فاتورة مشتريات مسحوبة من برنامج المكتبة.</summary>
public class Purchase
{
    public long Id { get; set; }
    public string SupplierName { get; set; }
    public string SupplierInvoiceNo { get; set; }
    public DateTime Date { get; set; }
    public string CreatedAt { get; set; }
    public string UserName { get; set; }
    public decimal SubTotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public bool IsCredit { get; set; }
    public string Notes { get; set; }
    public long ItemsCount { get; set; }
    public long NewProductsCount { get; set; }

    public string DateText => Date.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
    public string PaymentText => IsCredit ? "آجل" : "نقدي";
}

public class PurchaseItem
{
    public long? ProductId { get; set; }
    public string ProductName { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>سعر الشراء للوحدة كما في الفاتورة.</summary>
    public decimal UnitCost { get; set; }
    /// <summary>سعر الوحدة بعد توزيع خصم الفاتورة (هو الذي يدخل في متوسط التكلفة).</summary>
    public decimal NetUnitCost { get; set; }
    public decimal LineTotal { get; set; }
    public bool IsNewProduct { get; set; }
    public string NewText => IsNewProduct ? "صنف جديد" : "";
}

// ======================= المستودع =======================

public static class PurchaseRepo
{
    /// <summary>متوسط التكلفة المرجّح بعد إضافة كمية جديدة. المخزون السالب يُعامل كصفر.</summary>
    public static decimal WeightedCost(decimal oldQty, decimal oldCost, decimal addQty, decimal addCost)
    {
        var q = Math.Max(0, oldQty);
        if (q + addQty <= 0) return addCost;
        return Math.Round((q * oldCost + addQty * addCost) / (q + addQty), 3);
    }

    const string Select = @"SELECT p.Id, s.Name AS SupplierName, p.SupplierInvoiceNo, p.PurchaseDate, p.CreatedAt, IFNULL(u.FullName,'') AS UserName,
                                   p.SubTotal, p.Discount, p.Tax, p.Total, p.IsCredit, p.Notes,
                                   (SELECT COUNT(*) FROM PurchaseItems i WHERE i.PurchaseId = p.Id) AS ItemsCount,
                                   (SELECT COUNT(*) FROM PurchaseItems i WHERE i.PurchaseId = p.Id AND i.IsNewProduct = 1) AS NewProductsCount
                            FROM Purchases p JOIN Suppliers s ON s.Id = p.SupplierId LEFT JOIN Users u ON u.Id = p.UserId";

    static Purchase Map(SqliteDataReader r) => new()
    {
        Id = r.Long("Id"),
        SupplierName = r.Str("SupplierName"),
        SupplierInvoiceNo = r.Str("SupplierInvoiceNo"),
        Date = r.DateOnlyN("PurchaseDate") ?? DateTime.Today,
        CreatedAt = r.Str("CreatedAt"),
        UserName = r.Str("UserName"),
        SubTotal = r.Dec("SubTotal"),
        Discount = r.Dec("Discount"),
        Tax = r.Dec("Tax"),
        Total = r.Dec("Total"),
        IsCredit = r.Bool("IsCredit"),
        Notes = r.Str("Notes"),
        ItemsCount = r.Long("ItemsCount"),
        NewProductsCount = r.Long("NewProductsCount"),
    };

    public static List<Purchase> List(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Query(Select + " WHERE p.PurchaseDate BETWEEN $f AND $t ORDER BY p.PurchaseDate DESC, p.Id DESC", Map,
            ("$f", Db.ToDbDate(from.Date)), ("$t", Db.ToDbDate(to.Date)));
    }

    public static List<PurchaseItem> Items(long purchaseId)
    {
        using var c = Db.Open();
        return c.Query(@"SELECT ProductId, ProductName, Quantity, UnitCost, NetUnitCost, LineTotal, IsNewProduct
                         FROM PurchaseItems WHERE PurchaseId = $p ORDER BY Id", r => new PurchaseItem
        {
            ProductId = r.LongN("ProductId"),
            ProductName = r.Str("ProductName"),
            Quantity = r.Dec("Quantity"),
            UnitCost = r.Dec("UnitCost"),
            NetUnitCost = r.Dec("NetUnitCost"),
            LineTotal = r.Dec("LineTotal"),
            IsNewProduct = r.Bool("IsNewProduct"),
        }, ("$p", purchaseId));
    }

    /// <summary>معرّفات فواتير المكتبة التي سُحبت أو تم تجاهلها (حتى لا تظهر مرة أخرى).</summary>
    public static HashSet<string> HandledExternalIds()
    {
        using var c = Db.Open();
        var ids = c.Query("SELECT ExternalId FROM Purchases WHERE ExternalId IS NOT NULL UNION SELECT ExternalId FROM ExternalSkips",
            r => r.Str("ExternalId"));
        return new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
    }

    public static void Skip(IEnumerable<string> externalIds, long userId)
    {
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        foreach (var id in externalIds)
            tx.Exec("INSERT OR IGNORE INTO ExternalSkips(ExternalId, SkippedAt, UserId) VALUES($e, $d, $u)",
                ("$e", id), ("$d", Db.Now()), ("$u", userId));
        tx.Commit();
    }

    /// <summary>إظهار الفواتير التي تم تجاهلها مرة أخرى عند السحب القادم.</summary>
    public static int ClearSkips()
    {
        using var c = Db.Open();
        return c.Exec("DELETE FROM ExternalSkips");
    }

    public static DataTable BySupplier(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Table(@"SELECT s.Name AS ""المورد"", COUNT(*) AS ""عدد الفواتير"",
                                SUM(p.Total) * 1.0 AS ""إجمالي المشتريات"",
                                SUM(CASE WHEN p.IsCredit = 1 THEN 0 ELSE p.Total END) * 1.0 AS ""نقدي"",
                                SUM(CASE WHEN p.IsCredit = 1 THEN p.Total ELSE 0 END) * 1.0 AS ""آجل""
                         FROM Purchases p JOIN Suppliers s ON s.Id = p.SupplierId
                         WHERE p.PurchaseDate BETWEEN $f AND $t
                         GROUP BY p.SupplierId ORDER BY 3 DESC",
            ("$f", Db.ToDbDate(from.Date)), ("$t", Db.ToDbDate(to.Date)));
    }

    public static decimal Total(DateTime from, DateTime to)
    {
        using var c = Db.Open();
        return c.Scalar<decimal>("SELECT IFNULL(SUM(Total),0) * 1.0 FROM Purchases WHERE PurchaseDate BETWEEN $f AND $t",
            ("$f", Db.ToDbDate(from.Date)), ("$t", Db.ToDbDate(to.Date)));
    }
}
