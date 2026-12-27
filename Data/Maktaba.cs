using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DokkanPOS.Data;

// =====================================================================
//  الربط مع "برنامج المكتبة" (موقع ويب بقاعدة بيانات Supabase):
//  الكاشير يسحب فواتير المشتريات الجديدة ويضيف أصنافها إلى المخزون.
//  الربط في اتجاه واحد (قراءة فقط من المكتبة)، ولا يكتب الكاشير أي شيء هناك.
// =====================================================================

/// <summary>إعدادات الربط، محفوظة في جدول Settings على هذا الجهاز فقط.</summary>
public class MaktabaConfig
{
    public string SiteUrl { get; set; }
    public string SupabaseUrl { get; set; }
    public string ApiKey { get; set; }
    public string Email { get; set; }
    /// <summary>رمز الجلسة (refresh token). يُحفظ مشفّراً بـ Windows DPAPI لمستخدم ويندوز الحالي.</summary>
    public string RefreshToken { get; set; }
    /// <summary>لا تُسحب الفواتير الأقدم من هذا التاريخ.</summary>
    public DateTime FromDate { get; set; } = DateTime.Today;

    public bool HasServer => !string.IsNullOrWhiteSpace(SupabaseUrl) && !string.IsNullOrWhiteSpace(ApiKey);
    public bool IsLinked => HasServer && !string.IsNullOrEmpty(RefreshToken);

    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DokkanPOS.Maktaba.v1");

    public static MaktabaConfig Load()
    {
        using var c = Db.Open();
        var d = c.Query("SELECT Key, Value FROM Settings WHERE Key LIKE 'Maktaba%'", r => (r.Str("Key"), r.Str("Value") ?? ""))
                 .ToDictionary(x => x.Item1, x => x.Item2);
        string Get(string k) => d.TryGetValue(k, out var v) ? v : "";

        return new MaktabaConfig
        {
            SiteUrl = Get("MaktabaSite"),
            SupabaseUrl = Get("MaktabaUrl"),
            ApiKey = Get("MaktabaKey"),
            Email = Get("MaktabaEmail"),
            RefreshToken = Unprotect(Get("MaktabaSession")),
            FromDate = DateTime.TryParseExact(Get("MaktabaFromDate"), Db.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
                ? f : DateTime.Today,
        };
    }

    public void Save()
    {
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        void Set(string k, string v) => tx.Exec("INSERT OR REPLACE INTO Settings(Key, Value) VALUES($k, $v)", ("$k", k), ("$v", v ?? ""));
        Set("MaktabaSite", SiteUrl?.Trim());
        Set("MaktabaUrl", SupabaseUrl?.Trim().TrimEnd('/'));
        Set("MaktabaKey", ApiKey?.Trim());
        Set("MaktabaEmail", Email);
        Set("MaktabaSession", Protect(RefreshToken));
        Set("MaktabaFromDate", Db.ToDbDate(FromDate.Date));
        tx.Commit();
    }

    static string Protect(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(s), Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(bytes);
    }

    /// <summary>عند نقل البرنامج لجهاز أو مستخدم ويندوز آخر لا يمكن فك الرمز، فيُطلب تسجيل الدخول مرة أخرى.</summary>
    static string Unprotect(string s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), Entropy, DataProtectionScope.CurrentUser)); }
        catch { return null; }
    }
}

public class MaktabaException : Exception
{
    public int Status { get; }
    public MaktabaException(string message, int status = 0) : base(message) { Status = status; }
}

// ======================= بيانات المكتبة كما تصل =======================

public class RemoteItem
{
    public string ProductId { get; set; }
    public string ProductName { get; set; }
    public decimal Qty { get; set; }
    public decimal Price { get; set; }
    public decimal Total { get; set; }
}

public class RemoteInvoice
{
    public string Id { get; set; }
    public string Number { get; set; }
    public string PartyName { get; set; }
    public DateTime Date { get; set; }
    public string PaymentType { get; set; }
    public decimal SubTotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Tax { get; set; }
    public decimal NetTotal { get; set; }
    public string Notes { get; set; }
    public List<RemoteItem> Items { get; set; } = new();
}

public class RemoteProduct
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Barcode { get; set; }
    public decimal Price { get; set; }
    public string CategoryName { get; set; }
    public string Grade { get; set; }
}

// ======================= الاتصال =======================

public static class MaktabaClient
{
    public const int CallbackPort = 53682;
    public static string RedirectUrl => $"http://127.0.0.1:{CallbackPort}/callback";

