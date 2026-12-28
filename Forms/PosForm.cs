using DokkanPOS.Printing;

namespace DokkanPOS.Forms;

/// <summary>شاشة البيع (الكاشير).</summary>
public class PosForm : Form
{
    readonly BindingList<CartItem> cart = new();

    readonly TextBox txtSearch;
    readonly TextBox txtQty;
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
    readonly ComboBox cmbCategory;
    readonly ComboBox cmbGrade;
    readonly ComboBox cmbProduct;

    const string CategoryPlaceholder = "— اختر التصنيف —";
    const string AllCategories = "كل التصنيفات";
    List<Product> categoryProducts = new();
    bool fillingProducts;   // تعديل القائمة برمجياً (لا تُضاف أصناف أثناءه)
    bool navigatingProducts; // التنقل بالأسهم داخل القائمة (لا يضيف الصنف)

    decimal subTotal, discount, taxAmount, total;

    public PosForm()
    {
        Ui.Setup(this, $"نقطة البيع - {Session.CurrentUser.FullName}", 1250, 720, dialog: false);
        WindowState = FormWindowState.Maximized;
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(8) };
        // لوحة الحساب والأزرار على اليمين، والفاتورة على اليسار
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 410));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // ================= منطقة الأصناف =================
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(8, 0, 0, 0) };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));

        // ================= إدخال الأصناف: صفان بأعمدة متطابقة =================
        // الصف 1: الباركود أو الاسم + الكمية + إضافة
        // الصف 2: التصنيف + الصف الدراسي + الصنف + إضافة (الكمية مشتركة)
        var inputs = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 9, RowCount = 2, AutoSize = true, BackColor = Color.White, Padding = new Padding(10, 8, 10, 8), Margin = new Padding(3) };
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));        // 0 عنوان
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));   // 1 التصنيف
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));        // 2 عنوان
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));   // 3 الصف
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));        // 4 عنوان
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));    // 5 الصنف
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));        // 6 الكمية
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));    // 7 خانة الكمية
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));        // 8 إضافة

        var inputMargin = new Padding(4, 5, 4, 5);
        txtSearch = new TextBox { Dock = DockStyle.Fill, Font = Ui.InputFont, Margin = inputMargin };
        // حقل الكمية يبدأ فارغاً ويُمسح بعد كل إضافة (الفارغ = 1)
        txtQty = new TextBox { Font = Ui.InputFont, Dock = DockStyle.Fill, Margin = inputMargin, TextAlign = HorizontalAlignment.Center, PlaceholderText = "1", RightToLeft = RightToLeft.No };
        var btnAdd = Ui.Button("إضافة", Ui.Primary, (_, _) => AddFromSearch(), 100, 34);

        cmbCategory = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Font = Ui.ListFont, Margin = inputMargin, MaxDropDownItems = 15 };
        cmbCategory.Items.Add(CategoryPlaceholder);
        foreach (var c in CategoryRepo.GetAll()) cmbCategory.Items.Add(c);
        cmbCategory.Items.Add(AllCategories);
        cmbCategory.SelectedIndex = 0;

        cmbGrade = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Font = Ui.ListFont, Margin = inputMargin, MaxDropDownItems = 16 };
        cmbGrade.Items.Add(Grades.AllGrades);
        cmbGrade.Items.AddRange(Grades.All);
        cmbGrade.SelectedIndex = 0;

        cmbProduct = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Dock = DockStyle.Fill, Font = Ui.ListFont, Margin = inputMargin, MaxDropDownItems = 15, Enabled = false };
        var btnAddPicked = Ui.Button("إضافة", Ui.Primary, (_, _) => AddFromCategoryList(), 100, 34);

        Label Cap(string t) { var l = Ui.Label(t, Ui.BoldFont); l.Anchor = AnchorStyles.Right; l.Margin = new Padding(6, 0, 2, 0); return l; }

        inputs.Controls.Add(Cap("الباركود أو الاسم (F2):"), 0, 0);
        inputs.Controls.Add(txtSearch, 1, 0);
        inputs.SetColumnSpan(txtSearch, 5);
        inputs.Controls.Add(Cap("الكمية:"), 6, 0);
        inputs.Controls.Add(txtQty, 7, 0);
        inputs.Controls.Add(btnAdd, 8, 0);

        inputs.Controls.Add(Cap("التصنيف (F6):"), 0, 1);
        inputs.Controls.Add(cmbCategory, 1, 1);
        inputs.Controls.Add(Cap("الصف:"), 2, 1);
        inputs.Controls.Add(cmbGrade, 3, 1);
        inputs.Controls.Add(Cap("الصنف (F7):"), 4, 1);
        inputs.Controls.Add(cmbProduct, 5, 1);
        inputs.SetColumnSpan(cmbProduct, 3);
        inputs.Controls.Add(btnAddPicked, 8, 1);

        grid = Ui.Grid();
        grid.ReadOnly = false;
        grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        grid.Font = Ui.InputFont;
        grid.RowTemplate.Height = 34;
        Ui.Col(grid, nameof(CartItem.Barcode), "الباركود", 110);
        Ui.Col(grid, nameof(CartItem.Name), "الصنف", 260);
        Ui.Col(grid, nameof(CartItem.UnitPrice), "السعر", 90, "N2");
        var qtyCol = Ui.Col(grid, nameof(CartItem.Quantity), "الكمية (تعديل)", 90, "0.###");
        qtyCol.ReadOnly = false;
        Ui.NumberEdit(qtyCol);
        qtyCol.DefaultCellStyle.BackColor = Color.FromArgb(255, 253, 231);
        Ui.Col(grid, nameof(CartItem.LineTotal), "الإجمالي", 100, "N2");
        grid.DataSource = cart;

        lblCount = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            ForeColor = Ui.Gray,
            Padding = new Padding(4, 6, 4, 0),
            Text = "اختصارات:  F2 بحث  |  F6 التصنيف  |  F7 قائمة الأصناف  |  F3 الخصم  |  F4 المبلغ المدفوع  |  F8 أو Delete حذف الصنف  |  F5 فاتورة جديدة  |  F12 إتمام البيع",
        };

        left.Controls.Add(inputs, 0, 0);
        left.Controls.Add(grid, 0, 2);
        left.Controls.Add(lblCount, 0, 3);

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
        txtPaid = Ui.Field(fields, "المبلغ المدفوع", new TextBox { Font = Ui.BigFont, RightToLeft = RightToLeft.No, TextAlign = HorizontalAlignment.Right });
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

        root.Controls.Add(right, 0, 0);
        root.Controls.Add(left, 1, 0);
        Controls.Add(root);

        // ================= الأحداث =================
        txtSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddFromSearch(); }
            else if (e.KeyCode == Keys.Down && grid.Rows.Count > 0) { e.SuppressKeyPress = true; grid.Focus(); }
        };
        txtQty.KeyDown += (_, e) =>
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
        // الكمية التي لم تُكتب بعد (صفر) تظهر فارغة، وكذلك إجمالي سطرها
        grid.CellFormatting += (_, e) =>
        {
            var col = grid.Columns[e.ColumnIndex].Name;
            if ((col == nameof(CartItem.Quantity) || col == nameof(CartItem.LineTotal)) &&
                e.RowIndex >= 0 && e.RowIndex < cart.Count && cart[e.RowIndex].Quantity == 0)
            {
                e.Value = "";
                e.FormattingApplied = true;
            }
        };
        // قبول الأرقام العربية، والخانة الفارغة = بدون كمية
        grid.CellParsing += (_, e) =>
        {
            if (grid.Columns[e.ColumnIndex].Name != nameof(CartItem.Quantity)) return;
            var s = e.Value?.ToString()?.Trim() ?? "";
            if (s.Length == 0) { e.Value = 0m; e.ParsingApplied = true; }
            else if (Ui.TryParseDecimal(s, out var v)) { e.Value = v; e.ParsingApplied = true; }
        };
        grid.DataError += (_, e) =>
        {
            e.ThrowException = false;
            Ui.Warn("الكمية غير صحيحة. اكتب رقماً مثل 1 أو 2.5");
        };

        // تغيير التصنيف يرجّع الصف إلى "كل الصفوف"، حتى لا يبقى صف الكتب مختاراً مع الكراسات
        // فتظهر قائمة الأصناف فارغة ومعطّلة. والتصنيف الذي ليس في أصنافه صفوف (كراسات، أدوات...)
        // تظهر معه قائمة الصف فارغة ومعطّلة.
        bool resettingGrade = false;
        cmbCategory.SelectedIndexChanged += (_, _) =>
        {
            resettingGrade = true;
            try
            {
                bool gradesHere = cmbCategory.SelectedItem is not Category c ||
                    ProductRepo.Search("", c.Id, includeInactive: false).Any(p => !string.IsNullOrEmpty(p.Grade));
                cmbGrade.Enabled = gradesHere;
                cmbGrade.SelectedIndex = gradesHere ? 0 : -1;
            }
            finally { resettingGrade = false; }
            LoadCategoryProducts();
        };
        cmbGrade.SelectedIndexChanged += (_, _) => { if (!resettingGrade) LoadCategoryProducts(); };
        // اختيار التصنيف أو الصف لا يفتح قائمة الأصناف؛ تفتحها أنت بالسهم أو F7. Enter ينقل المؤشر إليها
        cmbCategory.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; (cmbGrade.Enabled ? cmbGrade : (Control)cmbProduct).Focus(); }
        };
        cmbGrade.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; cmbProduct.Focus(); }
        };
        cmbProduct.TextUpdate += (_, _) => FilterProducts();
        cmbProduct.KeyDown += (_, e) =>
        {
            navigatingProducts = e.KeyCode is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End;
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                QueuePick();
            }
        };
        cmbProduct.KeyUp += (_, _) => navigatingProducts = false;
        // الاختيار بالماوس من القائمة يضيف الصنف مباشرة
        cmbProduct.SelectionChangeCommitted += (_, _) =>
        {
            if (fillingProducts || navigatingProducts) return;
            QueuePick();
        };
        // منع تغيير الصنف بعجلة الماوس بالخطأ
        cmbProduct.MouseWheel += (_, e) =>
        {
            if (!cmbProduct.DroppedDown && e is HandledMouseEventArgs h) h.Handled = true;
        };
        cmbGrade.MouseWheel += (_, e) =>
        {
            if (!cmbGrade.DroppedDown && e is HandledMouseEventArgs h) h.Handled = true;
        };
        cmbCategory.MouseWheel += (_, e) =>
        {
            if (!cmbCategory.DroppedDown && e is HandledMouseEventArgs h) h.Handled = true;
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

        if (!TryReadQty(out var qty)) return;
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
        txtQty.Clear();
        txtSearch.Focus();
    }

    /// <summary>قراءة الكمية المكتوبة؛ إن كان الحقل فارغاً تكون 1.</summary>
    bool TryReadQty(out decimal qty)
    {
        var text = txtQty.Text.Trim();
        if (text.Length == 0) { qty = 1; return true; }
        if (Ui.TryParseDecimal(text, out qty) && qty > 0 && qty <= 100_000) return true;
        Ui.Warn("الكمية غير صحيحة. اكتب رقماً أكبر من صفر مثل 1 أو 2.5");
        txtQty.Focus();
        txtQty.SelectAll();
        return false;
    }

    // ================= الاختيار من التصنيف =================
    sealed class ProductItem
    {
        public readonly Product Product;
        readonly bool showGrade;
        // اسم الصنف فقط (بدون سعر ولا صف). الصف يُضاف فقط لو نفس الاسم ظاهر لأكثر من صف في القائمة
        public ProductItem(Product p, bool showGrade) { Product = p; this.showGrade = showGrade; }
        public override string ToString() => Ui.LatinDigits(showGrade ? Product.DisplayName : Product.Name);
    }

    void LoadCategoryProducts()
    {
        long? catId = cmbCategory.SelectedItem is Category c ? c.Id : null;
        bool all = Equals(cmbCategory.SelectedItem, AllCategories);
        // اختيار الصف وحده (بدون تصنيف) يعرض أصناف هذا الصف من كل التصنيفات
        string grade = cmbGrade.SelectedIndex > 0 ? (string)cmbGrade.SelectedItem : null;
        categoryProducts = catId != null || all || grade != null
            ? ProductRepo.Search("", catId, includeInactive: false, grade)
            : new List<Product>();

        SetProductItems(categoryProducts);
        cmbProduct.Text = "";
        cmbProduct.Enabled = categoryProducts.Count > 0;
    }

    void OpenProductList()
    {
        if (categoryProducts.Count == 0)
        {
            if (cmbCategory.SelectedIndex > 0 || cmbGrade.SelectedIndex > 0)
                Ui.Info(cmbGrade.SelectedIndex > 0 ? "لا توجد أصناف لهذا الصف في التصنيف المختار." : "لا توجد أصناف في هذا التصنيف.");
            return;
        }
        cmbProduct.Focus();
        cmbProduct.DroppedDown = true;
        Cursor.Current = Cursors.Default;
    }

    void SetProductItems(IEnumerable<Product> products)
    {
        fillingProducts = true;
        try
        {
            cmbProduct.BeginUpdate();
            cmbProduct.Items.Clear();
            var dupNames = products.GroupBy(p => Ui.NameKey(p.Name)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
            cmbProduct.Items.AddRange(products.Select(p => (object)new ProductItem(p, dupNames.Contains(Ui.NameKey(p.Name)))).ToArray());
            cmbProduct.EndUpdate();
        }
        finally { fillingProducts = false; }
    }

    static string SearchKey(string s) => Ui.SearchKey(s);

    static bool Matches(Product p, string[] words) =>
        words.All(w => SearchKey(p.DisplayName).Contains(w) || (p.Barcode ?? "").Contains(w));

    void FilterProducts()
    {
        var typed = cmbProduct.Text;
        var words = SearchKey(typed).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = words.Length == 0 ? categoryProducts : categoryProducts.Where(p => Matches(p, words)).ToList();

        SetProductItems(matches);
        fillingProducts = true;
        try
        {
            cmbProduct.DroppedDown = matches.Count > 0;
            cmbProduct.Text = typed;
            cmbProduct.SelectionStart = typed.Length;
            cmbProduct.SelectionLength = 0;
        }
        finally { fillingProducts = false; }
        Cursor.Current = Cursors.Default;
    }

    /// <summary>الاختيار من القائمة بـ Enter يُطلق حدثين معاً (اختيار + ضغط Enter)؛ نضيف الصنف مرة واحدة فقط
    /// حتى لا تُفتح القائمة مرة ثانية وتسحب المؤشر من خانة الكمية.</summary>
    bool pickQueued;
    void QueuePick()
    {
        if (pickQueued) return;
        pickQueued = true;
        BeginInvoke(new Action(() => { pickQueued = false; AddFromCategoryList(); }));
    }

    void AddFromCategoryList()
    {
        if (!cmbProduct.Enabled) return;
        Product product = (cmbProduct.SelectedItem as ProductItem)?.Product;
        if (product == null)
        {
            // لم يُحدَّد صنف: إن كان البحث يطابق صنفاً واحداً فقط نضيفه
            var words = SearchKey(cmbProduct.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                // لا نفتح القائمة أثناء كتابة الكمية في الفاتورة
                if (grid.IsCurrentCellInEditMode) return;
                cmbProduct.DroppedDown = true; Cursor.Current = Cursors.Default; return;
            }
            var matches = categoryProducts.Where(p => Matches(p, words)).ToList();
            if (matches.Count == 1) product = matches[0];
            else
            {
                Ui.Warn(matches.Count == 0 ? "لا يوجد صنف مطابق في هذا التصنيف." : "اختر الصنف من القائمة.");
                cmbProduct.Focus();
                if (matches.Count > 0) { cmbProduct.DroppedDown = true; Cursor.Current = Cursors.Default; }
                return;
            }
        }

        // تجهيز القائمة لاختيار صنف آخر من نفس التصنيف
        if (cmbProduct.DroppedDown) cmbProduct.DroppedDown = false;
        SetProductItems(categoryProducts);
        cmbProduct.Text = "";

        // الصنف يظهر في الفاتورة بسعره وخانة الكمية فارغة، والمؤشر فيها لتكتب الكمية بنفسك
        AddProduct(product, 0);
        int row = cart.ToList().FindIndex(i => i.ProductId == product.Id);
        if (row < 0) { cmbProduct.Focus(); return; }
        returnToPicker = true;
        grid.Focus();
        grid.CurrentCell = grid.Rows[row].Cells[nameof(CartItem.Quantity)];
        grid.BeginEdit(true);
    }

    /// <summary>بعد كتابة الكمية لصنف من القائمة يرجع المؤشر لقائمة الأصناف.</summary>
    bool returnToPicker;

    void AddProduct(Product p, decimal qty)
    {
        if (p.IsExpired && !Ui.Confirm($"تنبيه: انتهت صلاحية \"{p.DisplayName}\" بتاريخ {p.ExpiryDate.Value.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)}.\nهل تريد بيعه رغم ذلك؟"))
            return;

        var item = cart.FirstOrDefault(i => i.ProductId == p.Id);
        var newQty = (item?.Quantity ?? 0) + qty;
        if (qty > 0 && newQty > p.Quantity &&
            !Ui.Confirm($"الكمية المتاحة في المخزون من \"{p.DisplayName}\": {Ui.Qty(p.Quantity)}\nوالمطلوب: {Ui.Qty(newQty)}\n\nهل تريد المتابعة؟"))
            return;

        if (item == null)
        {
            item = new CartItem
            {
                ProductId = p.Id,
                Barcode = p.Barcode,
                Name = p.DisplayName,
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
        bool back = returnToPicker;
        returnToPicker = false;
        if (item.Quantity < 0)
        {
            Ui.Warn("الكمية يجب أن تكون أكبر من صفر. لحذف الصنف استخدم زر \"حذف الصنف\".");
            item.Quantity = 0;
        }
        else if (item.Quantity > item.Stock)
        {
            Ui.Warn($"تنبيه: الكمية المتاحة في المخزون من \"{item.Name}\" هي {Ui.Qty(item.Stock)} فقط.");
        }
        // الكمية الفارغة (صفر) تبقى فارغة، ولا تكتمل الفاتورة حتى تُكتب
        cart.ResetItem(rowIndex);
        Recalc();
        // الصنف من قائمة التصنيف: بعد الكمية نرجع لاختيار الصنف التالي
        if (back && item.Quantity > 0) BeginInvoke(new Action(() => cmbProduct.Focus()));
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
        int noQty = cart.ToList().FindIndex(i => i.Quantity <= 0);
        if (noQty >= 0)
        {
            Ui.Warn($"اكتب الكمية للصنف \"{cart[noQty].Name}\" أولاً، أو احذفه من الفاتورة.");
            grid.Focus();
            grid.CurrentCell = grid.Rows[noQty].Cells[nameof(CartItem.Quantity)];
            grid.BeginEdit(true);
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

        // يسأل دائماً قبل الطباعة
        if (Ui.Confirm(msg + "\n\nهل تريد طباعة الفاتورة؟", defaultYes: true))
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
        txtQty.Clear();
        Recalc();
        txtSearch.Clear();
        // تحديث الكميات المتاحة في قائمة التصنيف بعد البيع
        if (cmbCategory.SelectedIndex > 0 || cmbGrade.SelectedIndex > 0) LoadCategoryProducts();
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
            case Keys.F6:
                cmbCategory.Focus();
                cmbCategory.DroppedDown = true;
                return true;
            case Keys.F7:
                if (cmbProduct.Enabled) OpenProductList();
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
        Ui.Col(grid, nameof(Product.Grade), "الصف", 200);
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
