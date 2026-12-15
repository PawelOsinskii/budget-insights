using System.Globalization;
using System.Text;

namespace Domain;

public static class Categories
{
    public const string Other = "other";
    public const string Income = "income";
    public const string Transfer = "transfer";
    public const string Cash = "cash";

    public const string People = "people";
    public const string PeopleIn = "people_in";
    public const string Taxes = "taxes";
    public const string Benefits = "benefits";

    /// <summary>Kategorie wbudowane. Essential – wydatki trudne do ograniczenia (podpowiedzi oszczędzania je pomijają).</summary>
    public static readonly IReadOnlyList<Category> All =
    [
        new("groceries", "Zakupy spożywcze", "🛒", Essential: true),
        new("restaurants", "Restauracje i kawiarnie", "🍽️"),
        new("bars", "Bary i alkohol", "🍺"),
        new("sport", "Sport", "⚽"),
        new("fun", "Rozrywka i atrakcje", "🎟️"),
        new("transport", "Transport", "🚕"),
        new("fuel", "Paliwo i auto", "⛽"),
        new("home", "Mieszkanie i rachunki", "🏠", Essential: true),
        new("subscriptions", "Subskrypcje", "🔁"),
        new("health", "Zdrowie i uroda", "💊", Essential: true),
        new("shopping", "Zakupy i ubrania", "🛍️"),
        new("travel", "Podróże", "✈️"),
        new("gifts", "Prezenty", "🎁"),
        new("education", "Edukacja i korepetycje", "📚"),
        new("kids", "Dzieci", "🧸"),
        new("pets", "Zwierzęta", "🐾"),
        new("insurance", "Ubezpieczenia", "🛡️", Essential: true),
        new("loans", "Kredyty i raty", "🏦", Essential: true),
        new("savings", "Oszczędności i inwestycje", "🐷", Essential: true),
        new(Taxes, "Podatki i ZUS", "🏛️", Essential: true),
        new("fees", "Opłaty i odsetki", "🧾"),
        new("gambling", "Zakłady i gry losowe", "🎰"),
        new(People, "Przelewy do osób", "👥"),
        new("cash", "Wypłaty gotówki", "💵"),
        new(Other, "Inne", "❔"),
        new(Income, "Wpływy", "💰", Income: true),
        new(Benefits, "Świadczenia (ZUS, 800+)", "🍼", Income: true),
        new(PeopleIn, "Przelewy od osób", "🤝", Income: true),
        new(Transfer, "Przelewy własne", "🔄"),
    ];

    public static Category Get(string? id) => All.FirstOrDefault(c => c.Id == id) ?? All.First(c => c.Id == Other);

    /// <summary>Wbudowany słownik firm i rodzajów operacji (Merchants) – własne reguły mają pierwszeństwo.</summary>
    public static readonly IReadOnlyList<CategoryRule> DefaultRules =
        Merchants.Dictionary.SelectMany(d => d.Phrases.Select(p => new CategoryRule(p, d.CategoryId))).ToList();

    /// <summary>Tekst do porównań: małe litery, bez polskich znaków, pojedyncze spacje.</summary>
    public static string Normalize(string s)
    {
        var d = s.ToLowerInvariant().Replace('ł', 'l').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length + 2).Append(' ');
        var space = true;
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c)) { if (!space) sb.Append(' '); space = true; continue; }
            sb.Append(c);
            space = false;
        }
        if (!space) sb.Append(' ');
        return sb.ToString();
    }
}

/// <summary>
/// Nadawanie kategorii: własne reguły → słownik firm i rodzajów operacji → przelew do siebie (Twoje imię i nazwisko)
/// → przelew do / od osoby prywatnej → „Inne” / „Wpływy”. Reguła wpływu nie trafia do wydatku.
/// </summary>
public static class Categorizer
{
    public static string For(Transaction t, IReadOnlyList<CategoryRule> userRules, OwnNames? own = null)
    {
        if (t.IsTransfer) return Categories.Transfer;
        var text = Categories.Normalize(t.Text);
        // Wpływ przelewem (np. „TICKETING SERVICE – zapłata FA 9/2024”) to nie zakup – ze słownika tylko kategorie wpływów
        var incomingTransfer = t.Amount > 0 && People.IsTransferText(t);
        var match = Best(text, t.Amount, userRules) ?? Best(text, t.Amount, Categories.DefaultRules, incomingTransfer);
        if (match is not null) return match.CategoryId;
        if (own is not null && own.Matches(t)) return Categories.Transfer;
        if (People.IsPersonTransfer(t)) return t.Amount > 0 ? Categories.PeopleIn : Categories.People;
        return t.Amount > 0 ? Categories.Income : Categories.Other;
    }

