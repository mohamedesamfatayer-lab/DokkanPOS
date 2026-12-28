using System.Text.RegularExpressions;

namespace DokkanPOS.Forms;

public class UsersForm : Form
{
    readonly DataGridView grid;

    public UsersForm()
    {
        Ui.Setup(this, "المستخدمين والصلاحيات", 1050, 560, dialog: false);
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        grid = Ui.Grid();
        Ui.Col(grid, nameof(User.Username), "اسم المستخدم", 110);
        Ui.Col(grid, nameof(User.FullName), "الاسم", 140);
        Ui.Col(grid, nameof(User.RoleText), "النوع", 70);
        Ui.Col(grid, nameof(User.StatusText), "الحالة", 70);
        Ui.Col(grid, nameof(User.PermissionsText), "الصلاحيات", 420);
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditSelected(); };
        grid.RowPrePaint += (_, e) =>
        {
            if (grid.Rows[e.RowIndex].DataBoundItem is User u)
                grid.Rows[e.RowIndex].DefaultCellStyle.ForeColor = u.IsActive ? Color.Black : Color.DarkGray;
        };

        root.Controls.Add(grid, 0, 0);
        root.Controls.Add(Ui.ButtonBar(
            Ui.Button("مستخدم جديد", Ui.Success, (_, _) => AddNew()),
            Ui.Button("تعديل", Ui.Primary, (_, _) => EditSelected()),
            Ui.Button("تعيين كلمة مرور", Ui.Warning, (_, _) => ResetPassword(), 170),
            Ui.Button("إغلاق", Ui.Gray, (_, _) => Close())), 0, 1);
        Controls.Add(root);
        LoadData();
    }

    void LoadData() => grid.DataSource = UserRepo.GetAll();

    User Current => grid.CurrentRow?.DataBoundItem as User;

    void AddNew()
    {
        using var f = new UserEditForm(null);
        if (f.ShowDialog(this) == DialogResult.OK) LoadData();
    }

    void EditSelected()
    {
        if (Current == null) { Ui.Warn("اختر مستخدماً أولاً."); return; }
        using var f = new UserEditForm(UserRepo.GetById(Current.Id));
        if (f.ShowDialog(this) == DialogResult.OK) LoadData();
    }

    void ResetPassword()
    {
        var u = Current;
        if (u == null) { Ui.Warn("اختر مستخدماً أولاً."); return; }
        if (u.Id == Session.CurrentUser.Id)
        {
            Ui.Info("لتغيير كلمة المرور الخاصة بك استخدم زر \"تغيير كلمة المرور\" في الشاشة الرئيسية.");
            return;
        }

        var pw = PromptForm.Ask(this, $"كلمة مرور مؤقتة لـ {u.FullName}", "كلمة المرور المؤقتة");
        if (pw == null) return;
        if (pw.Length < ChangePasswordForm.MinLength)
        {
            Ui.Warn($"كلمة المرور يجب ألا تقل عن {ChangePasswordForm.MinLength} أحرف.");
            return;
        }
        UserRepo.SetPassword(u.Id, pw, mustChange: true);
        Ui.Info($"تم تعيين كلمة المرور المؤقتة.\nسيُطلب من \"{u.FullName}\" تغييرها عند أول دخول.");
        LoadData();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

public class UserEditForm : DialogBase
{
    readonly User user;
    readonly bool isNew;
    readonly TextBox txtUsername;
    readonly TextBox txtFullName;
    readonly TextBox txtPassword;
    readonly TextBox txtConfirm;
    readonly CheckBox chkAdmin;
    readonly CheckBox chkActive;
    readonly CheckedListBox lstPerms;

    public UserEditForm(User existing) : base(existing == null ? "مستخدم جديد" : "تعديل مستخدم", 640, existing == null ? 640 : 560)
    {
        isNew = existing == null;
        user = existing ?? new User { IsActive = true, Permissions = Perm.Sell };

        txtUsername = Ui.Field(Body, "اسم المستخدم *", new TextBox());
        txtFullName = Ui.Field(Body, "الاسم الكامل *", new TextBox());
        if (isNew)
        {
            txtPassword = Ui.Field(Body, "كلمة المرور *", new TextBox { UseSystemPasswordChar = true });
            txtConfirm = Ui.Field(Body, "تأكيد كلمة المرور *", new TextBox { UseSystemPasswordChar = true });
        }
        chkAdmin = Ui.Field(Body, "النوع", new CheckBox { Text = "مدير (كل الصلاحيات)", AutoSize = true });
        chkActive = Ui.Field(Body, "الحالة", new CheckBox { Text = "الحساب نشط ويمكنه الدخول", AutoSize = true });

        lstPerms = Ui.Field(Body, "الصلاحيات", new CheckedListBox { CheckOnClick = true, Height = 230, IntegralHeight = false });
        foreach (var (_, name) in PermInfo.All) lstPerms.Items.Add(name);

        var presets = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        presets.Controls.Add(Ui.Button("كاشير", Ui.Teal, (_, _) => ApplyPreset(Perm.Sell), 110, 34));
        presets.Controls.Add(Ui.Button("مشرف", Ui.Teal, (_, _) => ApplyPreset(Perm.Sell | Perm.Discount | Perm.ManageProducts | Perm.ManagePurchases | Perm.ViewInvoices | Perm.CancelInvoice | Perm.Returns | Perm.ViewReports | Perm.ManageExpenses), 110, 34));
        presets.Controls.Add(Ui.Button("إلغاء الكل", Ui.Gray, (_, _) => ApplyPreset(Perm.None), 110, 34));
        Ui.Field(Body, "قوالب جاهزة", presets);
        if (isNew) Ui.Note(Body, $"اسم المستخدم بالعربي أو الإنجليزي. كلمة المرور {ChangePasswordForm.MinLength} أحرف على الأقل.", Ui.Gray);

        txtUsername.Text = user.Username ?? "";
        txtFullName.Text = user.FullName ?? "";
        chkAdmin.Checked = user.IsAdmin;
        chkActive.Checked = user.IsActive;
        ApplyPreset(user.Permissions);
        chkAdmin.CheckedChanged += (_, _) => lstPerms.Enabled = !chkAdmin.Checked;
        lstPerms.Enabled = !chkAdmin.Checked;
    }

    void ApplyPreset(Perm perms)
    {
        for (int i = 0; i < PermInfo.All.Length; i++)
            lstPerms.SetItemChecked(i, (perms & PermInfo.All[i].Perm) == PermInfo.All[i].Perm);
    }

    Perm SelectedPerms()
    {
        var p = Perm.None;
        for (int i = 0; i < PermInfo.All.Length; i++)
            if (lstPerms.GetItemChecked(i)) p |= PermInfo.All[i].Perm;
        return p;
    }

    protected override void OnOk()
    {
        var username = UserRepo.CleanUsername(txtUsername.Text);
        var fullName = txtFullName.Text.Trim();

        if (!Regex.IsMatch(username, @"^[\p{L}\p{Nd}_. ]{3,30}$"))
        {
            Ui.Warn("اسم المستخدم يكون بحروف عربية أو إنجليزية وأرقام (ويمكن مسافة و _ و .) من 3 إلى 30 حرفاً.");
            txtUsername.Focus();
            return;
        }
        if (UserRepo.UsernameExists(username, user.Id))
        {
            Ui.Warn("اسم المستخدم مستخدم بالفعل.");
            txtUsername.Focus();
            return;
        }
        if (fullName.Length == 0)
        {
            Ui.Warn("من فضلك أدخل الاسم الكامل.");
            txtFullName.Focus();
            return;
        }
        if (isNew)
        {
            if (txtPassword.Text.Length < ChangePasswordForm.MinLength)
            {
                Ui.Warn($"كلمة المرور يجب ألا تقل عن {ChangePasswordForm.MinLength} أحرف.");
                txtPassword.Focus();
                return;
            }
            if (txtPassword.Text != txtConfirm.Text)
            {
                Ui.Warn("كلمة المرور وتأكيدها غير متطابقين.");
                txtConfirm.Focus();
                return;
            }
        }

        bool isSelf = !isNew && user.Id == Session.CurrentUser.Id;
        if (isSelf && (!chkActive.Checked || (user.IsAdmin && !chkAdmin.Checked)))
        {
            Ui.Warn("لا يمكنك إيقاف حسابك أو إزالة صلاحية المدير عن نفسك.");
            return;
        }
        if (!isNew && user.IsAdmin && user.IsActive && (!chkAdmin.Checked || !chkActive.Checked) && UserRepo.CountActiveAdmins(user.Id) == 0)
        {
            Ui.Warn("لا يمكن تنفيذ هذا: يجب أن يبقى مدير واحد نشط على الأقل.");
            return;
        }

        var perms = SelectedPerms();
        if (!chkAdmin.Checked && perms == Perm.None && !Ui.Confirm("لم تحدد أي صلاحية، فلن يستطيع هذا المستخدم فعل شيء. متابعة؟")) return;

        user.Username = username;
        user.FullName = fullName;
        user.IsAdmin = chkAdmin.Checked;
        user.IsActive = chkActive.Checked;
        user.Permissions = chkAdmin.Checked ? PermInfo.AllPerms : perms;

        if (isNew) UserRepo.Insert(user, txtPassword.Text);
        else UserRepo.Update(user);

        if (isSelf) Session.Refresh();
        base.OnOk();
    }
}
