using Api;
using Domain;
using Samples;
using Xunit;

/// <summary>Pełny przebieg na wygenerowanych wyciągach: plik → import → kategorie → podsumowania → podpowiedzi.</summary>
public class SampleStatementTests
{
    static List<Transaction> ImportAll()
    {
        var mbank = SampleStatements.MBankCsv();
        var revolut = SampleStatements.RevolutCsv();
        var list = new List<Transaction>();
        list.AddRange(CsvImport.Read(mbank, CsvImport.Preview(mbank).Guess!, "mBank").Transactions);
        list.AddRange(CsvImport.Read(revolut, CsvImport.Preview(revolut).Guess!, "Revolut").Transactions);
        list.AddRange(PdfStatement.Read(PdfText.Lines(SampleStatements.PkoPdf()), "PKO").Transactions);
        Transfers.Detect(list);
        Categorizer.Apply(list, []);
        return list;
    }

    [Theory]
    [InlineData("mBank")]
    [InlineData("Revolut")]
    [InlineData("PKO")]
    public void Every_file_imports_all_operations_with_exact_sums(string account)
    {
        var expected = SampleStatements.All().Where(t => t.Account == account).ToList();
        var actual = ImportAll().Where(t => t.Account == account).ToList();
        Assert.Equal(expected.Count, actual.Count);
        Assert.Equal(expected.Sum(t => t.Amount), actual.Sum(t => t.Amount));
        Assert.Equal(expected.Select(t => t.Date).Order(), actual.Select(t => t.Date).Order());
    }

    [Fact]
    public void Monthly_balance_matches_generated_data()
    {
        var all = ImportAll();
        var nov = Budget.Month(all, 2026, 11);
        var expected = SampleStatements.All().Where(t => t.Date.Month == 11 && !t.Description.Contains("WLASNY") && !t.Description.Contains("Top-up")).Sum(t => t.Amount);
        Assert.Equal(expected, nov.Balance);
        Assert.Equal(8450m + 300m, nov.Income);
    }

    [Fact]
    public void Insights_find_subscriptions_small_purchases_and_restaurant_growth()
    {
        var all = ImportAll();
        var subs = Insights.Subscriptions(all).Select(s => s.Name).ToList();
        Assert.Contains(subs, s => s.Contains("Netflix"));
        Assert.Contains(subs, s => s.Contains("Spotify"));
        Assert.Contains(subs, s => s.Contains("Multisport"));
        Assert.DoesNotContain(subs, s => s.Contains("Zabka"));

        var tips = Insights.For(all, 2026, 11);
        Assert.Contains(tips, i => i.Kind == "small" && i.Title.StartsWith("Zabka Warszawa:"));
        Assert.Contains(tips, i => i.Kind == "growth" && i.CategoryId == "restaurants");
        Assert.DoesNotContain(tips, i => i.CategoryId == "groceries" && i.Kind == "growth");   // wydatki konieczne pomijamy
        Assert.All(tips, i => Assert.True(i.YearlySaving > 0));
        var subTip = Assert.Single(tips, i => i.Kind == "subscriptions");
        Assert.DoesNotContain("Wspolnota", subTip.Detail);   // czynsz to wydatek konieczny – nie podpowiadamy rezygnacji
    }

    [Fact]
    public void Yearly_saving_simulation()
    {
        var all = ImportAll();
        var bars = -all.Where(t => t.CategoryId == "bars").Sum(t => t.Amount);
        Assert.Equal(Math.Round(bars / 4 * 12 * 0.3m, 2), Insights.YearlySaving(all, "bars", 30));
    }
}
