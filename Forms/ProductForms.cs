namespace DokkanPOS.Forms;

public class ProductsForm : Form
{
    readonly TextBox txtSearch;
    readonly ComboBox cmbCategory;
    readonly ComboBox cmbGrade;
    readonly CheckBox chkInactive;
    readonly DataGridView grid;
    readonly Label lblCount;
    readonly Button btnToggle;

    public ProductsForm()
    {
        Ui.Setup(this, "الأصناف والمخزون", 1150, 660, dialog: false);
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        txtSearch = new TextBox { Width = 320, Margin = new Padding(4, 6, 4, 4) };
        cmbCategory = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Margin = new Padding(4, 6, 4, 4) };
        cmbGrade = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Margin = new Padding(4, 6, 4, 4), MaxDropDownItems = 17 };
        cmbGrade.Items.Add(Grades.AllGrades);
        cmbGrade.Items.Add(Grades.NoGrade);
        cmbGrade.Items.AddRange(Grades.All);
        cmbGrade.SelectedIndex = 0;
        chkInactive = new CheckBox { Text = "عرض الأصناف المعطلة", AutoSize = true, Margin = new Padding(16, 9, 4, 4) };
        filters.Controls.AddRange(new Control[]
        {
            Ui.Label("بحث بالاسم أو الباركود:"), txtSearch,
            Ui.Label("التصنيف:"), cmbCategory,
            Ui.Label("الصف:"), cmbGrade,
            chkInactive,
        });

        grid = Ui.Grid();
        Ui.Col(grid, nameof(Product.Barcode), "الباركود", 120);
        Ui.Col(grid, nameof(Product.Name), "اسم الصنف", 240);
        Ui.Col(grid, nameof(Product.Grade), "الصف", 200);
        Ui.Col(grid, nameof(Product.CategoryName), "التصنيف", 110);
        Ui.Col(grid, nameof(Product.BuyPrice), "سعر الشراء", 90, "N2");
        Ui.Col(grid, nameof(Product.SellPrice), "سعر البيع", 90, "N2");
        Ui.Col(grid, nameof(Product.Quantity), "الكمية", 80, "0.###");
        Ui.Col(grid, nameof(Product.MinQuantity), "حد الطلب", 80, "0.###");
        Ui.Col(grid, nameof(Product.ExpiryDate), "الصلاحية", 100, "yyyy/MM/dd");
        Ui.Col(grid, nameof(Product.StatusText), "الحالة", 100);
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditSelected(); };
        grid.RowPrePaint += (_, e) =>
        {
            if (grid.Rows[e.RowIndex].DataBoundItem is not Product p) return;
            var style = grid.Rows[e.RowIndex].DefaultCellStyle;
            style.ForeColor = p.IsActive ? Color.Black : Color.DarkGray;
            style.BackColor = !p.IsActive ? Color.Empty : p.IsExpired ? Ui.ExpiredBack : p.IsLowStock ? Ui.LowStockBack : Color.Empty;
        };
        grid.SelectionChanged += (_, _) => UpdateToggleText();

        lblCount = new Label { AutoSize = true, ForeColor = Ui.Gray, Margin = new Padding(6) };

        btnToggle = Ui.Button("تعطيل الصنف", Ui.Warning, (_, _) => ToggleSelected(), 150);
        var buttons = Ui.ButtonBar(
            Ui.Button("صنف جديد", Ui.Success, (_, _) => AddNew()),
            Ui.Button("تعديل", Ui.Primary, (_, _) => EditSelected()),
            btnToggle,
            Ui.Button("التصنيفات", Ui.Teal, (_, _) => { using var f = new CategoriesForm(); f.ShowDialog(this); LoadCategories(); LoadData(); }),
            Ui.Button("تصدير Excel", Ui.Purple, (_, _) => Ui.ExportCsv(grid, "الأصناف", this)),
            Ui.Button("إغلاق", Ui.Gray, (_, _) => Close()));

        root.Controls.Add(filters, 0, 0);
        root.Controls.Add(grid, 0, 1);
        root.Controls.Add(lblCount, 0, 2);
        root.Controls.Add(buttons, 0, 3);
        Controls.Add(root);

        LoadCategories();
        txtSearch.TextChanged += (_, _) => LoadData();
        cmbCategory.SelectedIndexChanged += (_, _) => LoadData();
        cmbGrade.SelectedIndexChanged += (_, _) => LoadData();
        chkInactive.CheckedChanged += (_, _) => LoadData();
        LoadData();

        Shown += (_, _) => txtSearch.Focus();
    }

    void LoadCategories()
    {
        var selected = (cmbCategory.SelectedItem as Category)?.Id ?? 0;
        cmbCategory.Items.Clear();
        cmbCategory.Items.Add(new Category { Id = 0, Name = "الكل" });
        foreach (var c in CategoryRepo.GetAll()) cmbCategory.Items.Add(c);
        cmbCategory.SelectedItem = cmbCategory.Items.Cast<Category>().FirstOrDefault(c => c.Id == selected) ?? cmbCategory.Items[0];
    }

    void LoadData()
    {
        var catId = (cmbCategory.SelectedItem as Category)?.Id ?? 0;
        var grade = cmbGrade.SelectedIndex > 0 ? (string)cmbGrade.SelectedItem : null;
        var list = ProductRepo.Search(Ui.NormalizeDigits(txtSearch.Text), catId == 0 ? null : catId, chkInactive.Checked, grade);
        grid.DataSource = list;
        int low = list.Count(p => p.IsActive && p.IsLowStock);
        int expired = list.Count(p => p.IsActive && p.IsExpired);
        lblCount.Text = $"عدد الأصناف: {list.Count}     |     ناقص في المخزون: {low} (باللون الأحمر)     |     منتهي الصلاحية: {expired} (باللون البرتقالي)";
        UpdateToggleText();
    }

    Product Current => grid.CurrentRow?.DataBoundItem as Product;

    void UpdateToggleText()
    {
        var p = Current;
        btnToggle.Text = p != null && !p.IsActive ? "تفعيل الصنف" : "تعطيل الصنف";
    }

    void AddNew()
    {
        using var f = new ProductEditForm(null);
        f.ShowDialog(this);
        if (f.AddedCount > 0) LoadData();
    }

    void EditSelected()
    {
        var p = Current;
        if (p == null) { Ui.Warn("اختر صنفاً أولاً."); return; }
        using var f = new ProductEditForm(ProductRepo.GetById(p.Id));
        if (f.ShowDialog(this) == DialogResult.OK) LoadData();
    }

    void ToggleSelected()
    {
        var p = Current;
        if (p == null) { Ui.Warn("اختر صنفاً أولاً."); return; }
        if (p.IsActive && !Ui.Confirm($"تعطيل الصنف \"{p.DisplayName}\"؟\nلن يظهر في شاشة البيع، وتبقى فواتيره القديمة كما هي.")) return;
        ProductRepo.SetActive(p.Id, !p.IsActive);
        LoadData();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Insert || keyData == (Keys.Control | Keys.N)) { AddNew(); return true; }
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

