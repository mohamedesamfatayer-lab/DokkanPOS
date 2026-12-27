namespace DokkanPOS.Data;

public static class Db
{
    public const string DateTimeFormat = "yyyy-MM-dd HH:mm:ss";
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// البيانات تُحفظ في مجلد Data بجانب البرنامج (نسخة محمولة تُنقل بالفلاشة).
    /// إذا كان مجلد البرنامج للقراءة فقط (مثل Program Files) تُحفظ في AppData للمستخدم.
    /// مجلد Data مستثنى من GitHub في .gitignore.
    /// </summary>
    public static string DataFolder { get; } = ResolveDataFolder();

    static string ResolveDataFolder()
    {
        var portable = Path.Combine(AppContext.BaseDirectory, "Data");
        try
        {
            Directory.CreateDirectory(portable);
            var probe = Path.Combine(portable, ".write-test");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return portable;
        }
        catch
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DokkanPOS");
        }
    }

    public static string DbPath => Path.Combine(DataFolder, "dokkan.db");
    public static string BackupFolder => Path.Combine(DataFolder, "Backups");

    static string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = DbPath,
        ForeignKeys = true,
        Mode = SqliteOpenMode.ReadWriteCreate,
    }.ToString();

    public static SqliteConnection Open()
    {
        var c = new SqliteConnection(ConnectionString);
        c.Open();
        return c;
    }

    public static string Now() => DateTime.Now.ToString(DateTimeFormat, CultureInfo.InvariantCulture);
    public static string ToDb(DateTime d) => d.ToString(DateTimeFormat, CultureInfo.InvariantCulture);
    public static string ToDbDate(DateTime d) => d.ToString(DateFormat, CultureInfo.InvariantCulture);

    public static void Initialize()
    {
        Directory.CreateDirectory(DataFolder);
        using var c = Open();
        c.Exec("PRAGMA journal_mode=WAL;");
        c.Exec(Schema);
        Migrate(c);
        Seed(c);
    }

    /// <summary>أعمدة أُضيفت بعد الإصدار الأول (قواعد البيانات القديمة تحصل عليها تلقائياً).</summary>
    static void Migrate(SqliteConnection c)
    {
        if (c.Scalar<long>("SELECT COUNT(*) FROM pragma_table_info('Products') WHERE name = 'Grade'") == 0)
            c.Exec("ALTER TABLE Products ADD COLUMN Grade TEXT");
    }

    static void Seed(SqliteConnection c)
    {
        if (c.Scalar<long>("SELECT COUNT(*) FROM Users") == 0)
        {
            var (hash, salt) = PasswordHasher.Hash("admin");
            c.Exec(@"INSERT INTO Users(Username,FullName,PasswordHash,Salt,IsAdmin,Permissions,IsActive,MustChangePassword,CreatedAt)
                     VALUES('admin','مدير النظام',$h,$s,1,$p,1,1,$d)",
                ("$h", hash), ("$s", salt), ("$p", (long)PermInfo.AllPerms), ("$d", Now()));
        }

        if (c.Scalar<long>("SELECT COUNT(*) FROM Categories") == 0)
        {
            foreach (var name in new[] { "قرطاسية", "كتب", "اكسسوارات", "مواد غذائية" })
                c.Exec("INSERT INTO Categories(Name) VALUES($n)", ("$n", name));
        }

        foreach (var (key, value) in AppSettings.Defaults)
            c.Exec("INSERT OR IGNORE INTO Settings(Key,Value) VALUES($k,$v)", ("$k", key), ("$v", value));
    }

    public static void BackupTo(string path)
    {
        using var src = Open();
        using var dst = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        dst.Open();
        src.BackupDatabase(dst);
    }

    /// <summary>نسخة احتياطية يومية تلقائية، ويُحتفظ بآخر 14 نسخة.</summary>
    public static void AutoBackup()
    {
        Directory.CreateDirectory(BackupFolder);
        var today = Path.Combine(BackupFolder, $"dokkan-{DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.db");
        if (!File.Exists(today)) BackupTo(today);

        foreach (var old in new DirectoryInfo(BackupFolder).GetFiles("dokkan-*.db").OrderByDescending(f => f.Name).Skip(14))
            old.Delete();
    }

    const string Schema = @"
