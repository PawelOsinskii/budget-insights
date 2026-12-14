namespace Domain;

/// <summary>Pozycja planu oszczędzania: co zmienić i ile to daje rocznie.</summary>
public record PlanItem(string Key, string Title, string Detail, decimal Yearly, string? CategoryId);

/// <summary>Propozycje do planu oszczędzania całej rodziny (albo osoby) – z danych ostatnich miesięcy.</summary>
public static class SavingsPlan
{
    public const decimal CutPercent = 20m;

    public static IReadOnlyList<PlanItem> Candidates(IReadOnlyList<Transaction> all)
    {
        var months = Budget.Months(all);
        if (months.Count == 0) return [];
        var (y, m) = months[^1];
        var list = new List<PlanItem>();

        // Każda stała płatność (bez rachunków) osobno: „rezygnuję z …”
        foreach (var s in Insights.Subscriptions(all).Where(s => !Categories.Get(s.CategoryId).Essential && s.LastPayment >= new DateOnly(y, m, 1).AddMonths(-1)))
            list.Add(new($"sub:{s.Name.ToLowerInvariant()}", $"Rezygnuję z: {s.Name}", $"{Insights.Money(s.MonthlyAmount)} miesięcznie", s.YearlyAmount, s.CategoryId));

        // Podpowiedzi z ostatniego miesiąca (drobne zakupy, wzrost kategorii)
        foreach (var i in Insights.For(all, y, m).Where(i => i.Kind is "small" or "growth" && i.YearlySaving > 0))
        {
            // Klucz bez kwot – zaznaczenie w planie zostaje, gdy w kolejnym miesiącu kwota się zmieni
            var what = i.Kind == "growth" ? i.CategoryId : Categories.Normalize(i.Title.Split(':')[0]).Trim();
            list.Add(new($"tip:{i.Kind}:{what}", i.Title, i.Detail, i.YearlySaving, i.CategoryId));
        }

        // Największe kategorie, które da się ograniczyć: −20%
        var stats = Stats.Heat(months.TakeLast(12).Select(x => Budget.Month(all, x.Year, x.Month)).ToList());
        var grown = list.Where(p => p.Key.StartsWith("tip:growth:")).Select(p => p.CategoryId).ToHashSet();
        foreach (var h in stats.Where(h => !grown.Contains(h.CategoryId) && !h.Essential && h.CategoryId is not (Categories.Cash or Categories.Other or Categories.Transfer) && h.MonthlyAverage > 0).Take(4))
            list.Add(new($"cut:{h.CategoryId}", $"{h.Icon} {h.Name} o {CutPercent:0}% mniej",
                $"Średnio {Insights.Money(h.MonthlyAverage)} miesięcznie", Math.Round(h.MonthlyAverage * 12 * CutPercent / 100, 0), h.CategoryId));

        return list.DistinctBy(p => p.Key).OrderByDescending(p => p.Yearly).ToList();
    }
}