public class ProductEditForm : DialogBase
{
    Product product;
    readonly TextBox txtBarcode;
    readonly TextBox txtName;
    readonly ComboBox cmbCategory;
    readonly ComboBox cmbGrade;              // عند التعديل: صف واحد
    readonly List<CheckBox> gradeChecks = new(); // عند الإضافة: صف أو أكثر
    readonly NumericUpDown numBuy;
    readonly NumericUpDown numSell;
    readonly NumericUpDown numQty;
    readonly NumericUpDown numMin;
    readonly CheckBox chkExpiry;
    readonly DateTimePicker dtpExpiry;
    readonly CheckBox chkActive;

    public ProductEditForm(Product existing) : base(existing == null ? "صنف جديد" : "تعديل صنف", existing == null ? 760 : 600, existing == null ? 690 : 570)
    {
        product = existing ?? new Product { IsActive = true };

        var barcodeRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Height = 40 };
        barcodeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barcodeRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        txtBarcode = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 4, 0), RightToLeft = RightToLeft.No };
        barcodeRow.Controls.Add(txtBarcode, 0, 0);
        barcodeRow.Controls.Add(Ui.Button("توليد باركود", Ui.Teal, (_, _) => txtBarcode.Text = ProductRepo.GenerateBarcode(), 130, 34), 1, 0);
        Ui.Field(Body, "الباركود", barcodeRow);

        txtName = Ui.Field(Body, "اسم الصنف *", new TextBox());
        cmbCategory = Ui.Field(Body, "التصنيف", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        cmbCategory.Items.Add(new Category { Id = 0, Name = "بدون تصنيف" });
        foreach (var c in CategoryRepo.GetAll()) cmbCategory.Items.Add(c);
        if (existing == null)
        {
            // إضافة: علّم صفاً أو أكثر فيُنشأ صنف مستقل لكل صف (بدون تعليم = صنف بدون صف)
            // صف لكل مرحلة: مربع المرحلة يعلّم كل صفوفها
            var box = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
            foreach (var stage in Grades.Stages)
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
                var all = new CheckBox { Text = stage.Name, AutoSize = true, Font = Ui.BoldFont, MinimumSize = new Size(92, 0), Margin = new Padding(0, 0, 2, 0) };
                var mine = new List<CheckBox>();
                foreach (var gr in stage.Grades)
                {
                    var cb = new CheckBox { Text = Grades.Short(gr), Tag = gr, AutoSize = true, Margin = new Padding(0, 0, 1, 0) };
                    mine.Add(cb);
                    gradeChecks.Add(cb);
                }
                all.Click += (_, _) => mine.ForEach(c => c.Checked = all.Checked);
                row.Controls.Add(all);
                row.Controls.AddRange(mine.ToArray());
                box.Controls.Add(row);
            }
            var clear = new LinkLabel { Text = "إلغاء تعليم الكل", AutoSize = true, Margin = new Padding(0, 3, 0, 0) };
            clear.LinkClicked += (_, _) =>
            {
                gradeChecks.ForEach(c => c.Checked = false);
                foreach (Control row in box.Controls)
                    foreach (var c in row.Controls.OfType<CheckBox>()) c.Checked = false;
            };
            box.Controls.Add(clear);
            Ui.Field(Body, "الصفوف الدراسية\n(صف أو أكثر)", box);
        }
        else
        {
            cmbGrade = Ui.Field(Body, "الصف الدراسي", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 16 });
            cmbGrade.Items.Add(Grades.NoGrade);
            cmbGrade.Items.AddRange(Grades.All);
            // صف قديم غير موجود في القائمة يبقى كما هو
            if (Grades.Clean(product.Grade) is { } g && !Grades.All.Contains(g)) cmbGrade.Items.Add(g);
        }

        numBuy =Ui.Field(Body, "سعر الشراء (ج.م)", Ui.Number());
        numSell = Ui.Field(Body, "سعر البيع (ج.م) *", Ui.Number());
        numQty = Ui.Field(Body, "الكمية في المخزون", Ui.Number(10_000_000, 3));
        numQty.Minimum = -10_000_000;
        numMin = Ui.Field(Body, "حد الطلب (تنبيه النقص)", Ui.Number(10_000_000, 3));

        var expiryRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        chkExpiry = new CheckBox { Text = "له تاريخ صلاحية", AutoSize = true, Margin = new Padding(0, 8, 12, 0) };
        dtpExpiry = Ui.DatePicker(DateTime.Today.AddMonths(6));
        expiryRow.Controls.Add(chkExpiry);
        expiryRow.Controls.Add(dtpExpiry);
        Ui.Field(Body, "الصلاحية", expiryRow);
        chkExpiry.CheckedChanged += (_, _) => dtpExpiry.Enabled = chkExpiry.Checked;

        chkActive = Ui.Field(Body, "الحالة", new CheckBox { Text = "الصنف مفعل ويظهر في البيع", AutoSize = true });
        Ui.Note(Body, existing == null
            ? "الباركود يُولَّد تلقائياً، ويمكن مسح الباركود المطبوع بالقارئ بدلاً منه. عند تعليم أكثر من صف يأخذ أول صف الباركود المكتوب، وكل صف بعده باركوداً تلقائياً."
            : "تلميح: ضع المؤشر في خانة الباركود ثم امسح الصنف بقارئ الباركود.", Ui.Gray);

        // تعبئة البيانات (الصنف الجديد يأخذ باركود تلقائي)
        txtBarcode.Text = existing == null ? ProductRepo.GenerateBarcode() : product.Barcode ?? "";
        // الباركود محدد بالكامل عند دخول الخانة، فمسح القارئ يستبدله بدل أن يُضاف إليه
        txtBarcode.Enter += (_, _) => BeginInvoke(new Action(txtBarcode.SelectAll));
        txtName.Text = product.Name ?? "";
        cmbCategory.SelectedItem = cmbCategory.Items.Cast<Category>().FirstOrDefault(c => c.Id == (product.CategoryId ?? 0)) ?? cmbCategory.Items[0];
        if (cmbGrade != null) cmbGrade.SelectedItem = Grades.Clean(product.Grade) ?? Grades.NoGrade;
        numBuy.Value = Clamp(numBuy, product.BuyPrice);
        numSell.Value = Clamp(numSell, product.SellPrice);
        numQty.Value = Clamp(numQty, product.Quantity);
        numMin.Value = Clamp(numMin, product.MinQuantity);
        chkExpiry.Checked = product.ExpiryDate.HasValue;
        if (product.ExpiryDate.HasValue) dtpExpiry.Value = product.ExpiryDate.Value;
        dtpExpiry.Enabled = chkExpiry.Checked;
        chkActive.Checked = product.IsActive;

        // قارئ الباركود يرسل Enter بعد الرقم: ننتقل لخانة الاسم بدل حفظ النافذة
        txtBarcode.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; txtName.Focus(); }
        };
        Shown += (_, _) =>
        {
            var first = existing == null ? txtBarcode : txtName;
            first.Focus();
            first.SelectAll();
        };
        if (existing == null) CancelBtn.Text = "إغلاق";
    }

    static decimal Clamp(NumericUpDown n, decimal v) => Math.Max(n.Minimum, Math.Min(n.Maximum, v));

    protected override void OnOk()
    {
        var barcode = Ui.NormalizeDigits(txtBarcode.Text.Trim());
        var name = txtName.Text.Trim();

        if (name.Length == 0)
        {
            Ui.Warn("من فضلك أدخل اسم الصنف.");
            txtName.Focus();
            return;
        }
        if (barcode.Length > 0 && ProductRepo.BarcodeExists(barcode, product.Id))
        {
            Ui.Warn("هذا الباركود مستخدم لصنف آخر.");
            txtBarcode.Focus();
            return;
        }
        if (numSell.Value == 0 && !Ui.Confirm("سعر البيع صفر. هل تريد المتابعة؟")) return;
        if (numSell.Value < numBuy.Value && !Ui.Confirm("سعر البيع أقل من سعر الشراء (ستبيع بخسارة). هل تريد المتابعة؟")) return;

        var catId = (cmbCategory.SelectedItem as Category)?.Id ?? 0;
        void Fill(Product p, string grade, string code)
        {
            p.Barcode = string.IsNullOrEmpty(code) ? null : code;
            p.Name = name;
            p.CategoryId = catId == 0 ? null : catId;
            p.Grade = grade;
            p.BuyPrice = numBuy.Value;
            p.SellPrice = numSell.Value;
            p.Quantity = numQty.Value;
            p.MinQuantity = numMin.Value;
            p.ExpiryDate = chkExpiry.Checked ? dtpExpiry.Value.Date : null;
            p.IsActive = chkActive.Checked;
        }

        if (product.Id != 0)
        {
            Fill(product, cmbGrade.SelectedIndex > 0 ? (string)cmbGrade.SelectedItem : null, barcode);
            try { ProductRepo.Update(product); }
            catch (SqliteException ex) { Ui.Error("تعذر حفظ الصنف:\n" + ex.Message); return; }
            base.OnOk();
            return;
        }

        // صنف جديد: صنف مستقل لكل صف معلَّم (أول صف يأخذ الباركود المكتوب، والباقي باركود تلقائي)
        var grades = gradeChecks.Where(c => c.Checked).Select(c => (string)c.Tag).ToList();
        if (grades.Count == 0) grades.Add(null);
        var existingKeys = ProductRepo.Search(name, null, includeInactive: true).Select(p => Grades.Key(p.Name, p.Grade)).ToHashSet();
        var skipped = grades.Where(g => existingKeys.Contains(Grades.Key(name, g))).ToList();
        var todo = grades.Except(skipped).ToList();
        if (todo.Count == 0)
        {
            Ui.Warn(grades.Count == 1 && grades[0] == null
                ? $"الصنف \"{name}\" موجود بالفعل."
                : $"الصنف \"{name}\" موجود بالفعل لكل الصفوف المعلَّمة.");
            return;
        }
        if (skipped.Count > 0 && !Ui.Confirm($"\"{name}\" موجود بالفعل لـ: {string.Join("، ", skipped)}.\nسيُضاف للصفوف الأخرى فقط. هل تريد المتابعة؟"))
            return;

        var added = new List<Product>();
        try
        {
            for (int i = 0; i < todo.Count; i++)
            {
                var p = new Product();
                Fill(p, todo[i], i == 0 ? barcode : ProductRepo.GenerateBarcode());
                ProductRepo.Insert(p);
                added.Add(p);
            }
        }
        catch (SqliteException ex)
        {
            Ui.Error("تعذر حفظ الصنف:\n" + ex.Message);
            if (added.Count == 0) return;
        }

        // النافذة تبقى مفتوحة لصنف آخر (نفس التصنيف والصفوف) حتى الضغط على "إغلاق"
        AddedCount += added.Count;
        Text = $"صنف جديد  —  تمت إضافة {AddedCount} صنف (آخرها: {name}" + (added.Count > 1 ? $" لـ {added.Count} صفوف)" : added[0].Grade != null ? $" - {added[0].Grade})" : ")");
        product = new Product { IsActive = true };
        txtBarcode.Text = ProductRepo.GenerateBarcode();
        txtName.Clear();
        numBuy.Value = 0;
        numSell.Value = 0;
        numQty.Value = 0;
        numMin.Value = 0;
        chkExpiry.Checked = false;
        chkActive.Checked = true;
        txtBarcode.Focus();
        txtBarcode.SelectAll();
    }

    /// <summary>عدد الأصناف التي أُضيفت من هذه النافذة (لتحديث القائمة بعد إغلاقها).</summary>
    public int AddedCount { get; private set; }
}