CREATE TABLE IF NOT EXISTS Users(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Username TEXT NOT NULL UNIQUE COLLATE NOCASE,
    FullName TEXT NOT NULL,
    PasswordHash TEXT NOT NULL,
    Salt TEXT NOT NULL,
    IsAdmin INTEGER NOT NULL DEFAULT 0,
    Permissions INTEGER NOT NULL DEFAULT 0,
    IsActive INTEGER NOT NULL DEFAULT 1,
    MustChangePassword INTEGER NOT NULL DEFAULT 0,
    CreatedAt TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS Categories(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL UNIQUE
);

CREATE TABLE IF NOT EXISTS Products(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Barcode TEXT UNIQUE,
    Name TEXT NOT NULL,
    CategoryId INTEGER REFERENCES Categories(Id),
    BuyPrice REAL NOT NULL DEFAULT 0,
    SellPrice REAL NOT NULL DEFAULT 0,
    Quantity REAL NOT NULL DEFAULT 0,
    MinQuantity REAL NOT NULL DEFAULT 0,
    ExpiryDate TEXT,
    IsActive INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS Invoices(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedAt TEXT NOT NULL,
    UserId INTEGER NOT NULL REFERENCES Users(Id),
    SubTotal REAL NOT NULL,
    Discount REAL NOT NULL DEFAULT 0,
    TaxPercent REAL NOT NULL DEFAULT 0,
    TaxAmount REAL NOT NULL DEFAULT 0,
    Total REAL NOT NULL,
    Paid REAL NOT NULL DEFAULT 0,
    ChangeDue REAL NOT NULL DEFAULT 0,
    PaymentMethod TEXT NOT NULL,
    IsCancelled INTEGER NOT NULL DEFAULT 0,
    CancelledBy INTEGER REFERENCES Users(Id),
    CancelledAt TEXT
);

CREATE TABLE IF NOT EXISTS InvoiceItems(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    InvoiceId INTEGER NOT NULL REFERENCES Invoices(Id),
    ProductId INTEGER REFERENCES Products(Id),
    ProductName TEXT NOT NULL,
    Quantity REAL NOT NULL,
    UnitPrice REAL NOT NULL,
    BuyPrice REAL NOT NULL,
    LineTotal REAL NOT NULL
);

CREATE TABLE IF NOT EXISTS Settings(
    Key TEXT PRIMARY KEY,
    Value TEXT
);

CREATE TABLE IF NOT EXISTS Expenses(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ExpenseDate TEXT NOT NULL,
    Category TEXT NOT NULL,
    Amount REAL NOT NULL,
    Notes TEXT,
    UserId INTEGER REFERENCES Users(Id),
    CreatedAt TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS Returns(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    InvoiceId INTEGER NOT NULL REFERENCES Invoices(Id),
    CreatedAt TEXT NOT NULL,
    UserId INTEGER REFERENCES Users(Id),
    SubTotal REAL NOT NULL,
    Discount REAL NOT NULL DEFAULT 0,
    TaxAmount REAL NOT NULL DEFAULT 0,
    Total REAL NOT NULL,
    PaymentMethod TEXT,
    Reason TEXT
);

CREATE TABLE IF NOT EXISTS ReturnItems(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ReturnId INTEGER NOT NULL REFERENCES Returns(Id),
    InvoiceItemId INTEGER NOT NULL REFERENCES InvoiceItems(Id),
    ProductId INTEGER REFERENCES Products(Id),
    ProductName TEXT NOT NULL,
    Quantity REAL NOT NULL,
    UnitPrice REAL NOT NULL,
    BuyPrice REAL NOT NULL,
    LineTotal REAL NOT NULL,
    Restock INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS Suppliers(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL UNIQUE COLLATE NOCASE,
    CreatedAt TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS Purchases(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    SupplierId INTEGER NOT NULL REFERENCES Suppliers(Id),
    SupplierInvoiceNo TEXT,
    PurchaseDate TEXT NOT NULL,
    CreatedAt TEXT NOT NULL,
    UserId INTEGER REFERENCES Users(Id),
    SubTotal REAL NOT NULL,
    Discount REAL NOT NULL DEFAULT 0,
    Tax REAL NOT NULL DEFAULT 0,
    Total REAL NOT NULL,
    IsCredit INTEGER NOT NULL DEFAULT 0,
    Source TEXT NOT NULL DEFAULT 'maktaba',
    ExternalId TEXT UNIQUE,
    Notes TEXT
);

CREATE TABLE IF NOT EXISTS PurchaseItems(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    PurchaseId INTEGER NOT NULL REFERENCES Purchases(Id),
    ProductId INTEGER REFERENCES Products(Id),
    ProductName TEXT NOT NULL,
    Quantity REAL NOT NULL,
    UnitCost REAL NOT NULL,
    NetUnitCost REAL NOT NULL,
    LineTotal REAL NOT NULL,
    IsNewProduct INTEGER NOT NULL DEFAULT 0
);

-- ربط أصناف برنامج المكتبة (معرّف UUID) بأصناف الكاشير
CREATE TABLE IF NOT EXISTS ExternalProducts(
    ExternalId TEXT PRIMARY KEY,
    ProductId INTEGER NOT NULL REFERENCES Products(Id)
);

-- فواتير المكتبة التي اختار المستخدم تجاهلها
CREATE TABLE IF NOT EXISTS ExternalSkips(
    ExternalId TEXT PRIMARY KEY,
    SkippedAt TEXT NOT NULL,
    UserId INTEGER REFERENCES Users(Id)
);

CREATE INDEX IF NOT EXISTS IX_Purchases_Date ON Purchases(PurchaseDate);
CREATE INDEX IF NOT EXISTS IX_Purchases_Supplier ON Purchases(SupplierId);
CREATE INDEX IF NOT EXISTS IX_PurchaseItems_PurchaseId ON PurchaseItems(PurchaseId);
CREATE INDEX IF NOT EXISTS IX_Expenses_Date ON Expenses(ExpenseDate);
CREATE INDEX IF NOT EXISTS IX_Returns_CreatedAt ON Returns(CreatedAt);
CREATE INDEX IF NOT EXISTS IX_Returns_InvoiceId ON Returns(InvoiceId);
CREATE INDEX IF NOT EXISTS IX_ReturnItems_InvoiceItemId ON ReturnItems(InvoiceItemId);
CREATE INDEX IF NOT EXISTS IX_Invoices_CreatedAt ON Invoices(CreatedAt);
CREATE INDEX IF NOT EXISTS IX_InvoiceItems_InvoiceId ON InvoiceItems(InvoiceId);
CREATE INDEX IF NOT EXISTS IX_Products_Name ON Products(Name);
";
}

/// <summary>دوال مساعدة لتنفيذ أوامر SQL بمعاملات (parameters) آمنة.</summary>
public static class DbExt
{
    static SqliteCommand Build(SqliteConnection c, SqliteTransaction tx, string sql, (string Name, object Value)[] ps)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        foreach (var (name, value) in ps)
        {
            object v = value switch
            {
                null => DBNull.Value,
                decimal d => (double)d,
                bool b => b ? 1L : 0L,
                _ => value,
            };
            cmd.Parameters.AddWithValue(name, v);
        }
        return cmd;
    }

    public static int Exec(this SqliteConnection c, string sql, params (string, object)[] ps)
    {
        using var cmd = Build(c, null, sql, ps);
        return cmd.ExecuteNonQuery();
    }

    public static int Exec(this SqliteTransaction tx, string sql, params (string, object)[] ps)
    {
        using var cmd = Build(tx.Connection, tx, sql, ps);
        return cmd.ExecuteNonQuery();
    }

    public static T Scalar<T>(this SqliteConnection c, string sql, params (string, object)[] ps)
    {
        using var cmd = Build(c, null, sql, ps);
        return Convert<T>(cmd.ExecuteScalar());
    }

    public static T Scalar<T>(this SqliteTransaction tx, string sql, params (string, object)[] ps)
    {
        using var cmd = Build(tx.Connection, tx, sql, ps);
        return Convert<T>(cmd.ExecuteScalar());
    }

    static T Convert<T>(object r)
    {
        if (r is null or DBNull) return default;
        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        if (target == typeof(decimal)) return (T)(object)Math.Round(System.Convert.ToDecimal(r, CultureInfo.InvariantCulture), 3);
        return (T)System.Convert.ChangeType(r, target, CultureInfo.InvariantCulture);
    }

    public static List<T> Query<T>(this SqliteConnection c, string sql, Func<SqliteDataReader, T> map, params (string, object)[] ps)
    {
        using var cmd = Build(c, null, sql, ps);
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }

    public static List<T> Query<T>(this SqliteTransaction tx, string sql, Func<SqliteDataReader, T> map, params (string, object)[] ps)
    {
        using var cmd = Build(tx.Connection, tx, sql, ps);
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }

    /// <summary>نتيجة الاستعلام كجدول (للتقارير). الأعمدة العشرية تتحول إلى decimal.</summary>
    public static DataTable Table(this SqliteConnection c, string sql, params (string, object)[] ps)
    {
        using var cmd = Build(c, null, sql, ps);
        using var r = cmd.ExecuteReader();
        var rows = new List<object[]>();
        while (r.Read())
        {
            var vals = new object[r.FieldCount];
            r.GetValues(vals);
            rows.Add(vals);
        }

        var dt = new DataTable();
        var types = new Type[r.FieldCount];
        for (int i = 0; i < r.FieldCount; i++)
        {
            var values = rows.Select(x => x[i]).Where(v => v is not DBNull).ToList();
            types[i] = values.Any(v => v is double) ? typeof(decimal)
                     : values.Any(v => v is long) && values.All(v => v is long) ? typeof(long)
                     : typeof(string);
            dt.Columns.Add(r.GetName(i), types[i]);
        }

        foreach (var vals in rows)
        {
            var converted = new object[vals.Length];
            for (int i = 0; i < vals.Length; i++)
            {
                converted[i] = vals[i] is DBNull ? DBNull.Value
                    : types[i] == typeof(decimal) ? Math.Round(System.Convert.ToDecimal(vals[i], CultureInfo.InvariantCulture), 2)
                    : types[i] == typeof(long) ? vals[i]
                    : System.Convert.ToString(vals[i], CultureInfo.InvariantCulture);
            }
            dt.Rows.Add(converted);
        }
        return dt;
    }

    // ===== قراءة الأعمدة بالاسم =====
    public static string Str(this SqliteDataReader r, string col)
    {
        int i = r.GetOrdinal(col);
        return r.IsDBNull(i) ? null : r.GetString(i);
    }

    public static long Long(this SqliteDataReader r, string col)
    {
        int i = r.GetOrdinal(col);
        return r.IsDBNull(i) ? 0 : r.GetInt64(i);
    }

    public static long? LongN(this SqliteDataReader r, string col)
    {
        int i = r.GetOrdinal(col);
        return r.IsDBNull(i) ? null : r.GetInt64(i);
    }

    public static bool Bool(this SqliteDataReader r, string col) => r.Long(col) == 1;

    public static decimal Dec(this SqliteDataReader r, string col)
    {
        int i = r.GetOrdinal(col);
        return r.IsDBNull(i) ? 0m : Math.Round(System.Convert.ToDecimal(r.GetDouble(i)), 3);
    }

    public static DateTime Date(this SqliteDataReader r, string col)
    {
        var s = r.Str(col);
        return s == null ? DateTime.MinValue : DateTime.ParseExact(s, Db.DateTimeFormat, CultureInfo.InvariantCulture);
    }

    public static DateTime? DateOnlyN(this SqliteDataReader r, string col)
    {
        var s = r.Str(col);
        if (string.IsNullOrEmpty(s)) return null;
        return DateTime.TryParseExact(s, Db.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }
}
