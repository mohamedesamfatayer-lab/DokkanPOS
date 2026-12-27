using System.Drawing.Drawing2D;
using System.Drawing.Printing;

namespace DokkanPOS.Printing;

/// <summary>طباعة الفاتورة على طابعة حرارية (80 أو 58 مم) أو أي طابعة عادية.</summary>
public static class ReceiptPrinter
{
    public static void Print(long invoiceId, bool preview = false, IWin32Window owner = null)
    {
        var inv = InvoiceRepo.Get(invoiceId) ?? throw new InvalidOperationException("الفاتورة غير موجودة.");
        Run(inv, AppSettings.Current, preview, owner);
    }

    public static void PrintTest(AppSettings settings, bool preview, IWin32Window owner)
    {
        var inv = new Invoice
        {
            Id = 0,
            CreatedAt = DateTime.Now,
            UserName = Session.CurrentUser?.FullName ?? "تجربة",
            SubTotal = 75,
            Discount = 5,
            TaxPercent = settings.DefaultTaxPercent,
            PaymentMethod = PaymentMethods.Cash,
            Items =
            {
                new InvoiceItem { ProductName = "كشكول 100 ورقة", Quantity = 2, UnitPrice = 25, LineTotal = 50 },
                new InvoiceItem { ProductName = "قلم جاف أزرق", Quantity = 5, UnitPrice = 5, LineTotal = 25 },
            },
        };
        inv.TaxAmount = Math.Round((inv.SubTotal - inv.Discount) * inv.TaxPercent / 100m, 2);
        inv.Total = inv.SubTotal - inv.Discount + inv.TaxAmount;
        inv.Paid = Math.Ceiling(inv.Total / 10m) * 10m;
        inv.ChangeDue = inv.Paid - inv.Total;
        Run(inv, settings, preview, owner);
    }

    static void Run(Invoice inv, AppSettings s, bool preview, IWin32Window owner) =>
        Run(inv.Id == 0 ? "فاتورة تجريبية" : $"فاتورة {inv.Id}", 520 + inv.Items.Count * 45,
            (g, w) => Draw(g, w, inv, s), s, preview, owner);

    /// <summary>طباعة إيصال مرتجع.</summary>
    public static void PrintReturn(long returnId, bool preview = false, IWin32Window owner = null)
    {
        var ret = ReturnRepo.Get(returnId) ?? throw new InvalidOperationException("المرتجع غير موجود.");
        var s = AppSettings.Current;
        Run($"مرتجع {ret.Id}", 600 + ret.Lines.Count * 45, (g, w) => DrawReturn(g, w, ret, s), s, preview, owner);
    }

    static void Run(string docName, int height, Action<Graphics, float> draw, AppSettings s, bool preview, IWin32Window owner)
    {
        using var doc = new PrintDocument { DocumentName = docName };

        if (!string.IsNullOrWhiteSpace(s.PrinterName))
        {
            doc.PrinterSettings.PrinterName = s.PrinterName;
            if (!doc.PrinterSettings.IsValid)
                throw new InvalidOperationException($"الطابعة \"{s.PrinterName}\" غير موجودة. اختر طابعة أخرى من الإعدادات.");
        }
        else if (!doc.PrinterSettings.IsValid)
        {
            throw new InvalidOperationException("لا توجد طابعة افتراضية في ويندوز. اختر طابعة من الإعدادات.");
        }

        // المقاسات بوحدة 1/100 بوصة
        int width = (int)Math.Round(s.PaperWidthMm / 25.4 * 100);
        doc.DefaultPageSettings.PaperSize = new PaperSize("Receipt", width, height);
        doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
        doc.PrintPage += (_, e) =>
        {
            float printable = e.PageSettings.PrintableArea.Width;
            float pageWidth = printable > 0 ? Math.Min(printable, e.PageBounds.Width) : e.PageBounds.Width;
            draw(e.Graphics, pageWidth);
            e.HasMorePages = false;
        };

        if (preview)
        {
            using var dlg = new PrintPreviewDialog
            {
                Document = doc,
                Width = 480,
                Height = 760,
                StartPosition = FormStartPosition.CenterParent,
                UseAntiAlias = true,
            };
            dlg.ShowDialog(owner);
        }
        else
        {
            doc.PrintController = new StandardPrintController(); // بدون نافذة "جاري الطباعة"
            doc.Print();
        }
    }

