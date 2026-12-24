namespace DokkanPOS.Forms;

/// <summary>مرتجع من فاتورة سابقة: اختيار الأصناف والكميات، والسليم يرجع للمخزون.</summary>
public class ReturnForm : Form
{
    readonly TextBox txtInvoice;
    readonly Label lblInfo;
    readonly DataGridView grid;
    readonly TextBox txtReason;
    readonly Label lblRefund;
    readonly Button btnSave;
    readonly BindingList<ReturnLine> lines = new();

    Invoice invoice;

    public ReturnForm(long? invoiceId = null)
    {
        Ui.Setup(this, "مرتجع من فاتورة", 1050, 640, dialog: false);
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        txtInvoice = new TextBox { Width = 160, Font = Ui.BigFont, Margin = new Padding(4, 6, 4, 4) };
        var top = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        top.Controls.AddRange(new Control[]
        {
            Ui.Label("رقم الفاتورة:", Ui.BoldFont), txtInvoice,
            Ui.Button("عرض الفاتورة", Ui.Primary, (_, _) => LoadInvoice(), 140, 38),
            Ui.Button("إرجاع كل المتاح", Ui.Teal, (_, _) => ReturnAll(), 160, 38),
        });

        lblInfo = new Label { AutoSize = true, Font = Ui.BoldFont, Margin = new Padding(6, 4, 6, 8), Text = "اكتب رقم الفاتورة (المطبوع على الإيصال) واضغط Enter." };

        grid = Ui.Grid();
        grid.ReadOnly = false;
        grid.EditMode = DataGridViewEditMode.EditOnEnter;
        grid.Font = Ui.BaseFont;
        Ui.Col(grid, nameof(ReturnLine.ProductName), "الصنف", 220);
        Ui.Col(grid, nameof(ReturnLine.UnitPrice), "السعر", 70, "N2");
        Ui.Col(grid, nameof(ReturnLine.SoldQty), "المباع", 60, "0.###");
        Ui.Col(grid, nameof(ReturnLine.ReturnedQty), "مرتجع سابقاً", 75, "0.###");
        Ui.Col(grid, nameof(ReturnLine.Available), "المتاح للإرجاع", 80, "0.###");
        var qtyCol = Ui.Col(grid, nameof(ReturnLine.ReturnQty), "الكمية المرتجعة (اكتبها)", 105, "0.###");
        qtyCol.ReadOnly = false;
        qtyCol.DefaultCellStyle.BackColor = Color.FromArgb(255, 253, 231);
        qtyCol.DefaultCellStyle.Font = Ui.BoldFont;
        var damagedCol = new DataGridViewCheckBoxColumn
        {
            Name = nameof(ReturnLine.Damaged),
            DataPropertyName = nameof(ReturnLine.Damaged),
            HeaderText = "تالف / منتهي (لا يرجع للمخزون)",
            FillWeight = 105,
        };
        grid.Columns.Add(damagedCol);
        Ui.Col(grid, nameof(ReturnLine.LineTotal), "القيمة", 70, "N2");
        grid.DataSource = lines;
        grid.CellEndEdit += (_, e) => OnEdited(e.RowIndex);
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.CurrentCell is DataGridViewCheckBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        grid.CellValueChanged += (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == damagedCol.Index) UpdateRefund(); };
        grid.DataError += (_, e) =>
        {
            e.ThrowException = false;
            Ui.Warn("الكمية غير صحيحة. اكتب رقماً مثل 1 أو 2.5");
        };

        var reasonRow = Ui.Fields(150);
        txtReason = Ui.Field(reasonRow, "سبب المرتجع (اختياري)", new TextBox());
        reasonRow.Dock = DockStyle.Top;

        lblRefund = new Label { AutoSize = true, Font = Ui.BigFont, Margin = new Padding(6, 8, 6, 8), ForeColor = Ui.Danger };

        btnSave = Ui.Button("تنفيذ المرتجع", Ui.Danger, (_, _) => Save(), 180);
        btnSave.Enabled = false;