    /// <summary>فتح صفحة تسجيل الدخول في المتصفح الافتراضي (قابلة للاستبدال في الاختبارات).</summary>
    public static Action<string> OpenBrowser { get; set; } = url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(40) };
    static string accessToken;
    static string accessFor;
    static DateTime accessExpiresUtc;

    /// <summary>يُستدعى عند تغيير الحساب أو الخادم.</summary>
    public static void ResetSession()
    {
        accessToken = null;
        accessFor = null;
    }

    static string Base(MaktabaConfig cfg) => cfg.SupabaseUrl.Trim().TrimEnd('/');

    static HttpRequestMessage Request(HttpMethod method, MaktabaConfig cfg, string pathAndQuery, bool withUser)
    {
        var r = new HttpRequestMessage(method, Base(cfg) + pathAndQuery);
        r.Headers.Add("apikey", cfg.ApiKey.Trim());
        if (withUser) r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return r;
    }

    static StringContent Json(object o) => new(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json");

    static async Task<JsonElement> Send(HttpRequestMessage req)
    {
        HttpResponseMessage resp;
        try
        {
            resp = await Http.SendAsync(req);
        }
        catch (HttpRequestException)
        {
            throw new MaktabaException("لا يمكن الاتصال ببرنامج المكتبة.\n\n" +
                "• تأكد أن الإنترنت يعمل.\n" +
                "• إذا كان الإنترنت يعمل: قد يكون مشروع Supabase متوقفاً (Paused) — افتح لوحة Supabase واضغط Resume project.");
        }
        catch (TaskCanceledException)
        {
            throw new MaktabaException("انتهت مهلة الاتصال ببرنامج المكتبة. حاول مرة أخرى.");
        }

        using (resp)
        {
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new MaktabaException(ErrorText((int)resp.StatusCode, body), (int)resp.StatusCode);
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "null" : body);
            return doc.RootElement.Clone();
        }
    }

    static string ErrorText(int status, string body)
    {
        string detail = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            foreach (var key in new[] { "error_description", "msg", "message", "error" })
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String)
                {
                    detail = v.GetString();
                    break;
                }
        }
        catch { }

        var head = status switch
        {
            401 or 403 => "الخادم رفض الطلب (صلاحية الدخول).",
            404 => "لم يتم العثور على بيانات برنامج المكتبة على هذا الخادم.",
            _ => $"خطأ من خادم برنامج المكتبة (رمز {status}).",
        };
        return detail == null ? head : head + "\n" + detail;
    }

    static void TakeTokens(MaktabaConfig cfg, JsonElement j)
    {
        accessToken = j.GetProperty("access_token").GetString();
        accessFor = Base(cfg);
        int seconds = j.TryGetProperty("expires_in", out var e) && e.ValueKind == JsonValueKind.Number ? e.GetInt32() : 3600;
        accessExpiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, seconds - 60));
        cfg.RefreshToken = j.GetProperty("refresh_token").GetString();
        if (j.TryGetProperty("user", out var u) && u.ValueKind == JsonValueKind.Object && u.TryGetProperty("email", out var em))
            cfg.Email = em.GetString();
        cfg.Save();
    }

    static async Task EnsureAccess(MaktabaConfig cfg)
    {
        if (!cfg.HasServer) throw new MaktabaException("لم يتم ضبط إعدادات الربط مع برنامج المكتبة بعد.");
        if (accessToken != null && accessFor == Base(cfg) && DateTime.UtcNow < accessExpiresUtc) return;
        if (string.IsNullOrEmpty(cfg.RefreshToken))
            throw new MaktabaException("الكاشير غير مسجّل الدخول في برنامج المكتبة.\nافتح \"إعدادات الربط\" واضغط \"تسجيل الدخول بحساب Google\".");

        var req = Request(HttpMethod.Post, cfg, "/auth/v1/token?grant_type=refresh_token", false);
        req.Content = Json(new { refresh_token = cfg.RefreshToken });
        try
        {
            TakeTokens(cfg, await Send(req));
        }
        catch (MaktabaException ex) when (ex.Status is 400 or 401 or 403)
        {
            // الجلسة انتهت أو أُلغيت من لوحة Supabase
            cfg.RefreshToken = null;
            cfg.Save();
            ResetSession();
            throw new MaktabaException("انتهت جلسة الدخول إلى برنامج المكتبة.\nافتح \"إعدادات الربط\" وسجّل الدخول بحساب Google مرة أخرى.");
        }
    }

    static async Task<JsonElement> GetRest(MaktabaConfig cfg, string pathAndQuery)
    {
        await EnsureAccess(cfg);
        try
        {
            return await Send(Request(HttpMethod.Get, cfg, pathAndQuery, true));
        }
        catch (MaktabaException ex) when (ex.Status == 401)
        {
            ResetSession();
            await EnsureAccess(cfg);
            return await Send(Request(HttpMethod.Get, cfg, pathAndQuery, true));
        }
    }

    // ---------- تسجيل الدخول بحساب Google (PKCE + صفحة رجوع على هذا الجهاز) ----------

    static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>يفتح المتصفح لاختيار حساب Google، وينتظر رجوعه إلى الكاشير. يرجع إيميل الحساب.</summary>
    public static async Task<string> LoginWithGoogle(MaktabaConfig cfg, CancellationToken ct)
    {
        if (!cfg.HasServer) throw new MaktabaException("اكتب رابط Supabase والمفتاح العام أولاً.");

        var verifier = B64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        var listener = new TcpListener(IPAddress.Loopback, CallbackPort);
        try { listener.Start(); }
        catch (SocketException)
        {
            throw new MaktabaException($"المنفذ {CallbackPort} مستخدم من برنامج آخر على هذا الجهاز. أغلق نوافذ تسجيل الدخول السابقة وحاول مرة أخرى.");
        }

        try
        {
            var url = Base(cfg) + "/auth/v1/authorize?provider=google"
                    + "&redirect_to=" + Uri.EscapeDataString(RedirectUrl)
                    + "&code_challenge=" + challenge + "&code_challenge_method=s256&prompt=select_account";
            OpenBrowser(url);

            string code = null;
            while (code == null)
            {
                using var client = await listener.AcceptTcpClientAsync(ct);
                using var stream = client.GetStream();
                var target = await ReadRequestTarget(stream, ct);
                if (!target.StartsWith("/callback", StringComparison.OrdinalIgnoreCase))
                {
                    await Respond(stream, "404 Not Found", "");
                    continue;
                }

                var q = ParseQuery(target);
                if (q.TryGetValue("code", out var c) && !string.IsNullOrEmpty(c))
                {
                    code = c;
                    await Respond(stream, "200 OK", Page("✔ تم تسجيل الدخول بنجاح", "يمكنك إغلاق هذه الصفحة والرجوع إلى برنامج الكاشير.", "#2e7d32"));
                }
                else if (q.TryGetValue("error", out var err) || q.ContainsKey("fromhash"))
                {
                    var msg = q.GetValueOrDefault("error_description") ?? err ?? "لم يكتمل تسجيل الدخول.";
                    await Respond(stream, "200 OK", Page("✖ لم يتم تسجيل الدخول", WebUtility.HtmlEncode(msg), "#c62828"));
                    throw new MaktabaException("لم يكتمل تسجيل الدخول:\n" + msg);
                }
                else
                {
                    // بعض الأخطاء ترجع بعد علامة # في الرابط، فننقلها إلى الرابط ليقرأها الكاشير
                    await Respond(stream, "200 OK", "<!DOCTYPE html><html><head><meta charset='utf-8'></head><body><script>" +
                        "location.replace('/callback?fromhash=1&'+(location.hash||'').replace(/^#/,''));</script></body></html>");
                }
            }

            var req = Request(HttpMethod.Post, cfg, "/auth/v1/token?grant_type=pkce", false);
            req.Content = Json(new { auth_code = code, code_verifier = verifier });
            TakeTokens(cfg, await Send(req));
            return cfg.Email;
        }
        finally
        {
            listener.Stop();
        }
    }

    static async Task<string> ReadRequestTarget(NetworkStream stream, CancellationToken ct)
    {
        var buf = new byte[8192];
        int total = 0;
        while (total < buf.Length)
        {
            int n = await stream.ReadAsync(buf.AsMemory(total, buf.Length - total), ct);
            if (n == 0) break;
            total += n;
            if (Encoding.ASCII.GetString(buf, 0, total).Contains("\r\n")) break;
        }
        var firstLine = Encoding.ASCII.GetString(buf, 0, total).Split("\r\n")[0];
        var parts = firstLine.Split(' ');
        return parts.Length >= 2 ? parts[1] : "";
    }

    static Dictionary<string, string> ParseQuery(string target)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int i = target.IndexOf('?');
        if (i < 0) return d;
        foreach (var pair in target[(i + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            var k = WebUtility.UrlDecode(eq < 0 ? pair : pair[..eq]);
            var v = eq < 0 ? "" : WebUtility.UrlDecode(pair[(eq + 1)..]);
            d[k] = v;
        }
        return d;
    }

    static string Page(string title, string text, string color) =>
        "<!DOCTYPE html><html dir='rtl' lang='ar'><head><meta charset='utf-8'><title>دكّان POS</title></head>" +
        "<body style='font-family:Segoe UI,Tahoma,sans-serif;background:#f4f6f9;display:flex;align-items:center;justify-content:center;height:90vh'>" +
        $"<div style='background:#fff;padding:40px 56px;border-radius:14px;box-shadow:0 4px 18px rgba(0,0,0,.1);text-align:center'>" +
        $"<h2 style='color:{color};margin:0 0 12px'>{title}</h2><p style='font-size:18px;color:#333;margin:0'>{text}</p></div></body></html>";

    static async Task Respond(NetworkStream stream, string status, string html)
    {
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head);
        await stream.WriteAsync(body);
        await stream.FlushAsync();
    }

    // ---------- جلب إعدادات الخادم من موقع المنصة نفسها ----------

    /// <summary>يقرأ رابط Supabase والمفتاح العام من ملفات موقع المنصة (هي بيانات عامة يستخدمها المتصفح).</summary>
    public static async Task<(string Url, string Key)> DiscoverFromSite(string site)
    {
        site = (site ?? "").Trim().TrimEnd('/');
        if (site.Length == 0) throw new MaktabaException("اكتب رابط المنصة أولاً.");
        if (!site.StartsWith("http", StringComparison.OrdinalIgnoreCase)) site = "https://" + site;
        if (!Uri.TryCreate(site, UriKind.Absolute, out var root)) throw new MaktabaException("رابط المنصة غير صحيح.");
        site = root.GetLeftPart(UriPartial.Authority);

        async Task<string> Text(string url)
        {
            try { return await Http.GetStringAsync(url); }
            catch (HttpRequestException) { return null; }
            catch (TaskCanceledException) { return null; }
        }

        var html = await Text(site + "/login") ?? await Text(site);
        if (html == null) throw new MaktabaException("لا يمكن فتح موقع المنصة. تأكد من الرابط ومن الإنترنت.");

        string foundUrl = null, foundKey = null;
        void Scan(string text)
        {
            if (text == null) return;
            foundUrl ??= Regex.Match(text, @"https://[a-z0-9]{10,}\.supabase\.co") is { Success: true } m ? m.Value : null;
            var keys = Regex.Matches(text, @"sb_publishable_[A-Za-z0-9_\-]{10,}").Select(x => x.Value);
            foundKey ??= keys.OrderByDescending(k => k.Length).FirstOrDefault();
        }

        Scan(html);
        var chunks = Regex.Matches(html, @"/_next/static/[^""'\s<>]+?\.js").Select(m => m.Value).Distinct().Take(60);
        foreach (var chunk in chunks)
        {
            if (foundUrl != null && foundKey != null) break;
            Scan(await Text(site + chunk));
        }

        if (foundUrl == null || foundKey == null)
            throw new MaktabaException("لم أجد إعدادات Supabase في هذا الموقع. اكتب الرابط والمفتاح يدوياً من لوحة Supabase (Project Settings ← API Keys).");
        return (foundUrl, foundKey);
    }

    // ---------- قراءة البيانات ----------

    static string S(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString()) : null;

    static decimal N(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return 0;
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDecimal(),
            JsonValueKind.String when decimal.TryParse(v.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) => d,
            _ => 0,
        };
    }

    /// <summary>اختبار الاتصال: يرجع عدد فواتير المشتريات الموجودة في المكتبة من تاريخ البداية.</summary>
    public static async Task<int> Test(MaktabaConfig cfg) => (await FetchPurchases(cfg)).Count;

    public static async Task<List<RemoteInvoice>> FetchPurchases(MaktabaConfig cfg)
    {
        var path = "/rest/v1/maktaba_invoices?select=id,num,party_name,date,payment_type,subtotal,disc_amt,vat_amt,net_total,notes," +
                   "maktaba_invoice_items(product_id,product_name,qty,price,total)" +
                   "&type=eq.purchase&date=gte." + cfg.FromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) +
                   "&order=date.asc,created_at.asc&limit=1000";
        var j = await GetRest(cfg, path);
        var list = new List<RemoteInvoice>();
        if (j.ValueKind != JsonValueKind.Array) return list;

        foreach (var e in j.EnumerateArray())
        {
            var inv = new RemoteInvoice
            {
                Id = S(e, "id"),
                Number = S(e, "num"),
                PartyName = S(e, "party_name"),
                Date = DateTime.TryParseExact(S(e, "date") ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTime.Today,
                PaymentType = S(e, "payment_type"),
                SubTotal = N(e, "subtotal"),
                Discount = N(e, "disc_amt"),
                Tax = N(e, "vat_amt"),
                NetTotal = N(e, "net_total"),
                Notes = S(e, "notes"),
            };
            if (e.TryGetProperty("maktaba_invoice_items", out var items) && items.ValueKind == JsonValueKind.Array)
                foreach (var it in items.EnumerateArray())
                    inv.Items.Add(new RemoteItem
                    {
                        ProductId = S(it, "product_id"),
                        ProductName = S(it, "product_name"),
                        Qty = N(it, "qty"),
                        Price = N(it, "price"),
                        Total = N(it, "total"),
                    });
            if (!string.IsNullOrEmpty(inv.Id)) list.Add(inv);
        }
        return list;
    }

    public static async Task<Dictionary<string, RemoteProduct>> FetchProducts(MaktabaConfig cfg, IEnumerable<string> ids)
    {
        var result = new Dictionary<string, RemoteProduct>(StringComparer.OrdinalIgnoreCase);
        var all = ids.Where(x => !string.IsNullOrWhiteSpace(x) && Regex.IsMatch(x, "^[0-9a-fA-F-]{8,40}$")).Distinct().ToList();
        bool withGrade = true;
        foreach (var chunk in all.Chunk(60))
        {
            var ids60 = "&id=in.(" + string.Join(",", chunk) + ")";
            JsonElement j;
            try
            {
                j = await GetRest(cfg, "/rest/v1/maktaba_products?select=id,name,barcode,price," + (withGrade ? "grade," : "") + "maktaba_categories(name)" + ids60);
            }
            catch (MaktabaException ex) when (withGrade && ex.Status == 400)
            {
                // نسخة المكتبة القديمة (قبل إضافة عمود الصف)
                withGrade = false;
                j = await GetRest(cfg, "/rest/v1/maktaba_products?select=id,name,barcode,price,maktaba_categories(name)" + ids60);
            }
            if (j.ValueKind != JsonValueKind.Array) continue;
            foreach (var e in j.EnumerateArray())
            {
                string cat = null;
                if (e.TryGetProperty("maktaba_categories", out var c) && c.ValueKind == JsonValueKind.Object) cat = S(c, "name");
                var p = new RemoteProduct { Id = S(e, "id"), Name = S(e, "name"), Barcode = S(e, "barcode"), Price = N(e, "price"), CategoryName = cat,
                                            Grade = withGrade ? Grades.Clean(S(e, "grade")) : null };
                if (p.Id != null) result[p.Id] = p;
            }
        }
        return result;
    }
}

