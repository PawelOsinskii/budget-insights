using System.Text.RegularExpressions;

namespace Domain;

/// <summary>
/// Wyciąg PDF z PKO BP: linia operacji „data | identyfikator | TYP OPERACJI | kwota | saldo”, potem „data waluty | opis”
/// i linie dalszego opisu. Kwota jest zawsze z kolumny kwoty (nie z opisu – tam bywają „KAPITAŁ: 0,00 ODSETKI: 747,22”).
/// </summary>
public static partial class PkoStatement
{
    [GeneratedRegex(@"^(\d{2}\.\d{2}\.\d{4}) \| \S+ \| (.+?) \| ([+\-−]?\d{1,3}(?:[  ]\d{3})*,\d{2}) \| ([+\-−]?\d{1,3}(?:[  ]\d{3})*,\d{2})$")]
    private static partial Regex Operation();

    [GeneratedRegex(@"^\d{2}\.\d{2}\.\d{4} \| (.*)$")]
    private static partial Regex ValueDateLine();

    [GeneratedRegex(@"Lokalizacja:\s*(?:Adres:\s*)?(.+?)\s+(?:(?:[A-Z]{2})\s+)?Nr ref", RegexOptions.IgnoreCase)]
    private static partial Regex CardPlace();

    /// <summary>Numer rachunku kontrahenta (26 cyfr, ze spacjami lub bez).</summary>
    [GeneratedRegex(@"\b\d{2}(?:\s?\d{4}){6}\b")]
    private static partial Regex AccountNumber();

    [GeneratedRegex(@"\s*(?:Data dokumentu:.*|Ref\. wł\..*|Data przetw\..*|Kwota oryg\..*)$", RegexOptions.IgnoreCase)]
    private static partial Regex Tail();

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    static readonly string[] Stops = ["saldo do przeniesienia", "saldo z przeniesienia", "saldo koncowe", "niniejszy dokument", "www.pkobp.pl",
        "nr rachunku/karty", "data operacji", "data waluty", "strona ", "informacja o bankowym"];

    /// <summary>Czy tekst to wyciąg PKO BP (nagłówek tabeli operacji).</summary>
    public static bool Is(IReadOnlyList<string> lines) =>
        lines.Any(l => l.Contains("pkobp.pl", StringComparison.OrdinalIgnoreCase)) && lines.Any(l => l.Contains("TYP OPERACJI"));

    public static ImportResult Read(IReadOnlyList<string> lines, string account)
    {
        var list = new List<Transaction>();
        var sub = CsvImport.FileAccountId(string.Join("\n", lines.Take(40)));
        Transaction? current = null;
        var details = new List<string>();

        void Flush()
        {
            if (current is null) return;
            Describe(current, Spaces().Replace(string.Join(" ", details), " ").Trim());
            if (current.Amount != 0) list.Add(current);
            current = null;
            details.Clear();
        }

        foreach (var raw in lines)
        {
            var line = raw.Replace(' ', ' ').Trim();
            var m = Operation().Match(line);
            if (m.Success && CsvImport.ParseDate(m.Groups[1].Value) is { } date)
            {
                Flush();
                current = new Transaction
                {
                    Date = date, Amount = CsvImport.ParseAmount(m.Groups[3].Value.Replace('−', '-')) ?? 0, Kind = m.Groups[2].Value.Trim(),
                    Account = account, SubAccount = sub,
                };
                continue;
            }
            if (current is null) continue;
            var norm = Categories.Normalize(line);
            if (Stops.Any(s => norm.Contains(s))) { if (details.Count > 0 || norm.Contains("saldo")) Flush(); continue; }
            var v = ValueDateLine().Match(line);
            details.Add((v.Success ? v.Groups[1].Value : line).Replace(" | ", " "));
        }
        Flush();
        return new(list, []);
    }

    /// <summary>Karta: kontrahent z „Lokalizacja:”. Przelew: tytuł przed numerem rachunku, kontrahent po nim.</summary>
    static void Describe(Transaction t, string text)
    {
        text = Tail().Replace(text, "").Trim();
        var place = CardPlace().Match(text);
        if (place.Success)
        {
            t.Counterparty = place.Groups[1].Value.Trim();
            return;
        }
        var acc = AccountNumber().Match(text);
        if (acc.Success)
        {
            t.Description = text[..acc.Index].Trim();
            t.Counterparty = text[(acc.Index + acc.Length)..].Trim();
            return;
        }
        t.Description = text;
    }
}
