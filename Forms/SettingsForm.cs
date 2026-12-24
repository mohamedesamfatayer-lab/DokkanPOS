using System.Diagnostics;
using System.Drawing.Printing;
using DokkanPOS.Printing;

namespace DokkanPOS.Forms;

public class SettingsForm : DialogBase
{
    const string DefaultPrinterText = "(الطابعة الافتراضية في ويندوز)";

    readonly TextBox txtShopName;
    readonly TextBox txtPhone;
    readonly TextBox txtAddress;
    readonly TextBox txtFooter;
    readonly NumericUpDown numTax;
    readonly ComboBox cmbPrinter;
    readonly ComboBox cmbPaper;
    readonly CheckBox chkAutoPrint;

    public SettingsForm() : base("الإعدادات", 680, 640)
    {
        var s = AppSettings.Current;

        txtShopName = Ui.Field(Body, "اسم المحل *", new TextBox { Text = s.ShopName });
        txtPhone = Ui.Field(Body, "رقم الهاتف", new TextBox { Text = s.ShopPhone });
        txtAddress = Ui.Field(Body, "العنوان", new TextBox { Text = s.ShopAddress });
        txtFooter = Ui.Field(Body, "رسالة أسفل الفاتورة", new TextBox { Text = s.ReceiptFooter, Multiline = true, Height = 60 });
        numTax = Ui.Field(Body, "الضريبة الافتراضية %", Ui.Number(100, 2));
        numTax.Value = Math.Min(100, s.DefaultTaxPercent);
        Ui.Note(Body, "الضريبة تظهر في شاشة البيع ويمكن تعديلها يدوياً لكل فاتورة. اتركها 0 إذا لا توجد ضريبة.", Ui.Gray);

        cmbPrinter = Ui.Field(Body, "طابعة الفواتير", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        cmbPrinter.Items.Add(DefaultPrinterText);
        try
        {
            foreach (string p in PrinterSettings.InstalledPrinters) cmbPrinter.Items.Add(p);
        }
        catch { /* لا توجد خدمة طباعة */ }
        cmbPrinter.SelectedItem = string.IsNullOrEmpty(s.PrinterName) || !cmbPrinter.Items.Contains(s.PrinterName) ? DefaultPrinterText : s.PrinterName;

        cmbPaper = Ui.Field(Body, "عرض ورق الفاتورة", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        cmbPaper.Items.AddRange(new object[] { "80 مم (الأشهر)", "58 مم (صغير)" });
        cmbPaper.SelectedIndex = s.PaperWidthMm == 58 ? 1 : 0;

        chkAutoPrint = Ui.Field(Body, "الطباعة", new CheckBox { Text = "طباعة الفاتورة تلقائياً بعد كل عملية بيع", AutoSize = true, Checked = s.AutoPrint });

        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        tools.Controls.Add(Ui.Button("طباعة تجريبية", Ui.Teal, (_, _) => TestPrint(false), 150, 36));
        tools.Controls.Add(Ui.Button("معاينة", Ui.Teal, (_, _) => TestPrint(true), 100, 36));
        tools.Controls.Add(Ui.Button("نسخة احتياطية الآن", Ui.Primary, (_, _) => Backup(), 180, 36));
        tools.Controls.Add(Ui.Button("فتح مجلد البيانات", Ui.Gray, (_, _) => OpenDataFolder(), 170, 36));
        Ui.Field(Body, "أدوات", tools);

        Ui.Note(Body, $"مكان البيانات: {Db.DataFolder}\nنسخة احتياطية تلقائية يومية في مجلد Backups (آخر 14 يوم).", Ui.Gray);
    }

    AppSettings FromForm() => new()
    {
        ShopName = txtShopName.Text.Trim(),
        ShopPhone = txtPhone.Text.Trim(),
        ShopAddress = txtAddress.Text.Trim(),
        ReceiptFooter = txtFooter.Text.Trim(),
        DefaultTaxPercent = numTax.Value,
        PrinterName = cmbPrinter.SelectedItem as string == DefaultPrinterText ? "" : cmbPrinter.SelectedItem as string,
        PaperWidthMm = cmbPaper.SelectedIndex == 1 ? 58 : 80,
        AutoPrint = chkAutoPrint.Checked,
    };

    void TestPrint(bool preview)
    {
        try { ReceiptPrinter.PrintTest(FromForm(), preview, this); }
        catch (Exception ex) { Ui.Error("تعذرت الطباعة:\n" + ex.Message); }
    }

    void Backup()
    {
        using var dlg = new SaveFileDialog
        {
            Filter = "نسخة احتياطية (*.db)|*.db",
            FileName = $"DokkanPOS-backup-{DateTime.Now.ToString("yyyy-MM-dd_HH-mm", CultureInfo.InvariantCulture)}.db",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Db.BackupTo(dlg.FileName);
            Ui.Info("تم حفظ النسخة الاحتياطية بنجاح.\nاحتفظ بها على فلاشة أو مكان آمن.");
        }
        catch (Exception ex)
        {
            Ui.Error("تعذر عمل النسخة الاحتياطية:\n" + ex.Message);
        }
    }

    static void OpenDataFolder()
    {
        try { Process.Start(new ProcessStartInfo { FileName = Db.DataFolder, UseShellExecute = true }); }
        catch (Exception ex) { Ui.Error(ex.Message); }
    }

    protected override void OnOk()
    {
        var s = FromForm();
        if (s.ShopName.Length == 0)
        {
            Ui.Warn("من فضلك أدخل اسم المحل.");
            txtShopName.Focus();
            return;
        }
        s.Save();
        Ui.Info("تم حفظ الإعدادات.");
        base.OnOk();
    }
}
