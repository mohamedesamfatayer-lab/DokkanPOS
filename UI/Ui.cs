using System.Text;

namespace DokkanPOS.UI;

/// <summary>ألوان وخطوط ودوال مساعدة لبناء الواجهة العربية (من اليمين لليسار).</summary>
public static class Ui
{
    public const string AppName = "دكّان POS";
    public const string Currency = "ج.م";

    public static readonly Font BaseFont = new("Segoe UI", 11F);
    public static readonly Font BoldFont = new("Segoe UI", 11F, FontStyle.Bold);
    public static readonly Font TitleFont = new("Segoe UI", 18F, FontStyle.Bold);
    public static readonly Font TileFont = new("Segoe UI", 15F, FontStyle.Bold);
    public static readonly Font BigFont = new("Segoe UI", 14F, FontStyle.Bold);
    /// <summary>خانات الإدخال وجدول البيع في شاشة نقطة البيع.</summary>
    public static readonly Font InputFont = new("Segoe UI", 12F);
    /// <summary>القوائم المنسدلة في شاشة البيع (التصنيف والصف والصنف).</summary>
    public static readonly Font ListFont = new("Arial", 14F);
    public static readonly Font TotalFont = new("Segoe UI", 30F, FontStyle.Bold);

    public static readonly Color Primary = Color.FromArgb(21, 101, 192);
    public static readonly Color Success = Color.FromArgb(46, 125, 50);
    public static readonly Color Danger = Color.FromArgb(198, 40, 40);
    public static readonly Color Warning = Color.FromArgb(220, 110, 0);
    public static readonly Color Purple = Color.FromArgb(106, 27, 154);
    public static readonly Color Teal = Color.FromArgb(0, 121, 107);
    public static readonly Color Gray = Color.FromArgb(96, 104, 112);
    public static readonly Color Dark = Color.FromArgb(33, 47, 61);
    public static readonly Color Background = Color.FromArgb(244, 246, 249);
    public static readonly Color LowStockBack = Color.FromArgb(255, 228, 228);
    public static readonly Color ExpiredBack = Color.FromArgb(255, 236, 204);