// ======================= التحويل إلى مشتريات الكاشير =======================

public enum MatchKind { Linked, Barcode, Name, New }

/// <summary>سطر من فاتورة المكتبة بعد مطابقته بأصناف الكاشير.</summary>
public class ImportLine
{
    public string ExternalProductId { get; set; }
    public string Name { get; set; }
    public string Barcode { get; set; }
    public string CategoryName { get; set; }
    public string Grade { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal NetUnitCost { get; set; }
    public decimal SellPrice { get; set; }
    public decimal LineTotal => Math.Round(Quantity * UnitCost, 2);
    public string DisplayName => Grades.Display(Name, Grade);
    public long? ProductId { get; set; }
    public string LocalName { get; set; }
    public decimal CurrentStock { get; set; }
    public MatchKind Match { get; set; }

    public string MatchText => Match switch
    {
        MatchKind.Linked => "موجود",
        MatchKind.Barcode => "موجود (بالباركود)",
        MatchKind.Name => "موجود (بالاسم)",
        _ => "صنف جديد سيُضاف",
    };
    public string StockAfterText => Match == MatchKind.New ? Ui.Qty(Quantity) : $"{Ui.Qty(CurrentStock)} ← {Ui.Qty(CurrentStock + Quantity)}";
}

public class ImportInvoice
{
    public bool Selected { get; set; } = true;
    public string ExternalId { get; set; }
    public string Number { get; set; }
    public string SupplierName { get; set; }
    public DateTime Date { get; set; }
    public bool IsCredit { get; set; }
    public decimal Discount { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public string Notes { get; set; }
    public List<ImportLine> Lines { get; set; } = new();

    public string DateText => Date.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
    public string PaymentText => IsCredit ? "آجل" : "نقدي";
    public int ItemsCount => Lines.Count;
    /// <summary>عدد الأصناف الجديدة (الصنف المكرر في نفس الفاتورة يُحسب مرة واحدة).</summary>
    public int NewCount => Lines.Where(l => l.Match == MatchKind.New).Select(l => Grades.Key(l.Name, l.Grade)).Distinct().Count();
    public string StatusText => Lines.Count == 0 ? "فاتورة فارغة" : NewCount > 0 ? $"{NewCount} صنف جديد" : "كل الأصناف موجودة";
}

/// <summary>يطابق أصناف المكتبة بأصناف الكاشير: بالربط السابق، ثم بالباركود، ثم بالاسم.</summary>
sealed class ProductMatcher
{
    readonly Dictionary<string, long> links = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, long> byBarcode = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, long> byName = new();
    readonly Dictionary<long, (string Name, decimal Qty)> info = new();