    static void Draw(Graphics g, float pageWidth, Invoice inv, AppSettings s)
    {
        const float margin = 6;
        float x = margin;
        float w = pageWidth - margin * 2;
        float y = 4;

        using var fTitle = new Font("Tahoma", 11, FontStyle.Bold);
        using var fBold = new Font("Tahoma", 8, FontStyle.Bold);
        using var fNormal = new Font("Tahoma", 8);
        using var fSmall = new Font("Tahoma", 7);
        using var fTotal = new Font("Tahoma", 10, FontStyle.Bold);
        using var dash = new Pen(Color.Black, 1) { DashStyle = DashStyle.Dash };

        using var center = new StringFormat(StringFormatFlags.DirectionRightToLeft) { Alignment = StringAlignment.Center };
        center.SetDigitSubstitution(0, StringDigitSubstitute.None);
        using var right = new StringFormat(StringFormatFlags.DirectionRightToLeft) { Alignment = StringAlignment.Near };
        right.SetDigitSubstitution(0, StringDigitSubstitute.None);
        using var left = new StringFormat(StringFormatFlags.DirectionRightToLeft) { Alignment = StringAlignment.Far };
        left.SetDigitSubstitution(0, StringDigitSubstitute.None);   // أرقام إنجليزية في الإيصال

        float Text(string text, Font font, StringFormat sf, float top, float left0, float width)
        {
            var size = g.MeasureString(text, font, (int)Math.Max(1, width), sf);
            g.DrawString(text, font, Brushes.Black, new RectangleF(left0, top, width, size.Height + 1), sf);
            return size.Height;
        }

        void Line()
        {
            y += 3;
            g.DrawLine(dash, x, y, x + w, y);
            y += 4;
        }

        void Row(string label, string value, Font font)
        {
            float h1 = Text(label, font, right, y, x + w * 0.45f, w * 0.55f);
            float h2 = Text(value, font, left, y, x, w * 0.45f);
            y += Math.Max(h1, h2);
        }

        // ===== رأس الفاتورة =====
        y += Text(s.ShopName ?? "", fTitle, center, y, x, w);
        if (!string.IsNullOrWhiteSpace(s.ShopAddress)) y += Text(s.ShopAddress, fSmall, center, y, x, w);
        if (!string.IsNullOrWhiteSpace(s.ShopPhone)) y += Text("هاتف: " + s.ShopPhone, fSmall, center, y, x, w);
        Line();

        y += Text(inv.Id == 0 ? "فاتورة تجريبية" : $"فاتورة رقم: {inv.Id}", fBold, right, y, x, w);
        y += Text("التاريخ: " + inv.CreatedAt.ToString("yyyy/MM/dd  HH:mm", CultureInfo.InvariantCulture), fNormal, right, y, x, w);
        y += Text("الكاشير: " + (inv.UserName ?? ""), fNormal, right, y, x, w);
        if (inv.IsCancelled) y += Text("*** فاتورة ملغاة ***", fTotal, center, y, x, w);
        Line();

        // ===== الأصناف: الأعمدة من اليمين =====
        float wName = w * 0.44f, wQty = w * 0.14f, wPrice = w * 0.20f, wTotal = w - wName - wQty - wPrice;
        float xName = x + w - wName, xQty = xName - wQty, xPrice = xQty - wPrice, xTotal = x;

        // على الورق 58 مم نصغّر خط العناوين حتى لا تنكسر الكلمات
        using var fHead = new Font("Tahoma", w < 250 ? 6.5f : 8, FontStyle.Bold);
        float hh = Text("الصنف", fHead, right, y, xName, wName);
        Text("الكمية", fHead, center, y, xQty, wQty);
        Text("السعر", fHead, center, y, xPrice, wPrice);
        Text("الإجمالي", fHead, center, y, xTotal, wTotal);
        y += hh;
        Line();

        foreach (var item in inv.Items)
        {
            float h = Text(item.ProductName, fNormal, right, y, xName, wName);
            Text(Ui.Qty(item.Quantity), fNormal, center, y, xQty, wQty);
            Text(item.UnitPrice.ToString("N2", CultureInfo.InvariantCulture), fNormal, center, y, xPrice, wPrice);
            Text(item.LineTotal.ToString("N2", CultureInfo.InvariantCulture), fNormal, center, y, xTotal, wTotal);
            y += h + 2;
        }
        Line();

        // ===== الإجماليات =====
        string M(decimal v) => v.ToString("N2", CultureInfo.InvariantCulture);
        Row("عدد الأصناف:", inv.Items.Count.ToString(CultureInfo.InvariantCulture), fNormal);
        Row("المجموع:", M(inv.SubTotal), fNormal);
        if (inv.Discount > 0) Row("الخصم:", M(inv.Discount), fNormal);
        if (inv.TaxAmount > 0) Row($"الضريبة ({Ui.Qty(inv.TaxPercent)}%):", M(inv.TaxAmount), fNormal);
        y += 2;
        Row("الإجمالي:", M(inv.Total) + " " + Ui.Currency, fTotal);
        Row("طريقة الدفع:", inv.PaymentMethod ?? "", fNormal);
        if (inv.PaymentMethod == PaymentMethods.Cash && inv.Paid > 0)
        {
            Row("المدفوع:", M(inv.Paid), fNormal);
            Row("الباقي:", M(inv.ChangeDue), fNormal);
        }
        Line();

        if (!string.IsNullOrWhiteSpace(s.ReceiptFooter)) y += Text(s.ReceiptFooter, fNormal, center, y, x, w);
    }

