using DokkanPOS.Printing;

namespace DokkanPOS.Forms;

public class InvoicesForm : Form
{
    readonly DateTimePicker dtpFrom;
    readonly DateTimePicker dtpTo;
    readonly ComboBox cmbUser;
    readonly DataGridView grid;
    readonly Label lblSummary;

    public InvoicesForm()
    {
        Ui.Setup(this, "الفواتير السابقة", 1100, 640, dialog: false);
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        dtpFrom = Ui.DatePicker(DateTime.Today);
        dtpTo = Ui.DatePicker(DateTime.Today);
        cmbUser = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Margin = new Padding(4, 6, 4, 4) };
        cmbUser.Items.Add(new User { Id = 0, FullName = "الكل" });
        foreach (var u in UserRepo.GetAll()) cmbUser.Items.Add(u);
        cmbUser.SelectedIndex = 0;

        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        filters.Controls.AddRange(new Control[]
        {
            Ui.Label("من:"), dtpFrom, Ui.Label("إلى:"), dtpTo, Ui.Label("الكاشير:"), cmbUser,
            Ui.Button("عرض", Ui.Primary, (_, _) => LoadData(), 90, 36),
            Ui.Button("اليوم", Ui.Teal, (_, _) => { dtpFrom.Value = dtpTo.Value = DateTime.Today; LoadData(); }, 90, 36),
        });