    public static ProductMatcher Load(SqliteTransaction tx)
    {
        var m = new ProductMatcher();
        foreach (var (ext, pid) in tx.Query("SELECT e.ExternalId, e.ProductId FROM ExternalProducts e JOIN Products p ON p.Id = e.ProductId",
                     r => (r.Str("ExternalId"), r.Long("ProductId"))))
            m.links[ext] = pid;
        // الأصناف النشطة أولاً حتى تُفضَّل عند تشابه الأسماء
        foreach (var (id, barcode, name, grade, qty) in tx.Query("SELECT Id, Barcode, Name, Grade, Quantity FROM Products ORDER BY IsActive DESC, Id",
                     r => (r.Long("Id"), r.Str("Barcode"), r.Str("Name"), r.Str("Grade"), r.Dec("Quantity"))))
            m.Register(id, barcode, name, grade, qty);
        return m;
    }

    /// <summary>المطابقة بالاسم تشمل الصف: "سلاح التلميذ" للصف الأول غير "سلاح التلميذ" للصف الثاني.</summary>
    public void Register(long id, string barcode, string name, string grade, decimal qty)
    {
        info[id] = (Grades.Display(name, grade), qty);
        if (!string.IsNullOrWhiteSpace(barcode)) byBarcode.TryAdd(barcode.Trim(), id);
        var key = Grades.Key(name, grade);
        if (key.Length > 0) byName.TryAdd(key, id);
    }

