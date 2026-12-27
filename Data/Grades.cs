namespace DokkanPOS.Data;

/// <summary>الصفوف الدراسية (نفس القائمة في برنامج المكتبة). الصف جزء من الصنف: كل صف صنف مستقل بباركوده وسعره.</summary>
public static class Grades
{
    public const string AllGrades = "كل الصفوف";
    public const string NoGrade = "بدون صف";

    public static readonly string[] All =
    {
        "KG1", "KG2",
        "الصف الأول الابتدائي", "الصف الثاني الابتدائي", "الصف الثالث الابتدائي",
        "الصف الرابع الابتدائي", "الصف الخامس الابتدائي", "الصف السادس الابتدائي",
        "الصف الأول الإعدادي", "الصف الثاني الإعدادي", "الصف الثالث الإعدادي",
        "الصف الأول الثانوي", "الصف الثاني الثانوي", "الصف الثالث الثانوي",
    };

    /// <summary>المراحل الدراسية وصفوفها (لشاشة إضافة الصنف).</summary>
    public static readonly (string Name, string[] Grades)[] Stages =
    {
        ("رياض الأطفال", All[0..2]),
        ("الابتدائي", All[2..8]),
        ("الإعدادي", All[8..11]),
        ("الثانوي", All[11..14]),
    };

    /// <summary>اسم مختصر داخل المرحلة: "الصف الأول الابتدائي" ← "الأول".</summary>
    public static string Short(string grade) =>
        grade.StartsWith("الصف ") ? grade.Split(' ')[1] : grade;

    /// <summary>ترتيب الصف في القائمة (الأصناف بدون صف أولاً، والصف غير المعروف أخيراً).</summary>
    public static int Order(string grade)
    {
        if (Clean(grade) is not { } g) return -1;
        var i = Array.IndexOf(All, g);
        return i >= 0 ? i : All.Length;
    }

    public static string Clean(string grade) => string.IsNullOrWhiteSpace(grade) ? null : grade.Trim();

    /// <summary>اسم الصنف كما يظهر في البيع والفواتير: "سلاح التلميذ عربي - الصف الأول الابتدائي".</summary>
    public static string Display(string name, string grade) =>
        Clean(grade) is { } g ? $"{name} - {g}" : name;

    /// <summary>يفصل "الاسم - الصف" (كما يُكتب في سطر الفاتورة) إلى اسم وصف، إذا كان الصف من القائمة.</summary>
    public static (string Name, string Grade) Split(string text)
    {
        text = text?.Trim() ?? "";
        foreach (var g in All)
        {
            foreach (var sep in new[] { " - ", " — ", " – " })
            {
                var suffix = sep + g;
                if (text.Length > suffix.Length && text.EndsWith(suffix, StringComparison.Ordinal))
                    return (text[..^suffix.Length].Trim(), g);
            }
        }
        return (text, null);
    }

    /// <summary>مفتاح المطابقة بالاسم مع الصف (الشرطة والمسافات لا تفرق).</summary>
    public static string Key(string name, string grade) =>
        Ui.NameKey(Display(name ?? "", grade).Replace('-', ' ').Replace('—', ' ').Replace('–', ' '));
}