    static void DrawReturn(Graphics g, float pageWidth, SaleReturn ret, AppSettings s)
    {
        const float margin = 6;
        float x = margin;
        float w = pageWidth - margin * 2;
        float y = 4;

        using var fTitle = new Font("Tahoma", 11, FontStyle.Bold);
        using var fBold = new Font("Tahoma", 8, FontStyle.Bold);
        using var fNormal = new Font("Tahoma", 8);
        using var fSmall = new Font("Tahoma", 7);
        using var fTotal = new Font("Tahoma", 10, FontStyle.Bold);
        using var dash = new Pen(Color.Black, 1) { DashStyle = DashStyle.Dash };
        using var box = new Pen(Color.Black, 1.5f);

        using var center = new StringFormat(StringFormatFlags.DirectionRightToLeft) { Alignment = StringAlignment.Center };
        center.SetDigitSubstitution(0, StringDigitSubstitute.None);
        using var right = new StringFormat(StringFormatFlags.DirectionRightToLeft) { Alignment = StringAlignment.Near };
        right.SetDigitSubstitution(0, StringDigitSubstitute.None);
        using var left = new StringFormat(StringFormatFlags.DirectionRightToLeft) { Alignment = StringAlignment.Far };
        left.SetDigitSubstitution(0, StringDigitSubstitute.None);   // أرقام إنجليزية في الإيصال

        float Text(string text, Font font, StringFormat sf, float top, float left0, float width)
        {
            var size = g.MeasureString(text, font, (int)Math.Max(1, width), sf);
            g.DrawString(text, font, Brushes.Black, new RectangleF(left0, top, width, size.Height + 1), sf);
            return size.Height;
        }

        void Line()
        {
            y += 3;
            g.DrawLine(dash, x, y, x + w, y);
            y += 4;
        }

        void Row(string label, string value, Font font)
        {
            float h1 = Text(label, font, right, y, x + w * 0.45f, w * 0.55f);
            float h2 = Text(value, font, left, y, x, w * 0.45f);
            y += Math.Max(h1, h2);
        }

        string M(decimal v) => v.ToString("N2", CultureInfo.InvariantCulture);
        string D(DateTime d) => d.ToString("yyyy/MM/dd  HH:mm", CultureInfo.InvariantCulture);

        // ===== الرأس =====
        y += Text(s.ShopName ?? "", fTitle, center, y, x, w);
        if (!string.IsNullOrWhiteSpace(s.ShopAddress)) y += Text(s.ShopAddress, fSmall, center, y, x, w);
        if (!string.IsNullOrWhiteSpace(s.ShopPhone)) y += Text("هاتف: " + s.ShopPhone, fSmall, center, y, x, w);
        Line();

        // عنوان واضح داخل إطار حتى لا يُخلط بفاتورة بيع
        y += 2;
        float th = g.MeasureString("إيصال مرتجع", fTitle).Height;
        g.DrawRectangle(box, x + w * 0.2f, y, w * 0.6f, th + 4);
        Text("إيصال مرتجع", fTitle, center, y + 2, x, w);
        y += th + 8;

        y += Text($"رقم المرتجع: {ret.Id}", fBold, right, y, x, w);
        y += Text($"من فاتورة رقم: {ret.InvoiceId}" + (ret.InvoiceDate > DateTime.MinValue ? $"  ({ret.InvoiceDate.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)})" : ""), fNormal, right, y, x, w);
        y += Text("تاريخ المرتجع: " + D(ret.CreatedAt), fNormal, right, y, x, w);
        y += Text("بواسطة: " + (ret.UserName ?? ""), fNormal, right, y, x, w);
        Line();

        // ===== الأصناف المرتجعة =====
        float wName = w * 0.44f, wQty = w * 0.14f, wPrice = w * 0.20f, wTotal = w - wName - wQty - wPrice;
        float xName = x + w - wName, xQty = xName - wQty, xPrice = xQty - wPrice, xTotal = x;

        // على الورق 58 مم نصغّر خط العناوين حتى لا تنكسر الكلمات
        using var fHead = new Font("Tahoma", w < 250 ? 6.5f : 8, FontStyle.Bold);
        float hh = Text("الصنف", fHead, right, y, xName, wName);
        Text("الكمية", fHead, center, y, xQty, wQty);
        Text("السعر", fHead, center, y, xPrice, wPrice);
        Text("الإجمالي", fHead, center, y, xTotal, wTotal);
        y += hh;
        Line();

        foreach (var l in ret.Lines)
        {
            float h = Text(l.ProductName + (l.Damaged ? " (تالف)" : ""), fNormal, right, y, xName, wName);
            Text(Ui.Qty(l.ReturnQty), fNormal, center, y, xQty, wQty);
            Text(M(l.UnitPrice), fNormal, center, y, xPrice, wPrice);
            Text(M(l.LineTotal), fNormal, center, y, xTotal, wTotal);
            y += h + 2;
        }
        Line();

        // ===== المبالغ =====
        Row("عدد الأصناف:", ret.Lines.Count.ToString(CultureInfo.InvariantCulture), fNormal);
        Row("قيمة الأصناف:", M(ret.SubTotal), fNormal);
        if (ret.Discount > 0) Row("حصتها من خصم الفاتورة:", "- " + M(ret.Discount), fNormal);
        if (ret.TaxAmount > 0) Row("الضريبة المستردة:", "+ " + M(ret.TaxAmount), fNormal);
        y += 2;
        Row("المبلغ المردود:", M(ret.Total) + " " + Ui.Currency, fTotal);
        Row("طريقة الرد:", ret.PaymentMethod ?? "", fNormal);
        if (!string.IsNullOrWhiteSpace(ret.Reason))
        {
            y += 2;
            y += Text("السبب: " + ret.Reason, fNormal, right, y, x, w);
        }
        Line();

        y += 6;
        y += Text("توقيع العميل: ............................", fNormal, right, y, x, w);
        y += 6;
        y += Text("توقيع الكاشير: ...........................", fNormal, right, y, x, w);
        Line();
        if (!string.IsNullOrWhiteSpace(s.ReceiptFooter)) y += Text(s.ReceiptFooter, fNormal, center, y, x, w);
    }
}