    public void AddBarcode(long id, string barcode)
    {
        if (!string.IsNullOrWhiteSpace(barcode)) byBarcode.TryAdd(barcode.Trim(), id);
    }

    public void Link(string externalId, long productId)
    {
        if (!string.IsNullOrEmpty(externalId)) links[externalId] = productId;
    }

    public void AddQty(long id, decimal qty)
    {
        if (info.TryGetValue(id, out var x)) info[id] = (x.Name, x.Qty + qty);
    }

    public (long? Id, MatchKind Kind) Find(string externalId, string barcode, string name, string grade)
    {
        if (!string.IsNullOrEmpty(externalId) && links.TryGetValue(externalId, out var l)) return (l, MatchKind.Linked);
        if (!string.IsNullOrWhiteSpace(barcode) && byBarcode.TryGetValue(barcode.Trim(), out var b)) return (b, MatchKind.Barcode);
        var key = Grades.Key(name, grade);
        if (key.Length > 0 && byName.TryGetValue(key, out var n)) return (n, MatchKind.Name);
        return (null, MatchKind.New);
    }

    public (string Name, decimal Qty) Info(long id) => info.TryGetValue(id, out var x) ? x : ("", 0);
    public bool BarcodeTaken(string barcode) => !string.IsNullOrWhiteSpace(barcode) && byBarcode.ContainsKey(barcode.Trim());
}

public static class MaktabaImport
{
    public const string UnknownSupplier = "مورد غير محدد";

