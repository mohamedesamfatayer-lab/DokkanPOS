using DokkanPOS.Forms;

namespace DokkanPOS;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        // تخزين الأرقام والتواريخ بصيغة ثابتة (ميلادي، والفاصلة العشرية نقطة) مهما كانت لغة ويندوز
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        CultureInfo.DefaultThreadCurrentCulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;

        using var mutex = new Mutex(true, "DokkanPOS_SingleInstance", out bool firstInstance);
        if (!firstInstance)
        {
            Ui.Warn("البرنامج مفتوح بالفعل.");
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Ui.Error("حدث خطأ غير متوقع:\n" + e.Exception.Message);

        try
        {
            Db.Initialize();
            AppSettings.Reload();
        }
        catch (Exception ex)
        {
            Ui.Error("تعذر فتح قاعدة البيانات:\n" + ex.Message);
            return;
        }

        try { Db.AutoBackup(); } catch { /* النسخ الاحتياطي التلقائي لا يجب أن يمنع تشغيل البرنامج */ }

        while (true)
        {
            using (var login = new LoginForm())
            {
                if (login.ShowDialog() != DialogResult.OK) return;
            }

            if (Session.CurrentUser.MustChangePassword)
            {
                using var change = new ChangePasswordForm(forced: true);
                if (change.ShowDialog() != DialogResult.OK)
                {
                    Session.End();
                    continue;
                }
            }

            bool loggedOut;
            using (var main = new MainForm())
            {
                main.ShowDialog();
                loggedOut = main.LoggedOut;
            }

            Session.End();
            if (!loggedOut) return;
        }
    }
}
