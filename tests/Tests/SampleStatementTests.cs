using Api;
using Domain;
using Samples;
using Xunit;

/// <summary>Pełny przebieg na wygenerowanych wyciągach rodziny: pliki → import → przelewy → kategorie → podsumowania → podpowiedzi.</summary>
public class SampleStatementTests
{
    static readonly SampleFamily F = SampleFamily.Default;

    static IEnumerable<Transaction> Csv(string text, string account) => CsvImport.Read(text, CsvImport.Preview(text).Guess!, account).Transactions;

    internal static List<Transaction> ImportAll()
    {
        var list = new List<Transaction>();
        list.AddRange(Csv(F.MBankCsv(), SampleFamily.MBank));
        list.AddRange(Csv(F.RevolutCsv(), SampleFamily.Revolut));
        list.AddRange(Csv(F.MillenniumCsv(), SampleFamily.Millennium));
        list.AddRange(PdfStatement.Read(PdfText.Lines(F.PkoPdf()), SampleFamily.Pko).Transactions);
        Transfers.Detect(list);
        Categorizer.Apply(list, []);
        return list;
    }

    [Theory]
    [InlineData(SampleFamily.MBank)]
    [InlineData(SampleFamily.Revolut)]
    [InlineData(SampleFamily.Pko)]
    [InlineData(SampleFamily.Millennium)]
    public void Every_file_imports_all_operations_with_exact_sums(string account)
    {
        var expected = F.All().Where(t => t.Account == account).ToList();
        var actual = ImportAll().Where(t => t.Account == account).ToList();
        Assert.Equal(expected.Count, actual.Count);
        Assert.Equal(expected.Sum(t => t.Amount), actual.Sum(t => t.Amount));
        Assert.Equal(expected.Select(t => (t.Date, t.Amount)).Order(), actual.Select(t => (t.Date, t.Amount)).Order());
    }

    [Fact]
    public void Internal_transfers_between_spouses_and_own_accounts_are_found()
    {
        var actual = ImportAll();
        Assert.Equal(F.All().Count(t => t.IsTransfer), actual.Count(t => t.IsTransfer));
        Assert.All(actual.Where(t => t.IsTransfer), t => Assert.Contains(Math.Abs(t.Amount), new[] { 1000m, 1500m }));
    }

    [Fact]
    public void Every_month_matches_the_generated_family_budget()
    {
        var actual = ImportAll();
        foreach (var m in Budget.Months(F.All()))
        {
            var e = Budget.Month(F.All(), m.Year, m.Month);
            var a = Budget.Month(actual, m.Year, m.Month);
            Assert.Equal((e.Income, e.Expenses, e.Balance), (a.Income, a.Expenses, a.Balance));
        }
        Assert.Equal(8450m + 6200m, Budget.Month(actual, 2026, 11).Income);   // dwie pensje, bez przelewów wewnętrznych
    }

    [Fact]
    public void Insights_find_subscriptions_small_purchases_and_restaurant_growth()
    {
        var all = ImportAll();
        var subs = Insights.Subscriptions(all).Select(s => s.Name).ToList();
        Assert.Contains("Netflix.com", subs);
        Assert.Contains("HBO MAX", subs);
        Assert.DoesNotContain(subs, s => s.Contains("Zabka"));

        var tips = Insights.For(all, 2026, 11);
        Assert.Contains(tips, i => i.Kind == "small" && i.Title.StartsWith("Zabka Warszawa:"));
        Assert.Contains(tips, i => i.Kind == "growth" && i.CategoryId == "restaurants");
        Assert.DoesNotContain(tips, i => i.CategoryId == "groceries" && i.Kind == "growth");
        Assert.DoesNotContain("Wspolnota", Assert.Single(tips, i => i.Kind == "subscriptions").Detail);
    }

    [Fact]
    public void Yearly_saving_simulation()
    {
        var all = ImportAll();
        var bars = -all.Where(t => t.CategoryId == "bars" && !t.IsTransfer).Sum(t => t.Amount);
        Assert.Equal(Math.Round(bars / Budget.Months(all).Count * 12 * 0.3m, 2), Insights.YearlySaving(all, "bars", 30));
    }
}
