using System.Globalization;
using System.Text;

namespace Domain;

public static class Categories
{
    public const string Other = "other";
    public const string Income = "income";
    public const string Transfer = "transfer";
    public const string Cash = "cash";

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
        new("loans", "Kredyty i raty", "🏦", Essential: true),
        new("savings", "Oszczędności i inwestycje", "🐷", Essential: true),
        new("cash", "Wypłaty gotówki", "💵"),
        new(Other, "Inne", "❔"),
        new(Income, "Wpływy", "💰", Income: true),
        new(Transfer, "Przelewy własne", "🔄"),
    ];

    public static Category Get(string? id) => All.FirstOrDefault(c => c.Id == id) ?? All.First(c => c.Id == Other);

    /// <summary>Podstawowe reguły dla popularnych polskich sklepów i usług (można dodawać własne).</summary>
    public static readonly IReadOnlyList<CategoryRule> DefaultRules =
    [
        .. Rules("groceries", "biedronka", "lidl", "zabka", "auchan", "carrefour", "kaufland", "dino", "netto", "lewiatan", "stokrotka", "frisco", "aldi"),
        .. Rules("restaurants", "restauracja", "pizza", "pizzeria", "trattoria", "pierogarnia", "kebab", "sushi", "mcdonald", "kfc", "burger king", "starbucks", "costa coffee", "pyszne.pl", "glovo", "wolt", "uber eats", "bistro", "kawiarnia", "cafe"),
        .. Rules("bars", " pub", "bar ", "browar", "piwiarnia", "alkohole", "wine"),
        .. Rules("sport", "multisport", "medicover sport", "decathlon", "silownia", "fitness", "gym", "basen", "squash", "orlik", "padel"),
        .. Rules("fun", "kino", "cinema city", "multikino", "helios", "teatr", "ebilet", "eventim", "bilety", "kupbilet", "bowling", "escape"),
        .. Rules("transport", "uber", "bolt", "free now", "jakdojade", "ztm", "pkp", "intercity", "koleje", "mpk", "flixbus"),
        .. Rules("fuel", "orlen", "bp ", "shell", "circle k", "moya", "amic", "autostrada", "parking", "myjnia"),
        .. Rules("home", "czynsz", "wspolnota mieszkaniowa", "pge", "tauron", "enea", "energa", "innogy", "veolia", "pgnig", "wodociagi", "orange", "play", "plus", "t-mobile", "upc", "vectra", "netia", "ikea", "castorama", "leroy merlin", "obi"),
        .. Rules("subscriptions", "netflix", "spotify", "youtube premium", "hbo", "max.com", "disney", "canal+", "apple.com", "google one", "icloud", "chatgpt", "openai", "claude.ai", "anthropic", "xbox", "playstation", "amazon prime"),
        .. Rules("health", "apteka", "rossmann", "hebe", "lux med", "luxmed", "medicover", "enel-med", "dentyst", "fryzjer", "barber"),
        .. Rules("shopping", "allegro", "zalando", "amazon", "temu", "aliexpress", "shein", "reserved", "h&m", "zara", "cropp", "sinsay", "media expert", "rtv euro agd", "x-kom", "empik", "smyk"),
        .. Rules("travel", "booking.com", "airbnb", "ryanair", "wizz", "lot.com", "hotel", "hostel", "lotnisko"),
        .. Rules("education", "korepetycje", "szkola jezykowa", "kurs ", "udemy", "czesne", "uczelnia"),
        .. Rules("kids", "przedszkole", "zlobek", "zajecia dodatkowe", "kieszonkowe"),
        .. Rules("pets", "weterynarz", "zooplus", "maxi zoo", "kakadu"),
        .. Rules("loans", "splata raty", "rata kredytu", "kredyt hipoteczny", "leasing"),
        .. Rules("savings", "lokata", "konto oszczednosciowe", "ppk", "obligacje", "xtb", "inwestycje"),
        .. Rules("cash", "wyplata z bankomatu", "wypłata z bankomatu", "bankomat", "atm"),
        .. Rules(Income, "wynagrodzenie", "pensja", "premia", "zwrot podatku"),
    ];

    static IEnumerable<CategoryRule> Rules(string categoryId, params string[] phrases) => phrases.Select(p => new CategoryRule(p, categoryId));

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

/// <summary>Nadawanie kategorii według reguł (własne mają pierwszeństwo, potem najdłuższa pasująca fraza).</summary>
public static class Categorizer
{
    public static string For(Transaction t, IReadOnlyList<CategoryRule> userRules)
    {
        if (t.IsTransfer) return Categories.Transfer;
        var text = Categories.Normalize(t.Text);
        var match = Best(text, t.Amount, userRules) ?? Best(text, t.Amount, Categories.DefaultRules);
        if (match is not null) return match.CategoryId;
        return t.Amount > 0 ? Categories.Income : Categories.Other;
    }

    /// <summary>Reguły z kwotą (dokładniejsze) przed regułami bez kwoty, potem najdłuższa fraza.</summary>
    static CategoryRule? Best(string text, decimal amount, IReadOnlyList<CategoryRule> rules) =>
        rules.Where(r => r.Phrase.Trim().Length > 0 && Matches(text, r.Phrase) && (r.Amount is null || r.Amount == Math.Abs(amount)))
            .OrderByDescending(r => r.Amount is not null).ThenByDescending(r => r.Phrase.Trim().Length).FirstOrDefault();

    /// <summary>
    /// Fraza jest w tekście jako ciągły fragment albo – gdy ma kilka wyrazów – każdy jej wyraz jest w tekście jako cały wyraz
    /// („piekarnia jozefa” pasuje do „PIEKARNIA U JOZEFA”).
    /// </summary>
    static bool Matches(string text, string phrase)
    {
        var (whole, words) = Prepared.GetOrAdd(phrase, p => (Phrase(p),
            p.StartsWith(' ') || p.EndsWith(' ') ? [] : Categories.Normalize(p).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => ' ' + w + ' ').ToArray()));
        if (text.Contains(whole, StringComparison.Ordinal)) return true;
        return words.Length > 1 && words.All(w => text.Contains(w, StringComparison.Ordinal));
    }

    /// <summary>Frazy reguł po normalizacji – liczone raz, nie przy każdej operacji.</summary>
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Whole, string[] Words)> Prepared = new();

    /// <summary>Fraza z zachowaniem spacji brzegowych (np. „ pub” nie łapie „republika”).</summary>
    static string Phrase(string p)
    {
        var n = Categories.Normalize(p).Trim();
        return (p.StartsWith(' ') ? " " : "") + n + (p.EndsWith(' ') ? " " : "");
    }

    /// <summary>Kategoryzuje wszystkie operacje bez kategorii ustawionej ręcznie.</summary>
    public static void Apply(IEnumerable<Transaction> list, IReadOnlyList<CategoryRule> userRules)
    {
        foreach (var t in list.Where(t => !t.CategoryManual)) t.CategoryId = For(t, userRules);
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
