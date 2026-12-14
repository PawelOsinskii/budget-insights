using Domain;
using Xunit;

public class HouseholdTests
{
    static Transaction T(int day, decimal amount, string text = "ZABKA", string account = "a") =>
        new() { Date = new(2026, 11, day), Amount = amount, Description = text, Account = account };

    [Fact]
    public void Cutoff_is_today_minus_years_limit() =>
        Assert.Equal(new DateOnly(2024, 12, 14), new Household { YearsLimit = 2 }.Cutoff(new DateOnly(2026, 12, 14)));

    [Theory]
    [InlineData(HouseholdMode.Family, 1, "co najmniej dwóch")]
    [InlineData(HouseholdMode.Single, 2, "tylko jedna")]
    public void People_count_must_match_mode(HouseholdMode mode, int people, string error)
    {
        var h = new Household { Mode = mode, People = Enumerable.Range(0, people).Select(i => new Person(Guid.NewGuid(), $"Osoba {i}")).ToList() };
        Assert.Contains(h.Validate(), e => e.Contains(error));
    }

    [Fact]
    public void Names_must_differ_and_years_must_be_allowed()
    {
        var h = new Household { Mode = HouseholdMode.Family, YearsLimit = 4, People = [new(Guid.NewGuid(), "Ania"), new(Guid.NewGuid(), " ania ")] };
        var errors = h.Validate();
        Assert.Contains(errors, e => e.Contains("muszą się różnić"));
        Assert.Contains(errors, e => e.Contains("1, 2, 3 albo 5"));
    }

    [Fact]
    public void Two_identical_coffees_same_day_are_both_kept()
    {
        var plan = ImportFilter.Plan([T(5, -12), T(5, -12)], [], new DateOnly(2020, 1, 1));
        Assert.Equal(2, plan.ToAdd.Count);
        Assert.Equal(0, plan.Duplicates);
    }

    [Fact]
    public void Reimport_and_overlapping_statements_add_only_missing()
    {
        var first = new[] { T(1, -10), T(5, -12), T(5, -12) };
        // drugi wyciąg nakłada się na 5.11 (te same dwie kawy) i ma nową operację 9.11
        var plan = ImportFilter.Plan([T(5, -12), T(5, -12), T(9, -30)], first, new DateOnly(2020, 1, 1));
        Assert.Equal([9], plan.ToAdd.Select(t => t.Date.Day));
        Assert.Equal(2, plan.Duplicates);
    }

    [Fact]
    public void Third_coffee_in_later_file_is_added()
    {
        var plan = ImportFilter.Plan([T(5, -12), T(5, -12), T(5, -12)], [T(5, -12), T(5, -12)], new DateOnly(2020, 1, 1));
        Assert.Single(plan.ToAdd);
    }

    [Fact]
    public void Operations_older_than_cutoff_are_counted_and_skipped()
    {
        var plan = ImportFilter.Plan([T(1, -10), T(2, -10, "X"), T(20, -10)], [], new DateOnly(2026, 11, 3));
        Assert.Equal(2, plan.TooOld);
        Assert.Equal([20], plan.ToAdd.Select(t => t.Date.Day));
    }

    [Fact]
    public void Same_operation_on_another_account_is_not_a_duplicate()
    {
        var plan = ImportFilter.Plan([T(5, -12, account: "b")], [T(5, -12, account: "a")], new DateOnly(2020, 1, 1));
        Assert.Single(plan.ToAdd);
    }
}
