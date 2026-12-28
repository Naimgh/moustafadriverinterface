using DeliveryTracker.Core.Services.Import;
using Row = DeliveryTracker.Tests.Import.SyntheticTaskListPdf.Row;

namespace DeliveryTracker.Tests.Import;

public class TaskListPdfParserTests
{
    private static readonly Row[] ThreeRows =
    [
        new("100231", "Shop", "Ali Test", "70123451", "Hamra Beirut", "10.00", "Test Driver"),
        new("100232", "Shop", "Sara Demo", "70123452", "Verdun", "15.50", "Test Driver"),
        new("100233", "Shop", "Omar Fake", "70123453", "Achrafieh", "20.00", "Test Driver"),
    ];

    [Fact]
    public void Reads_every_column_of_every_row()
    {
        var pdf = SyntheticTaskListPdf.Build("20/12/2026", ThreeRows, footerTotal: "45.50");

        var file = TaskListPdfParser.Parse(pdf, "list.pdf");

        Assert.Equal(new DateTime(2026, 12, 20), file.Date);
        Assert.Equal(3, file.Rows.Count);

        var first = file.Rows[0];
        Assert.Equal(1, first.No);
        Assert.Equal("100231", first.IssueNum);
        Assert.Equal("Shop", first.Client);
        Assert.Equal("Ali Test", first.Customer);
        Assert.Equal("70123451", first.Phone);
        Assert.Equal("Hamra Beirut", first.Address);
        Assert.Equal(10.00m, first.Amount);
        Assert.Equal("Test Driver", first.Driver);

        Assert.Equal(new[] { "100231", "100232", "100233" }, file.Rows.Select(r => r.IssueNum));
    }

    [Fact]
    public void Footer_matches_rows_so_there_are_no_warnings()
    {
        var file = TaskListPdfParser.Parse(SyntheticTaskListPdf.Build("20/12/2026", ThreeRows, "45.50"), "list.pdf");

        Assert.Equal(3, file.FooterCount);
        Assert.Equal(45.50m, file.FooterTotal);
        Assert.Equal(45.50m, file.RowsTotal);
        Assert.Empty(file.Warnings);
    }

    [Fact]
    public void Wrong_footer_total_or_count_gives_a_warning()
    {
        var file = TaskListPdfParser.Parse(
            SyntheticTaskListPdf.Build("20/12/2026", ThreeRows, footerTotal: "99.00", footerCount: 4), "list.pdf");

        Assert.Equal(3, file.Rows.Count);
        Assert.Equal(2, file.Warnings.Count); // one for the count, one for the total
    }

    [Fact]
    public void File_without_the_table_header_gives_a_warning_and_no_rows()
    {
        var file = TaskListPdfParser.Parse(
            SyntheticTaskListPdf.Build("20/12/2026", ThreeRows, "45.50", includeHeader: false), "list.pdf");

        Assert.Empty(file.Rows);
        Assert.NotEmpty(file.Warnings);
    }

    [Fact]
    public void Unreadable_amount_becomes_zero_with_a_warning()
    {
        Row[] rows = [new("100241", "Shop", "Ali Test", "70123451", "Hamra", "abc", "Test Driver")];

        var file = TaskListPdfParser.Parse(SyntheticTaskListPdf.Build("20/12/2026", rows, footerTotal: null), "list.pdf");

        Assert.Single(file.Rows);
        Assert.Equal(0m, file.Rows[0].Amount);
        Assert.Single(file.Warnings);
    }
}
