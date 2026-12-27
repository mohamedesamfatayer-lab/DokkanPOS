using System.Security.Cryptography;

namespace DokkanPOS.Security;

/// <summary>صلاحيات المستخدم. المدير (IsAdmin) يملكها كلها تلقائياً.</summary>
[Flags]
public enum Perm : long
{
    None = 0,
    Sell = 1,
    Discount = 2,
    ManageProducts = 4,
    ViewInvoices = 8,
    CancelInvoice = 16,
    ViewReports = 32,
    ManageUsers = 64,
    ManageSettings = 128,
    ManageExpenses = 256,
    Returns = 512,
    ManagePurchases = 1024,
}

public static class PermInfo
{
    public static readonly (Perm Perm, string Name)[] All =
    {
        (Perm.Sell, "البيع (نقطة البيع)"),
        (Perm.Discount, "عمل خصم على الفاتورة"),
        (Perm.ManageProducts, "إدارة الأصناف والتصنيفات"),
        (Perm.ManagePurchases, "مشتريات المكتبة (سحب الفواتير)"),
        (Perm.ViewInvoices, "عرض الفواتير"),
        (Perm.CancelInvoice, "إلغاء الفواتير"),
        (Perm.Returns, "عمل مرتجع من فاتورة"),
        (Perm.ViewReports, "التقارير والأرباح"),
        (Perm.ManageExpenses, "تسجيل المصروفات"),
        (Perm.ManageUsers, "إدارة المستخدمين"),
        (Perm.ManageSettings, "الإعدادات والنسخ الاحتياطي"),
    };

    public static Perm AllPerms => All.Aggregate(Perm.None, (acc, p) => acc | p.Perm);

    public static string Describe(Perm perms)
    {
        var names = All.Where(p => (perms & p.Perm) == p.Perm).Select(p => p.Name).ToList();
        return names.Count == 0 ? "بدون صلاحيات" : string.Join("، ", names);
    }
}

/// <summary>تشفير كلمات المرور بـ PBKDF2-SHA256 مع salt عشوائي لكل مستخدم.</summary>
public static class PasswordHasher
{
    const int Iterations = 100_000;
    const int SaltSize = 16;
    const int HashSize = 32;

    public static (string Hash, string Salt) Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    public static bool Verify(string password, string hash, string salt)
    {
        try
        {
            var saltBytes = Convert.FromBase64String(salt);
            var expected = Convert.FromBase64String(hash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, saltBytes, Iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public static class Session
{
    public static User CurrentUser { get; private set; }

    public static void Start(User user) => CurrentUser = user;
    public static void End() => CurrentUser = null;
    public static void Refresh()
    {
        if (CurrentUser != null) CurrentUser = UserRepo.GetById(CurrentUser.Id) ?? CurrentUser;
    }

    public static bool Has(Perm perm) => CurrentUser?.Has(perm) == true;
}
