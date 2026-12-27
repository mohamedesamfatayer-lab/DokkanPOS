namespace DokkanPOS.Forms;

public class MainForm : Form
{
    public bool LoggedOut { get; private set; }

    readonly Label lblShop;
    readonly Label lblUserClock;
    readonly Label lblStatus;
    readonly System.Windows.Forms.Timer clock = new() { Interval = 1000 };
    readonly Button maktabaTile;
    const string MaktabaTileText = "مشتريات\nالمكتبة";

    public MainForm()
    {
        Ui.Setup(this, Ui.AppName, 1000, 640, dialog: false);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

        // ===== الشريط العلوي =====
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Ui.Dark, Margin = Padding.Empty, Padding = new Padding(20, 0, 20, 0) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        lblShop = new Label { Dock = DockStyle.Fill, ForeColor = Color.White, Font = Ui.TitleFont, TextAlign = ContentAlignment.MiddleLeft };
        lblUserClock = new Label { Dock = DockStyle.Fill, ForeColor = Color.Gainsboro, Font = Ui.BoldFont, TextAlign = ContentAlignment.MiddleRight };
        header.Controls.Add(lblShop, 0, 0);
        header.Controls.Add(lblUserClock, 1, 0);

        // ===== الأزرار الرئيسية =====
        var tiles = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(30), AutoScroll = true };
        AddTile(tiles, "البيع\nنقطة البيع (F1)", Ui.Success, Perm.Sell, OpenPos);
        AddTile(tiles, "الأصناف\nوالمخزون", Ui.Primary, Perm.ManageProducts, () => Open(new ProductsForm()));
        AddTile(tiles, "التصنيفات", Ui.Teal, Perm.ManageProducts, () => Open(new CategoriesForm()));
        AddTile(tiles, "الفواتير\nالسابقة", Ui.Purple, Perm.ViewInvoices, () => Open(new InvoicesForm()));
        AddTile(tiles, "المرتجعات", Color.FromArgb(121, 85, 72), Perm.Returns, () => Open(new ReturnForm()));
        AddTile(tiles, "المصروفات", Color.FromArgb(173, 20, 87), Perm.ManageExpenses, () => Open(new ExpensesForm()));
        maktabaTile = AddTile(tiles, MaktabaTileText, Color.FromArgb(2, 119, 189), Perm.ManagePurchases, OpenMaktaba);
        AddTile(tiles, "التقارير\nوالأرباح", Ui.Warning, Perm.ViewReports, () => Open(new ReportsForm()));
        AddTile(tiles, "المستخدمين\nوالصلاحيات", Ui.Dark, Perm.ManageUsers, () => Open(new UsersForm()));
        AddTile(tiles, "الإعدادات", Ui.Gray, Perm.ManageSettings, () => Open(new SettingsForm()));
        AddTile(tiles, "تغيير كلمة\nالمرور", Color.FromArgb(84, 110, 122), Perm.None, () => Open(new ChangePasswordForm(false)));
        AddTile(tiles, "تسجيل\nالخروج", Ui.Danger, Perm.None, Logout);

        lblStatus = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Ui.Gray, Padding = new Padding(12, 0, 12, 0), BackColor = Color.White };

        root.Controls.Add(header, 0, 0);
        root.Controls.Add(tiles, 0, 1);
        root.Controls.Add(lblStatus, 0, 2);
        Controls.Add(root);

        clock.Tick += (_, _) => UpdateClock();
        clock.Start();
        RefreshInfo();

        FormClosing += (_, e) =>
        {
            if (!LoggedOut && e.CloseReason == CloseReason.UserClosing && !Ui.Confirm("هل تريد إغلاق البرنامج؟", defaultYes: true))
                e.Cancel = true;
        };
        FormClosed += (_, _) => clock.Dispose();
        Shown += async (_, _) => await CheckMaktaba();
    }

    Button AddTile(FlowLayoutPanel panel, string text, Color color, Perm perm, Action action)
    {
        if (perm != Perm.None && !Session.Has(perm)) return null;
        var b = Ui.Button(text, color, (_, _) => action(), 230, 140);
        b.Font = Ui.TileFont;
        b.Margin = new Padding(12);
        panel.Controls.Add(b);
        return b;
    }

    void UpdateClock()
    {
        lblUserClock.Text = $"المستخدم: {Session.CurrentUser.FullName}     {DateTime.Now.ToString("yyyy/MM/dd   HH:mm:ss", CultureInfo.InvariantCulture)}";
    }

    void RefreshInfo()
    {
        lblShop.Text = AppSettings.Current.ShopName;
        Text = $"{AppSettings.Current.ShopName} - {Ui.AppName}";
        UpdateClock();

        var parts = new List<string>();
        if (Session.Has(Perm.ManageProducts))
        {
            int low = ProductRepo.CountLowStock();
            int expiry = ProductRepo.CountNearExpiry(30);
            if (low > 0) parts.Add($"⚠ أصناف ناقصة في المخزون: {low}");
            if (expiry > 0) parts.Add($"⚠ أصناف منتهية أو قريبة الانتهاء (30 يوم): {expiry}");
        }
        if (Session.Has(Perm.ManageSettings)) parts.Add($"مكان البيانات: {Db.DataFolder}");
        lblStatus.Text = string.Join("      |      ", parts);
    }

    void Open(Form f)
    {
        using (f) f.ShowDialog(this);
        RefreshInfo();
    }

    void OpenMaktaba()
    {
        Open(new MaktabaForm());
        _ = CheckMaktaba();
    }

    /// <summary>فحص هادئ: هل توجد فواتير مشتريات جديدة في برنامج المكتبة؟ (أي خطأ يُتجاهل هنا)</summary>
    async Task CheckMaktaba()
    {
        if (maktabaTile == null) return;
        var cfg = MaktabaConfig.Load();
        if (!cfg.IsLinked) return;
        try
        {
            var list = await MaktabaClient.FetchPurchases(cfg);
            var handled = PurchaseRepo.HandledExternalIds();
            int n = list.Count(i => !handled.Contains(i.Id));
            if (IsDisposed) return;
            maktabaTile.Text = n > 0 ? $"مشتريات المكتبة\n({n} فاتورة جديدة)" : MaktabaTileText;
            maktabaTile.BackColor = n > 0 ? Color.FromArgb(230, 81, 0) : Color.FromArgb(2, 119, 189);
        }
        catch { }
    }

    void OpenPos()
    {
        if (Session.Has(Perm.Sell)) Open(new PosForm());
    }

    void Logout()
    {
        if (!Ui.Confirm("هل تريد تسجيل الخروج؟", defaultYes: true)) return;
        LoggedOut = true;
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F1)
        {
            OpenPos();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
