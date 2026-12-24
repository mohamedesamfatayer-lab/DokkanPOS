using DokkanPOS.Printing;

namespace DokkanPOS.Forms;

/// <summary>شاشة البيع (الكاشير).</summary>
public class PosForm : Form
{
    readonly BindingList<CartItem> cart = new();

    readonly TextBox txtSearch;
    readonly NumericUpDown numQty;
    readonly DataGridView grid;
    readonly Label lblTotal;
    readonly Label lblSubTotal;
    readonly Label lblTaxAmount;
    readonly Label lblChange;
    readonly Label lblCount;
    readonly NumericUpDown numDiscount;
    readonly NumericUpDown numTax;
    readonly ComboBox cmbPayment;
    readonly TextBox txtPaid;

    decimal subTotal, discount, taxAmount, total;

    public PosForm()
    {
        Ui.Setup(this, $"نقطة البيع - {Session.CurrentUser.FullName}", 1250, 720, dialog: false);
        WindowState = FormWindowState.Maximized;
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(8) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 410));

        // ================= منطقة الأصناف =================
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 8, 0) };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var searchBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, AutoSize = true, BackColor = Color.White, Padding = new Padding(8) };
        searchBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        searchBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        txtSearch = new TextBox { Dock = DockStyle.Fill, Font = Ui.BigFont, Margin = new Padding(4, 6, 4, 4) };
        numQty = Ui.Number(100_000, 3);
        numQty.Value = 1;
        numQty.Font = Ui.BigFont;
        numQty.Dock = DockStyle.Fill;
        numQty.Margin = new Padding(4, 6, 4, 4);
        var btnAdd = Ui.Button("إضافة", Ui.Primary, (_, _) => AddFromSearch(), 100);

        searchBar.Controls.Add(Ui.Label("الباركود أو اسم الصنف (F2):", Ui.BoldFont), 0, 0);
        searchBar.Controls.Add(txtSearch, 1, 0);
        searchBar.Controls.Add(Ui.Label("الكمية:", Ui.BoldFont), 2, 0);
        searchBar.Controls.Add(numQty, 3, 0);
        searchBar.Controls.Add(btnAdd, 4, 0);

        grid = Ui.Grid();
        grid.ReadOnly = false;
        grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        grid.Font = Ui.BigFont;
        grid.RowTemplate.Height = 40;
        Ui.Col(grid, nameof(CartItem.Barcode), "الباركود", 110);
        Ui.Col(grid, nameof(CartItem.Name), "الصنف", 260);
        Ui.Col(grid, nameof(CartItem.UnitPrice), "السعر", 90, "N2");
        var qtyCol = Ui.Col(grid, nameof(CartItem.Quantity), "الكمية (تعديل)", 90, "0.###");
        qtyCol.ReadOnly = false;
        qtyCol.DefaultCellStyle.BackColor = Color.FromArgb(255, 253, 231);
        Ui.Col(grid, nameof(CartItem.LineTotal), "الإجمالي", 100, "N2");
        grid.DataSource = cart;

        lblCount = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = Ui.Gray,
            Padding = new Padding(4, 6, 4, 0),
            Text = "اختصارات:  F2 بحث  |  F3 الخصم  |  F4 المبلغ المدفوع  |  F8 أو Delete حذف الصنف  |  F5 فاتورة جديدة  |  F12 إتمام البيع",
        };

        left.Controls.Add(searchBar, 0, 0);
        left.Controls.Add(grid, 0, 1);
        left.Controls.Add(lblCount, 0, 2);

        // ================= لوحة الحساب =================
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.White, Margin = Padding.Empty };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 120));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var totalBox = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Ui.Dark, Margin = Padding.Empty, ColumnCount = 1, RowCount = 2 };
        totalBox.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        totalBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        totalBox.Controls.Add(new Label { Text = "الإجمالي المطلوب", ForeColor = Color.Gainsboro, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = Ui.BoldFont }, 0, 0);
        lblTotal = new Label { Text = Ui.Money(0), ForeColor = Color.FromArgb(129, 199, 132), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = Ui.TotalFont };
        totalBox.Controls.Add(lblTotal, 0, 1);

        var fields = Ui.Fields(150);
        lblSubTotal = Ui.Field(fields, "المجموع", ValueLabel());
        numDiscount = Ui.Field(fields, "الخصم (ج.م)", Ui.Number());
        numDiscount.Enabled = Session.Has(Perm.Discount);
        numTax = Ui.Field(fields, "الضريبة %", Ui.Number(100, 2));
        numTax.Value = Math.Min(100, AppSettings.Current.DefaultTaxPercent);
        lblTaxAmount = Ui.Field(fields, "قيمة الضريبة", ValueLabel());
        cmbPayment = Ui.Field(fields, "طريقة الدفع", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        cmbPayment.Items.AddRange(PaymentMethods.All);
        cmbPayment.SelectedIndex = 0;
        txtPaid = Ui.Field(fields, "المبلغ المدفوع", new TextBox { Font = Ui.BigFont });
        lblChange = Ui.Field(fields, "الباقي للعميل", ValueLabel());
        lblChange.Font = Ui.BigFont;
        if (!Session.Has(Perm.Discount))
            Ui.Note(fields, "ليس لديك صلاحية عمل خصم.", Ui.Gray);

        var btnPay = Ui.Button("إتمام البيع (F12)", Ui.Success, (_, _) => Checkout(), 380, 62);
        btnPay.Font = Ui.BigFont;
        var btnRemove = Ui.Button("حذف الصنف", Ui.Warning, (_, _) => RemoveSelected(), 186);
        var btnNew = Ui.Button("فاتورة جديدة", Ui.Gray, (_, _) => NewInvoice(ask: true), 186);
        var btnClose = Ui.Button("إغلاق الشاشة", Ui.Danger, (_, _) => Close(), 380);
        var buttons = Ui.ButtonBar(btnPay, btnRemove, btnNew, btnClose);

        right.Controls.Add(totalBox, 0, 0);
        right.Controls.Add(fields, 0, 1);
        right.Controls.Add(buttons, 0, 2);

        root.Controls.Add(left, 0, 0);
        root.Controls.Add(right, 1, 0);
        Controls.Add(root);

        // ================= الأحداث =================
        txtSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddFromSearch(); }
            else if (e.KeyCode == Keys.Down && grid.Rows.Count > 0) { e.SuppressKeyPress = true; grid.Focus(); }
        };
        numQty.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; txtSearch.Focus(); }
        };
        txtPaid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Checkout(); }
        };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete && !grid.IsCurrentCellInEditMode) { e.Handled = true; RemoveSelected(); }
        };
        grid.CellEndEdit += (_, e) => OnQuantityEdited(e.RowIndex);
        grid.DataError += (_, e) =>
        {
            e.ThrowException = false;
            Ui.Warn("الكمية غير صحيحة. اكتب رقماً مثل 1 أو 2.5");
        };

        numDiscount.ValueChanged += (_, _) => Recalc();
        numTax.ValueChanged += (_, _) => Recalc();
        txtPaid.TextChanged += (_, _) => UpdateChange();
        cmbPayment.SelectedIndexChanged += (_, _) =>
        {
            bool cash = cmbPayment.Text == PaymentMethods.Cash;
            txtPaid.Enabled = cash;
            if (!cash) txtPaid.Clear();
            UpdateChange();
        };

        Shown += (_, _) => txtSearch.Focus();
        FormClosing += (_, e) =>
        {
            if (cart.Count > 0 && !Ui.Confirm("الفاتورة الحالية لم تُحفظ بعد.\nهل تريد إغلاق شاشة البيع؟"))
                e.Cancel = true;
        };

        Recalc();
    }

    static Label ValueLabel() => new()
    {
        Text = "0.00",
        Font = Ui.BoldFont,
        TextAlign = ContentAlignment.MiddleLeft,
        AutoSize = false,
        Height = 30,
    };

    // ================= إضافة الأصناف =================
    void AddFromSearch()
    {
        var text = Ui.NormalizeDigits(txtSearch.Text.Trim());
        if (text.Length == 0) return;

        var qty = numQty.Value <= 0 ? 1 : numQty.Value;
        var product = ProductRepo.GetByBarcode(text);
        if (product == null)
        {
            var matches = ProductRepo.Search(text, null, includeInactive: false);
            if (matches.Count == 1)
            {
                product = matches[0];
            }
            else if (matches.Count > 1)
            {
                using var picker = new ProductPickerForm(matches);
                if (picker.ShowDialog(this) == DialogResult.OK) product = picker.Selected;
            }
            else
            {
                Ui.Warn($"لا يوجد صنف بهذا الباركود أو الاسم:\n{text}");
                txtSearch.SelectAll();
                txtSearch.Focus();
                return;
            }
        }

        if (product != null) AddProduct(product, qty);
        txtSearch.Clear();
        numQty.Value = 1;
        txtSearch.Focus();
    }

    void AddProduct(Product p, decimal qty)
    {
        if (p.IsExpired && !Ui.Confirm($"تنبيه: انتهت صلاحية \"{p.Name}\" بتاريخ {p.ExpiryDate.Value.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)}.\nهل تريد بيعه رغم ذلك؟"))
            return;

        var item = cart.FirstOrDefault(i => i.ProductId == p.Id);
        var newQty = (item?.Quantity ?? 0) + qty;
        if (newQty > p.Quantity &&
            !Ui.Confirm($"الكمية المتاحة في المخزون من \"{p.Name}\": {Ui.Qty(p.Quantity)}\nوالمطلوب: {Ui.Qty(newQty)}\n\nهل تريد المتابعة؟"))
            return;

        if (item == null)
        {
            item = new CartItem
            {
                ProductId = p.Id,
                Barcode = p.Barcode,
                Name = p.Name,
                UnitPrice = p.SellPrice,
                BuyPrice = p.BuyPrice,
                Quantity = qty,
                Stock = p.Quantity,
            };
            cart.Add(item);
        }
        else
        {
            item.Quantity = newQty;
            item.Stock = p.Quantity;
            cart.ResetItem(cart.IndexOf(item));
        }

        int index = cart.IndexOf(item);
        if (index >= 0 && index < grid.Rows.Count)
        {
            grid.ClearSelection();
            grid.Rows[index].Selected = true;
            grid.CurrentCell = grid.Rows[index].Cells[nameof(CartItem.Name)];
        }
        Recalc();
    }

    void OnQuantityEdited(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= cart.Count) return;
        var item = cart[rowIndex];
        if (item.Quantity <= 0)
        {
            Ui.Warn("الكمية يجب أن تكون أكبر من صفر. لحذف الصنف استخدم زر \"حذف الصنف\".");
            item.Quantity = 1;
        }
        else if (item.Quantity > item.Stock)
        {
            Ui.Warn($"تنبيه: الكمية المتاحة في المخزون من \"{item.Name}\" هي {Ui.Qty(item.Stock)} فقط.");
        }
        cart.ResetItem(rowIndex);
        Recalc();
    }

    void RemoveSelected()
    {
        if (grid.CurrentRow == null || grid.CurrentRow.Index >= cart.Count) return;
        var item = cart[grid.CurrentRow.Index];
        if (!Ui.Confirm($"حذف \"{item.Name}\" من الفاتورة؟", defaultYes: true)) return;
        cart.Remove(item);
        Recalc();
        txtSearch.Focus();
    }

    // ================= الحساب =================
    void Recalc()
    {
        subTotal = cart.Sum(i => i.LineTotal);
        discount = Math.Min(numDiscount.Value, subTotal);
        taxAmount = Math.Round((subTotal - discount) * numTax.Value / 100m, 2);
        total = subTotal - discount + taxAmount;

        lblSubTotal.Text = Ui.Money(subTotal);
        lblTaxAmount.Text = Ui.Money(taxAmount);
        lblTotal.Text = Ui.Money(total);
        numDiscount.ForeColor = numDiscount.Value > subTotal ? Ui.Danger : Color.Black;
        UpdateChange();
    }

    void UpdateChange()
    {
        if (cmbPayment.Text != PaymentMethods.Cash || string.IsNullOrWhiteSpace(txtPaid.Text))
        {
            lblChange.Text = "—";
            lblChange.ForeColor = Color.Black;
            return;
        }
        if (!Ui.TryParseDecimal(txtPaid.Text, out var paid))
        {
            lblChange.Text = "رقم غير صحيح";
            lblChange.ForeColor = Ui.Danger;
            return;
        }
        var change = paid - total;
        lblChange.Text = change < 0 ? $"ناقص {Ui.Money(-change)}" : Ui.Money(change);
        lblChange.ForeColor = change < 0 ? Ui.Danger : Ui.Success;
    }

    // ================= إتمام البيع =================
    void Checkout()
    {
        if (grid.IsCurrentCellInEditMode) grid.EndEdit();
        Recalc();

        if (cart.Count == 0)
        {
            Ui.Warn("الفاتورة فارغة. أضف صنفاً أولاً.");
            txtSearch.Focus();
            return;
        }
        if (numDiscount.Value > subTotal)
        {
            Ui.Warn("الخصم أكبر من مجموع الفاتورة.");
            numDiscount.Focus();
            return;
        }

        var method = cmbPayment.Text;
        decimal paid = total;
        if (method == PaymentMethods.Cash && !string.IsNullOrWhiteSpace(txtPaid.Text))
        {
            if (!Ui.TryParseDecimal(txtPaid.Text, out paid))
            {
                Ui.Warn("المبلغ المدفوع غير صحيح.");
                txtPaid.Focus();
                return;
            }
            if (paid < total)
            {
                Ui.Warn($"المبلغ المدفوع أقل من الإجمالي ({Ui.Money(total)}).");
                txtPaid.Focus();
                txtPaid.SelectAll();
                return;
            }
        }

        var invoice = new Invoice
        {
            CreatedAt = DateTime.Now,
            UserId = Session.CurrentUser.Id,
            SubTotal = subTotal,
            Discount = discount,
            TaxPercent = numTax.Value,
            TaxAmount = taxAmount,
            Total = total,
            Paid = paid,
            ChangeDue = paid - total,
            PaymentMethod = method,
            Items = cart.Select(i => new InvoiceItem
            {
                ProductId = i.ProductId,
                ProductName = i.Name,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                BuyPrice = i.BuyPrice,
                LineTotal = i.LineTotal,
            }).ToList(),
        };

        long id;
        try
        {
            id = InvoiceRepo.Save(invoice);
        }
        catch (Exception ex)
        {
            Ui.Error("تعذر حفظ الفاتورة:\n" + ex.Message);
            return;
        }

        var msg = $"تم حفظ الفاتورة رقم {id}\nالإجمالي: {Ui.Money(total)}";
        if (paid > total) msg += $"\nالباقي للعميل: {Ui.Money(paid - total)}";

        if (AppSettings.Current.AutoPrint)
        {
            TryPrint(id);
            Ui.Info(msg);
        }
        else if (Ui.Confirm(msg + "\n\nهل تريد طباعة الفاتورة؟", defaultYes: true))
        {
            TryPrint(id);
        }

        NewInvoice(ask: false);
    }

    void TryPrint(long invoiceId)
    {
        try { ReceiptPrinter.Print(invoiceId); }
        catch (Exception ex) { Ui.Error("تعذرت الطباعة:\n" + ex.Message + "\n\nالفاتورة محفوظة ويمكن طباعتها لاحقاً من شاشة الفواتير."); }
    }

    void NewInvoice(bool ask)
    {
        if (ask && cart.Count > 0 && !Ui.Confirm("سيتم مسح الفاتورة الحالية. هل أنت متأكد؟")) return;
        cart.Clear();
        numDiscount.Value = 0;
        numTax.Value = Math.Min(100, AppSettings.Current.DefaultTaxPercent);
        cmbPayment.SelectedIndex = 0;
        txtPaid.Clear();
        numQty.Value = 1;
        Recalc();
        txtSearch.Clear();
        txtSearch.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F2:
                txtSearch.Focus();
                txtSearch.SelectAll();
                return true;
            case Keys.F3:
                if (numDiscount.Enabled) { numDiscount.Focus(); numDiscount.Select(0, numDiscount.Text.Length); }
                return true;
            case Keys.F4:
                if (txtPaid.Enabled) { txtPaid.Focus(); txtPaid.SelectAll(); }
                return true;
            case Keys.F5:
                NewInvoice(ask: true);
                return true;
            case Keys.F8:
                RemoveSelected();
                return true;
            case Keys.F12:
                Checkout();
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

/// <summary>اختيار صنف عند وجود أكثر من نتيجة للبحث.</summary>
public class ProductPickerForm : Form
{
    public Product Selected { get; private set; }
    readonly DataGridView grid;

    public ProductPickerForm(List<Product> products)
    {
        Ui.Setup(this, "اختر الصنف", 820, 480);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        grid = Ui.Grid();
        Ui.Col(grid, nameof(Product.Name), "الصنف", 240);
        Ui.Col(grid, nameof(Product.Barcode), "الباركود", 130);
        Ui.Col(grid, nameof(Product.CategoryName), "التصنيف", 110);
        Ui.Col(grid, nameof(Product.SellPrice), "السعر", 90, "N2");
        Ui.Col(grid, nameof(Product.Quantity), "المتاح", 80, "0.###");
        grid.DataSource = products;
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Pick(); };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; Pick(); }
        };

        var btnPick = Ui.Button("اختيار", Ui.Success, (_, _) => Pick());
        var btnCancel = Ui.Button("إلغاء", Ui.Gray, (_, _) => { DialogResult = DialogResult.Cancel; Close(); });

        root.Controls.Add(grid, 0, 0);
        root.Controls.Add(Ui.ButtonBar(btnPick, btnCancel), 0, 1);
        Controls.Add(root);
        CancelButton = btnCancel;
        Shown += (_, _) => grid.Focus();
    }

    void Pick()
    {
        if (grid.CurrentRow?.DataBoundItem is not Product p) return;
        Selected = p;
        DialogResult = DialogResult.OK;
        Close();
    }
}
