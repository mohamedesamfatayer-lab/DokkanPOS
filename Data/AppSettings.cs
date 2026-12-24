namespace DokkanPOS.Data;

public class AppSettings
{
    public string ShopName { get; set; }
    public string ShopPhone { get; set; }
    public string ShopAddress { get; set; }
    public string ReceiptFooter { get; set; }
    public decimal DefaultTaxPercent { get; set; }
    public string PrinterName { get; set; }
    public int PaperWidthMm { get; set; } = 80;
    public bool AutoPrint { get; set; }

    public static readonly (string Key, string Value)[] Defaults =
    {
        ("ShopName", "مكتبة دكّان"),
        ("ShopPhone", ""),
        ("ShopAddress", ""),
        ("ReceiptFooter", "شكراً لزيارتكم"),
        ("DefaultTaxPercent", "0"),
        ("PrinterName", ""),
        ("PaperWidthMm", "80"),
        ("AutoPrint", "0"),
    };

    public static AppSettings Current { get; private set; } = new();

    public static void Reload() => Current = Load();

    public static AppSettings Load()
    {
        using var c = Db.Open();
        var d = c.Query("SELECT Key, Value FROM Settings", r => (r.Str("Key"), r.Str("Value") ?? ""))
                 .ToDictionary(x => x.Item1, x => x.Item2);
        string Get(string k) => d.TryGetValue(k, out var v) ? v : Defaults.First(x => x.Key == k).Value;

        return new AppSettings
        {
            ShopName = Get("ShopName"),
            ShopPhone = Get("ShopPhone"),
            ShopAddress = Get("ShopAddress"),
            ReceiptFooter = Get("ReceiptFooter"),
            DefaultTaxPercent = decimal.TryParse(Get("DefaultTaxPercent"), NumberStyles.Number, CultureInfo.InvariantCulture, out var t) ? t : 0,
            PrinterName = Get("PrinterName"),
            PaperWidthMm = int.TryParse(Get("PaperWidthMm"), out var w) && w > 0 ? w : 80,
            AutoPrint = Get("AutoPrint") == "1",
        };
    }

    public void Save()
    {
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        void Set(string k, string v) => tx.Exec("INSERT OR REPLACE INTO Settings(Key, Value) VALUES($k, $v)", ("$k", k), ("$v", v ?? ""));
        Set("ShopName", ShopName);
        Set("ShopPhone", ShopPhone);
        Set("ShopAddress", ShopAddress);
        Set("ReceiptFooter", ReceiptFooter);
        Set("DefaultTaxPercent", DefaultTaxPercent.ToString(CultureInfo.InvariantCulture));
        Set("PrinterName", PrinterName);
        Set("PaperWidthMm", PaperWidthMm.ToString(CultureInfo.InvariantCulture));
        Set("AutoPrint", AutoPrint ? "1" : "0");
        tx.Commit();
        Reload();
    }
}