        root.Controls.Add(top, 0, 0);
        root.Controls.Add(lblInfo, 0, 1);
        root.Controls.Add(grid, 0, 2);
        root.Controls.Add(reasonRow, 0, 3);
        root.Controls.Add(lblRefund, 0, 4);
        root.Controls.Add(Ui.ButtonBar(btnSave,
            Ui.Button("إعادة طباعة مرتجع", Ui.Success, (_, _) => Reprint(false), 170),
            Ui.Button("معاينة مرتجع", Ui.Teal, (_, _) => Reprint(true), 140),
            Ui.Button("إغلاق", Ui.Gray, (_, _) => Close())), 0, 5);
        Controls.Add(root);

        txtInvoice.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; LoadInvoice(); }
        };

        if (invoiceId.HasValue)
        {
            txtInvoice.Text = invoiceId.Value.ToString(CultureInfo.InvariantCulture);
            Shown += (_, _) => LoadInvoice();
        }
        else Shown += (_, _) => txtInvoice.Focus();
        UpdateRefund();
    }

    void LoadInvoice()
    {
        var text = Ui.NormalizeDigits(txtInvoice.Text.Trim());
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            Ui.Warn("اكتب رقم الفاتورة (أرقام فقط).");
            txtInvoice.Focus();
            return;
        }

        var inv = InvoiceRepo.Get(id);
        if (inv == null)
        {
            Clear($"لا توجد فاتورة برقم {id}.");
            Ui.Warn($"لا توجد فاتورة برقم {id}.");
            txtInvoice.SelectAll();
            txtInvoice.Focus();
            return;
        }
        if (inv.IsCancelled)
        {
            Clear($"الفاتورة رقم {id} ملغاة، ولا يمكن عمل مرتجع منها.");
            return;
        }

        invoice = inv;
        lines.RaiseListChangedEvents = false;
        lines.Clear();
        foreach (var l in ReturnRepo.GetLines(id)) lines.Add(l);
        lines.RaiseListChangedEvents = true;
        lines.ResetBindings();

        var returned = ReturnRepo.ReturnedTotal(id);
        lblInfo.ForeColor = Color.Black;
        lblInfo.Text = $"فاتورة رقم {inv.Id}     التاريخ: {inv.CreatedAtText}     الكاشير: {inv.UserName}     الدفع: {inv.PaymentMethod}     " +
                       $"الإجمالي: {Ui.Money(inv.Total)}" + (returned > 0 ? $"     (مرتجع منها سابقاً: {Ui.Money(returned)})" : "");

        if (lines.All(l => l.Available <= 0))
        {
            lblInfo.ForeColor = Ui.Danger;
            lblInfo.Text += "\nتم إرجاع كل أصناف هذه الفاتورة من قبل.";
        }

        btnSave.Enabled = lines.Any(l => l.Available > 0);
        UpdateRefund();
        if (lines.Count > 0)
        {
            grid.Focus();
            grid.CurrentCell = grid.Rows[0].Cells[nameof(ReturnLine.ReturnQty)];
        }
    }

    void Clear(string message)
    {
        invoice = null;
        lines.Clear();
        btnSave.Enabled = false;
        lblInfo.ForeColor = Ui.Danger;
        lblInfo.Text = message;
        UpdateRefund();
    }

    void ReturnAll()
    {
        if (invoice == null) { LoadInvoice(); if (invoice == null) return; }
        foreach (var l in lines) l.ReturnQty = Math.Max(0, l.Available);
        lines.ResetBindings();
        UpdateRefund();
    }

    void OnEdited(int row)
    {
        if (row < 0 || row >= lines.Count) return;
        var l = lines[row];
        if (l.ReturnQty < 0)
        {
            Ui.Warn("الكمية لا يمكن أن تكون بالسالب.");
            l.ReturnQty = 0;
        }
        else if (l.ReturnQty > l.Available)
        {
            Ui.Warn($"المتاح للإرجاع من \"{l.ProductName}\" هو {Ui.Qty(l.Available)} فقط.");
            l.ReturnQty = Math.Max(0, l.Available);
        }
        lines.ResetItem(row);
        UpdateRefund();
    }

    void UpdateRefund()
    {
        if (invoice == null || lines.All(l => l.ReturnQty <= 0))
        {
            lblRefund.Text = "المبلغ المردود للعميل: 0.00 ج.م";
            return;
        }
        var preview = ReturnRepo.Preview(invoice, lines.ToList());
        var damaged = lines.Where(l => l.ReturnQty > 0 && l.Damaged).ToList();
        lblRefund.Text = $"المبلغ المردود للعميل: {Ui.Money(preview.Total)}   ({invoice.PaymentMethod})" +
                         (invoice.Discount > 0 || invoice.TaxAmount > 0 ? "   — محسوب بعد خصم وضريبة الفاتورة" : "") +
                         (damaged.Count > 0 ? $"\nأصناف تالفة لن ترجع للمخزون: {damaged.Count}" : "");
    }

    void Save()
    {
        if (grid.IsCurrentCellInEditMode) grid.EndEdit();
        if (invoice == null) { Ui.Warn("اعرض الفاتورة أولاً."); return; }
        var picked = lines.Where(l => l.ReturnQty > 0).ToList();
        if (picked.Count == 0)
        {
            Ui.Warn("اكتب الكمية المرتجعة أمام الصنف، أو اضغط \"إرجاع كل المتاح\".");
            return;
        }

        var preview = ReturnRepo.Preview(invoice, lines.ToList());
        var summary = string.Join("\n", picked.Select(l => $"• {l.ProductName} × {Ui.Qty(l.ReturnQty)}" + (l.Damaged ? "  (تالف)" : "")));
        if (!Ui.Confirm($"تنفيذ مرتجع من الفاتورة رقم {invoice.Id}:\n\n{summary}\n\nالمبلغ المردود للعميل: {Ui.Money(preview.Total)} ({invoice.PaymentMethod})\n\nهل أنت متأكد؟"))
            return;

        try
        {
            var ret = ReturnRepo.Save(invoice.Id, lines.ToList(), txtReason.Text, Session.CurrentUser.Id);
            var msg = $"تم حفظ المرتجع رقم {ret.Id}.\nرُدّ للعميل: {Ui.Money(ret.Total)}";
            if (AppSettings.Current.AutoPrint)
            {
                TryPrint(ret.Id, false);
                Ui.Info(msg);
            }
            else if (Ui.Confirm(msg + "\n\nهل تريد طباعة إيصال المرتجع؟", defaultYes: true))
            {
                TryPrint(ret.Id, false);
            }
            txtReason.Clear();
            LoadInvoice();
        }
        catch (Exception ex)
        {
            Ui.Error("تعذر حفظ المرتجع:\n" + ex.Message);
            LoadInvoice();
        }
    }

    void TryPrint(long returnId, bool preview)
    {
        try { DokkanPOS.Printing.ReceiptPrinter.PrintReturn(returnId, preview, this); }
        catch (Exception ex) { Ui.Error("تعذرت الطباعة:\n" + ex.Message + "\n\nالمرتجع محفوظ ويمكن طباعته لاحقاً بزر \"إعادة طباعة مرتجع\"."); }
    }

    /// <summary>إعادة طباعة أو معاينة مرتجع سابق برقمه.</summary>
    void Reprint(bool preview)
    {
        string initial = "";
        if (invoice != null)
        {
            var ids = ReturnRepo.IdsForInvoice(invoice.Id);
            if (ids.Count > 0) initial = ids[^1].ToString(CultureInfo.InvariantCulture);
        }
        var text = PromptForm.Ask(this, preview ? "معاينة مرتجع" : "إعادة طباعة مرتجع", "رقم المرتجع", initial);
        if (text == null) return;
        if (!long.TryParse(Ui.NormalizeDigits(text), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || ReturnRepo.Get(id) == null)
        {
            Ui.Warn("لا يوجد مرتجع بهذا الرقم.\nأرقام المرتجعات تجدها في التقارير ← تبويب \"المرتجعات\".");
            return;
        }
        TryPrint(id, preview);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && !grid.IsCurrentCellInEditMode) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