public class CategoriesForm : Form
{
    readonly ListBox list;

    public CategoriesForm()
    {
        Ui.Setup(this, "التصنيفات", 460, 460);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(10) };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        list = new ListBox { Dock = DockStyle.Fill, Font = Ui.BigFont, IntegralHeight = false };
        list.DoubleClick += (_, _) => Rename();

        root.Controls.Add(list, 0, 0);
        root.Controls.Add(Ui.ButtonBar(
            Ui.Button("إضافة", Ui.Success, (_, _) => Add(), 100),
            Ui.Button("تعديل", Ui.Primary, (_, _) => Rename(), 100),
            Ui.Button("حذف", Ui.Danger, (_, _) => Delete(), 100),
            Ui.Button("إغلاق", Ui.Gray, (_, _) => Close(), 100)), 0, 1);
        Controls.Add(root);
        LoadData();
    }

    void LoadData()
    {
        list.Items.Clear();
        foreach (var c in CategoryRepo.GetAll()) list.Items.Add(c);
    }

    void Add()
    {
        var name = PromptForm.Ask(this, "تصنيف جديد", "اسم التصنيف");
        if (name == null) return;
        if (CategoryRepo.Exists(name, 0)) { Ui.Warn("هذا التصنيف موجود بالفعل."); return; }
        CategoryRepo.Insert(name);
        LoadData();
    }

    void Rename()
    {
        if (list.SelectedItem is not Category c) { Ui.Warn("اختر تصنيفاً أولاً."); return; }
        var name = PromptForm.Ask(this, "تعديل التصنيف", "اسم التصنيف", c.Name);
        if (name == null || name == c.Name) return;
        if (CategoryRepo.Exists(name, c.Id)) { Ui.Warn("هذا التصنيف موجود بالفعل."); return; }
        CategoryRepo.Rename(c.Id, name);
        LoadData();
    }

    void Delete()
    {
        if (list.SelectedItem is not Category c) { Ui.Warn("اختر تصنيفاً أولاً."); return; }
        if (!Ui.Confirm($"حذف التصنيف \"{c.Name}\"؟")) return;
        if (!CategoryRepo.Delete(c.Id)) Ui.Warn("لا يمكن حذف هذا التصنيف لأن عليه أصنافاً. انقل الأصناف لتصنيف آخر أولاً.");
        LoadData();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
