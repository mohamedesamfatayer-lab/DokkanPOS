namespace DokkanPOS.Forms;

/// <summary>تسجيل المصروفات (إيجار، كهرباء، مرتبات...) لخصمها من الربح.</summary>
public class ExpensesForm : Form
{
    readonly DateTimePicker dtpFrom;
    readonly DateTimePicker dtpTo;
    readonly ComboBox cmbCategory;
    readonly DataGridView grid;
    readonly Label lblSummary;

    const string AllCategories = "الكل";

    public ExpensesForm()
    {
        Ui.Setup(this, "المصروفات", 1050, 620, dialog: false);
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        dtpFrom = Ui.DatePicker(monthStart);
        dtpTo = Ui.DatePicker(DateTime.Today);
        cmbCategory = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180, Margin = new Padding(4, 6, 4, 4) };
        FillCategories();

        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        filters.Controls.AddRange(new Control[]
        {
            Ui.Label("من:"), dtpFrom, Ui.Label("إلى:"), dtpTo, Ui.Label("النوع:"), cmbCategory,
            Ui.Button("عرض", Ui.Primary, (_, _) => LoadData(), 90, 36),
            Ui.Button("اليوم", Ui.Teal, (_, _) => SetRange(DateTime.Today, DateTime.Today), 90, 36),
            Ui.Button("هذا الشهر", Ui.Teal, (_, _) => SetRange(monthStart, DateTime.Today), 110, 36),
        });

