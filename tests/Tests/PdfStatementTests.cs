using Domain;
using Xunit;

public class PdfStatementTests
{
    [Fact]
    public void Unsigned_amounts_get_direction_from_balance_change()
    {
        var lines = new[]
        {
            "Saldo poczatkowe 1 000,00",
            "02.11.2026 PLATNOSC KARTA ORLEN 200,00 800,00",
            "05.11.2026 UZNANIE PRZELEW 50,00 850,00",
        };
        var r = PdfStatement.Read(lines, "PKO");
        Assert.Equal([-200m, 50m], r.Transactions.Select(t => t.Amount));
        Assert.Equal("PLATNOSC KARTA ORLEN", r.Transactions[0].Description);
    }

    [Fact]
    public void Signed_amounts_are_kept_and_continuation_lines_join_description()
    {
        var lines = new[] { "2026-11-03 2026-11-04 Przelew -1 250,00 PLN", "do: Wspolnota Mieszkaniowa", "tytul: czynsz", "Strona 1 z 2" };
        var t = Assert.Single(PdfStatement.Read(lines, "x").Transactions);
        Assert.Equal(-1250m, t.Amount);
        Assert.Equal(new DateOnly(2026, 11, 3), t.Date);
        Assert.Contains("Wspolnota Mieszkaniowa", t.Description);
    }

    [Fact]
    public void Summary_lines_are_skipped_and_missing_amount_reported()
    {
        var r = PdfStatement.Read(["01.11.2026 Saldo koncowe 900,00", "02.11.2026 Opis bez kwoty"], "x");
        Assert.Empty(r.Transactions);
        Assert.Single(r.Errors);
    }

    [Fact]
    public void Without_balance_income_words_decide_direction()
    {
        var r = PdfStatement.Read(["01.11.2026 WYNAGRODZENIE 5 000,00", "02.11.2026 SKLEP 20,00"], "x");
        Assert.Equal([5000m, -20m], r.Transactions.Select(t => t.Amount));
    }

    [Fact]
    public void Number_in_description_does_not_merge_with_amount_column()
    {
        var r = PdfStatement.Read(["Saldo poczatkowe 1 000,00", "02.11.2026 | PLATNOSC ORLEN STACJA 77 | 200,00 | 800,00"], "PKO");
        var t = Assert.Single(r.Transactions);
        Assert.Equal(-200m, t.Amount);
        Assert.Equal("PLATNOSC ORLEN STACJA 77", t.Description);
    }

    [Theory]
    [InlineData("10.08.2024 | WYNAGRODZENIE | 6200,00 | 10478,76", 6200)]
    [InlineData("10.08.2024 | WYNAGRODZENIE | 6 200,00 | 10 478,76", 6200)]
    [InlineData("10.08.2024 | WYNAGRODZENIE | 12345,67 | 20000,00", 12345.67)]
    [InlineData("11.08.2024 | UZNANIE PRZELEW JAN PRZYKLADOWY 1000,00 | 11478,76", 1000)]
    public void Amounts_over_thousand_with_and_without_separators(string line, double expected)
    {
        var t = Assert.Single(PdfStatement.Read([line], "x").Transactions);
        Assert.Equal((decimal)expected, Math.Abs(t.Amount));
    }
}
