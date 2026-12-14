using Domain;
using Xunit;

public class BudgetTests
{
    static Transaction T(int day, decimal amount, string cat, string account = "a") =>
        new() { Date = new(2026, 11, day), Amount = amount, CategoryId = cat, Account = account };

    [Fact]
    public void Month_summary_sums_income_expenses_and_categories()
    {
        var s = Budget.Month([T(1, 5000, "income"), T(2, -300, "groceries"), T(3, -100, "bars"), T(3, -100, "groceries")], 2026, 11);
        Assert.Equal(5000m, s.Income);
        Assert.Equal(500m, s.Expenses);
        Assert.Equal(4500m, s.Balance);
        Assert.Equal(0.9m, s.SavingsRate);
        Assert.Equal("groceries", s.Categories[0].CategoryId);
        Assert.Equal(400m, s.Categories[0].Amount);
        Assert.Equal(0.8m, s.Categories[0].Share);
        Assert.Equal(30, s.Days.Count);
        Assert.Equal(4500m, s.Days[^1].CumulativeBalance);
    }

    [Fact]
    public void Transfers_between_own_accounts_are_detected_and_excluded()
    {
        var list = new List<Transaction> { T(10, -1500, "other", "mBank"), T(11, 1500, "income", "Revolut"), T(11, -40, "bars", "Revolut") };
        Assert.Equal(2, Transfers.Detect(list));
        var s = Budget.Month(list, 2026, 11);
        Assert.Equal(0m, s.Income);
        Assert.Equal(40m, s.Expenses);
    }

    [Fact]
    public void Same_amount_on_same_account_is_not_a_transfer()
    {
        var list = new List<Transaction> { T(10, -100, "x", "a"), T(11, 100, "y", "a") };
        Assert.Equal(0, Transfers.Detect(list));
    }

    [Fact]
    public void Trend_lists_months_in_order()
    {
        var list = new[] { T(5, -10, "x"), new Transaction { Date = new(2026, 9, 1), Amount = -20, CategoryId = "x" } };
        Assert.Equal([9, 11], Budget.Trend(list).Select(m => m.Month));
    }
}
