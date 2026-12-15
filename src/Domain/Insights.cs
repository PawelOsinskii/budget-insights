namespace Domain;

public record Subscription(string Name, string CategoryId, decimal MonthlyAmount, decimal YearlyAmount, int Months, DateOnly LastPayment);
public record Insight(string Kind, string Title, string Detail, decimal YearlySaving, string? CategoryId = null);

/// <summary>Podpowiedzi „gdzie oszczędzić” – wszystko liczone z operacji, bez zewnętrznych usług.</summary>
public static class Insights
{
    /// <summary>Kawa, przekąski – jeden zakup tańszy niż tyle zł…</summary>
    public const decimal SmallPurchase = 40m;
    /// <summary>…powtarzany co najmniej tyle razy w miesiącu.</summary>
    public const int FrequentCount = 8;

    /// <summary>Klucz kontrahenta: pierwsze dwa słowa bez cyfr (np. „ZABKA Z1234 WARSZAWA” → „zabka”).</summary>
    public static string Merchant(Transaction t)
    {
        var words = Categories.Normalize(Display(t))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 1 && !w.Any(char.IsDigit) && !Noise.Contains(w)).Take(2);
        return string.Join(' ', words);
    }

    /// <summary>
    /// Subskrypcje: ten sam kontrahent co miesiąc (co najmniej 3 kolejne miesiące), kwota różni się najwyżej o 10%.
    /// </summary>
    public static IReadOnlyList<Subscription> Subscriptions(IEnumerable<Transaction> all)
    {
        var result = new List<Subscription>();
        foreach (var g in all.Where(t => t.IsExpense).GroupBy(Merchant).Where(g => g.Key.Length > 0))
        {
            var byMonth = g.GroupBy(t => t.Date.Year * 12 + t.Date.Month - 1)
                .Select(m => (Index: m.Key, Amount: -m.Sum(t => t.Amount), Count: m.Count(), Last: m.Max(t => t.Date)))
                .OrderBy(m => m.Index).ToList();
            if (byMonth.Any(m => m.Count > 2)) continue;   // częste zakupy, nie abonament
            var run = LongestRun(byMonth.Select(m => m.Index).ToList());
            if (run.Count < 3) continue;
            var amounts = byMonth.Where(m => run.Contains(m.Index)).Select(m => m.Amount).ToList();
            var avg = amounts.Average();
            if (amounts.Any(a => Math.Abs(a - avg) > avg * 0.10m)) continue;
            var last = g.OrderBy(t => t.Date).Last();
            var monthly = Math.Round(amounts.Last(), 2);
            result.Add(new Subscription(Display(last), last.CategoryId ?? Categories.Other, monthly, monthly * 12, run.Count, last.Date));
        }
        return result.OrderByDescending(s => s.MonthlyAmount).ToList();
    }

    static List<int> LongestRun(List<int> months)
    {
        var best = new List<int>();
        var cur = new List<int>();
        foreach (var m in months)
        {
            if (cur.Count > 0 && m != cur[^1] + 1) cur = [];
            cur.Add(m);
            if (cur.Count > best.Count) best = [.. cur];
        }
        return best;
    }

    /// <summary>Słowa opisujące rodzaj operacji, nie kontrahenta („PRZELEW NA TELEFON BLIK ANNA NOWAK” → „Anna Nowak”).</summary>
    static readonly HashSet<string> Noise = ["platnosc", "płatność", "karta", "karty", "kartą", "przelew", "zakup", "transakcja", "blik", "card", "payment",
        "sp", "sp.", "z", "o", "o.o.", "o.o", "sa", "s.a.", "s.a", "spolka", "spółka", "ograniczona", "ograniczoną", "na", "do", "w", "telefon", "wyplata", "wypłata", "bankomatu", "uznanie", "obciazenie", "obciążenie", "internecie",
        // pośrednicy płatności – prawdziwy sprzedawca jest obok („www.sklep.pl PayU S.A.” → „www.sklep.pl”)
        "payu", "paypro", "autopay", "przelewy24", "p24", "cashbill", "tpay", "dotpay", "sumup", "sumup*", "paypal", "paypal*", "aion*", "ul", "ul.", "none", "eur", "gbp", "usd", "pln", "czk", "data", "transakcji", "lokalizacja:", "adres:"];

    /// <summary>Czytelna nazwa: słowa bez cyfr i bez szumu („ZABKA Z8237 WARSZAWA PLATNOSC KARTA” → „Zabka Warszawa”).</summary>
    public static string Display(Transaction t)
    {
        foreach (var src in new[] { t.Counterparty, t.Description, t.Kind })
        {
            var s = Clean(src);
            if (s.Length > 0) return s.Length > 40 ? s[..40] : s;
        }
        var raw = Source(t).Trim();
        return raw.Length > 40 ? raw[..40] : raw;
    }

    /// <summary>Pośrednicy płatności – po nich w opisie jest już tylko ich adres („www.sklep.pl PayU S.A. ul. Grunwaldzka 186 Poznań”).</summary>
    static readonly HashSet<string> Processors = ["payu", "paypro", "autopay", "przelewy24", "p24", "cashbill", "tpay", "dotpay"];

    static string Clean(string src)
    {
        var words = new List<string>();
        foreach (var raw in src.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = raw.Trim(',', ';');
            var key = w.ToLowerInvariant().Trim('.', ',');
            if (Processors.Contains(key)) break;
            if (w.StartsWith('/') || w.Contains("//") || !w.Any(char.IsLetter) || w.Any(char.IsDigit) || Noise.Contains(key)) continue;
            if (words.Any(x => x.Equals(w, StringComparison.OrdinalIgnoreCase))) continue;
            words.Add(w.Length > 3 && w.All(c => !char.IsLower(c)) ? char.ToUpper(w[0]) + w[1..].ToLowerInvariant() : w);
            if (words.Count == 3) break;
        }
        return string.Join(' ', words);
    }

    /// <summary>Same miasta i ogólne słowa („Sklep Warszawa”, „Helsinki”) – nie ma czego pytać Claude.</summary>
    static readonly HashSet<string> Vague = ["sklep", "shop", "store", "market", "p", "h", "u", "phu", "s.c.", "centrala", "spolki", "spolka",
        "warszawa", "krakow", "lodz", "wroclaw", "poznan", "gdansk", "gdynia", "sopot", "szczecin", "katowice", "lublin", "lubin", "bialystok",
        "czestochowa", "radom", "rzeszow", "torun", "kielce", "olsztyn", "opole", "gliwice", "zabrze", "bytom", "sosnowiec", "bydgoszcz",
        "innego", "banku", "bank", "wychodzacy", "przychodzacy", "express", "elixir", "online", "https", "war", "budapest", "lisboa", "beograd", "sarajevo", "oslo", "stockholm", "rotterdam", "torino", "napoli", "bucuresti", "vilnius", "kaunas", "tallinn", "valletta", "braga", "bilbao", "luton", "manchester", "preston", "sek", "chf", "ron", "eur", "helsinki", "berlin", "london", "paris", "praha", "wien", "milano", "roma", "madrid", "barcelona", "amsterdam", "pol", "poland", "polska"];

    public static bool IsVague(string name) =>
        Categories.Normalize(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => Vague.Contains(w.Trim('.', ',')));

    /// <summary>Skąd brać nazwę: kontrahent, opis, a gdy oba puste – rodzaj operacji z banku.</summary>
    static string Source(Transaction t) =>
        t.Counterparty.Trim().Length > 0 ? t.Counterparty : t.Description.Trim().Length > 0 ? t.Description : t.Kind;

    /// <summary>Podpowiedzi dla wybranego miesiąca (porównanie ze średnią z 3 poprzednich).</summary>
    public static IReadOnlyList<Insight> For(IReadOnlyList<Transaction> all, int year, int month)
    {
        var list = new List<Insight>();
        var monthTx = all.Where(t => t.Date.Year == year && t.Date.Month == month && t.IsExpense).ToList();

        // 1. Drobne, częste zakupy u jednego kontrahenta
        foreach (var g in monthTx.Where(t => -t.Amount < SmallPurchase).GroupBy(Merchant).Where(g => g.Key.Length > 0 && g.Count() >= FrequentCount))
        {
            var sum = -g.Sum(t => t.Amount);
            list.Add(new Insight("small", $"{Display(g.First())}: {g.Count()} razy w miesiącu",
                $"Razem {Money(sum)}. Połowa mniej to ok. {Money(sum / 2 * 12)} rocznie.", Math.Round(sum / 2 * 12, 0), g.First().CategoryId));
        }

        // 2. Kategorie, które urosły względem średniej z 3 poprzednich miesięcy (bez wydatków koniecznych)
        var current = Budget.Month(all, year, month);
        var previous = Enumerable.Range(1, 3).Select(i => new DateOnly(year, month, 1).AddMonths(-i))
            .Select(d => Budget.Month(all, d.Year, d.Month)).Where(s => s.Expenses > 0).ToList();
        if (previous.Count > 0)
            foreach (var c in current.Categories.Where(c => !Categories.Get(c.CategoryId).Essential))
            {
                var avg = previous.Average(p => p.Categories.FirstOrDefault(x => x.CategoryId == c.CategoryId)?.Amount ?? 0);
                var diff = c.Amount - avg;
                if (diff < 100 || (avg > 0 && diff / avg < 0.3m)) continue;
                var pct = avg == 0 ? "nowa kategoria" : $"+{diff / avg:P0} względem średniej";
                list.Add(new Insight("growth", $"{c.Icon} {c.Name}: {Money(c.Amount)} ({pct})",
                    $"Średnio wydajesz tu {Money(avg)} miesięcznie. Powrót do średniej to {Money(diff * 12)} rocznie.", Math.Round(diff * 12, 0), c.CategoryId));
            }

        // 3. Subskrypcje
        // (czynsz, prąd i inne wydatki konieczne zostają w tabeli stałych płatności, ale nie w podpowiedzi)
        var subs = Subscriptions(all).Where(s => s.LastPayment >= new DateOnly(year, month, 1).AddMonths(-1) && !Categories.Get(s.CategoryId).Essential).ToList();
        if (subs.Count > 0)
            list.Add(new Insight("subscriptions", $"🔁 {subs.Count} stałych płatności, z których można zrezygnować: {Money(subs.Sum(s => s.MonthlyAmount))} miesięcznie",
                $"To {Money(subs.Sum(s => s.YearlyAmount))} rocznie. Sprawdź, z których naprawdę korzystasz: {string.Join(", ", subs.Take(5).Select(s => s.Name))}.",
                Math.Round(subs.Min(s => s.YearlyAmount), 0)));

        return list.OrderByDescending(i => i.YearlySaving).ToList();
    }

    /// <summary>Symulacja: ile zostaje rocznie przy ograniczeniu kategorii o podany procent (na podstawie średniej miesięcznej).</summary>
    public static decimal YearlySaving(IReadOnlyList<Transaction> all, string categoryId, decimal percent)
    {
        var months = Budget.Months(all);
        if (months.Count == 0) return 0;
        var total = -all.Where(t => t.IsExpense && t.CategoryId == categoryId).Sum(t => t.Amount);
        return Math.Round(total / months.Count * 12 * percent / 100, 2);
    }

    public static string Money(decimal v) => v.ToString("#,##0.00", new System.Globalization.CultureInfo("pl-PL")) + " zł";
}
