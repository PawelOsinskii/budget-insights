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

    [Fact]
    public void Mbank_like_export_reads_operation_kind_title_and_own_account_from_the_header()
    {
        var preamble = string.Concat(Enumerable.Range(1, 30).Select(i => $"Linia wstępu {i};\n")) + "\t\tSkrytka;\n";   // długi wstęp jak w mBanku
        var text = preamble + "#Klient;\nJAN PRZYKLADOWY;\n#Numer rachunku;\n11 2222 3333 4444 5555 6666 8888;\n\n" +
            "#Data księgowania;#Data operacji;#Opis operacji;#Tytuł;#Nadawca/Odbiorca;#Numer konta;#Kwota;#Saldo po operacji;\n" +
            "2026-03-02;2026-03-02;PRZELEW ZEWNĘTRZNY WYCHODZĄCY;\"Czynsz marzec\";\"WSPOLNOTA MIESZKANIOWA DLUGA 1\";'99000000000000000000000000';-800,00;1 200,00;\n";
        var m = CsvImport.Preview(text).Guess!;
        var t = Assert.Single(CsvImport.Read(text, m, "mBank").Transactions);
        Assert.Equal("PRZELEW ZEWNĘTRZNY WYCHODZĄCY", t.Kind);
        Assert.Equal("Czynsz marzec", t.Description);
        Assert.Equal("WSPOLNOTA MIESZKANIOWA DLUGA 1", t.Counterparty);
        Assert.Equal("8888", t.SubAccount);   // nasz rachunek z nagłówka, nie „#Numer konta” kontrahenta
    }

    [Fact]
    public void Unescaped_quote_inside_a_name_does_not_swallow_the_rest_of_the_file()
    {
        var text = "\"Data\",\"Opis\",\"Kwota\"\r\n" +
            "\"2026-03-01\",\"RESTAURACJA  \"U KOWALA  , KRAKOW\",\"-10.0\"\r\n" +
            "\"2026-03-02\",\"PIEKARNIA , KRAKOW\",\"-5.5\"\r\n" +
            "\"2026-03-03\",\"Sklep \"\"Pod Lipa\"\"\",\"-3.0\"\r\n";
        var r = CsvImport.Read(text, CsvImport.Preview(text).Guess!, "Karta");
        Assert.Equal([-10m, -5.5m, -3m], r.Transactions.Select(t => t.Amount));
        Assert.Equal("RESTAURACJA \"U KOWALA , KRAKOW", r.Transactions[0].Description);   // spacje scalone przy odczycie
        Assert.Equal("Sklep \"Pod Lipa\"", r.Transactions[2].Description);
    }
}
