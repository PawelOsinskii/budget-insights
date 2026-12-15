namespace Domain;

/// <summary>Jedna kategoria w mapie cieplnej: kwoty w kolejnych miesiącach, rekordowy miesiąc, średnia i trend.</summary>
public record HeatRow(string CategoryId, string Name, string Icon, IReadOnlyList<decimal> Values, int MaxIndex,
    decimal MonthlyAverage, decimal Total, decimal TrendPercent, bool Essential);

/// <summary>Kategoria, która najbardziej podbiła nietypowy miesiąc.</summary>
public record AnomalyCause(string CategoryId, string Name, string Icon, decimal Amount, decimal Typical, decimal Extra);

/// <summary>Miesiąc z wydatkami wyraźnie wyższymi niż zwykle (porównanie z medianą pozostałych miesięcy).</summary>
public record Anomaly(int Year, int Month, decimal Expenses, decimal Typical, decimal Percent, IReadOnlyList<AnomalyCause> Causes);

public record PersonShare(string Name, decimal Expenses, IReadOnlyList<(string CategoryId, decimal Amount)> Categories);

public record StatsView(IReadOnlyList<MonthTrend> Months, IReadOnlyList<HeatRow> Heat, IReadOnlyList<Anomaly> Anomalies,
    decimal AverageExpenses, decimal AverageIncome, decimal AverageBalance, decimal DepositsNet = 0);

/// <summary>Statystyki wielu miesięcy: mapa cieplna kategorii, nietypowe miesiące, ranking, porównanie osób.</summary>
public static class Stats
{
    /// <summary>Miesiąc jest nietypowy, gdy wydatki są wyższe od mediany o co najmniej tyle procent…</summary>
    public const decimal AnomalyPercent = 25m;
    /// <summary>…i o co najmniej tyle złotych (żeby drobne budżety nie dawały fałszywych alarmów).</summary>
    public const decimal AnomalyMinExtra = 500m;
    public const int MinMonthsForAnomaly = 4;

    /// <summary>Ostatnie <paramref name="maxMonths"/> miesięcy z danymi (najstarszy pierwszy).</summary>
    public static StatsView For(IReadOnlyList<Transaction> all, int maxMonths = 12)
    {
        var months = Budget.Months(all).TakeLast(maxMonths).ToList();
        var trend = Budget.Trend(all).Where(t => months.Contains((t.Year, t.Month))).ToList();
        var summaries = months.Select(m => Budget.Month(all, m.Year, m.Month)).ToList();
        var heat = Heat(summaries);
        var n = Math.Max(1, months.Count);
        var inRange = all.Where(t => months.Contains((t.Date.Year, t.Date.Month)));
        return new(trend, heat, Anomalies(summaries),
            Math.Round(trend.Sum(t => t.Expenses) / n, 2), Math.Round(trend.Sum(t => t.Income) / n, 2), Math.Round(trend.Sum(t => t.Balance) / n, 2),
            DepositsNet(inRange));
    }

    static readonly string[] Deposit = ["zasil.lokaty", "zasilenie lokaty", "zalozenie lokaty", "kap. z lok", "lokata", "lokaty", "lokat", "lokacie"];

    /// <summary>
    /// Ile netto trafiło na lokaty: wpłaty na lokaty minus zwroty kapitału z lokat. Przelewy własne nie są wydatkiem,
    /// więc ta kwota już jest w „zostaje” – osobno pokazuje, ile z tego leży na lokatach.
    /// </summary>
    public static decimal DepositsNet(IEnumerable<Transaction> all) =>
        -all.Where(t => t.IsTransfer && Deposit.Any(p => Categorizer.Matches(Categories.Normalize(t.Text), p))).Sum(t => t.Amount);