    /// <summary>يسحب فواتير المشتريات الجديدة (التي لم تُسحب ولم يتم تجاهلها) ويطابق أصنافها.</summary>
    public static async Task<List<ImportInvoice>> FetchNew(MaktabaConfig cfg)
    {
        var all = await MaktabaClient.FetchPurchases(cfg);
        var handled = PurchaseRepo.HandledExternalIds();
        var fresh = all.Where(i => !handled.Contains(i.Id)).ToList();
        var products = await MaktabaClient.FetchProducts(cfg, fresh.SelectMany(i => i.Items).Select(x => x.ProductId));
        return BuildPlan(fresh, products);
    }

    public static List<ImportInvoice> BuildPlan(List<RemoteInvoice> invoices, Dictionary<string, RemoteProduct> products)
    {
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var matcher = ProductMatcher.Load(tx);

        var plan = new List<ImportInvoice>();
        foreach (var r in invoices)
        {
            var inv = new ImportInvoice
            {
                ExternalId = r.Id,
                Number = r.Number,
                SupplierName = string.IsNullOrWhiteSpace(r.PartyName) ? UnknownSupplier : r.PartyName.Trim(),
                Date = r.Date,
                IsCredit = !string.Equals(r.PaymentType ?? "cash", "cash", StringComparison.OrdinalIgnoreCase),
                Discount = Math.Max(0, r.Discount),
                Tax = Math.Max(0, r.Tax),
                Total = r.NetTotal,
                Notes = r.Notes,
            };

            foreach (var it in r.Items.Where(x => x.Qty > 0))
            {
                products.TryGetValue(it.ProductId ?? "", out var p);
                // إذا حُذف الصنف من المكتبة نأخذ الاسم والصف من سطر الفاتورة ("الاسم - الصف")
                var (lineName, lineGrade) = p != null ? (p.Name, p.Grade) : Grades.Split(it.ProductName);
                var line = new ImportLine
                {
                    ExternalProductId = p?.Id ?? it.ProductId,
                    Name = string.IsNullOrWhiteSpace(lineName) ? "صنف بدون اسم" : lineName.Trim(),
                    Grade = Grades.Clean(lineGrade),
                    Barcode = string.IsNullOrWhiteSpace(p?.Barcode) ? null : p.Barcode.Trim(),
                    CategoryName = p?.CategoryName,
                    Quantity = it.Qty,
                    UnitCost = Math.Max(0, it.Price),
                    SellPrice = Math.Max(0, p?.Price ?? 0),
                };
                var (id, kind) = matcher.Find(line.ExternalProductId, line.Barcode, line.Name, line.Grade);
                line.ProductId = id;
                line.Match = kind;
                if (id.HasValue)
                {
                    var (name, qty) = matcher.Info(id.Value);
                    line.LocalName = name;
                    line.CurrentStock = qty;
                }
                inv.Lines.Add(line);
            }
            ApplyDiscount(inv);
            plan.Add(inv);
        }
        return plan;
    }