    public static string Money(decimal v) => v.ToString("N2", CultureInfo.InvariantCulture) + " " + Currency;
    public static string Qty(decimal v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    // ===== النوافذ =====
    public static void Setup(Form f, string title, int width, int height, bool dialog = true)
    {
        f.Text = title;
        f.Font = BaseFont;
        f.RightToLeft = RightToLeft.Yes;
        f.RightToLeftLayout = true;
        f.ClientSize = new Size(width, height);
        f.BackColor = Background;
        f.KeyPreview = true;
        f.StartPosition = FormStartPosition.CenterParent;
        if (dialog)
        {
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false;
            f.MinimizeBox = false;
            f.ShowInTaskbar = false;
        }
        else
        {
            f.MinimumSize = new Size(Math.Min(width, 900), Math.Min(height, 560));
        }
        // الأرقام تظهر بالإنجليزية (1 2 3) في كل عناصر النافذة
        f.Load += (_, _) => LatinDigitsIn(f);
        f.TextChanged += (_, _) => FixText(f);
    }

    // ===== الأرقام الإنجليزية =====
    // ويندوز يرسم الأرقام بالشكل العربي (١٢٣) إذا جاءت بعد كلام عربي أو في خانة من اليمين لليسار.
    // علامة الاتجاه LRM قبل كل رقم تجعلها تُرسم بالإنجليزية (123) دون تغيير ترتيب الكلام.
    const char Lrm = '\u200E';

    /// <summary>يحوّل الأرقام العربية إلى إنجليزية ويضع علامة LRM قبل كل رقم حتى يُرسم بالإنجليزية.</summary>
    public static string LatinDigits(string s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        s = NormalizeDigits(s);
        if (!s.Any(char.IsAsciiDigit)) return s;
        var sb = new StringBuilder(s.Length + 8);
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (char.IsAsciiDigit(ch) && (i == 0 || !(char.IsAsciiDigit(s[i - 1]) || s[i - 1] is Lrm or '.' or ',' or ':' or '/')))
                sb.Append(Lrm);
            sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>يزيل علامات الاتجاه (للتصدير إلى Excel).</summary>
    public static string StripMarks(string s) => (s ?? "").Replace(Lrm.ToString(), "");

    static void FixText(Control c)
    {
        var fixedText = LatinDigits(c.Text);
        if (fixedText != c.Text) c.Text = fixedText;
    }

    /// <summary>يطبّق الأرقام الإنجليزية على عناصر النافذة الآن وعلى ما يُضاف أو يتغيّر لاحقاً.</summary>
    static void LatinDigitsIn(Control root)
    {
        foreach (Control c in root.Controls) Hook(c);
        root.ControlAdded += (_, e) => Hook(e.Control);
    }

    static void Hook(Control c)
    {
        switch (c)
        {
            case System.Windows.Forms.Label or ButtonBase or GroupBox or TabPage:
                FixText(c);
                c.TextChanged += (_, _) => FixText(c);
                break;
            // خانات الأرقام والتواريخ تُكتب من اليسار لليمين فتظهر أرقامها بالإنجليزية
            case NumericUpDown or DateTimePicker:
                c.RightToLeft = RightToLeft.No;
                if (c is NumericUpDown n) n.TextAlign = HorizontalAlignment.Right;
                break;
            case DataGridView g:
                HookGrid(g);
                break;
        }
        if (c is not (DataGridView or NumericUpDown or DateTimePicker or ComboBox or TextBoxBase)) LatinDigitsIn(c);
    }

    static readonly HashSet<DataGridView> hookedGrids = new();

    static void HookGrid(DataGridView g)
    {
        if (!hookedGrids.Add(g)) return;
        g.Disposed += (_, _) => hookedGrids.Remove(g);
        g.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex < 0 || g.Columns[e.ColumnIndex] is not DataGridViewTextBoxColumn) return;
            string s = e.Value switch
            {
                null or DBNull => null,
                string str => str,
                IFormattable fmt => fmt.ToString(string.IsNullOrEmpty(e.CellStyle.Format) ? null : e.CellStyle.Format,
                                                 e.CellStyle.FormatProvider ?? CultureInfo.CurrentCulture),
                _ => null,
            };
            if (s == null) return;
            e.Value = LatinDigits(s);
            e.FormattingApplied = true;
        };
    }

    /// <summary>خانة رقم قابلة للتعديل (مثل الكمية): تُكتب من اليسار لليمين فتظهر أرقامها بالإنجليزية.
    /// الاتجاه يُحدَّد عند إنشاء خانة التعديل نفسها، لأن تغييره بعد ظهورها يعيد إنشاءها
    /// فيتوقف الجدول عن ملاحظة ما يُكتب فيها بعد أول سطر وتضيع الكمية.</summary>
    public static void NumberEdit(DataGridViewTextBoxColumn c) => c.CellTemplate = new LtrNumberCell();

    sealed class LtrNumberCell : DataGridViewTextBoxCell
    {
        public override Type EditType => typeof(LtrNumberEditor);
    }

    sealed class LtrNumberEditor : DataGridViewTextBoxEditingControl
    {
        string lastText;
        public LtrNumberEditor() { RightToLeft = RightToLeft.No; }

        public override void PrepareEditingControlForEdit(bool selectAll)
        {
            base.PrepareEditingControlForEdit(selectAll);
            lastText = Text;
        }

