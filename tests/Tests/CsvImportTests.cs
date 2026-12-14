using System.Text;
using Domain;
using Xunit;

public class CsvImportTests
{
    [Theory]
    [InlineData("-1 234,56", -1234.56)]
    [InlineData("1.234,56 PLN", 1234.56)]
    [InlineData("-1234.56", -1234.56)]
    [InlineData("+25,00", 25.00)]
    [InlineData("1,234.50", 1234.50)]
    [InlineData("-12,5", -12.5)]
    public void Amounts_in_polish_and_english_notation(string text, double expected) =>
        Assert.Equal((decimal)expected, CsvImport.ParseAmount(text));

    [Theory]
    [InlineData("03.11.2026")]
    [InlineData("2026-11-03")]
    [InlineData("2026-11-03 14:22:10")]
    [InlineData("03/11/2026")]
    public void Dates_in_common_formats(string text) =>
        Assert.Equal(new DateOnly(2026, 11, 3), CsvImport.ParseDate(text));

    [Fact]
    public void Header_found_below_bank_info_lines()
    {
        var csv = "Bank;\nOkres;01.11.2026;\n\n#Data operacji;#Opis operacji;#Kwota;\n2026-11-02;\"ŻABKA; sklep\";-12,50 PLN;\n";
        var m = CsvImport.Preview(csv).Guess!;
        var r = CsvImport.Read(csv, m, "mBank");
        var t = Assert.Single(r.Transactions);
        Assert.Equal(-12.50m, t.Amount);
        Assert.Equal("ŻABKA; sklep", t.Description);
        Assert.Empty(r.Errors);
    }

    [Fact]
    public void Separate_debit_and_credit_columns()
    {
        var csv = "Data;Kontrahent;Opis;Obciążenia;Uznania\n01.11.2026;BIEDRONKA;zakupy;45,10;\n02.11.2026;FIRMA;pensja;;5000,00\n";
        var r = CsvImport.Read(csv, CsvImport.Preview(csv).Guess!, "PKO");
        Assert.Equal([-45.10m, 5000.00m], r.Transactions.Select(t => t.Amount));
        Assert.Equal("BIEDRONKA", r.Transactions[0].Counterparty);
    }

    [Fact]
    public void Bad_rows_are_reported_not_fatal()
    {
        var csv = "Data;Opis;Kwota\nwczoraj;kawa;-10\n01.11.2026;kawa;-10\n";
        var r = CsvImport.Read(csv, CsvImport.Preview(csv).Guess!, "x");
        Assert.Single(r.Transactions);
        Assert.Contains("wczoraj", Assert.Single(r.Errors));
    }

    [Fact]
    public void Windows_1250_files_are_decoded()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding(1250).GetBytes("Opis: Żabka łódź");
        Assert.Equal("Opis: Żabka łódź", CsvImport.Decode(bytes));
    }

    [Fact]
    public void Same_operation_has_same_duplicate_key()
    {
        var a = new Transaction { Account = "m", Date = new(2026, 11, 1), Amount = -5, Description = "KAWA  " };
        var b = new Transaction { Account = "m", Date = new(2026, 11, 1), Amount = -5, Description = "kawa" };
        Assert.Equal(CsvImport.Key(a), CsvImport.Key(b));
    }
}