    /// <summary>يوزّع خصم الفاتورة على الأصناف بالتناسب، فتدخل التكلفة الصافية في متوسط سعر الشراء.</summary>
    static void ApplyDiscount(ImportInvoice inv)
    {
        var basis = inv.Lines.Sum(l => l.Quantity * l.UnitCost);
        var factor = basis > 0 && inv.Discount > 0 ? Math.Clamp((basis - inv.Discount) / basis, 0m, 1m) : 1m;
        foreach (var l in inv.Lines) l.NetUnitCost = Math.Round(l.UnitCost * factor, 4);
    }

    /// <summary>يضيف فاتورة واحدة إلى المخزون في عملية واحدة (كلها أو لا شيء).</summary>
    public static long Import(ImportInvoice inv, long userId)
    {
        if (inv.Lines.Count == 0) throw new InvalidOperationException($"الفاتورة رقم {inv.Number} لا تحتوي على أصناف.");
        ApplyDiscount(inv);

        using var c = Db.Open();
        using var tx = c.BeginTransaction();

        if (tx.Scalar<long>("SELECT COUNT(*) FROM Purchases WHERE ExternalId = $e", ("$e", inv.ExternalId)) > 0)
            throw new InvalidOperationException($"الفاتورة رقم {inv.Number} مسحوبة من قبل.");

        var supplier = string.IsNullOrWhiteSpace(inv.SupplierName) ? UnknownSupplier : inv.SupplierName.Trim();
        var supplierId = tx.Scalar<long?>("SELECT Id FROM Suppliers WHERE Name = $n", ("$n", supplier));
        if (supplierId == null)
        {
            tx.Exec("INSERT INTO Suppliers(Name, CreatedAt) VALUES($n, $d)", ("$n", supplier), ("$d", Db.Now()));
            supplierId = tx.Scalar<long>("SELECT last_insert_rowid()");
        }

        var subTotal = Math.Round(inv.Lines.Sum(l => l.LineTotal), 2);
        tx.Exec(@"INSERT INTO Purchases(SupplierId,SupplierInvoiceNo,PurchaseDate,CreatedAt,UserId,SubTotal,Discount,Tax,Total,IsCredit,Source,ExternalId,Notes)
                  VALUES($s,$no,$d,$now,$u,$sub,$disc,$tax,$tot,$cr,'maktaba',$ext,$notes)",
            ("$s", supplierId), ("$no", inv.Number), ("$d", Db.ToDbDate(inv.Date)), ("$now", Db.Now()), ("$u", userId),
            ("$sub", subTotal), ("$disc", inv.Discount), ("$tax", inv.Tax), ("$tot", inv.Total), ("$cr", inv.IsCredit),
            ("$ext", inv.ExternalId), ("$notes", string.IsNullOrWhiteSpace(inv.Notes) ? null : inv.Notes.Trim()));
        var purchaseId = tx.Scalar<long>("SELECT last_insert_rowid()");

        var matcher = ProductMatcher.Load(tx);
        var categories = tx.Query("SELECT Id, Name FROM Categories", r => (Id: r.Long("Id"), Name: r.Str("Name"))).ToList();

        foreach (var line in inv.Lines)
        {
            var (pid, kind) = matcher.Find(line.ExternalProductId, line.Barcode, line.Name, line.Grade);
            bool isNew = pid == null;

            if (isNew)
            {
                long? catId = null;
                if (!string.IsNullOrWhiteSpace(line.CategoryName))
                {
                    var key = Ui.NameKey(line.CategoryName);
                    var cat = categories.FirstOrDefault(x => Ui.NameKey(x.Name) == key);
                    if (cat.Name == null)
                    {
                        tx.Exec("INSERT INTO Categories(Name) VALUES($n)", ("$n", line.CategoryName.Trim()));
                        cat = (tx.Scalar<long>("SELECT last_insert_rowid()"), line.CategoryName.Trim());
                        categories.Add(cat);
                    }
                    catId = cat.Id;
                }

                var barcode = matcher.BarcodeTaken(line.Barcode) ? null : line.Barcode;
                tx.Exec(@"INSERT INTO Products(Barcode,Name,Grade,CategoryId,BuyPrice,SellPrice,Quantity,MinQuantity,IsActive)
                          VALUES($b,$n,$g,$cat,$buy,$sell,$q,0,1)",
                    ("$b", barcode), ("$n", line.Name), ("$g", line.Grade), ("$cat", catId), ("$buy", line.NetUnitCost), ("$sell", line.SellPrice), ("$q", line.Quantity));
                pid = tx.Scalar<long>("SELECT last_insert_rowid()");
                matcher.Register(pid.Value, barcode, line.Name, line.Grade, line.Quantity);
            }
            else
            {
                var cur = tx.Query("SELECT Quantity, BuyPrice, SellPrice, Barcode, Grade FROM Products WHERE Id = $id",
                    r => (Q: r.Dec("Quantity"), Buy: r.Dec("BuyPrice"), Sell: r.Dec("SellPrice"), Barcode: r.Str("Barcode"), Grade: r.Str("Grade")), ("$id", pid)).First();
                var newCost = PurchaseRepo.WeightedCost(cur.Q, cur.Buy, line.Quantity, line.NetUnitCost);
                // سعر البيع في الكاشير لا يتغير، إلا إذا كان صفراً
                var sell = cur.Sell > 0 ? cur.Sell : line.SellPrice;
                tx.Exec("UPDATE Products SET Quantity = Quantity + $q, BuyPrice = $buy, SellPrice = $sell, IsActive = 1 WHERE Id = $id",
                    ("$q", line.Quantity), ("$buy", newCost), ("$sell", sell), ("$id", pid));
                // صنف بدون باركود في الكاشير يأخذ باركود المكتبة (إن لم يكن مستخدماً)
                if (string.IsNullOrWhiteSpace(cur.Barcode) && !string.IsNullOrWhiteSpace(line.Barcode) && !matcher.BarcodeTaken(line.Barcode))
                {
                    tx.Exec("UPDATE Products SET Barcode = $b WHERE Id = $id", ("$b", line.Barcode), ("$id", pid));
                    matcher.AddBarcode(pid.Value, line.Barcode);
                }
                // وكذلك الصف إن لم يكن محدداً في الكاشير
                if (Grades.Clean(cur.Grade) == null && line.Grade != null)
                    tx.Exec("UPDATE Products SET Grade = $g WHERE Id = $id", ("$g", line.Grade), ("$id", pid));
                matcher.AddQty(pid.Value, line.Quantity);
            }

            if (!string.IsNullOrEmpty(line.ExternalProductId))
            {
                tx.Exec("INSERT OR REPLACE INTO ExternalProducts(ExternalId, ProductId) VALUES($e, $p)", ("$e", line.ExternalProductId), ("$p", pid));
                matcher.Link(line.ExternalProductId, pid.Value);
            }

            tx.Exec(@"INSERT INTO PurchaseItems(PurchaseId,ProductId,ProductName,Quantity,UnitCost,NetUnitCost,LineTotal,IsNewProduct)
                      VALUES($p,$prod,$n,$q,$cost,$net,$line,$new)",
                ("$p", purchaseId), ("$prod", pid), ("$n", line.DisplayName), ("$q", line.Quantity), ("$cost", line.UnitCost),
                ("$net", line.NetUnitCost), ("$line", line.LineTotal), ("$new", isNew));
        }

        tx.Commit();
        return purchaseId;
    }
}
