using System.Globalization;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace DeliveryTracker.Tests.Import;

/// <summary>
/// Builds a fake "Start Driver Delivery Task List" PDF with the same layout as the Bolt Drop files.
/// All names and numbers are invented: real task lists contain customer data and must never be committed.
/// </summary>
internal static class SyntheticTaskListPdf
{
    public sealed record Row(string Issue, string Client, string Customer, string Phone, string Address, string Payment, string Driver);

    private const double FontSize = 9;
    private const double HeaderY = 700;
    private const double RowGap = 22;

    public static byte[] Build(string date, IReadOnlyList<Row> rows, string? footerTotal, int? footerCount = null,
        bool includeHeader = true)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);

        double Width(string text)
        {
            var letters = page.MeasureText(text, FontSize, new PdfPoint(0, 0), font);
            return letters.Count == 0 ? 0 : letters[^1].EndBaseLine.X - letters[0].StartBaseLine.X;
        }

        void At(string text, double left, double y) => page.AddText(text, FontSize, new PdfPoint(left, y), font);

        void Centered(string text, double centerX, double y)
        {
            const double gap = 3;
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var total = words.Sum(Width) + gap * (words.Length - 1);
            var x = centerX - total / 2;
            foreach (var word in words)
            {
                At(word, x, y);
                x += Width(word) + gap;
            }
        }

        // Title (contains the word "Driver" on purpose: it must not be taken for the column header)
        var titleX = 200.0;
        foreach (var word in new[] { "Start", "Driver", "Delivery", "Task", "List" })
        {
            At(word, titleX, 780);
            titleX += Width(word) + 4;
        }
        At(date, 450, 760);

        (string Text, double Left)[] headers =
        [
            ("No", 26), ("Issue", 60), ("Num", 84), ("Client", 140), ("Customer", 196),
            ("Cust", 268), ("Num", 290), ("Cust", 338), ("Address", 360), ("Payment", 448), ("Driver", 508),
        ];
        if (includeHeader)
            foreach (var (text, left) in headers) At(text, left, HeaderY);

        double Right(int i) => headers[i].Left + Width(headers[i].Text);
        double Mid(int i) => headers[i].Left + Width(headers[i].Text) / 2;
        double[] centers =
        [
            Mid(0), (headers[1].Left + Right(2)) / 2, Mid(3), Mid(4),
            (headers[5].Left + Right(6)) / 2, (headers[7].Left + Right(8)) / 2, Mid(9), Mid(10),
        ];

        var y = HeaderY - RowGap;
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            string[] values =
                [(i + 1).ToString(CultureInfo.InvariantCulture), r.Issue, r.Client, r.Customer, r.Phone, r.Address, r.Payment, r.Driver];
            for (var c = 0; c < values.Length; c++) Centered(values[c], centers[c], y);
            y -= RowGap;
        }

        if (footerTotal is not null)
        {
            var fy = y - 10;
            At("Order", 30, fy);
            At("Count", 60, fy);
            At((footerCount ?? rows.Count).ToString(CultureInfo.InvariantCulture), 95, fy);
            At("Total", 300, fy);
            At("Payments", 326, fy);
            At(footerTotal, 450, fy);
        }

        return builder.Build();
    }
}
