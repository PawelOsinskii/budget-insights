namespace Domain;

/// <summary>
/// Pytanie z kolejki „Do wyjaśnienia”: aplikacja nie wie, na co poszły pieniądze.
/// Kind: recurring (powtarzalna płatność / wypłata), cash (pojedyncza wypłata gotówki), unknown (nieznany kontrahent).
/// </summary>
public record Question(
    string Key, string Kind, string Title, string Detail, string Phrase, decimal? Amount,
    int Count, decimal Total, DateOnly First, DateOnly Last, string CategoryId, string? Cadence, IReadOnlyList<Guid> TransactionIds);

public static class Questions
{
    public const int MinRecurring = 4;
    public const decimal MinCash = 50m;
    static readonly string[] Unclear = [Categories.Cash, Categories.Other, Categories.People];

    /// <summary>Pytania od najważniejszych (największa kwota). Odrzucone klucze są pomijane.</summary>
    public static IReadOnlyList<Question> For(IEnumerable<Transaction> all, IReadOnlySet<string>? dismissed = null)
    {
        dismissed ??= new HashSet<string>();
        var open = all.Where(t => t.IsExpense && !t.IsTransfer && !t.CategoryManual && Unclear.Contains(t.CategoryId)).ToList();
        var list = new List<Question>();
        var used = new HashSet<Guid>();

        // 1. Powtarzalne: ten sam kontrahent i ta sama kwota w regularnych odstępach
        foreach (var g in open.GroupBy(t => (Merchant: Insights.Merchant(t), Amount: -t.Amount)).Where(g => g.Key.Merchant.Length > 0 && g.Count() >= MinRecurring))
        {
            var items = g.OrderBy(t => t.Date).ToList();
            var cadence = Cadence(items.Select(t => t.Date).ToList());
            if (cadence is null) continue;
            var first = items[0];
            var cash = first.CategoryId == Categories.Cash;
            var name = Insights.Display(first);
            var what = cash ? $"wypłata gotówki {Insights.Money(g.Key.Amount)}" : $"{Insights.Money(g.Key.Amount)} dla: {name}";
            if (first.CategoryId == Categories.People) what = $"przelew {Insights.Money(g.Key.Amount)} do: {name}";
            list.Add(new($"rec:{g.Key.Merchant}|{g.Key.Amount:0.00}", "recurring",
                $"{Capitalize(cadence)} {what}",
                $"{items.Count} razy od {first.Date:dd.MM.yyyy}, razem {Insights.Money(g.Key.Amount * items.Count)}. Co to jest? (np. korepetycje, kieszonkowe, sprzątanie)",
                g.Key.Merchant, g.Key.Amount, items.Count, g.Key.Amount * items.Count, first.Date, items[^1].Date, first.CategoryId, cadence,
                items.Select(t => t.Id).ToList()));
            used.UnionWith(items.Select(t => t.Id));
        }

        // 2. Pojedyncze wypłaty gotówki – na co poszły (można podzielić na kategorie)
        foreach (var t in open.Where(t => t.CategoryId == Categories.Cash && !used.Contains(t.Id) && -t.Amount >= MinCash))
            list.Add(new($"cash:{t.Id}", "cash", $"Wypłata gotówki {Insights.Money(-t.Amount)} ({t.Date:dd.MM.yyyy})",
                "Na co poszła ta gotówka? Możesz ją podzielić na kilka kategorii.", Insights.Merchant(t), null,
                1, -t.Amount, t.Date, t.Date, t.CategoryId, null, [t.Id]));

        // 3. Nieznani kontrahenci (kategoria „Inne”)
        foreach (var g in open.Where(t => t.CategoryId == Categories.Other && !used.Contains(t.Id)).GroupBy(Insights.Merchant).Where(g => g.Key.Length > 0))
        {
            var items = g.OrderBy(t => t.Date).ToList();
            var total = -items.Sum(t => t.Amount);
            list.Add(new($"unk:{g.Key}", "unknown", Insights.Display(items[0]),
                $"{items.Count} {(items.Count == 1 ? "operacja" : "operacji")}, razem {Insights.Money(total)}. Nie wiemy, co to za firma.",
                g.Key, null, items.Count, total, items[0].Date, items[^1].Date, Categories.Other, null, items.Select(t => t.Id).ToList()));
        }

        return list.Where(q => !dismissed.Contains(q.Key)).OrderByDescending(q => q.Total).ToList();
    }

    /// <summary>
    /// Rytm płatności: „co tydzień”, „co 2 tygodnie” albo „co miesiąc” – gdy co najmniej 70% odstępów
    /// mieści się w tolerancji (±2 dni dla tygodni, ±4 dla miesięcy). Inaczej null.
    /// </summary>
    public static string? Cadence(IReadOnlyList<DateOnly> dates)
    {
        if (dates.Count < MinRecurring) return null;
        var gaps = dates.Zip(dates.Skip(1), (a, b) => b.DayNumber - a.DayNumber).ToList();
        foreach (var (days, tolerance, name) in new[] { (7, 2, "co tydzień"), (14, 2, "co 2 tygodnie"), (30, 4, "co miesiąc") })
            if (gaps.Count(g => Math.Abs(g - days) <= tolerance) >= Math.Ceiling(gaps.Count * 0.7)) return name;
        return null;
    }

    /// <summary>Błędy podziału: części muszą sumować się do kwoty operacji, kwoty dodatnie, kategorie wydatków.</summary>
    public static IReadOnlyList<string> ValidateSplit(Transaction t, IReadOnlyList<SplitPart> parts)
    {
        var errors = new List<string>();
        if (!t.IsExpense) errors.Add("Podzielić można tylko wydatek.");
        if (parts.Count is 1 or > 10) errors.Add("Podział to od 2 do 10 części.");
        if (parts.Any(p => p.Amount <= 0)) errors.Add("Kwoty części muszą być większe od zera.");
        if (parts.Any(p => Categories.All.All(c => c.Id != p.CategoryId) || Categories.Get(p.CategoryId).Income || p.CategoryId == Categories.Transfer))
            errors.Add("Wybierz kategorię wydatku dla każdej części.");
        if (parts.Count > 1 && parts.Sum(p => p.Amount) != -t.Amount)
            errors.Add($"Części muszą razem dać {Insights.Money(-t.Amount)} (teraz {Insights.Money(parts.Sum(p => p.Amount))}).");
        return errors;
    }

    /// <summary>Operacje do wyliczeń: podzielona operacja zamienia się w kilka – po jednej na część.</summary>
    public static List<Transaction> Expand(IEnumerable<Transaction> all, IReadOnlyDictionary<Guid, IReadOnlyList<SplitPart>> splits) =>
        all.SelectMany(t => splits.TryGetValue(t.Id, out var parts) && parts.Count > 1
            ? parts.Select(p => new Transaction
            {
                Id = t.Id, Date = t.Date, Amount = -p.Amount, Currency = t.Currency, Description = t.Description, Counterparty = t.Counterparty,
                Account = t.Account, CategoryId = p.CategoryId, CategoryManual = true, IsTransfer = t.IsTransfer,
            })
            : [t]).ToList();

    static string Capitalize(string s) => char.ToUpper(s[0]) + s[1..];
}
