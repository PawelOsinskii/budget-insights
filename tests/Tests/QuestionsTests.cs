using Domain;
using Xunit;

public class QuestionsTests
{
    static readonly DateOnly Start = new(2026, 1, 5);

    static Transaction T(DateOnly d, decimal amount, string party, string? category = null, bool manual = false) =>
        new() { Id = Guid.NewGuid(), Date = d, Amount = amount, Counterparty = party, Description = "", CategoryId = category ?? Categorizer.For(new() { Amount = amount, Counterparty = party }, []), CategoryManual = manual };

    static List<Transaction> Weekly(string party, decimal amount, int n, int every = 7) =>
        Enumerable.Range(0, n).Select(i => T(Start.AddDays(i * every), -amount, party)).ToList();

    [Theory]
    [InlineData(7, "co tydzień")]
    [InlineData(14, "co 2 tygodnie")]
    [InlineData(30, "co miesiąc")]
    public void Cadence_is_detected(int every, string expected) =>
        Assert.Equal(expected, Questions.Cadence(Enumerable.Range(0, 6).Select(i => Start.AddDays(i * every)).ToList()));

    [Fact]
    public void Cadence_tolerates_small_shifts_and_real_months()
    {
        Assert.Equal("co tydzień", Questions.Cadence([Start, Start.AddDays(6), Start.AddDays(14), Start.AddDays(21), Start.AddDays(29)]));
        Assert.Equal("co miesiąc", Questions.Cadence([new(2026, 1, 31), new(2026, 2, 28), new(2026, 3, 31), new(2026, 4, 30)]));
    }

    [Fact]
    public void Irregular_or_too_few_payments_have_no_cadence()
    {
        Assert.Null(Questions.Cadence([Start, Start.AddDays(7), Start.AddDays(14)]));
        Assert.Null(Questions.Cadence([Start, Start.AddDays(3), Start.AddDays(20), Start.AddDays(22), Start.AddDays(50)]));
    }

    [Fact]
    public void Weekly_cash_withdrawal_of_same_amount_is_one_recurring_question()
    {
        var q = Assert.Single(Questions.For(Weekly("BANKOMAT PKO 0123", 200, 8)));
        Assert.Equal("recurring", q.Kind);
        Assert.Equal("Co tydzień wypłata gotówki 200,00 zł", q.Title);
        Assert.Equal(("bankomat pko", 200m, 8, 1600m), (q.Phrase, q.Amount, q.Count, q.Total));
    }

    [Fact]
    public void Weekly_blik_to_a_person_asks_what_it_is()
    {
        var q = Assert.Single(Questions.For(Weekly("ANNA NOWAK", 150, 5)));
        Assert.Equal("Co tydzień 150,00 zł dla: Anna Nowak", q.Title);
        Assert.Equal("co tydzień", q.Cadence);
    }

    [Fact]
    public void Other_cash_withdrawals_are_single_questions_small_ones_skipped()
    {
        var list = Questions.For([T(Start, -400, "BANKOMAT"), T(Start.AddDays(9), -20, "BANKOMAT"), T(Start.AddDays(40), -300, "BANKOMAT")]);
        Assert.Equal([400m, 300m], list.Select(q => q.Total));
        Assert.All(list, q => Assert.Equal("cash", q.Kind));
    }

    [Fact]
    public void Unknown_merchants_are_grouped_and_sorted_by_total()
    {
        var list = Questions.For([T(Start, -30, "FIRMA XYZ"), T(Start.AddDays(3), -45, "FIRMA XYZ"), T(Start, -500, "JAKIS SKLEP")]);
        Assert.Equal(["Jakis Sklep", "Firma XYZ"], list.Select(q => q.Title));
        Assert.Equal(2, list[1].Count);
    }

    [Fact]
    public void Known_manual_and_dismissed_operations_are_not_asked()
    {
        var list = new List<Transaction> { T(Start, -50, "BIEDRONKA"), T(Start, -60, "FIRMA XYZ", Categories.Other, manual: true), T(Start, -70, "INNA FIRMA") };
        Assert.Single(Questions.For(list));
        Assert.Empty(Questions.For(list, new HashSet<string> { "unk:inna firma" }));
    }

    [Fact]
    public void Rule_with_amount_catches_only_that_amount()
    {
        var rules = new List<CategoryRule> { new("bankomat pko", "education", 200m) };
        Assert.Equal("education", Categorizer.For(T(Start, -200, "BANKOMAT PKO 0123"), rules));
        Assert.Equal(Categories.Cash, Categorizer.For(T(Start, -300, "BANKOMAT PKO 0123"), rules));
    }

    [Fact]
    public void Split_must_sum_to_the_amount_and_use_expense_categories()
    {
        var t = T(Start, -400, "BANKOMAT");
        Assert.Empty(Questions.ValidateSplit(t, [new("groceries", 250), new("education", 150)]));
        Assert.Contains(Questions.ValidateSplit(t, [new("groceries", 250), new("education", 100)]), e => e.Contains("razem dać 400,00 zł"));
        Assert.Contains(Questions.ValidateSplit(t, [new("groceries", 400), new("income", 0)]), e => e.Contains("większe od zera"));
        Assert.Contains(Questions.ValidateSplit(t, [new("groceries", 200), new("income", 200)]), e => e.Contains("kategorię wydatku"));
    }

    [Fact]
    public void Split_operation_counts_in_each_category()
    {
        var t = T(Start, -400, "BANKOMAT");
        var expanded = Questions.Expand([t], new Dictionary<Guid, IReadOnlyList<SplitPart>> { [t.Id] = [new("groceries", 250), new("education", 150)] });
        var month = Budget.Month(expanded, 2026, 1);
        Assert.Equal(400m, month.Expenses);
        Assert.Equal([("groceries", 250m), ("education", 150m)], month.Categories.Select(c => (c.CategoryId, c.Amount)));
    }

    [Theory]
    [InlineData("PIEKARNIA U JOZEFA", true)]
    [InlineData("JOZEFA PIEKARNIA", true)]
    [InlineData("PIEKARNIA U JOZEFINY", false)]
    public void Multi_word_rule_matches_all_words_even_with_words_between(string party, bool match)
    {
        var rules = new List<CategoryRule> { new("piekarnia jozefa", "groceries") };
        Assert.Equal(match ? "groceries" : Categories.Other, Categorizer.For(T(Start, -10, party), rules));
    }
}
