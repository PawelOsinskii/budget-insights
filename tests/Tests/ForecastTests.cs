using Domain;
using Xunit;

public class ForecastTests
{
    static readonly DateOnly Today = new(2026, 12, 14);

    static Transaction T(int year, int month, int day, decimal amount, string party, string? category = null) => new()
    {
        Id = Guid.NewGuid(), Date = new(year, month, day), Amount = amount, Currency = "PLN", Description = party, Counterparty = party,
        Account = "konto", CategoryId = category ?? (amount > 0 ? "income" : "groceries"),
    };

    /// <summary>12 miesięcy (12.2025–11.2026): pensja 8000, zakupy 3000, rata 1200 → bilans 3800; w lipcu wakacje 6000 zł.</summary>
    static List<Transaction> Year(bool holiday = true)
    {
        var list = new List<Transaction>();
        for (var i = 0; i < 12; i++)
        {
            var d = new DateOnly(2025, 12, 1).AddMonths(i);
            list.Add(T(d.Year, d.Month, 1, 8000, "PRACODAWCA SA"));
            list.Add(T(d.Year, d.Month, 5, -3000, "BIEDRONKA"));
            list.Add(T(d.Year, d.Month, 10, -1200, "LEASING AUTO SA", "loans"));
        }
        if (holiday) list.Add(T(2026, 7, 15, -6000, "BOOKING.COM", "travel"));
        list.Add(T(2026, 12, 3, -500, "BIEDRONKA"));   // bieżący, niepełny miesiąc – nie liczy się
        return list;
    }

    static readonly HashSet<Guid> None = [];

    [Fact]
    public void Pace_is_median_of_full_months_and_ignores_current_month()
    {
        var p = Forecast.PaceOf(Year(holiday: false), Today, 6, None);
        Assert.Equal(3800m, p.Monthly);
        Assert.Equal([(2026, 6), (2026, 7), (2026, 8), (2026, 9), (2026, 10), (2026, 11)], p.Months.Select(m => (m.Year, m.Month)));
    }

    [Fact]
    public void Big_one_off_is_listed_and_skipped_but_can_be_included_back()
    {
        var all = Year();
        var p = Forecast.PaceOf(all, Today, 6, None);
        var o = Assert.Single(p.OneOffs);
        Assert.Equal((6000m, "travel", false), (o.Amount, o.CategoryId, o.Included));
        Assert.Equal(3800m, p.Monthly);                              // bez wakacji
        Assert.Equal(2800m, p.Average);                              // średnia z wakacjami: (6×3800 − 6000) / 6
        Assert.Equal(3300m, p.Average12);
        Assert.Equal(-2200m, p.Months.Single(m => m.Month == 7).Balance);
        Assert.Equal(3800m, p.Months.Single(m => m.Month == 7).Adjusted);

        var back = Forecast.PaceOf(all, Today, 3, new HashSet<Guid> { o.TransactionId });
        Assert.Empty(back.OneOffs);                                   // lipiec poza oknem 3 miesięcy
        var with = Forecast.PaceOf(all, Today, 6, new HashSet<Guid> { o.TransactionId });
        Assert.True(with.OneOffs[0].Included);
        Assert.Equal(3800m, with.Monthly);                            // mediana i tak odporna na jeden miesiąc
        Assert.Equal(-2200m, with.Months.Single(m => m.Month == 7).Adjusted);
    }