        grid = Ui.Grid();
        Ui.Col(grid, nameof(Expense.DateText), "التاريخ", 90);
        Ui.Col(grid, nameof(Expense.Category), "نوع المصروف", 140);
        Ui.Col(grid, nameof(Expense.Amount), "المبلغ", 90, "N2");
        Ui.Col(grid, nameof(Expense.Notes), "ملاحظات", 220);
        Ui.Col(grid, nameof(Expense.UserName), "سجّله", 110);
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditSelected(); };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) { e.Handled = true; DeleteSelected(); }
            else if (e.KeyCode == Keys.Enter) { e.Handled = true; EditSelected(); }
        };

        lblSummary = new Label { AutoSize = true, Font = Ui.BoldFont, Margin = new Padding(6) };

        root.Controls.Add(filters, 0, 0);
        root.Controls.Add(grid, 0, 1);
        root.Controls.Add(lblSummary, 0, 2);
        root.Controls.Add(Ui.ButtonBar(
            Ui.Button("مصروف جديد (Ins)", Ui.Success, (_, _) => AddNew(), 170),
            Ui.Button("تعديل", Ui.Primary, (_, _) => EditSelected()),
            Ui.Button("حذف", Ui.Danger, (_, _) => DeleteSelected()),
            Ui.Button("تصدير Excel", Ui.Purple, (_, _) => Ui.ExportCsv(grid, $"المصروفات {dtpFrom.Value:yyyy-MM-dd} إلى {dtpTo.Value:yyyy-MM-dd}", this)),
            Ui.Button("إغلاق", Ui.Gray, (_, _) => Close())), 0, 3);
        Controls.Add(root);

        LoadData();
    }

    void FillCategories()
    {
        var current = cmbCategory.SelectedItem as string;
        cmbCategory.Items.Clear();
        cmbCategory.Items.Add(AllCategories);
        foreach (var c in ExpenseRepo.Categories()) cmbCategory.Items.Add(c);
        cmbCategory.SelectedItem = current != null && cmbCategory.Items.Contains(current) ? current : AllCategories;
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

        var category = cmbCategory.SelectedItem as string;
        var list = ExpenseRepo.List(from, to, category == AllCategories ? null : category);
        grid.DataSource = list;

        var total = list.Sum(e => e.Amount);
        var text = $"عدد المصروفات: {list.Count}      إجمالي المصروفات: {Ui.Money(total)}";

        // لمن يملك صلاحية التقارير: نعرض الربح بعد المصروفات لنفس الفترة
        if (Session.Has(Perm.ViewReports) && category == AllCategories)
        {
            var s = ReportRepo.Summary(from, to);
            text += $"      |      ربح المبيعات: {Ui.Money(s.Profit)}      صافي الربح بعد المصروفات: {Ui.Money(s.NetProfit)}";
            lblSummary.ForeColor = s.NetProfit >= 0 ? Ui.Success : Ui.Danger;
        }
        else lblSummary.ForeColor = Color.Black;
        lblSummary.Text = text;
    }

    Expense Selected => grid.CurrentRow?.DataBoundItem as Expense;

    void AddNew()
    {
        using var f = new ExpenseEditForm(null);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        AfterChange();
    }

    void EditSelected()
    {
        var e = Selected;
        if (e == null) { Ui.Warn("اختر مصروفاً أولاً."); return; }
        using var f = new ExpenseEditForm(e);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        AfterChange();
    }

    void DeleteSelected()
    {
        var e = Selected;
        if (e == null) { Ui.Warn("اختر مصروفاً أولاً."); return; }
        if (!Ui.Confirm($"حذف المصروف \"{e.Category}\" بمبلغ {Ui.Money(e.Amount)} بتاريخ {e.DateText}؟")) return;
        ExpenseRepo.Delete(e.Id);
        AfterChange();
    }

    void AfterChange()
    {
        FillCategories();
        LoadData();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        if (keyData == Keys.Insert) { AddNew(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

public class ExpenseEditForm : DialogBase
{
    readonly Expense expense;
    readonly DateTimePicker dtpDate;
    readonly ComboBox cmbCategory;
    readonly NumericUpDown numAmount;
    readonly TextBox txtNotes;

    public ExpenseEditForm(Expense existing) : base(existing == null ? "مصروف جديد" : "تعديل مصروف", 520, 330)
    {
        expense = existing ?? new Expense { Date = DateTime.Today, UserId = Session.CurrentUser.Id };

        dtpDate = Ui.Field(Body, "التاريخ", Ui.DatePicker(expense.Date));
        cmbCategory = Ui.Field(Body, "نوع المصروف", new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            AutoCompleteMode = AutoCompleteMode.SuggestAppend,
            AutoCompleteSource = AutoCompleteSource.ListItems,
            MaxDropDownItems = 15,
        });
        foreach (var c in ExpenseRepo.Categories()) cmbCategory.Items.Add(c);
        cmbCategory.Text = expense.Category ?? "";
        numAmount = Ui.Field(Body, "المبلغ (ج.م)", Ui.Number());
        numAmount.Value = Math.Min(numAmount.Maximum, expense.Amount);
        txtNotes = Ui.Field(Body, "ملاحظات (اختياري)", new TextBox { Text = expense.Notes ?? "" });
        Ui.Note(Body, "اختر النوع من القائمة أو اكتب نوعاً جديداً.", Ui.Gray);

        Shown += (_, _) => { if (existing == null) cmbCategory.Focus(); else numAmount.Focus(); };
    }

    protected override void OnOk()
    {
        var category = cmbCategory.Text.Trim();
        if (category.Length == 0)
        {
            Ui.Warn("اختر نوع المصروف أو اكتبه.");
            cmbCategory.Focus();
            return;
        }
        if (numAmount.Value <= 0)
        {
            Ui.Warn("المبلغ يجب أن يكون أكبر من صفر.");
            numAmount.Focus();
            return;
        }
        if (dtpDate.Value.Date > DateTime.Today && !Ui.Confirm("تاريخ المصروف في المستقبل. هل أنت متأكد؟"))
            return;

        expense.Date = dtpDate.Value.Date;
        expense.Category = category;
        expense.Amount = numAmount.Value;
        expense.Notes = txtNotes.Text;
        try
        {
            if (expense.Id == 0) ExpenseRepo.Insert(expense);
            else ExpenseRepo.Update(expense);
        }
        catch (Exception ex)
        {
            Ui.Error("تعذر حفظ المصروف:\n" + ex.Message);
            return;
        }
        base.OnOk();
    }
}
