namespace DokkanPOS.UI;

/// <summary>نافذة إدخال أساسية: منطقة حقول + زرّا حفظ وإلغاء.</summary>
public class DialogBase : Form
{
    protected readonly TableLayoutPanel Body;
    protected readonly Button OkButton;
    protected readonly Button CancelBtn;

    public DialogBase(string title, int width, int height, string okText = "حفظ")
    {
        Ui.Setup(this, title, width, height);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        Body = Ui.Fields();
        OkButton = Ui.Button(okText, Ui.Success, (_, _) => OnOk());
        CancelBtn = Ui.Button("إلغاء", Ui.Gray, (_, _) => { DialogResult = DialogResult.Cancel; Close(); });

        root.Controls.Add(Body, 0, 0);
        root.Controls.Add(Ui.ButtonBar(OkButton, CancelBtn), 0, 1);
        Controls.Add(root);

        AcceptButton = OkButton;
        CancelButton = CancelBtn;
    }

    protected virtual void OnOk()
    {
        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>نافذة صغيرة لإدخال نص واحد.</summary>
public class PromptForm : DialogBase
{
    readonly TextBox input;

    PromptForm(string title, string label, string initial) : base(title, 480, 170, "موافق")
    {
        input = Ui.Field(Body, label, new TextBox { Text = initial ?? "" });
        Shown += (_, _) => { input.Focus(); input.SelectAll(); };
    }

    protected override void OnOk()
    {
        if (string.IsNullOrWhiteSpace(input.Text))
        {
            Ui.Warn("من فضلك أدخل قيمة.");
            return;
        }
        base.OnOk();
    }

    /// <summary>يرجع النص المُدخل، أو null عند الإلغاء.</summary>
    public static string Ask(IWin32Window owner, string title, string label, string initial = "")
    {
        using var f = new PromptForm(title, label, initial);
        return f.ShowDialog(owner) == DialogResult.OK ? f.input.Text.Trim() : null;
    }
}
