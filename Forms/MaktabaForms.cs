namespace DokkanPOS.Forms;

/// <summary>سحب فواتير المشتريات من برنامج المكتبة وإضافتها إلى مخزون الكاشير.</summary>
public class MaktabaForm : Form
{
    MaktabaConfig cfg = MaktabaConfig.Load();
    bool busy;

    readonly Label lblStatus;
    readonly Button btnFetch;
    readonly TabControl tabs;

    // الفواتير الجديدة
    readonly DataGridView gridNew;
    readonly DataGridView gridLines;
    readonly Button btnImport;
    readonly Button btnSkip;
    BindingList<ImportInvoice> pending = new();

    // المشتريات المسحوبة
    readonly DateTimePicker dtpFrom;
    readonly DateTimePicker dtpTo;
    readonly DataGridView gridHist;
    readonly DataGridView gridHistLines;
    readonly Label lblHist;

    static readonly Color NewBack = Color.FromArgb(232, 245, 233);

    public MaktabaForm()
    {
        Ui.Setup(this, "مشتريات المكتبة", 1180, 700, dialog: false);
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // ===== الشريط العلوي =====
        var top = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        lblStatus = new Label { Dock = DockStyle.Fill, Font = Ui.BoldFont, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        btnFetch = Ui.Button("سحب الفواتير الجديدة (F5)", Ui.Primary, async (_, _) => await Fetch(true), 230);
        var topButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        topButtons.Controls.Add(btnFetch);
        topButtons.Controls.Add(Ui.Button("إعدادات الربط", Ui.Teal, (_, _) => OpenSettings(), 150));
        top.Controls.Add(lblStatus, 0, 0);
        top.Controls.Add(topButtons, 1, 0);

        tabs = new TabControl { Dock = DockStyle.Fill, RightToLeftLayout = true, Font = Ui.BoldFont, Padding = new Point(14, 6) };

        // ===== تبويب: فواتير جديدة =====
        gridNew = Ui.Grid();
        gridNew.ReadOnly = false;
        gridNew.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(ImportInvoice.Selected), HeaderText = "اختيار", FillWeight = 45 });
        Ui.Col(gridNew, nameof(ImportInvoice.DateText), "التاريخ", 80);
        Ui.Col(gridNew, nameof(ImportInvoice.Number), "رقم الفاتورة", 80);
        Ui.Col(gridNew, nameof(ImportInvoice.SupplierName), "المورد", 150);
        Ui.Col(gridNew, nameof(ImportInvoice.PaymentText), "الدفع", 55);
        Ui.Col(gridNew, nameof(ImportInvoice.ItemsCount), "عدد الأصناف", 70);
        Ui.Col(gridNew, nameof(ImportInvoice.StatusText), "الأصناف", 110);
        Ui.Col(gridNew, nameof(ImportInvoice.Total), "الإجمالي", 80, "N2");
        gridNew.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (gridNew.IsCurrentCellDirty) gridNew.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        gridNew.CellValueChanged += (_, _) => UpdateButtons();
        gridNew.CurrentCellChanged += (_, _) => ShowLines();
        gridNew.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && gridNew.Rows[e.RowIndex].DataBoundItem is ImportInvoice inv && inv.NewCount > 0)
                e.CellStyle.BackColor = NewBack;
        };

        gridLines = Ui.Grid();
        Ui.Col(gridLines, nameof(ImportLine.DisplayName), "الصنف", 220);
        Ui.Col(gridLines, nameof(ImportLine.Barcode), "الباركود", 100);
        Ui.Col(gridLines, nameof(ImportLine.Quantity), "الكمية", 60, "0.###");
        Ui.Col(gridLines, nameof(ImportLine.UnitCost), "سعر الشراء", 75, "N2");
        Ui.Col(gridLines, nameof(ImportLine.NetUnitCost), "بعد الخصم", 75, "N2");
        Ui.Col(gridLines, nameof(ImportLine.SellPrice), "سعر البيع (المكتبة)", 85, "N2");
        Ui.Col(gridLines, nameof(ImportLine.MatchText), "في الكاشير", 115);
        Ui.Col(gridLines, nameof(ImportLine.StockAfterText), "المخزون: قبل ← بعد", 110);
        gridLines.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && gridLines.Rows[e.RowIndex].DataBoundItem is ImportLine l && l.Match == MatchKind.New)
                e.CellStyle.BackColor = NewBack;
        };

        btnImport = Ui.Button("إضافة المحدد إلى المخزون", Ui.Success, (_, _) => ImportSelected(), 230);
        btnSkip = Ui.Button("تجاهل المحدد", Ui.Danger, (_, _) => SkipSelected(), 140);
        var newPage = new TabPage("فواتير جديدة من المكتبة") { Padding = new Padding(4) };
        newPage.Controls.Add(BuildPage(
            "حدّد الفواتير ثم اضغط \"إضافة المحدد إلى المخزون\". الأصناف الجديدة (باللون الأخضر) تُضاف تلقائياً بسعر البيع المسجل في المكتبة، والأصناف الموجودة تزيد كميتها ويُحسب لها متوسط سعر الشراء.",
            gridNew, gridLines,
            Ui.ButtonBar(btnImport, btnSkip,
                Ui.Button("تحديد الكل", Ui.Gray, (_, _) => SelectAll(true), 120),
                Ui.Button("إلغاء التحديد", Ui.Gray, (_, _) => SelectAll(false), 130))));
        tabs.TabPages.Add(newPage);

        // ===== تبويب: المشتريات المسحوبة =====
        var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        dtpFrom = Ui.DatePicker(monthStart);
        dtpTo = Ui.DatePicker(DateTime.Today);
        gridHist = Ui.Grid();
        Ui.Col(gridHist, nameof(Purchase.DateText), "التاريخ", 80);
        Ui.Col(gridHist, nameof(Purchase.SupplierInvoiceNo), "رقم الفاتورة", 80);
        Ui.Col(gridHist, nameof(Purchase.SupplierName), "المورد", 150);
        Ui.Col(gridHist, nameof(Purchase.PaymentText), "الدفع", 55);
        Ui.Col(gridHist, nameof(Purchase.ItemsCount), "عدد الأصناف", 70);
        Ui.Col(gridHist, nameof(Purchase.NewProductsCount), "أصناف جديدة", 70);
        Ui.Col(gridHist, nameof(Purchase.Discount), "الخصم", 65, "N2");
        Ui.Col(gridHist, nameof(Purchase.Total), "الإجمالي", 80, "N2");
        Ui.Col(gridHist, nameof(Purchase.UserName), "سحبها", 100);
        Ui.Col(gridHist, nameof(Purchase.CreatedAt), "وقت السحب", 120);
        gridHist.CurrentCellChanged += (_, _) =>
            gridHistLines.DataSource = gridHist.CurrentRow?.DataBoundItem is Purchase p ? PurchaseRepo.Items(p.Id) : null;

        gridHistLines = Ui.Grid();
        Ui.Col(gridHistLines, nameof(PurchaseItem.ProductName), "الصنف", 220);
        Ui.Col(gridHistLines, nameof(PurchaseItem.Quantity), "الكمية", 60, "0.###");
        Ui.Col(gridHistLines, nameof(PurchaseItem.UnitCost), "سعر الشراء", 80, "N2");
        Ui.Col(gridHistLines, nameof(PurchaseItem.NetUnitCost), "بعد الخصم", 80, "N2");
        Ui.Col(gridHistLines, nameof(PurchaseItem.LineTotal), "الإجمالي", 80, "N2");
        Ui.Col(gridHistLines, nameof(PurchaseItem.NewText), "", 80);

        lblHist = new Label { AutoSize = true, Font = Ui.BoldFont, Margin = new Padding(6) };
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        filters.Controls.AddRange(new Control[]
        {
            Ui.Label("من:"), dtpFrom, Ui.Label("إلى:"), dtpTo,
            Ui.Button("عرض", Ui.Primary, (_, _) => LoadHistory(), 90, 36),
            Ui.Button("هذا الشهر", Ui.Teal, (_, _) => { dtpFrom.Value = monthStart; dtpTo.Value = DateTime.Today; LoadHistory(); }, 110, 36),
            Ui.Button("تصدير Excel", Ui.Purple, (_, _) => Ui.ExportCsv(gridHist, $"المشتريات {dtpFrom.Value:yyyy-MM-dd} إلى {dtpTo.Value:yyyy-MM-dd}", this), 120, 36),
        });
        var histPage = new TabPage("المشتريات المسحوبة") { Padding = new Padding(4) };
        var histRoot = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        histRoot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        histRoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        histRoot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        histRoot.Controls.Add(filters, 0, 0);
        histRoot.Controls.Add(Split(gridHist, gridHistLines), 0, 1);
        histRoot.Controls.Add(lblHist, 0, 2);
        histPage.Controls.Add(histRoot);
        tabs.TabPages.Add(histPage);

        root.Controls.Add(top, 0, 0);
        root.Controls.Add(tabs, 0, 1);
        root.Controls.Add(Ui.ButtonBar(Ui.Button("إغلاق", Ui.Gray, (_, _) => Close())), 0, 2);
        Controls.Add(root);

        gridNew.DataSource = pending;
        LoadHistory();
        UpdateButtons();
        ShowConfigStatus();

        Shown += async (_, _) =>
        {
            if (cfg.IsLinked) await Fetch(false);
            else if (Ui.Confirm("الكاشير غير مربوط ببرنامج المكتبة بعد.\nهل تريد فتح إعدادات الربط الآن؟", defaultYes: true)) OpenSettings();
        };
    }

    static SplitContainer Split(Control upper, Control lower)
    {
        var s = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        s.Panel1.Controls.Add(upper);
        s.Panel2.Controls.Add(lower);
        bool sized = false;
        s.SizeChanged += (_, _) =>
        {
            if (sized || s.Height < 250) return;
            s.SplitterDistance = s.Height * 55 / 100;
            sized = true;
        };
        return s;
    }

    static Control BuildPage(string hint, Control upper, Control lower, Control buttons)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label { Text = hint, AutoSize = true, ForeColor = Ui.Gray, MaximumSize = new Size(1100, 0), Margin = new Padding(4, 4, 4, 8) }, 0, 0);
        t.Controls.Add(Split(upper, lower), 0, 1);
        t.Controls.Add(buttons, 0, 2);
        return t;
    }

    void ShowConfigStatus()
    {
        if (!cfg.HasServer) SetStatus("⚠ لم يتم ضبط الربط مع برنامج المكتبة. اضغط \"إعدادات الربط\".", Ui.Warning);
        else if (!cfg.IsLinked) SetStatus("⚠ الكاشير غير مسجّل الدخول في برنامج المكتبة. اضغط \"إعدادات الربط\" ثم \"تسجيل الدخول بحساب Google\".", Ui.Warning);
        else SetStatus($"مربوط ببرنامج المكتبة بحساب: {cfg.Email}      (الفواتير من {cfg.FromDate:yyyy/MM/dd})", Ui.Dark);
    }

    void SetStatus(string text, Color color)
    {
        lblStatus.Text = text;
        lblStatus.ForeColor = color;
    }

    void SetBusy(bool on)
    {
        busy = on;
        btnFetch.Enabled = !on;
        UseWaitCursor = on;
        UpdateButtons();
    }

    void UpdateButtons()
    {
        bool any = pending.Any(i => i.Selected);
        btnImport.Enabled = any && !busy;
        btnSkip.Enabled = any && !busy;
    }

    void ShowLines() =>
        gridLines.DataSource = gridNew.CurrentRow?.DataBoundItem is ImportInvoice inv ? inv.Lines : null;

    void SelectAll(bool on)
    {
        gridNew.EndEdit();
        foreach (var i in pending) i.Selected = on;
        gridNew.Refresh();
        UpdateButtons();
    }

    async Task Fetch(bool showMessages)
    {
        if (busy) return;
        if (!cfg.IsLinked)
        {
            ShowConfigStatus();
            if (showMessages) Ui.Warn(lblStatus.Text.TrimStart('⚠', ' '));
            return;
        }

        SetBusy(true);
        SetStatus("⏳ جاري سحب فواتير المشتريات من برنامج المكتبة...", Ui.Primary);
        try
        {
            var list = await MaktabaImport.FetchNew(cfg);
            pending = new BindingList<ImportInvoice>(list);
            gridNew.DataSource = pending;
            ShowLines();
            if (list.Count == 0) SetStatus($"✔ لا توجد فواتير مشتريات جديدة في برنامج المكتبة.      (الحساب: {cfg.Email})", Ui.Success);
            else SetStatus($"يوجد {list.Count} فاتورة مشتريات جديدة — راجعها ثم اضغط \"إضافة المحدد إلى المخزون\".", Ui.Primary);
            tabs.SelectedIndex = 0;
        }
        catch (MaktabaException ex)
        {
            cfg = MaktabaConfig.Load();
            SetStatus("✖ تعذر السحب من برنامج المكتبة.", Ui.Danger);
            Ui.Warn(ex.Message);
        }
        catch (Exception ex)
        {
            SetStatus("✖ تعذر السحب من برنامج المكتبة.", Ui.Danger);
            Ui.Error("حدث خطأ غير متوقع أثناء السحب:\n" + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    void ImportSelected()
    {
        gridNew.EndEdit();
        var selected = pending.Where(i => i.Selected).ToList();
        if (selected.Count == 0) return;

        int lines = selected.Sum(i => i.ItemsCount);
        int newOnes = selected.Sum(i => i.NewCount);
        var msg = $"سيتم إضافة {selected.Count} فاتورة ({lines} سطر) إلى المخزون";
        if (newOnes > 0) msg += $"،\nمنها {newOnes} صنف جديد سيُضاف للكاشير";
        if (!Ui.Confirm(msg + ".\n\nهل تريد المتابعة؟", defaultYes: true)) return;

        int ok = 0;
        var errors = new List<string>();
        foreach (var inv in selected)
        {
            try
            {
                MaktabaImport.Import(inv, Session.CurrentUser.Id);
                pending.Remove(inv);
                ok++;
            }
            catch (Exception ex)
            {
                errors.Add($"• فاتورة {inv.Number}: {ex.Message}");
            }
        }

        ShowLines();
        LoadHistory();
        UpdateButtons();
        if (errors.Count == 0)
        {
            Ui.Info($"تمت إضافة {ok} فاتورة إلى المخزون بنجاح ✔");
            SetStatus($"✔ تمت إضافة {ok} فاتورة إلى المخزون.", Ui.Success);
        }
        else
        {
            Ui.Warn($"تمت إضافة {ok} فاتورة، وتعذرت إضافة {errors.Count}:\n\n" + string.Join("\n", errors));
        }
    }

    void SkipSelected()
    {
        gridNew.EndEdit();
        var selected = pending.Where(i => i.Selected).ToList();
        if (selected.Count == 0) return;
        if (!Ui.Confirm($"سيتم تجاهل {selected.Count} فاتورة: لن تُضاف للمخزون ولن تظهر هنا مرة أخرى.\n" +
                        "(يمكن إظهارها لاحقاً من إعدادات الربط)\n\nهل أنت متأكد؟")) return;

        PurchaseRepo.Skip(selected.Select(i => i.ExternalId), Session.CurrentUser.Id);
        foreach (var inv in selected) pending.Remove(inv);
        ShowLines();
        UpdateButtons();
        SetStatus($"تم تجاهل {selected.Count} فاتورة.", Ui.Gray);
    }

    void LoadHistory()
    {
        var from = dtpFrom.Value.Date;
        var to = dtpTo.Value.Date;
        if (from > to)
        {
            Ui.Warn("تاريخ البداية بعد تاريخ النهاية.");
            return;
        }
        var list = PurchaseRepo.List(from, to);
        gridHist.DataSource = list;
        lblHist.Text = $"عدد الفواتير: {list.Count}      إجمالي المشتريات: {Ui.Money(list.Sum(p => p.Total))}" +
                       $"      نقدي: {Ui.Money(list.Where(p => !p.IsCredit).Sum(p => p.Total))}      آجل: {Ui.Money(list.Where(p => p.IsCredit).Sum(p => p.Total))}";
    }

    void OpenSettings()
    {
        using (var f = new MaktabaLinkForm()) f.ShowDialog(this);
        cfg = MaktabaConfig.Load();
        ShowConfigStatus();
        if (cfg.IsLinked) _ = Fetch(false);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5)
        {
            _ = Fetch(true);
            return true;
        }
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

/// <summary>إعدادات الربط: عنوان الخادم + تسجيل الدخول بحساب Google + تاريخ البداية.</summary>
public class MaktabaLinkForm : DialogBase
{
    readonly MaktabaConfig cfg = MaktabaConfig.Load();
    readonly TextBox txtSite;
    readonly TextBox txtUrl;
    readonly TextBox txtKey;
    readonly DateTimePicker dtpFrom;
    readonly Label lblAccount;
    readonly Button btnLogin;
    readonly Button btnDiscover;
    CancellationTokenSource loginCts;

    public MaktabaLinkForm() : base("إعدادات الربط مع برنامج المكتبة", 760, 600)
    {
        Ui.Note(Body, "الكاشير يقرأ فواتير المشتريات من برنامج المكتبة فقط، ولا يغيّر فيه أي شيء.", Ui.Gray);

        txtSite = new TextBox { Text = cfg.SiteUrl ?? "", PlaceholderText = "مثال: https://my-site.vercel.app", RightToLeft = RightToLeft.No };
        btnDiscover = Ui.Button("جلب الإعدادات", Ui.Teal, async (_, _) => await Discover(), 140, 34);
        var siteRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Height = 40, Margin = Padding.Empty };
        siteRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        siteRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        txtSite.Dock = DockStyle.Fill;
        txtSite.Margin = new Padding(0, 4, 4, 0);
        siteRow.Controls.Add(txtSite, 0, 0);
        siteRow.Controls.Add(btnDiscover, 1, 0);
        Ui.Field(Body, "رابط المنصة", siteRow);

        txtUrl = Ui.Field(Body, "رابط Supabase", new TextBox { Text = cfg.SupabaseUrl ?? "", RightToLeft = RightToLeft.No, PlaceholderText = "https://xxxx.supabase.co" });
        txtKey = Ui.Field(Body, "المفتاح العام", new TextBox { Text = cfg.ApiKey ?? "", RightToLeft = RightToLeft.No, PlaceholderText = "sb_publishable_..." });
        Ui.Note(Body, "اكتب رابط المنصة واضغط \"جلب الإعدادات\" فيُملأ الحقلان تلقائياً.", Ui.Gray);

        dtpFrom = Ui.Field(Body, "سحب الفواتير من تاريخ", Ui.DatePicker(cfg.FromDate));
        Ui.Note(Body, "فواتير المشتريات الأقدم من هذا التاريخ لن تظهر، حتى لا تُضاف بضاعة قديمة موجودة أصلاً في المخزون.", Ui.Gray);

        lblAccount = Ui.Field(Body, "الحساب", new Label { AutoSize = true, Font = Ui.BoldFont, MaximumSize = new Size(520, 0) });
        btnLogin = Ui.Button("تسجيل الدخول بحساب Google", Ui.Primary, async (_, _) => await Login(), 250, 38);
        var accButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        accButtons.Controls.Add(btnLogin);
        accButtons.Controls.Add(Ui.Button("اختبار الاتصال", Ui.Teal, async (_, _) => await TestConnection(), 140, 38));
        accButtons.Controls.Add(Ui.Button("تسجيل الخروج", Ui.Danger, (_, _) => Logout(), 130, 38));
        Ui.Field(Body, "", accButtons);
        var more = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        more.Controls.Add(Ui.Button("إظهار الفواتير التي تم تجاهلها", Ui.Gray, (_, _) => ClearSkips(), 270, 36));
        Ui.Field(Body, "", more);

        ShowAccount();
        FormClosing += (_, _) => loginCts?.Cancel();
    }

    void ShowAccount()
    {
        if (cfg.IsLinked)
        {
            lblAccount.Text = $"✔ مربوط بحساب: {cfg.Email}";
            lblAccount.ForeColor = Ui.Success;
        }
        else
        {
            lblAccount.Text = "غير مسجّل الدخول";
            lblAccount.ForeColor = Ui.Danger;
        }
    }

    /// <summary>ينقل ما في الحقول إلى الإعدادات. تغيير الخادم يلغي تسجيل الدخول السابق.</summary>
    bool ApplyFields(bool requireServer)
    {
        var url = txtUrl.Text.Trim().TrimEnd('/');
        var key = txtKey.Text.Trim();
        if (requireServer)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps)
            {
                Ui.Warn("رابط Supabase غير صحيح. يجب أن يبدأ بـ https://");
                txtUrl.Focus();
                return false;
            }
            if (key.Length < 20)
            {
                Ui.Warn("المفتاح العام غير صحيح.");
                txtKey.Focus();
                return false;
            }
        }

        if (!string.Equals(url, cfg.SupabaseUrl ?? "", StringComparison.OrdinalIgnoreCase) || key != (cfg.ApiKey ?? ""))
        {
            cfg.RefreshToken = null;
            cfg.Email = null;
            MaktabaClient.ResetSession();
        }
        cfg.SiteUrl = txtSite.Text.Trim();
        cfg.SupabaseUrl = url;
        cfg.ApiKey = key;
        cfg.FromDate = dtpFrom.Value.Date;
        return true;
    }

    async Task Discover()
    {
        btnDiscover.Enabled = false;
        UseWaitCursor = true;
        try
        {
            var (url, key) = await MaktabaClient.DiscoverFromSite(txtSite.Text);
            txtUrl.Text = url;
            txtKey.Text = key;
            Ui.Info("تم جلب إعدادات الخادم ✔\nالخطوة التالية: اضغط \"تسجيل الدخول بحساب Google\".");
        }
        catch (MaktabaException ex) { Ui.Warn(ex.Message); }
        finally
        {
            btnDiscover.Enabled = true;
            UseWaitCursor = false;
        }
    }

    async Task Login()
    {
        if (loginCts != null)
        {
            loginCts.Cancel();
            return;
        }
        if (!ApplyFields(true)) return;
        cfg.Save();

        loginCts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        btnLogin.Text = "إلغاء الانتظار";
        btnLogin.BackColor = Ui.Gray;
        lblAccount.Text = "⏳ أكمل تسجيل الدخول في المتصفح الذي فُتح الآن...";
        lblAccount.ForeColor = Ui.Primary;
        try
        {
            var email = await MaktabaClient.LoginWithGoogle(cfg, loginCts.Token);
            Activate();
            ShowAccount();
            Ui.Info($"تم تسجيل الدخول بنجاح ✔\nالحساب: {email}");
        }
        catch (OperationCanceledException)
        {
            ShowAccount();
        }
        catch (MaktabaException ex)
        {
            Activate();
            ShowAccount();
            Ui.Warn(ex.Message);
        }
        catch (Exception ex)
        {
            ShowAccount();
            Ui.Error("تعذر تسجيل الدخول:\n" + ex.Message);
        }
        finally
        {
            loginCts?.Dispose();
            loginCts = null;
            if (!IsDisposed)
            {
                btnLogin.Text = "تسجيل الدخول بحساب Google";
                btnLogin.BackColor = Ui.Primary;
            }
        }
    }

    async Task TestConnection()
    {
        if (!ApplyFields(true)) return;
        cfg.Save();
        UseWaitCursor = true;
        try
        {
            int n = await MaktabaClient.Test(cfg);
            ShowAccount();
            Ui.Info($"الاتصال ناجح ✔\nالحساب: {cfg.Email}\nعدد فواتير المشتريات في المكتبة من {cfg.FromDate:yyyy/MM/dd}: {n}");
        }
        catch (MaktabaException ex)
        {
            ShowAccount();
            Ui.Warn(ex.Message);
        }
        finally { UseWaitCursor = false; }
    }

    void Logout()
    {
        if (!cfg.IsLinked) return;
        if (!Ui.Confirm("هل تريد تسجيل خروج الكاشير من برنامج المكتبة؟")) return;
        cfg.RefreshToken = null;
        cfg.Email = null;
        cfg.Save();
        MaktabaClient.ResetSession();
        ShowAccount();
    }

    void ClearSkips()
    {
        int n = PurchaseRepo.ClearSkips();
        Ui.Info(n == 0 ? "لا توجد فواتير متجاهلة." : $"ستظهر {n} فاتورة متجاهلة مرة أخرى عند السحب القادم.");
    }

    protected override void OnOk()
    {
        bool hasServer = txtUrl.Text.Trim().Length > 0 || txtKey.Text.Trim().Length > 0;
        if (!ApplyFields(hasServer)) return;
        cfg.Save();
        base.OnOk();
    }
}