    /// <summary>Kategorie wydatków × miesiące, od największej sumy. Trend: ostatnie 3 miesiące wobec 3 wcześniejszych.</summary>
    public static IReadOnlyList<HeatRow> Heat(IReadOnlyList<MonthSummary> months)
    {
        var ids = months.SelectMany(m => m.Categories.Select(c => c.CategoryId)).Distinct();
        var rows = new List<HeatRow>();
        foreach (var id in ids)
        {
            var c = Categories.Get(id);
            var values = months.Select(m => m.Categories.FirstOrDefault(x => x.CategoryId == id)?.Amount ?? 0m).ToList();
            var total = values.Sum();
            var max = values.IndexOf(values.Max());
            rows.Add(new(id, c.Name, c.Icon, values, max, Math.Round(total / Math.Max(1, values.Count), 2), total, TrendPercent(values), c.Essential));
        }
        return rows.OrderByDescending(r => r.Total).ToList();
    }

    /// <summary>Zmiana w %: średnia z ostatnich 3 miesięcy wobec średniej z 3 wcześniejszych (0, gdy za mało danych).</summary>
    public static decimal TrendPercent(IReadOnlyList<decimal> values)
    {
        if (values.Count < 6) return 0;
        var recent = values.TakeLast(3).Average();
        var before = values.SkipLast(3).TakeLast(3).Average();
        return before == 0 ? 0 : Math.Round((recent - before) / before * 100, 0);
    }

    public static decimal Median(IEnumerable<decimal> values)
    {
        var v = values.Order().ToList();
        if (v.Count == 0) return 0;
        return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
    }

    /// <summary>
    /// Nietypowe miesiące: wydatki wyższe od mediany pozostałych miesięcy o ≥ 25% i ≥ 500 zł.
    /// Przyczyny: kategorie z największą nadwyżką ponad swoją medianę (najwyżej 3).
    /// </summary>
    public static IReadOnlyList<Anomaly> Anomalies(IReadOnlyList<MonthSummary> months)
    {
        if (months.Count < MinMonthsForAnomaly) return [];
        var list = new List<Anomaly>();
        foreach (var m in months)
        {
            var others = months.Where(x => x != m).ToList();
            var typical = Median(others.Select(x => x.Expenses));
            var extra = m.Expenses - typical;
            if (typical <= 0 || extra < AnomalyMinExtra || extra / typical * 100 < AnomalyPercent) continue;
            var causes = m.Categories
                .Select(c => (c, typ: Median(others.Select(o => o.Categories.FirstOrDefault(x => x.CategoryId == c.CategoryId)?.Amount ?? 0m))))
                .Select(x => new AnomalyCause(x.c.CategoryId, x.c.Name, x.c.Icon, x.c.Amount, x.typ, x.c.Amount - x.typ))
                // Pomijamy drobiazgi: przyczyna to co najmniej 10% nadwyżki miesiąca i 50 zł
                .Where(x => x.Extra >= Math.Max(50m, extra * 0.1m)).OrderByDescending(x => x.Extra).Take(3).ToList();
            list.Add(new(m.Year, m.Month, m.Expenses, typical, Math.Round(extra / typical * 100, 0), causes));
        }
        return list.OrderByDescending(a => a.Expenses - a.Typical).ToList();
    }

    /// <summary>Kto ile wydaje (średnio miesięcznie) – całkowicie i w każdej kategorii.</summary>
    public static IReadOnlyList<PersonShare> People(IReadOnlyList<Transaction> all, IReadOnlyDictionary<string, string> ownerOfAccount, int maxMonths = 12)
    {
        var months = Budget.Months(all).TakeLast(maxMonths).ToHashSet();
        var n = Math.Max(1, months.Count);
        return all.Where(t => t.IsExpense && !t.IsTransfer && months.Contains((t.Date.Year, t.Date.Month)) && ownerOfAccount.ContainsKey(t.Account))
            .GroupBy(t => ownerOfAccount[t.Account])
            .Select(g => new PersonShare(g.Key, Math.Round(-g.Sum(t => t.Amount) / n, 2),
                g.GroupBy(t => t.CategoryId ?? Categories.Other).Select(c => (c.Key, Math.Round(-c.Sum(t => t.Amount) / n, 2))).OrderByDescending(c => c.Item2).ToList()))
            .OrderByDescending(p => p.Expenses).ToList();
    }
}
