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
        MessageBox.Show(msg, AppName, MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, Rtl);

    public static void Warn(string msg) =>
        MessageBox.Show(msg, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, Rtl);

    public static void Error(string msg) =>
        MessageBox.Show(msg, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Rtl);

    /// <summary>سؤال نعم/لا. الافتراضي "لا" للعمليات الخطرة.</summary>
    public static bool Confirm(string msg, bool defaultYes = false) =>
        MessageBox.Show(msg, AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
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

        static string Esc(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        var cols = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).ToList();
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", cols.Select(c => Esc(c.HeaderText))));
        foreach (DataGridViewRow row in grid.Rows)
            sb.AppendLine(string.Join(",", cols.Select(c => Esc(Convert.ToString(row.Cells[c.Index].FormattedValue, CultureInfo.InvariantCulture)))));

        File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
        Info("تم التصدير بنجاح.");
    }
}
