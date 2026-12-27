namespace DokkanPOS.Forms;

public class ReportsForm : Form
{
    readonly DateTimePicker dtpFrom;
    readonly DateTimePicker dtpTo;
    readonly FlowLayoutPanel cards;
    readonly TabControl tabs;
    readonly DataGridView gridTop, gridCategory, gridUser, gridPayment, gridReturns, gridExpenses, gridPurchases, gridLow, gridExpiry;

    public ReportsForm()
    {
        Ui.Setup(this, "التقارير والأرباح", 1150, 700, dialog: false);
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        dtpFrom = Ui.DatePicker(DateTime.Today);
        dtpTo = Ui.DatePicker(DateTime.Today);
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        filters.Controls.AddRange(new Control[]
        {
            Ui.Label("من:"), dtpFrom, Ui.Label("إلى:"), dtpTo,
            Ui.Button("عرض التقرير", Ui.Primary, (_, _) => LoadData(), 130, 36),
            Ui.Button("اليوم", Ui.Teal, (_, _) => SetRange(DateTime.Today, DateTime.Today), 90, 36),
            Ui.Button("أمس", Ui.Teal, (_, _) => SetRange(DateTime.Today.AddDays(-1), DateTime.Today.AddDays(-1)), 90, 36),
            Ui.Button("هذا الشهر", Ui.Teal, (_, _) => SetRange(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), DateTime.Today), 110, 36),
            Ui.Button("الشهر الماضي", Ui.Teal, (_, _) =>
            {
                var first = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1);
                SetRange(first, first.AddMonths(1).AddDays(-1));
            }, 130, 36),
        });

        cards = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 6, 0, 6) };

        tabs = new TabControl { Dock = DockStyle.Fill, RightToLeftLayout = true, Font = Ui.BoldFont, Padding = new Point(14, 6) };
        gridTop = AddTab("الأصناف الأكثر مبيعاً");
        gridCategory = AddTab("حسب التصنيف");
        gridUser = AddTab("حسب الكاشير");
        gridPayment = AddTab("طرق الدفع");
        gridReturns = AddTab("المرتجعات");
        // نقرتان على مرتجع = معاينة إيصاله وطباعته
        gridReturns.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || gridReturns.Rows[e.RowIndex].DataBoundItem is not DataRowView row) return;
            try { DokkanPOS.Printing.ReceiptPrinter.PrintReturn(Convert.ToInt64(row["رقم المرتجع"]), true, this); }
            catch (Exception ex) { Ui.Error("تعذرت الطباعة:\n" + ex.Message); }
        };
        gridExpenses = AddTab("المصروفات حسب النوع");
        gridPurchases = AddTab("المشتريات حسب المورد");
        gridLow = AddTab("نواقص المخزون");
        gridExpiry = AddTab("الصلاحية (30 يوم)");

        root.Controls.Add(filters, 0, 0);
        root.Controls.Add(cards, 0, 1);
        root.Controls.Add(tabs, 0, 2);
        root.Controls.Add(Ui.ButtonBar(
            Ui.Button("تصدير الجدول الحالي", Ui.Purple, (_, _) => ExportCurrent(), 190),
            Ui.Button("إغلاق", Ui.Gray, (_, _) => Close())), 0, 3);
        Controls.Add(root);

        LoadData();
    }

    DataGridView AddTab(string title)
    {
        var page = new TabPage(title) { Padding = new Padding(4) };
        var g = Ui.Grid();
        g.AutoGenerateColumns = true;
        g.Font = Ui.BaseFont;
        g.DataBindingComplete += (_, _) => Ui.FormatDecimalColumns(g);
        page.Controls.Add(g);
        tabs.TabPages.Add(page);
        return g;
    }

    void SetRange(DateTime from, DateTime to)
    {
        dtpFrom.Value = from;
        dtpTo.Value = to;
        LoadData();
    }

    void LoadData()
    {
        var from = dtpFrom.Value.Date;
        var to = dtpTo.Value.Date;
        if (from > to)
        {
            Ui.Warn("تاريخ البداية بعد تاريخ النهاية.");
            return;
        }

        var s = ReportRepo.Summary(from, to);
        cards.SuspendLayout();
        cards.Controls.Clear();
        AddCard("عدد الفواتير", s.InvoiceCount.ToString(CultureInfo.InvariantCulture), Ui.Gray);
        AddCard("المبيعات قبل الخصم", Ui.Money(s.SubTotal), Ui.Primary);
        AddCard("الخصومات", Ui.Money(s.Discount), Ui.Warning);
        AddCard($"المرتجعات ({s.ReturnCount})", Ui.Money(s.ReturnTotal), Color.FromArgb(121, 85, 72));
        AddCard("صافي المبيعات", Ui.Money(s.NetSales), Ui.Teal);
        AddCard("الضريبة المحصلة", Ui.Money(s.NetTax), Ui.Purple);
        AddCard("صافي المحصّل", Ui.Money(s.NetTotal), Ui.Dark);
        AddCard("تكلفة البضاعة", Ui.Money(s.NetCost), Ui.Gray);
        if (s.DamagedCost > 0) AddCard("منها مرتجع تالف", Ui.Money(s.DamagedCost), Color.FromArgb(141, 110, 99));
        AddCard("ربح المبيعات", Ui.Money(s.Profit), s.Profit >= 0 ? Ui.Success : Ui.Danger);
        AddCard("المصروفات", Ui.Money(s.Expenses), Ui.Danger);
        AddCard("صافي الربح بعد المصروفات", Ui.Money(s.NetProfit), s.NetProfit >= 0 ? Color.FromArgb(27, 94, 32) : Color.FromArgb(183, 28, 28), wide: true);
        cards.ResumeLayout();

        gridTop.DataSource = ReportRepo.TopProducts(from, to);
        gridCategory.DataSource = ReportRepo.ByCategory(from, to);
        gridUser.DataSource = ReportRepo.ByUser(from, to);
        gridPayment.DataSource = ReportRepo.ByPayment(from, to);
        gridReturns.DataSource = ReportRepo.Returns(from, to);
        gridExpenses.DataSource = ReportRepo.ExpensesByCategory(from, to);
        gridPurchases.DataSource = PurchaseRepo.BySupplier(from, to);
        gridLow.DataSource = ReportRepo.LowStock();
        gridExpiry.DataSource = ReportRepo.NearExpiry(30);
    }

    void AddCard(string title, string value, Color color, bool wide = false)
    {
        var card = new TableLayoutPanel { Size = new Size(wide ? 250 : 170, 78), BackColor = color, Margin = new Padding(5), ColumnCount = 1, RowCount = 2 };
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.Controls.Add(new Label { Text = title, ForeColor = Color.Gainsboro, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter }, 0, 0);
        card.Controls.Add(new Label { Text = value, ForeColor = Color.White, Font = Ui.BoldFont, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter }, 0, 1);
        cards.Controls.Add(card);
    }

    void ExportCurrent()
    {
        var page = tabs.SelectedTab;
        if (page?.Controls.Count > 0 && page.Controls[0] is DataGridView g)
            Ui.ExportCsv(g, $"تقرير - {page.Text} - {dtpFrom.Value:yyyy-MM-dd} إلى {dtpTo.Value:yyyy-MM-dd}", this);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
