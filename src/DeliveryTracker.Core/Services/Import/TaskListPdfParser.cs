using System.Globalization;
using UglyToad.PdfPig;

namespace DeliveryTracker.Core.Services.Import;

/// <summary>سطر طلبية مقري من ملف PDF.</summary>
public record TaskListRow(
    int No,
    string IssueNum,
    string Client,
    string Customer,
    string Phone,
    string Address,
    decimal Amount,
    string Driver);

/// <summary>ملف «Task List» مقري: اليوم، الطلبيات، ومجموع آخر الملف للتأكّد.</summary>
public class TaskListFile
{
    public string FileName { get; init; } = string.Empty;
    public DateTime? Date { get; set; }
    public List<TaskListRow> Rows { get; } = [];

    /// <summary>من سطر «Order Count ... Total Payments ...» آخر الملف.</summary>
    public int? FooterCount { get; set; }
    public decimal? FooterTotal { get; set; }

    public List<string> Warnings { get; } = [];

    public decimal RowsTotal => Rows.Sum(r => r.Amount);
}

/// <summary>
/// بيقرا ملف PDF تبع «Start Driver Delivery Task List» (Bolt Drop).
/// الجدول مش جدول حقيقي بالـ PDF: منلاقي الأعمدة من مكان العناوين (Issue Num, Client, ...)،
/// ومنلاقي السطور من أرقام عمود «No». الكلام اللي على سطرين (متل «maasal alamir») بينضمّ لسطره.
/// الصفحات اللي بعد الأولى ما فيها عناوين: منستعمل نفس الأعمدة.
/// </summary>
public static class TaskListPdfParser
{
    private const int ColNo = 0, ColIssue = 1, ColClient = 2, ColCustomer = 3,
        ColPhone = 4, ColAddress = 5, ColPayment = 6, ColDriver = 7, ColumnCount = 8;

    private static readonly string[] DateFormats = ["d/M/yyyy", "dd/MM/yyyy", "d-M-yyyy", "yyyy-MM-dd"];

    /// <summary>كلمة مع مكانها. Y من فوق لتحت (عكس الـ PDF).</summary>
    private sealed record Word(string Text, double Left, double Right, double Top, double Bottom)
    {
        public double Cx => (Left + Right) / 2;
        public double Cy => (Top + Bottom) / 2;
    }

