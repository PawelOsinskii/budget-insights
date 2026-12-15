using Domain;
using Samples;
using Xunit;

public class StatsTests
{
    static MonthSummary M(int month, decimal expenses, params (string Id, decimal Amount)[] cats) =>
        new(2026, month, 0, expenses, -expenses, 0, cats.Select(c => new CategoryTotal(c.Id, c.Id, "", c.Amount, 1, 0)).ToList(), []);

    [Fact]
    public void Median_of_odd_and_even_lists()
    {
        Assert.Equal(3m, Stats.Median([5, 1, 3]));
        Assert.Equal(2.5m, Stats.Median([4, 1, 2, 3]));
        Assert.Equal(0m, Stats.Median([]));
    }

    [Fact]
    public void Month_far_above_median_is_an_anomaly_with_its_causes()
    {
        var months = new[]
        {
            M(1, 4000, ("groceries", 2000), ("travel", 0)), M(2, 4100, ("groceries", 2100)), M(3, 3900, ("groceries", 1900)),
            M(4, 8000, ("groceries", 2050), ("travel", 3500), ("restaurants", 500)), M(5, 4050, ("groceries", 2000)),
        };
        var a = Assert.Single(Stats.Anomalies(months));
        Assert.Equal((4, 4025m), (a.Month, a.Typical));
        Assert.Equal(99m, a.Percent);
        Assert.Equal(["travel", "restaurants"], a.Causes.Select(c => c.CategoryId));   // groceries +25 zł – drobiazg
        Assert.Equal(3500m, a.Causes[0].Extra);
    }

    [Theory]
    [InlineData(5000, 0)]     // +24% – poniżej progu procentowego
    [InlineData(1400, 1)]     // dużo procentowo, ale +400 zł – poniżej progu kwotowego
    public void Small_deviations_are_not_anomalies(decimal high, int dummy)
    {
        _ = dummy;
        var typical = high == 5000 ? 4030m : 1000m;
        var months = new[] { M(1, typical), M(2, typical), M(3, typical), M(4, high) };
        Assert.Empty(Stats.Anomalies(months));
    }

    [Fact]
    public void Too_few_months_give_no_anomalies() =>
        Assert.Empty(Stats.Anomalies([M(1, 100), M(2, 100), M(3, 9000)]));

    [Fact]
    public void Trend_compares_last_three_months_with_three_before()
    {
        Assert.Equal(50m, Stats.TrendPercent([100, 100, 100, 150, 150, 150]));
        Assert.Equal(0m, Stats.TrendPercent([100, 150, 200]));
    }

    [Fact]
    public void Heat_rows_have_values_per_month_record_month_and_average()
    {
        var rows = Stats.Heat([M(1, 0, ("groceries", 100)), M(2, 0, ("groceries", 300), ("fun", 50)), M(3, 0, ("groceries", 200))]);
        Assert.Equal(["groceries", "fun"], rows.Select(r => r.CategoryId));
        Assert.Equal([100m, 300m, 200m], rows[0].Values);
        Assert.Equal((1, 200m), (rows[0].MaxIndex, rows[0].MonthlyAverage));
        Assert.Equal([0m, 50m, 0m], rows[1].Values);
    }

    [Fact]
    public void Family_sample_july_vacation_is_found_as_anomaly()
    {
        var all = SampleStatementTests.ImportAll();
        var view = Stats.For(all);
        Assert.Equal(12, view.Months.Count);
        var july = Assert.Single(view.Anomalies, a => a.Month == 7);
        Assert.Equal("travel", july.Causes[0].CategoryId);
        Assert.Contains(july.Causes, c => c.CategoryId == "restaurants");
        Assert.Equal(Math.Round(view.Months.Average(m => m.Expenses), 2), view.AverageExpenses);
    }

    [Fact]
    public void People_shares_are_monthly_averages_per_owner()
    {
        var all = SampleStatementTests.ImportAll();
        var owners = SampleFamily.Owners.ToDictionary(x => x.Key, x => x.Value);
        var people = Stats.People(all, owners);
        Assert.Equal(["Jan", "Maria"], people.Select(p => p.Name).Order());
        var months = Budget.Months(all).TakeLast(12).ToHashSet();
        var maria = -all.Where(t => owners[t.Account] == "Maria" && t.IsExpense && !t.IsTransfer && months.Contains((t.Date.Year, t.Date.Month))).Sum(t => t.Amount) / 12;
        Assert.Equal(Math.Round(maria, 2), people.Single(p => p.Name == "Maria").Expenses);
    }

    [Fact]
    public void Savings_plan_lists_subscriptions_tips_and_category_cuts_without_essentials()
    {
        var plan = SavingsPlan.Candidates(SampleStatementTests.ImportAll());
        Assert.Contains(plan, p => p.Key == "sub:netflix.com" && p.Yearly == 49m * 12);
        Assert.Contains(plan, p => p.Key == "cut:bars");
        Assert.DoesNotContain(plan, p => p.Key == "cut:restaurants");   // jest już „powrót do średniej” restauracji
        Assert.DoesNotContain(plan, p => p.CategoryId is "home" or "health" || p.Key == "cut:groceries");
        Assert.Contains(plan, p => p.Key == "tip:growth:restaurants");
        Assert.Contains(plan, p => p.Key == "tip:small:zabka warszawa");
        Assert.True(plan.SequenceEqual(plan.OrderByDescending(p => p.Yearly)));
        Assert.Equal(plan.Count, plan.Select(p => p.Key).Distinct().Count());
    }

    [Fact]
    public void Net_amount_put_on_deposits_counts_payments_in_minus_capital_back()
    {
        Transaction Tx(string kind, string desc, decimal amount) =>
            new() { Id = Guid.NewGuid(), Date = new DateOnly(2026, 4, 1), Kind = kind, Description = desc, Amount = amount, Account = "Bank", IsTransfer = true, CategoryId = Categories.Transfer };
        var list = new[]
        {
            Tx("OPERACJE NA LOKATACH", "Zasil.lokaty 1234 Zlec. PRZYKLADOWY J", -10000m),
            Tx("OPERACJE NA LOKATACH", "Zasil.lokaty 5678 Zlec. PRZYKLADOWY J", -5000m),
            Tx("UZNANIE", "Kap. z lok. 1234", 10000m),
            Tx("PRZELEW WŁASNY", "na wakacje", -2000m),   // zwykły przelew własny – nie lokata
        };
        Assert.Equal(5000m, Stats.DepositsNet(list));
    }
}
