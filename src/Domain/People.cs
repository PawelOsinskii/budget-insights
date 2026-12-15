namespace Domain;

/// <summary>
/// Imiona i nazwiska właściciela kont (Twoje i rodziny) – przelew do / od siebie to przelew własny, nie wydatek ani wpływ.
/// Uczy się z operacji opisanych przez bank jako przelew własny / wewnętrzny (kontrahent to wtedy Ty)
/// oraz z pełnych imion i nazwisk wpisanych w ustawieniach budżetu.
/// </summary>
public class OwnNames
{
    readonly HashSet<string> pairs;
    OwnNames(HashSet<string> pairs) => this.pairs = pairs;

    public IReadOnlyCollection<string> Pairs => pairs;

    static readonly string[] OwnKinds = ["przelew wlasny", "przelew wewnetrzny", "przelew na rachunek wlasny", "przelew miedzy rachunkami"];

    public static OwnNames Learn(IEnumerable<Transaction> all, IEnumerable<string> householdNames)
    {
        var set = new HashSet<string>();
        foreach (var n in householdNames) if (Pair(n) is { } p) set.Add(p);
        foreach (var t in all)
        {
            if (t.Counterparty.Length == 0) continue;
            var text = Categories.Normalize($"{t.Description} {t.Kind}");
            if (OwnKinds.Any(k => Categorizer.Matches(text, k)) && Pair(t.Counterparty) is { } p) set.Add(p);
        }
        return new(set);
    }

    /// <summary>Kontrahent zaczyna się od imienia i nazwiska właściciela (w dowolnej kolejności).</summary>
    public bool Matches(Transaction t) => pairs.Count > 0 && Pair(t.Counterparty) is { } p && pairs.Contains(p);

    /// <summary>Dwa pierwsze wyrazy z samych liter, posortowane („OSIŃSKI PAWEŁ UL…” i „Paweł Osiński” → „osinski pawel”).</summary>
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
    static readonly string[] TransferWords = ["przelew", "transfer", "przekaz"];

    /// <summary>Oznaki firmy lub instytucji w nazwie kontrahenta.</summary>
    static readonly string[] CompanyMarks = ["sp.", "sp z o", "z o.o", "z o. o", "zoo", "s.a", "s. a", "spolka", "s.c.", "sp.j", "sp.k", "ltd", "gmbh",
        "inc", "bank", "urzad", "fundacja", "stowarzyszenie", "szkola", "uczelnia", "przedszkole", ".pl", ".com", ".eu", "www", "sklep", "hotel",
        "klub", "parafia", "wspolnota", "spoldzielnia", "osrodek", "centrum", "firma", "uslugi", "zaklad", "przedsiebiorstwo", "pphu", "phu",
        "fhu", "ppuh", "biuro", "kancelaria", "gabinet", "studio", "agencja", "instytut", "towarzystwo", "zwiazek", "skarb panstwa", "gmina",
        "miasto", "powiat", "prezydent", "starostwo", "s.r.o", "oy", "ab", "as", "bv", "srl", "spa", "sarl", "llc", "limited", "corporation"];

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