        grid = Ui.Grid();
        Ui.Col(grid, nameof(Invoice.Id), "رقم الفاتورة", 80);
        Ui.Col(grid, nameof(Invoice.CreatedAtText), "التاريخ والوقت", 140);
        Ui.Col(grid, nameof(Invoice.UserName), "الكاشير", 120);
        Ui.Col(grid, nameof(Invoice.SubTotal), "المجموع", 90, "N2");
        Ui.Col(grid, nameof(Invoice.Discount), "الخصم", 80, "N2");
        Ui.Col(grid, nameof(Invoice.TaxAmount), "الضريبة", 80, "N2");
        Ui.Col(grid, nameof(Invoice.Total), "الإجمالي", 100, "N2");
        Ui.Col(grid, nameof(Invoice.PaymentMethod), "طريقة الدفع", 110);
        Ui.Col(grid, nameof(Invoice.StatusText), "الحالة", 80);
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ViewSelected(); };
        grid.RowPrePaint += (_, e) =>
        {
            if (grid.Rows[e.RowIndex].DataBoundItem is Invoice inv)
                grid.Rows[e.RowIndex].DefaultCellStyle.ForeColor = inv.IsCancelled ? Ui.Danger : Color.Black;
        };

        lblSummary = new Label { AutoSize = true, Font = Ui.BoldFont, Margin = new Padding(6) };

        var buttons = new List<Control>
        {
            Ui.Button("عرض الفاتورة", Ui.Primary, (_, _) => ViewSelected(), 150),
            Ui.Button("طباعة", Ui.Success, (_, _) => PrintSelected(false)),
            Ui.Button("معاينة الطباعة", Ui.Teal, (_, _) => PrintSelected(true), 150),
        };
        if (Session.Has(Perm.Returns))
            buttons.Add(Ui.Button("مرتجع", Color.FromArgb(121, 85, 72), (_, _) => ReturnSelected(), 110));
        if (Session.Has(Perm.CancelInvoice))
            buttons.Add(Ui.Button("إلغاء الفاتورة", Ui.Danger, (_, _) => CancelSelected(), 150));
        buttons.Add(Ui.Button("تصدير Excel", Ui.Purple, (_, _) => Ui.ExportCsv(grid, "الفواتير", this)));
        buttons.Add(Ui.Button("إغلاق", Ui.Gray, (_, _) => Close()));

        root.Controls.Add(filters, 0, 0);
        root.Controls.Add(grid, 0, 1);
        root.Controls.Add(lblSummary, 0, 2);
        root.Controls.Add(Ui.ButtonBar(buttons.ToArray()), 0, 3);
        Controls.Add(root);
        LoadData();
    }

    void LoadData()
    {
        if (dtpFrom.Value.Date > dtpTo.Value.Date)
        {
            Ui.Warn("تاريخ البداية بعد تاريخ النهاية.");
            return;
        }
        var userId = (cmbUser.SelectedItem as User)?.Id ?? 0;
        var list = InvoiceRepo.List(dtpFrom.Value, dtpTo.Value, userId == 0 ? null : userId);
        grid.DataSource = list;
        var valid = list.Where(i => !i.IsCancelled).ToList();
        lblSummary.Text = $"عدد الفواتير: {valid.Count}     |     الإجمالي: {Ui.Money(valid.Sum(i => i.Total))}     |     الملغاة: {list.Count - valid.Count}";
    }

    Invoice Current => grid.CurrentRow?.DataBoundItem as Invoice;

    void ViewSelected()
    {
        if (Current == null) { Ui.Warn("اختر فاتورة أولاً."); return; }
        using var f = new InvoiceViewForm(Current.Id);
        f.ShowDialog(this);
    }

    void PrintSelected(bool preview)
    {
        if (Current == null) { Ui.Warn("اختر فاتورة أولاً."); return; }
        try { ReceiptPrinter.Print(Current.Id, preview, this); }
        catch (Exception ex) { Ui.Error("تعذرت الطباعة:\n" + ex.Message); }
    }

    void ReturnSelected()
    {
        if (Current == null) { Ui.Warn("اختر فاتورة أولاً."); return; }
        if (Current.IsCancelled) { Ui.Info("هذه الفاتورة ملغاة، ولا يمكن عمل مرتجع منها."); return; }
        using var f = new ReturnForm(Current.Id);
        f.ShowDialog(this);
        LoadData();
    }

    void CancelSelected()
    {
        var inv = Current;
        if (inv == null) { Ui.Warn("اختر فاتورة أولاً."); return; }
        if (inv.IsCancelled) { Ui.Info("هذه الفاتورة ملغاة بالفعل."); return; }
        if (!Ui.Confirm($"إلغاء الفاتورة رقم {inv.Id} بقيمة {Ui.Money(inv.Total)}؟\nسيتم إرجاع الكميات إلى المخزون ولا يمكن التراجع.")) return;
        try
        {
            InvoiceRepo.Cancel(inv.Id, Session.CurrentUser.Id);
            Ui.Info("تم إلغاء الفاتورة وإرجاع الكميات للمخزون.");
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
        }
        LoadData();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

public class InvoiceViewForm : Form
{
    public InvoiceViewForm(long invoiceId)
    {
        var inv = InvoiceRepo.Get(invoiceId);
        Ui.Setup(this, $"فاتورة رقم {invoiceId}", 760, 560);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var info = new Label
        {
            AutoSize = true,
            Font = Ui.BoldFont,
            Text = $"التاريخ: {inv.CreatedAtText}     الكاشير: {inv.UserName}     الدفع: {inv.PaymentMethod}" +
                   (inv.IsCancelled ? "     (فاتورة ملغاة)" : ""),
            ForeColor = inv.IsCancelled ? Ui.Danger : Color.Black,
            Margin = new Padding(4, 4, 4, 8),
        };

        var grid = Ui.Grid();
        Ui.Col(grid, nameof(InvoiceItem.ProductName), "الصنف", 240);
        Ui.Col(grid, nameof(InvoiceItem.UnitPrice), "السعر", 90, "N2");
        Ui.Col(grid, nameof(InvoiceItem.Quantity), "الكمية", 80, "0.###");
        Ui.Col(grid, nameof(InvoiceItem.LineTotal), "الإجمالي", 100, "N2");
        grid.DataSource = inv.Items;

        var totals = new Label
        {
            AutoSize = true,
            Font = Ui.BoldFont,
            Margin = new Padding(4, 8, 4, 4),
            Text = $"المجموع: {Ui.Money(inv.SubTotal)}     الخصم: {Ui.Money(inv.Discount)}     الضريبة ({Ui.Qty(inv.TaxPercent)}%): {Ui.Money(inv.TaxAmount)}\n" +
                   $"الإجمالي: {Ui.Money(inv.Total)}     المدفوع: {Ui.Money(inv.Paid)}     الباقي: {Ui.Money(inv.ChangeDue)}",
        };
        var returned = ReturnRepo.ReturnedTotal(invoiceId);
        if (returned > 0)
        {
            totals.Text += $"\nمرتجع من هذه الفاتورة: {Ui.Money(returned)}     الصافي بعد المرتجع: {Ui.Money(inv.Total - returned)}";
            totals.ForeColor = Color.FromArgb(121, 85, 72);
        }

        root.Controls.Add(info, 0, 0);
        root.Controls.Add(grid, 0, 1);
        root.Controls.Add(totals, 0, 2);
        root.Controls.Add(Ui.ButtonBar(
            Ui.Button("طباعة", Ui.Success, (_, _) => Print(invoiceId, false)),
            Ui.Button("معاينة", Ui.Teal, (_, _) => Print(invoiceId, true)),
            Ui.Button("إغلاق", Ui.Gray, (_, _) => Close())), 0, 3);
        Controls.Add(root);
    }

    void Print(long id, bool preview)
    {
        try { ReceiptPrinter.Print(id, preview, this); }
        catch (Exception ex) { Ui.Error("تعذرت الطباعة:\n" + ex.Message); }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
