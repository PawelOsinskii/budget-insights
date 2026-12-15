namespace Domain;

/// <summary>
/// Imiona i nazwiska właściciela kont (Twoje i rodziny) – przelew do / od siebie to przelew własny, nie wydatek ani wpływ.
/// Uczy się z operacji opisanych przez bank jako przelew własny / wewnętrzny (kontrahent to wtedy Ty)
/// oraz z pełnych imion i nazwisk wpisanych w ustawieniach budżetu.
/// </summary>
public class OwnNames
{
    readonly HashSet<string> pairs;
    readonly HashSet<string> firstNames;
    readonly HashSet<string> surnames;
    OwnNames(HashSet<string> pairs, HashSet<string> firstNames)
    {
        this.pairs = pairs;
        this.firstNames = firstNames;
        // nazwiska z poznanych par (słowo, które nie jest imieniem domownika), bez końcówki rodzaju: kowalski / kowalska → kowalsk
        surnames = pairs.SelectMany(p => p.Split(' ')).Where(w => !firstNames.Contains(w) && w.Length >= 4).Select(Stem).ToHashSet();
    }

    static string Stem(string surname) => surname.Length > 4 && "aiy".Contains(surname[^1]) ? surname[..^1] : surname;

    /// <summary>Banki i portfele, które w przelewie do siebie wpisują jako nadawcę siebie, a Twoje imię i nazwisko dają w tytule.</summary>
    static readonly string[] Wallets = ["revolut", "wise", "zen.com", "n26", "bunq", "curve", "paypal"];

    public IReadOnlyCollection<string> Pairs => pairs;

    static readonly string[] OwnKinds = ["przelew wlasny", "przelew na rachunek wlasny", "przelew miedzy rachunkami"];
    /// <summary>Przelew w obrębie banku – własny tylko wtedy, gdy kontrahent nosi imię domownika (inaczej to np. pensja).</summary>
    static readonly string[] SameBankKinds = ["przelew wewnetrzny"];

    public static OwnNames Learn(IEnumerable<Transaction> all, IEnumerable<string> householdNames)
    {
        var set = new HashSet<string>();
        var names = householdNames.ToList();
        foreach (var n in names) if (Pair(n) is { } p) set.Add(p);
        var first = names.Select(n => Categories.Normalize(n).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault())
            .Where(w => w is { Length: >= 2 }).Select(w => w!).ToHashSet();
        foreach (var t in all)
        {
            if (t.Counterparty.Length == 0) continue;
            var text = Categories.Normalize($"{t.Description} {t.Kind}");
            if (Pair(t.Counterparty) is not { } p) continue;
            if (OwnKinds.Any(k => Categorizer.Matches(text, k))) set.Add(p);
            else if (SameBankKinds.Any(k => Categorizer.Matches(text, k)) && p.Split(' ').Any(first.Contains)) set.Add(p);
        }
        return new(set, first);
    }

    /// <summary>Kontrahent zaczyna się od imienia i nazwiska właściciela (w dowolnej kolejności).</summary>
    public bool Matches(Transaction t)
    {
        if (pairs.Count == 0) return false;
        if (Own(t.Counterparty)) return true;
        // „Revolut Bank UAB” + tytuł „JAN KOWALSKI Wyslane” – przelew z własnego portfela
        var party = Categories.Normalize(t.Counterparty);
        return Wallets.Any(w => party.Contains(w)) && Own(t.Description);
    }

    /// <summary>Imię i nazwisko właściciela albo domownik z tym samym nazwiskiem („MARIA KOWALSKA”, gdy znamy „Jan Kowalski” i domowniczkę Marię).</summary>
    bool Own(string name)
    {
        if (Pair(name) is not { } p) return false;
        if (pairs.Contains(p)) return true;
        var w = p.Split(' ');
        return firstNames.Contains(w[0]) && surnames.Contains(Stem(w[1])) || firstNames.Contains(w[1]) && surnames.Contains(Stem(w[0]));
    }

    /// <summary>Dwa pierwsze wyrazy z samych liter, posortowane („KOWALSKI JAN UL…” i „Jan Kowalski” → „jan kowalski”).</summary>
    public static string? Pair(string name)
    {
        var words = Categories.Normalize(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).ToList();
        if (words.Count < 2 || words.Any(w => w.Length < 2 || !w.All(char.IsLetter))) return null;
        return string.Join(' ', words.Order(StringComparer.Ordinal));
    }
}

/// <summary>Przelewy między osobami prywatnymi (BLIK na telefon, przelew do znajomego) – osobna kategoria, bez wysyłania nazwisk do Claude.</summary>
public static class People
{
    static readonly string[] PhoneTransfer = ["na telefon", "blik na telefon", "przelew na telefon", "blik p2p", "p2p", "transfer to", "transfer from", "payment from", "sent to", "received from"];
    static readonly string[] TransferWords = ["przelew", "przel", "transfer", "przekaz"];

    /// <summary>Oznaki firmy lub instytucji w nazwie kontrahenta.</summary>
    static readonly string[] CompanyMarks = ["sp.", "sp z o", "z o.o", "z o. o", "zoo", "s.a", "s. a", "spolka", "s.c.", "sp.j", "sp.k", "ltd", "gmbh",
        "inc", "bank", "urzad", "fundacja", "stowarzyszenie", "szkola", "uczelnia", "przedszkole", ".pl", ".com", ".eu", "www", "sklep", "hotel",
        "klub", "parafia", "wspolnota", "spoldzielnia", "osrodek", "centrum", "firma", "uslugi", "zaklad", "przedsiebiorstwo", "pphu", "phu",
        "fhu", "ppuh", "biuro", "kancelaria", "gabinet", "studio", "agencja", "instytut", "towarzystwo", "zwiazek", "skarb panstwa", "gmina",
        "miasto", "powiat", "prezydent", "starostwo", "s.r.o", "oy", "ab", "as", "bv", "srl", "spa", "sarl", "llc", "limited", "corporation",
        "stichting", "worldpay", "payments", "services", "custodian"];

    /// <summary>Operacja to przelew (nie płatność kartą): „przelew”, „transfer”, „przekaz” w opisie lub rodzaju operacji.</summary>
    public static bool IsTransferText(Transaction t)
    {
        var text = Categories.Normalize($"{t.Description} {t.Kind}");
        return TransferWords.Any(p => Categorizer.Matches(text, p)) || PhoneTransfer.Any(p => Categorizer.Matches(text, p));
    }

    public static bool IsPersonTransfer(Transaction t)
    {
        var text = Categories.Normalize($"{t.Description} {t.Kind}");
        if (PhoneTransfer.Any(p => Categorizer.Matches(text, p))) return true;
        if (!TransferWords.Any(p => Categorizer.Matches(text, p))) return false;
        return LooksLikePerson(t.Counterparty);
    }

    /// <summary>Kontrahent bez oznak firmy, z co najmniej jednym wyrazem z liter (imię, imię i nazwisko).</summary>
    public static bool LooksLikePerson(string counterparty)
    {
        var n = Categories.Normalize(counterparty);
        if (n.Trim().Length == 0) return false;
        if (CompanyMarks.Any(m => m.Length <= 3 && m.All(char.IsLetter) ? n.Contains(' ' + m + ' ') : n.Contains(m))) return false;
        return n.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => w.Length >= 2 && w.All(char.IsLetter));
    }
}