    public static TaskListFile Parse(byte[] pdf, string fileName)
    {
        var result = new TaskListFile { FileName = fileName };
        double[]? bounds = null;

        using var document = PdfDocument.Open(pdf);
        foreach (var page in document.GetPages())
        {
            var height = page.Height;
            var words = page.GetWords()
                .Where(w => !string.IsNullOrWhiteSpace(w.Text))
                .Select(w => new Word(
                    w.Text.Trim(),
                    w.BoundingBox.Left,
                    w.BoundingBox.Right,
                    height - w.BoundingBox.Top,
                    height - w.BoundingBox.Bottom))
                .ToList();

            // ---------- التاريخ (أوّل تاريخ بالملف) ----------
            if (result.Date is null)
            {
                foreach (var w in words)
                {
                    if (DateTime.TryParseExact(w.Text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    {
                        result.Date = d.Date;
                        break;
                    }
                }
            }

            // ---------- العناوين: منها حدود الأعمدة ----------
            var headerBottom = double.MinValue;
            var header = FindHeader(words);
            if (header is not null)
            {
                bounds = header.Value.Bounds;
                headerBottom = header.Value.Bottom;
            }
            if (bounds is null) continue;

            // ---------- سطر المجموع آخر الملف ----------
            var footerTop = double.MaxValue;
            var orderWord = words.FirstOrDefault(w =>
                w.Text.Equals("Order", StringComparison.OrdinalIgnoreCase)
                && words.Any(x => x.Text.Equals("Count", StringComparison.OrdinalIgnoreCase) && Math.Abs(x.Cy - w.Cy) < 4));
            if (orderWord is not null)
            {
                footerTop = orderWord.Top - 0.5;
                var numbers = words
                    .Where(x => Math.Abs(x.Cy - orderWord.Cy) < 4)
                    .OrderBy(x => x.Left)
                    .Select(x => x.Text)
                    .Where(t => decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                    .ToList();
                if (numbers.Count >= 1 && int.TryParse(numbers[0], out var count)) result.FooterCount = count;
                if (numbers.Count >= 2 && decimal.TryParse(numbers[^1], NumberStyles.Number, CultureInfo.InvariantCulture, out var total))
                    result.FooterTotal = total;
            }

            var body = words.Where(w => w.Cy > headerBottom && w.Cy < footerTop && !IsPageNumber(w.Text)).ToList();

            // ---------- السطور: رقم بعمود No ومعه رقم بعمود Issue Num ----------
            var anchors = body
                .Where(w => Column(w.Cx, bounds) == ColNo && int.TryParse(w.Text, out _))
                .Where(a => body.Any(x => Column(x.Cx, bounds) == ColIssue && IsDigits(x.Text) && Math.Abs(x.Cy - a.Cy) < 4))
                .OrderBy(a => a.Cy)
                .ToList();
            if (anchors.Count == 0) continue;

            var ys = anchors.Select(a => a.Cy).ToList();
            var gap = TypicalGap(ys);

            for (var i = 0; i < anchors.Count; i++)
            {
                var lo = i > 0 ? (ys[i - 1] + ys[i]) / 2 : ys[i] - gap / 2 - 6;
                var hi = i + 1 < ys.Count ? (ys[i] + ys[i + 1]) / 2 : ys[i] + gap / 2 + 6;

                var cells = Enumerable.Range(0, ColumnCount).Select(_ => new List<Word>()).ToArray();
                foreach (var w in body.Where(w => w.Cy >= lo && w.Cy < hi))
                    cells[Column(w.Cx, bounds)].Add(w);

                string Cell(int c, string separator = " ") =>
                    string.Join(separator, cells[c].OrderBy(w => Math.Round(w.Top)).ThenBy(w => w.Left).Select(w => w.Text)).Trim();

                var no = int.Parse(anchors[i].Text, CultureInfo.InvariantCulture);
                var issue = Cell(ColIssue, string.Empty);
                var amountText = Cell(ColPayment, string.Empty);

                if (!decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                {
                    result.Warnings.Add($"سطر {no} (طلبية {issue}): ما قدرنا نقرا المبلغ «{amountText}».");
                    amount = 0;
                }

                result.Rows.Add(new TaskListRow(
                    no,
                    issue,
                    Cell(ColClient),
                    Cell(ColCustomer),
                    Cell(ColPhone, string.Empty),
                    Cell(ColAddress),
                    amount,
                    Cell(ColDriver)));
            }
        }

        // ---------- تأكيد ----------
        if (bounds is null)
            result.Warnings.Add("ما لقينا جدول الطلبيات (عناوين Issue Num, Customer, ...). يمكن الملف مصوّر (scan) أو بشكل تاني.");
        if (result.Date is null)
            result.Warnings.Add("ما لقينا التاريخ بالملف. اختار اليوم بإيدك.");
        if (result.FooterCount is int fc && fc != result.Rows.Count)
            result.Warnings.Add($"الملف بيقول {fc} طلبية، ونحنا قرينا {result.Rows.Count}. راجع الملف.");
        if (result.FooterTotal is decimal ft && ft != result.RowsTotal)
            result.Warnings.Add($"مجموع الملف {ft:0.00} ومجموع اللي قريناه {result.RowsTotal:0.00}. راجع المبالغ.");

        return result;
    }

    /// <summary>بيلاقي سطر العناوين وبيحسب حدود الأعمدة (نص المسافة بين كل عنوانين).</summary>
    private static (double[] Bounds, double Bottom)? FindHeader(List<Word> words)
    {
        var issue = words.FirstOrDefault(w => w.Text.Equals("Issue", StringComparison.OrdinalIgnoreCase));
        if (issue is null) return null;

        // بس كلمات نفس سطر العناوين (حتى «Driver» تبع العنوان الكبير ما تنحسب)
        var line = words.Where(w => Math.Abs(w.Cy - issue.Cy) < 8).OrderBy(w => w.Left).ToList();
        Word? Find(string text, int nth = 0) =>
            line.Where(w => w.Text.Equals(text, StringComparison.OrdinalIgnoreCase)).Skip(nth).FirstOrDefault();

        var no = words
            .Where(w => (w.Text == "No" || w.Text == "No." || w.Text == "#") && Math.Abs(w.Cy - issue.Cy) < 15 && w.Right <= issue.Left)
            .OrderBy(w => w.Left)
            .FirstOrDefault();
        var issueNum = Find("Num", 0);
        var client = Find("Client");
        var customer = Find("Customer");
        var cust1 = Find("Cust", 0);
        var custNum = Find("Num", 1);
        var cust2 = Find("Cust", 1);
        var address = Find("Address");
        var payment = Find("Payment");
        var driver = Find("Driver");

        if (issueNum is null || client is null || customer is null || cust1 is null || custNum is null
            || cust2 is null || address is null || payment is null || driver is null)
            return null;

        double[] centers =
        [
            no?.Cx ?? issue.Left - 25,
            (issue.Left + issueNum.Right) / 2,
            client.Cx,
            customer.Cx,
            (cust1.Left + custNum.Right) / 2,
            (cust2.Left + address.Right) / 2,
            payment.Cx,
            driver.Cx,
        ];

        var bounds = new double[ColumnCount - 1];
        for (var i = 0; i < bounds.Length; i++)
            bounds[i] = (centers[i] + centers[i + 1]) / 2;

        var bottom = words
            .Where(w => w.Cy >= issue.Cy - 15 && w.Cy <= issue.Cy + 12)
            .Max(w => w.Bottom);

        return (bounds, bottom);
    }

    private static int Column(double x, double[] bounds)
    {
        for (var i = 0; i < bounds.Length; i++)
            if (x < bounds[i]) return i;
        return bounds.Length;
    }

    /// <summary>المسافة العادية بين سطرين (الوسيط، حتى السطور العالية ما تخرّب).</summary>
    private static double TypicalGap(List<double> ys)
    {
        if (ys.Count < 2) return 20;
        var gaps = ys.Zip(ys.Skip(1), (a, b) => b - a).OrderBy(g => g).ToList();
        return gaps[gaps.Count / 2];
    }

    private static bool IsDigits(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);

    /// <summary>«1/2» تحت الصفحة.</summary>
    private static bool IsPageNumber(string text)
    {
        var parts = text.Split('/');
        return parts.Length == 2 && IsDigits(parts[0]) && IsDigits(parts[1]) && parts[0].Length <= 3 && parts[1].Length <= 3;
    }
}