    /// <summary>Reguły z kwotą (dokładniejsze) przed regułami bez kwoty, potem najdłuższa fraza.</summary>
    static CategoryRule? Best(string text, decimal amount, IReadOnlyList<CategoryRule> rules, bool incomeOnly = false)
    {
        CategoryRule? best = null;
        foreach (var r in Candidates(text, rules))
        {
            if (r.Amount is not null && r.Amount != Math.Abs(amount)) continue;
            if (amount < 0 && Categories.Get(r.CategoryId).Income) continue;
            if (incomeOnly && !Categories.Get(r.CategoryId).Income && r.CategoryId != Categories.Transfer) continue;
            if (best is not null && !Better(r, best)) continue;
            if (!Matches(text, r.Phrase)) continue;
            best = r;
        }
        return best;
    }

    static bool Better(CategoryRule r, CategoryRule best) =>
        r.Amount is not null && best.Amount is null
        || (r.Amount is null) == (best.Amount is null) && r.Phrase.Trim().Length > best.Phrase.Trim().Length;

    /// <summary>
    /// Duży słownik: tylko reguły, których pierwszy wyraz zaczyna się tak jak któryś wyraz tekstu (indeks po 2–3 pierwszych znakach).
    /// Małe listy (własne reguły) – wszystkie.
    /// </summary>
    static IEnumerable<CategoryRule> Candidates(string text, IReadOnlyList<CategoryRule> rules)
    {
        if (rules.Count < 50) return rules;
        var index = Indexes.GetValue(rules, BuildIndex);
        var result = new HashSet<CategoryRule>();
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsLetterOrDigit(text[i]) && text[i] != '*') continue;
            if (i > 0 && char.IsLetterOrDigit(text[i - 1])) continue;
            for (var len = 2; len <= 3 && i + len <= text.Length; len++)
                if (index.TryGetValue(text.Substring(i, len), out var list)) result.UnionWith(list);
        }
        return result;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<CategoryRule>, Dictionary<string, List<CategoryRule>>> Indexes = new();

    static Dictionary<string, List<CategoryRule>> BuildIndex(IReadOnlyList<CategoryRule> rules)
    {
        var d = new Dictionary<string, List<CategoryRule>>();
        foreach (var r in rules)
        {
            var n = Categories.Normalize(r.Phrase).Trim();
            if (n.Length == 0) continue;
            var key = n[..Math.Min(3, n.Length)];
            if (!d.TryGetValue(key, out var list)) d[key] = list = [];
            list.Add(r);
        }
        return d;
    }

    /// <summary>
    /// Fraza zaczyna wyraz w tekście (krótka – do 4 znaków – musi być całym wyrazem, więc „obi” nie łapie „MOBILE”),
    /// albo – gdy ma kilka wyrazów – każdy jej wyraz jest w tekście jako cały wyraz („smaki jozefa” pasuje do „SMAKI U JOZEFA”).
    /// </summary>
    public static bool Matches(string text, string phrase)
    {
        var (whole, words) = Prepared.GetOrAdd(phrase, p => (Categories.Normalize(p).Trim(),
            Categories.Normalize(p).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => ' ' + w + ' ').ToArray()));
        if (whole.Length == 0) return false;
        for (var i = text.IndexOf(whole, StringComparison.Ordinal); i >= 0; i = text.IndexOf(whole, i + 1, StringComparison.Ordinal))
        {
            if (i > 0 && char.IsLetterOrDigit(text[i - 1])) continue;
            var end = i + whole.Length;
            if (whole.Length <= 4 && end < text.Length && char.IsLetter(text[end])) continue;
            return true;
        }
        return words.Length > 1 && words.All(w => text.Contains(w, StringComparison.Ordinal));
    }

    /// <summary>Frazy reguł po normalizacji – liczone raz, nie przy każdej operacji.</summary>
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Whole, string[] Words)> Prepared = new();

    /// <summary>Kategoryzuje wszystkie operacje bez kategorii ustawionej ręcznie.</summary>
    public static void Apply(IEnumerable<Transaction> list, IReadOnlyList<CategoryRule> userRules, IEnumerable<string>? householdNames = null)
    {
        var all = list as IReadOnlyCollection<Transaction> ?? list.ToList();
        var own = OwnNames.Learn(all, householdNames ?? []);
        foreach (var t in all.Where(t => !t.CategoryManual))
        {
            t.CategoryId = For(t, userRules, own);
            if (t.CategoryId == Categories.Transfer) t.IsTransfer = true;
        }
    }

    /// <summary>Propozycja reguły po ręcznej zmianie kategorii: nazwa kontrahenta (albo początek opisu).</summary>
    public static string SuggestPhrase(Transaction t)
    {
        var source = t.Counterparty.Trim().Length > 0 ? t.Counterparty : t.Description;
        var words = Categories.Normalize(source).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 1 && !w.Any(char.IsDigit)).Take(2);
        return string.Join(' ', words);
    }
}
