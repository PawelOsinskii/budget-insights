namespace Domain;

/// <summary>Stała płatność w prognozie. Wykryta z wyciągów (jest już w tempie) – <see cref="End"/> = miesiąc ostatniej raty,
/// od następnego miesiąca kwota zostaje w kieszeni. Dopisana ręcznie (jeszcze jej nie ma w wyciągach) – obciąża od <see cref="Start"/> do <see cref="End"/>.</summary>
public record FixedPayment(string Key, string Name, string CategoryId, decimal Monthly, DateOnly? LastPayment, DateOnly? Start, DateOnly? End, bool Manual);

/// <summary>Duży, jednorazowy wydatek w oknie tempa – domyślnie nie liczony do tempa oszczędzania.</summary>
public record OneOff(Guid TransactionId, DateOnly Date, string Name, string CategoryId, decimal Amount, bool Included);

/// <summary>Bilans miesiąca z okna: zwykły i po pominięciu jednorazowych wydatków.</summary>
public record PaceMonth(int Year, int Month, decimal Balance, decimal Adjusted);

/// <summary>Tempo oszczędzania: mediana bilansu (odporna na pojedynczy miesiąc) oraz średnie dla porównania.</summary>
public record Pace(int WindowMonths, decimal Monthly, decimal Average, decimal Average12, IReadOnlyList<PaceMonth> Months, IReadOnlyList<OneOff> OneOffs);

/// <summary>Zmiana miesięcznego tempa w prognozie (koniec raty, nowa rata).</summary>
public record ForecastStep(DateOnly Month, decimal Change, string Name);

public record ForecastPoint(DateOnly Month, decimal Base, decimal WithPlan);

public record ForecastResult(Pace Pace, decimal PlanMonthly, IReadOnlyList<ForecastPoint> Points, IReadOnlyList<ForecastStep> Steps,
    decimal BaseTotal, decimal PlanTotal, decimal? Goal, DateOnly? GoalBase, DateOnly? GoalPlan);

/// <summary>
/// Prognoza oszczędności: tempo z ostatnich pełnych miesięcy (mediana bilansu, bez dużych jednorazowych wydatków)
/// przedłużone w przyszłość, z końcami rat i planem oszczędzania. Bez inflacji, podwyżek i odsetek.
/// </summary>
public static class Forecast
{
    public static readonly int[] Windows = [3, 6, 12];
    public static readonly int[] Horizons = [1, 2, 3, 5];
    /// <summary>Jednorazowy wydatek: co najmniej tyle złotych…</summary>
    public const decimal OneOffMin = 1000m;
    /// <summary>…i co najmniej tyle razy więcej niż typowy (mediana) miesiąc tej kategorii z ostatnich 12 miesięcy.</summary>
    public const decimal OneOffFactor = 3m;
    /// <summary>Cel szukany najwyżej tyle miesięcy do przodu.</summary>
    const int GoalSearchMonths = 50 * 12;

    static DateOnly First(DateOnly d) => new(d.Year, d.Month, 1);

    /// <summary>Pełne miesiące z danymi przed bieżącym (bieżący, niepełny miesiąc nie liczy się do tempa).</summary>
    public static IReadOnlyList<(int Year, int Month)> FullMonths(IReadOnlyList<Transaction> all, DateOnly today) =>
        Budget.Months(all).Where(m => new DateOnly(m.Year, m.Month, 1) < First(today)).ToList();

    /// <summary>Duże jednorazowe wydatki w podanych miesiącach (bez przelewów własnych i bez stałych płatności).</summary>
    public static IReadOnlyList<OneOff> OneOffs(IReadOnlyList<Transaction> all, IReadOnlyList<(int Year, int Month)> window,
        IReadOnlyList<(int Year, int Month)> last12, IReadOnlySet<Guid> included)
    {
        if (window.Count == 0) return [];
        var typical = last12.Select(m => Budget.Month(all, m.Year, m.Month)).SelectMany(s => s.Categories.Select(c => (c.CategoryId, c.Amount)))
            .GroupBy(x => x.CategoryId).ToDictionary(g => g.Key, g => Stats.Median(
                [.. g.Select(x => x.Amount), .. Enumerable.Repeat(0m, Math.Max(0, last12.Count - g.Count()))]));
        var fixedNames = Insights.Subscriptions(all).Select(s => s.Name).ToHashSet();
        var inWindow = window.ToHashSet();
        return all.Where(t => t.IsExpense && inWindow.Contains((t.Date.Year, t.Date.Month)) && -t.Amount >= OneOffMin
                && -t.Amount >= OneOffFactor * typical.GetValueOrDefault(t.CategoryId ?? Categories.Other)
                && !fixedNames.Contains(Insights.Display(t)))
            .OrderByDescending(t => -t.Amount)
            .Select(t => new OneOff(t.Id, t.Date, Insights.Display(t), t.CategoryId ?? Categories.Other, -t.Amount, included.Contains(t.Id)))
            .ToList();
    }

