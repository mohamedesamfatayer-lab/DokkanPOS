namespace DokkanPOS.Data;

public class User
{
    public long Id { get; set; }
    public string Username { get; set; }
    public string FullName { get; set; }
    public string PasswordHash { get; set; }
    public string Salt { get; set; }
    public bool IsAdmin { get; set; }
    public Perm Permissions { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public string CreatedAt { get; set; }

    public bool Has(Perm perm) => IsAdmin || (Permissions & perm) == perm;

    public string RoleText => IsAdmin ? "مدير" : "مستخدم";
    public string StatusText => IsActive ? "نشط" : "موقوف";
    public string PermissionsText => IsAdmin ? "كل الصلاحيات" : PermInfo.Describe(Permissions);
    public override string ToString() => FullName;
}

public class Category
{
    public long Id { get; set; }
    public string Name { get; set; }
    public override string ToString() => Name;
}

public class Product
{
    public long Id { get; set; }
    public string Barcode { get; set; }
    public string Name { get; set; }
    public string Grade { get; set; }
    public long? CategoryId { get; set; }
    public string CategoryName { get; set; }
    /// <summary>الاسم مع الصف، يظهر في البيع والفاتورة.</summary>
    public string DisplayName => Grades.Display(Name, Grade);
    public decimal BuyPrice { get; set; }
    public decimal SellPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal MinQuantity { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public bool IsActive { get; set; } = true;

    public bool IsLowStock => Quantity <= MinQuantity;
    public bool IsExpired => ExpiryDate.HasValue && ExpiryDate.Value.Date < DateTime.Today;
    public string StatusText => !IsActive ? "معطل" : IsExpired ? "منتهي الصلاحية" : IsLowStock ? "ناقص" : "متوفر";
}

/// <summary>صنف داخل سلة البيع الحالية.</summary>
public class CartItem
{
    public long ProductId { get; set; }
    public string Barcode { get; set; }
    public string Name { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal BuyPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal Stock { get; set; }
    public decimal LineTotal => Math.Round(UnitPrice * Quantity, 2);
}

public class Invoice
{
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public long UserId { get; set; }
    public string UserName { get; set; }
    public decimal SubTotal { get; set; }
    public decimal Discount { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Total { get; set; }
    public decimal Paid { get; set; }
    public decimal ChangeDue { get; set; }
    public string PaymentMethod { get; set; }
    public bool IsCancelled { get; set; }
    public List<InvoiceItem> Items { get; set; } = new();

    public string CreatedAtText => CreatedAt.ToString("yyyy/MM/dd  HH:mm", CultureInfo.InvariantCulture);
    public string StatusText => IsCancelled ? "ملغاة" : "مكتملة";
}

public class InvoiceItem
{
    public long? ProductId { get; set; }
    public string ProductName { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal BuyPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public static class PaymentMethods
{
    public const string Cash = "نقدي";
    public static readonly string[] All = { Cash, "فيزا", "إنستاباي / محفظة" };
}

public class Expense
{
    public long Id { get; set; }
    public DateTime Date { get; set; }
    public string Category { get; set; }
    public decimal Amount { get; set; }
    public string Notes { get; set; }
    public long? UserId { get; set; }
    public string UserName { get; set; }
    public string DateText => Date.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);

    /// <summary>أنواع مقترحة تظهر في القائمة (ويمكن كتابة أي نوع آخر).</summary>
    public static readonly string[] SuggestedCategories =
    {
        "إيجار", "كهرباء", "مياه", "إنترنت وتليفون", "مرتبات", "نقل ومواصلات",
        "صيانة", "أكياس وأدوات تغليف", "ضرائب ورسوم", "نثريات", "أخرى",
    };
}

/// <summary>مرتجع من فاتورة سابقة.</summary>
public class SaleReturn
{
    public long Id { get; set; }
    public long InvoiceId { get; set; }
    public DateTime CreatedAt { get; set; }
    public long UserId { get; set; }
    public decimal SubTotal { get; set; }
    public decimal Discount { get; set; }
    public decimal TaxAmount { get; set; }
    /// <summary>المبلغ المرتد للعميل.</summary>
    public decimal Total { get; set; }
    public string PaymentMethod { get; set; }
    public string Reason { get; set; }
    public string UserName { get; set; }
    public DateTime InvoiceDate { get; set; }
    public List<ReturnLine> Lines { get; set; } = new();
}

/// <summary>سطر في شاشة المرتجع: صنف من الفاتورة وكمية الإرجاع.</summary>
public class ReturnLine
{
    public long InvoiceItemId { get; set; }
    public long? ProductId { get; set; }
    public string ProductName { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal BuyPrice { get; set; }
    public decimal SoldQty { get; set; }
    public decimal ReturnedQty { get; set; }
    public decimal Available => SoldQty - ReturnedQty;
    /// <summary>الكمية المطلوب إرجاعها الآن.</summary>
    public decimal ReturnQty { get; set; }
    /// <summary>تالف/منتهي: لا يرجع للمخزون.</summary>
    public bool Damaged { get; set; }
    public decimal LineTotal => Math.Round(ReturnQty * UnitPrice, 2);
}