        // خانة من اليسار لليمين داخل جدول من اليمين لليسار: بعد أول سطر لا يصل للجدول خبر أن النص تغيّر
        // فيتجاهل الكمية المكتوبة. لذلك نُبلغه بأنفسنا بعد كل حرف أو لصق أو حذف.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg is not (0x100 or 0x102 or 0x286 or 0x300 or 0x302 or 0x303 or 0x304)) return;
            if (EditingControlDataGridView is not { IsCurrentCellInEditMode: true } g || Text == lastText) return;
            lastText = Text;
            EditingControlValueChanged = true;
            g.NotifyCurrentCellDirty(true);
        }
    }

    public static Button Button(string text, Color back, EventHandler onClick, int width = 140, int height = 42)
    {
        var b = new Button
        {
            Text = text,
            BackColor = back,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = BoldFont,
            Size = new Size(width, height),
            Cursor = Cursors.Hand,
            Margin = new Padding(4),
            UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderSize = 0;
        if (onClick != null) b.Click += onClick;
        return b;
    }

    public static FlowLayoutPanel ButtonBar(params Control[] controls)
    {
        var p = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(8, 6, 8, 6),
        };
        p.Controls.AddRange(controls);
        return p;
    }

    public static Label Label(string text, Font font = null, Color? color = null)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Font = font ?? BaseFont,
            ForeColor = color ?? Color.Black,
            Margin = new Padding(4, 10, 4, 4),
        };
    }

    // ===== الجداول =====
    public static DataGridView Grid()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoGenerateColumns = false,
            RowHeadersVisible = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            EnableHeadersVisualStyles = false,
        };
        g.ColumnHeadersDefaultCellStyle.BackColor = Dark;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        g.ColumnHeadersDefaultCellStyle.Font = BoldFont;
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(4);
        g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(187, 222, 251);
        g.DefaultCellStyle.SelectionForeColor = Color.Black;
        g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 249, 251);
        g.RowTemplate.Height = 34;
        return g;
    }

    public static DataGridViewTextBoxColumn Col(DataGridView g, string property, string header, float weight = 100, string format = null)
    {
        var c = new DataGridViewTextBoxColumn
        {
            Name = property,
            DataPropertyName = property,
            HeaderText = header,
            FillWeight = weight,
            ReadOnly = true,
        };
        if (format != null) c.DefaultCellStyle.Format = format;
        g.Columns.Add(c);
        return c;
    }

    /// <summary>تنسيق الأعمدة العشرية في الجداول المولدة تلقائياً (التقارير).</summary>
    public static void FormatDecimalColumns(DataGridView g)
    {
        foreach (DataGridViewColumn col in g.Columns)
            if (col.ValueType == typeof(decimal)) col.DefaultCellStyle.Format = "N2";
    }

    // ===== نماذج الإدخال (عنوان + حقل) =====
    public static TableLayoutPanel Fields(int labelWidth = 170)
    {
        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(16, 12, 16, 4),
            AutoScroll = true,
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelWidth));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return t;
    }

    public static T Field<T>(TableLayoutPanel t, string label, T control) where T : Control
    {
        int row = t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        // المحاذاة من الأعلى: الصف الأخير في TableLayoutPanel قد يتمدد، فلا نريد العنوان في منتصفه
        t.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(3, 9, 3, 4),
        }, 0, row);
        if (control is Label)
            control.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        else
            control.Dock = DockStyle.Fill;
        control.Margin = new Padding(3, 5, 3, 5);
        t.Controls.Add(control, 1, row);
        return control;
    }

    public static Label Note(TableLayoutPanel t, string text, Color color)
    {
        int row = t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var l = new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = color,
            Font = BoldFont,
            MaximumSize = new Size(560, 0),
            Margin = new Padding(3, 4, 3, 10),
        };
        t.Controls.Add(l, 0, row);
        t.SetColumnSpan(l, 2);
        return l;
    }

    public static NumericUpDown Number(decimal max = 10_000_000, int decimals = 2)
    {
        return new NumericUpDown
        {
            Minimum = 0,
            Maximum = max,
            DecimalPlaces = decimals,
            ThousandsSeparator = true,
            TextAlign = HorizontalAlignment.Left,
        };
    }

    public static DateTimePicker DatePicker(DateTime value)
    {
        return new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "yyyy/MM/dd",
            Value = value,
            RightToLeftLayout = true,
            Width = 150,
        };
    }

    // ===== الرسائل =====
    const MessageBoxOptions Rtl = MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading;

    public static void Info(string msg) =>
        MessageBox.Show(LatinDigits(msg), AppName, MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, Rtl);

    public static void Warn(string msg) =>
        MessageBox.Show(LatinDigits(msg), AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, Rtl);

    public static void Error(string msg) =>
        MessageBox.Show(LatinDigits(msg), AppName, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Rtl);

    /// <summary>سؤال نعم/لا. الافتراضي "لا" للعمليات الخطرة.</summary>
    public static bool Confirm(string msg, bool defaultYes = false) =>
        MessageBox.Show(LatinDigits(msg), AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            defaultYes ? MessageBoxDefaultButton.Button1 : MessageBoxDefaultButton.Button2, Rtl) == DialogResult.Yes;

    // ===== الأرقام =====
    /// <summary>يحوّل الأرقام العربية (٠١٢٣) إلى إنجليزية، ليعمل الباركود والإدخال مع أي لوحة مفاتيح.</summary>
    public static string NormalizeDigits(string s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        var chars = s.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            char ch = chars[i];
            if (ch >= '\u0660' && ch <= '\u0669') chars[i] = (char)('0' + (ch - '\u0660'));
            else if (ch >= '\u06F0' && ch <= '\u06F9') chars[i] = (char)('0' + (ch - '\u06F0'));
            else if (ch == '\u066B') chars[i] = '.';
            else if (ch == '\u066C' || ch == '\u060C') chars[i] = ',';
        }
        return new string(chars);
    }

    public static bool TryParseDecimal(string s, out decimal value) =>
        decimal.TryParse(NormalizeDigits(s ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out value);

    /// <summary>توحيد الحروف العربية للبحث (أ إ آ = ا، ة = ه، ى = ي، بدون تشكيل).</summary>
    public static string SearchKey(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (var ch in NormalizeDigits(s).ToLowerInvariant())
        {
            if (ch >= '\u064B' && ch <= '\u0652') continue; // التشكيل
            if (ch == 'ـ') continue;                         // التطويل
            sb.Append(ch switch
            {
                'أ' or 'إ' or 'آ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                _ => ch,
            });
        }
        return sb.ToString();
    }

    /// <summary>مفتاح لمطابقة اسمين لنفس الصنف: توحيد الحروف وإزالة المسافات الزائدة.</summary>
    public static string NameKey(string s) =>
        string.Join(' ', SearchKey(s).Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

    // ===== التصدير =====
    /// <summary>تصدير أي جدول إلى ملف CSV يفتح في Excel بالعربي.</summary>
    public static void ExportCsv(DataGridView grid, string fileName, IWin32Window owner)
    {
        if (grid.Rows.Count == 0)
        {
            Warn("لا توجد بيانات للتصدير.");
            return;
        }

        using var dlg = new SaveFileDialog
        {
            Filter = "ملف Excel CSV (*.csv)|*.csv",
            FileName = fileName + ".csv",
        };
        if (dlg.ShowDialog(owner) != DialogResult.OK) return;

        static string Esc(string v) => "\"" + StripMarks(v).Replace("\"", "\"\"") + "\"";
        var cols = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).ToList();
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", cols.Select(c => Esc(c.HeaderText))));
        foreach (DataGridViewRow row in grid.Rows)
            sb.AppendLine(string.Join(",", cols.Select(c => Esc(Convert.ToString(row.Cells[c.Index].FormattedValue, CultureInfo.InvariantCulture)))));

        File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
        Info("تم التصدير بنجاح.");
    }
}
