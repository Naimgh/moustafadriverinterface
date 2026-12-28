using DeliveryTracker.Core.Services;
using DeliveryTracker.Core.Services.Import;

namespace DeliveryTracker.Tests.Unit;

public class TextRulesTests
{
    [Theory]
    [InlineData("03 123-456", "03123456")]
    [InlineData("  +961 3 123 456 ", "+9613123456")]
    [InlineData("٠٣١٢٣٤٥٦", "03123456")]   // Arabic-Indic digits become 0-9
    [InlineData("(70) 12.34.56", "70123456")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizePhone_keeps_digits_and_a_leading_plus(string? input, string expected)
        => Assert.Equal(expected, DriverService.NormalizePhone(input));

    [Theory]
    [InlineData("  Mostafa   Jnub ", "mostafa jnub")]
    [InlineData("HAMRA", "hamra")]
    [InlineData(null, "")]
    public void Import_normalize_lowercases_and_collapses_spaces(string? input, string expected)
        => Assert.Equal(expected, ImportService.Normalize(input));

    [Theory]
    [InlineData(1.5, "1.5 $")]
    [InlineData(2, "2 $")]
    [InlineData(12.25, "12.25 $")]
    public void Money_shows_up_to_two_decimals_and_the_symbol(double amount, string expected)
        => Assert.Equal(expected, new GeneralSettings().Money((decimal)amount));
}
