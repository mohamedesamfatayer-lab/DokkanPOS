namespace DokkanPOS.Forms;

public class LoginForm : Form
{
    const int MaxAttempts = 5;
    static int failedAttempts;
    static DateTime lockedUntil = DateTime.MinValue;

    readonly TextBox txtUser;
    readonly TextBox txtPass;

    public LoginForm()
    {
        Ui.Setup(this, $"تسجيل الدخول - {Ui.AppName}", 460, 330);
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(10) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var title = new Label
        {
            Text = AppSettings.Current.ShopName,
            Font = Ui.TitleFont,
            ForeColor = Ui.Primary,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Height = 48,
        };
        var subtitle = new Label
        {
            Text = "نظام الكاشير - سجّل دخولك للمتابعة",
            ForeColor = Ui.Gray,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Height = 28,
        };

        var fields = Ui.Fields(140);
        txtUser = Ui.Field(fields, "اسم المستخدم", new TextBox());
        txtPass = Ui.Field(fields, "كلمة المرور", new TextBox { UseSystemPasswordChar = true });

        var btnLogin = Ui.Button("دخول", Ui.Primary, (_, _) => DoLogin());
        var btnExit = Ui.Button("خروج", Ui.Gray, (_, _) => { DialogResult = DialogResult.Cancel; Close(); });

        root.Controls.Add(title, 0, 0);
        root.Controls.Add(subtitle, 0, 1);
        root.Controls.Add(fields, 0, 2);
        root.Controls.Add(Ui.ButtonBar(btnLogin, btnExit), 0, 3);
        Controls.Add(root);

        AcceptButton = btnLogin;
        CancelButton = btnExit;
        Shown += (_, _) => txtUser.Focus();
    }

    void DoLogin()
    {
        if (DateTime.Now < lockedUntil)
        {
            var seconds = (int)Math.Ceiling((lockedUntil - DateTime.Now).TotalSeconds);
            Ui.Warn($"تم إيقاف الدخول مؤقتاً بسبب محاولات خاطئة متكررة.\nحاول مرة أخرى بعد {seconds} ثانية.");
            return;
        }

        if (string.IsNullOrWhiteSpace(txtUser.Text) || txtPass.Text.Length == 0)
        {
            Ui.Warn("من فضلك أدخل اسم المستخدم وكلمة المرور.");
            return;
        }

        var user = UserRepo.Authenticate(txtUser.Text, txtPass.Text);
        if (user == null)
        {
            failedAttempts++;
            if (failedAttempts >= MaxAttempts)
            {
                failedAttempts = 0;
                lockedUntil = DateTime.Now.AddSeconds(30);
            }
            Ui.Error("اسم المستخدم أو كلمة المرور غير صحيحة، أو الحساب موقوف.");
            txtPass.Clear();
            txtPass.Focus();
            return;
        }

        failedAttempts = 0;
        Session.Start(user);
        DialogResult = DialogResult.OK;
        Close();
    }
}

public class ChangePasswordForm : DialogBase
{
    public const int MinLength = 6;

    readonly TextBox txtCurrent;
    readonly TextBox txtNew;
    readonly TextBox txtConfirm;

    public ChangePasswordForm(bool forced) : base("تغيير كلمة المرور", 520, forced ? 290 : 240)
    {
        if (forced)
        {
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Ui.Note(Body, "لحماية حسابك يجب تغيير كلمة المرور قبل المتابعة.", Ui.Warning);
        }

        txtCurrent = Ui.Field(Body, "كلمة المرور الحالية", new TextBox { UseSystemPasswordChar = true });
        txtNew = Ui.Field(Body, "كلمة المرور الجديدة", new TextBox { UseSystemPasswordChar = true });
        txtConfirm = Ui.Field(Body, "تأكيد كلمة المرور", new TextBox { UseSystemPasswordChar = true });
    }

    protected override void OnOk()
    {
        var user = UserRepo.GetById(Session.CurrentUser.Id);
        if (user == null || !PasswordHasher.Verify(txtCurrent.Text, user.PasswordHash, user.Salt))
        {
            Ui.Error("كلمة المرور الحالية غير صحيحة.");
            txtCurrent.Focus();
            return;
        }
        if (txtNew.Text.Length < MinLength)
        {
            Ui.Warn($"كلمة المرور الجديدة يجب ألا تقل عن {MinLength} أحرف.");
            txtNew.Focus();
            return;
        }
        if (txtNew.Text != txtConfirm.Text)
        {
            Ui.Warn("كلمة المرور الجديدة وتأكيدها غير متطابقين.");
            txtConfirm.Focus();
            return;
        }
        if (txtNew.Text == txtCurrent.Text)
        {
            Ui.Warn("اختر كلمة مرور مختلفة عن الحالية.");
            txtNew.Focus();
            return;
        }

        UserRepo.SetPassword(user.Id, txtNew.Text, mustChange: false);
        Session.Refresh();
        Ui.Info("تم تغيير كلمة المرور بنجاح.");
        base.OnOk();
    }
}