    public static Pace PaceOf(IReadOnlyList<Transaction> all, DateOnly today, int windowMonths, IReadOnlySet<Guid> included)
    {
        var full = FullMonths(all, today);
        var window = full.TakeLast(windowMonths).ToList();
        var oneOffs = OneOffs(all, window, full.TakeLast(12).ToList(), included);
        var months = window.Select(m =>
        {
            var balance = Budget.Month(all, m.Year, m.Month).Balance;
            var skipped = oneOffs.Where(o => !o.Included && o.Date.Year == m.Year && o.Date.Month == m.Month).Sum(o => o.Amount);
            return new PaceMonth(m.Year, m.Month, balance, balance + skipped);
        }).ToList();
        var last12 = full.TakeLast(12).Select(m => Budget.Month(all, m.Year, m.Month).Balance).ToList();
        return new(windowMonths,
            months.Count == 0 ? 0 : Math.Round(Stats.Median(months.Select(m => m.Adjusted).ToList()), 2),
            months.Count == 0 ? 0 : Math.Round(months.Average(m => m.Balance), 2),
            last12.Count == 0 ? 0 : Math.Round(last12.Average(), 2),
            months, oneOffs);
    }

    /// <summary>Stałe płatności wykryte w wyciągach, które wciąż trwają (ostatnia płatność w ostatnich 2 pełnych miesiącach).</summary>
    public static IReadOnlyList<FixedPayment> Detected(IReadOnlyList<Transaction> all, DateOnly today) =>
        Insights.Subscriptions(all).Where(s => s.LastPayment >= First(today).AddMonths(-2))
            .Select(s => new FixedPayment(Key(s.Name), s.Name, s.CategoryId, s.MonthlyAmount, s.LastPayment, null, null, false)).ToList();

    public static string Key(string name) => "fix:" + Categories.Normalize(name).Trim();

    /// <summary>Błąd w ustawieniach stałej płatności albo null.</summary>
    public static string? Validate(FixedPayment p)
    {
        if (p.Manual)
        {
            if (string.IsNullOrWhiteSpace(p.Name)) return "Podaj nazwę płatności.";
            if (p.Name.Trim().Length > 60) return "Nazwa może mieć najwyżej 60 znaków.";
            if (p.Monthly <= 0) return "Kwota miesięczna musi być większa od zera.";
            if (p.Start is null) return "Podaj, od kiedy płacisz.";
            if (p.End is { } e && e < p.Start) return "Koniec nie może być przed początkiem.";
        }
        else if (p.End is { } e && p.LastPayment is { } last && First(e) < First(last))
            return $"Ostatnia rata nie może być przed ostatnią płatnością z wyciągu ({last:MM.yyyy}).";
        return null;
    }

    /// <summary>Zmiany tempa w kolejnych miesiącach: koniec wykrytej raty (+kwota od następnego miesiąca), ręczna rata (−kwota w czasie trwania).</summary>
    public static IReadOnlyList<ForecastStep> Steps(IReadOnlyList<FixedPayment> fixedPayments, DateOnly from)
    {
        var steps = new List<ForecastStep>();
        foreach (var p in fixedPayments)
        {
            if (p.Manual)
            {
                var start = First(p.Start!.Value) < from ? from : First(p.Start!.Value);
                if (p.End is { } me && First(me) < from) continue;
                steps.Add(new(start, -p.Monthly, p.Name));
                if (p.End is { } end) steps.Add(new(First(end).AddMonths(1), p.Monthly, p.Name));
            }
            else if (p.End is { } end)
            {
                var free = First(end).AddMonths(1);
                steps.Add(new(free < from ? from : free, p.Monthly, p.Name));
            }
        }
        return steps.OrderBy(s => s.Month).ThenBy(s => s.Name).ToList();
    }

    public static ForecastResult For(IReadOnlyList<Transaction> all, DateOnly today, int windowMonths, int years,
        IReadOnlyList<FixedPayment> fixedPayments, IReadOnlySet<Guid> included, decimal planMonthly, decimal? goal)
    {
        var pace = PaceOf(all, today, windowMonths, included);
        var from = First(today);
        var steps = Steps(fixedPayments, from);
        var points = new List<ForecastPoint>();
        decimal sumBase = 0, sumPlan = 0;
        DateOnly? goalBase = null, goalPlan = null;
        var horizon = years * 12;
        for (var i = 0; i < Math.Max(horizon, goal is > 0 ? GoalSearchMonths : 0); i++)
        {
            var month = from.AddMonths(i);
            var monthly = pace.Monthly + steps.Where(s => s.Month <= month).Sum(s => s.Change);
            sumBase += monthly;
            sumPlan += monthly + planMonthly;
            if (i < horizon) points.Add(new(month, Math.Round(sumBase, 2), Math.Round(sumPlan, 2)));
            if (goal is > 0)
            {
                if (goalBase is null && sumBase >= goal) goalBase = month;
                if (goalPlan is null && sumPlan >= goal) goalPlan = month;
                if (i >= horizon && goalBase is not null && goalPlan is not null) break;
            }
        }
        var last = from.AddMonths(horizon - 1);
        return new(pace, planMonthly, points, steps.Where(s => s.Month <= last).ToList(),
            points.Count == 0 ? 0 : points[^1].Base, points.Count == 0 ? 0 : points[^1].WithPlan, goal, goalBase, goalPlan);
    }
}