    [Fact]
    public void Regular_big_payments_are_not_one_offs()
    {
        var all = Year(holiday: false);
        all.AddRange(Enumerable.Range(6, 6).Select(m => T(2026, m, 1, -2900, "CZYNSZ SPOLDZIELNIA", "housing")));
        Assert.Empty(Forecast.PaceOf(all, Today, 6, None).OneOffs);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    public void Window_chooses_how_many_months_count(int window) =>
        Assert.Equal(window, Forecast.PaceOf(Year(), Today, window, None).Months.Count);

    [Fact]
    public void Detected_fixed_payment_ends_and_pace_goes_up_from_next_month()
    {
        var all = Year(holiday: false);
        var leasing = Assert.Single(Forecast.Detected(all, Today), f => f.Name.Contains("Leasing", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1200m, leasing.Monthly);
        var ending = leasing with { End = new DateOnly(2027, 3, 1) };

        var r = Forecast.For(all, Today, 6, 1, [ending], None, 0, null);
        var step = Assert.Single(r.Steps);
        Assert.Equal((new DateOnly(2027, 4, 1), 1200m), (step.Month, step.Change));
        Assert.Equal(12, r.Points.Count);
        Assert.Equal(new DateOnly(2026, 12, 1), r.Points[0].Month);
        Assert.Equal(4 * 3800m + 8 * 5000m, r.BaseTotal);             // 12.2026–03.2027 z ratą, potem bez
    }

    [Fact]
    public void Manual_future_payment_lowers_pace_while_it_lasts()
    {
        var car = new FixedPayment("man:1", "Rata za samochód", "loans", 800, null, new DateOnly(2027, 2, 1), new DateOnly(2027, 7, 1), true);
        var r = Forecast.For(Year(holiday: false), Today, 6, 1, [car], None, 0, null);
        Assert.Equal([(new DateOnly(2027, 2, 1), -800m), (new DateOnly(2027, 8, 1), 800m)], r.Steps.Select(s => (s.Month, s.Change)));
        Assert.Equal(12 * 3800m - 6 * 800m, r.BaseTotal);
    }

    [Fact]
    public void Plan_line_adds_chosen_savings_and_goal_month_is_found()
    {
        var r = Forecast.For(Year(holiday: false), Today, 6, 2, [], None, 200, 40_000);
        Assert.Equal(24 * 3800m, r.BaseTotal);
        Assert.Equal(24 * 4000m, r.PlanTotal);
        Assert.Equal(new DateOnly(2027, 10, 1), r.GoalBase);          // 11 × 3800 = 41 800
        Assert.Equal(new DateOnly(2027, 9, 1), r.GoalPlan);           // 10 × 4000 = 40 000
    }

    [Fact]
    public void Goal_beyond_horizon_is_still_found_and_unreachable_goal_is_null()
    {
        var far = Forecast.For(Year(holiday: false), Today, 6, 1, [], None, 0, 100_000);
        Assert.Equal(new DateOnly(2029, 2, 1), far.GoalBase);          // 27 × 3800 = 102 600
        Assert.Equal(12, far.Points.Count);

        var minus = new List<Transaction> { T(2026, 11, 1, 1000, "PRACODAWCA"), T(2026, 11, 2, -2000, "SKLEP") };
        Assert.Null(Forecast.For(minus, Today, 6, 1, [], None, 0, 1000).GoalBase);
    }

    [Fact]
    public void Validation_messages()
    {
        Assert.Equal("Podaj nazwę płatności.", Forecast.Validate(new("m", " ", "loans", 10, null, new DateOnly(2027, 1, 1), null, true)));
        Assert.Equal("Kwota miesięczna musi być większa od zera.", Forecast.Validate(new("m", "Rata", "loans", 0, null, new DateOnly(2027, 1, 1), null, true)));
        Assert.Equal("Podaj, od kiedy płacisz.", Forecast.Validate(new("m", "Rata", "loans", 10, null, null, null, true)));
        Assert.Equal("Koniec nie może być przed początkiem.", Forecast.Validate(new("m", "Rata", "loans", 10, null, new DateOnly(2027, 5, 1), new DateOnly(2027, 1, 1), true)));
        Assert.StartsWith("Ostatnia rata nie może być przed", Forecast.Validate(new("f", "Leasing", "loans", 10, new DateOnly(2026, 11, 10), null, new DateOnly(2026, 10, 1), false)));
        Assert.Null(Forecast.Validate(new("f", "Leasing", "loans", 10, new DateOnly(2026, 11, 10), null, new DateOnly(2026, 11, 1), false)));
    }
}
