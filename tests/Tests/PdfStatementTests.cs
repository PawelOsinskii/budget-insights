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

    /// <summary>Układ wyciągu PKO BP (dane wymyślone): linia operacji z typem i kwotą, potem data waluty i opis.</summary>
    static readonly string[] Pko =
    [
        "www.pkobp.pl, infolinia: 800 000 000",
        "Nr rachunku/karty: 11 2222 3333 4444 5555 6666 7777",
        "Data operacji Identyfikator operacji | TYP OPERACJI | Kwota operacji | Saldo",
        "Data waluty | Opis operacji",
        "01.03.2026 | 1111AA00000000001 | ZAKUP PRZY UŻYCIU KARTY | -12,50 | 987,50",
        "28.02.2026 | Karta:400000******1234 Lokalizacja: KAWIARNIA POD LIPA KRAKOW PL Nr ref:",
        "00000000000000000000001",
        "Kwota oryg.: 12,50 PLN",
        "05.03.2026 | 1111AA00000000002 | KREDYT - SPŁATA RATY | -1 200,00 | -212,50",
        "05.03.2026 | KAPITAŁ: 1000,00 ODSETKI: 200,00 ODSETKI SKAPIT.: 0,00",
        "ODSETKI KARNE: 0,00 99000000000000000000000000",
        "Saldo do przeniesienia | -212,50",
        "Niniejszy dokument jest wydrukiem z systemu informatycznego PKO Banku Polskiego SA",
        "Saldo z przeniesienia | -212,50",
        "Data operacji Identyfikator operacji | TYP OPERACJI | Kwota operacji | Saldo",
        "10.03.2026 | 1111AA00000000003 | PRZELEW PRZYCHODZĄCY | 2 500,00 | 2 287,50",
        "10.03.2026 | Zwrot za wycieczke 12 3456 7890 1234 5678 9012 3456 JAN PRZYKLADOWY UL. DLUGA 1",
        "00-001 WARSZAWA Data dokumentu: 10.03.2026",
        "11.03.2026 | 1111AA00000000004 | UZNANIE VISA DIRECT | 0,00 | 2 287,50",
        "11.03.2026 | 0000 KAUCJOMAT",
        "Saldo końcowe | 2 287,50",
    ];

    [Fact]
    public void Pko_statement_takes_amounts_from_the_amount_column_and_kind_from_the_type_column()
    {
        var r = PdfStatement.Read(Pko, "PKO");
        Assert.Empty(r.Errors);
        Assert.Equal([-12.50m, -1200m, 2500m], r.Transactions.Select(t => t.Amount));   // „KAPITAŁ: 1000,00” to nie kwota, 0,00 pominięte
        Assert.Equal(["ZAKUP PRZY UŻYCIU KARTY", "KREDYT - SPŁATA RATY", "PRZELEW PRZYCHODZĄCY"], r.Transactions.Select(t => t.Kind));
        Assert.Equal([new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 5), new DateOnly(2026, 3, 10)], r.Transactions.Select(t => t.Date));
        Assert.All(r.Transactions, t => Assert.Equal("7777", t.SubAccount));
        Assert.All(r.Transactions, t => Assert.DoesNotContain("Niniejszy", t.Text));
    }

    [Fact]
    public void Pko_card_payment_counterparty_is_the_location_and_transfer_splits_title_and_name()
    {
        var r = PdfStatement.Read(Pko, "PKO");
        Assert.Equal("KAWIARNIA POD LIPA KRAKOW", r.Transactions[0].Counterparty);
        Assert.Equal("Zwrot za wycieczke", r.Transactions[2].Description);
        Assert.Equal("JAN PRZYKLADOWY UL. DLUGA 1 00-001 WARSZAWA", r.Transactions[2].Counterparty);
    }

    [Fact]
    public void Pko_loan_instalment_is_a_loan_not_a_fee()
    {
        var r = PdfStatement.Read(Pko, "PKO");
        Categorizer.Apply(r.Transactions, []);
        Assert.Equal(["restaurants", "loans"], r.Transactions.Take(2).Select(t => t.CategoryId));
    }
}
