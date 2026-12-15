using System.Text.RegularExpressions;

namespace Domain;

/// <summary>
/// Odczyt operacji z tekstu wyciągu PDF (dowolny bank). Operacja zaczyna się linią z datą; kolejne linie bez daty
/// dopisują się do opisu. Pierwsza kwota w operacji to kwota operacji, ostatnia (jeśli są dwie) – saldo po operacji.
/// Gdy kwota nie ma znaku, kierunek ustala zmiana salda albo słowa kluczowe (uznanie / obciążenie).
/// </summary>
public static partial class PdfStatement
{
    [GeneratedRegex(@"^\s*(\d{2}[.\-/]\d{2}[.\-/]\d{4}|\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex DateStart();

    [GeneratedRegex(@"(?<![\d,.])([+\-−]?\s?(?:\d{1,3}(?:[  .]\d{3})+|\d+),\d{2}|[+\-−]?\d+\.\d{2})(?![\d,])(?:\s?(PLN|EUR|USD|GBP|CHF|zł))?")]
    private static partial Regex AmountRx();

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    static readonly string[] IncomeWords = ["uznanie", "wplyw", "przelew przychodzacy", "zwrot", "wynagrodzenie", "top-up", "doladowanie konta"];
    static readonly string[] SkipWords = ["saldo poczatkowe", "saldo koncowe", "saldo otwarcia", "saldo zamkniecia", "suma obciazen", "suma uznan", "razem"];

    public static ImportResult Read(IEnumerable<string> input, string account)
    {
        var lines = input as IReadOnlyList<string> ?? input.ToList();
        if (PkoStatement.Is(lines)) return PkoStatement.Read(lines, account);
        var sub = CsvImport.FileAccountId(string.Join("\n", lines.Take(40)));
        var blocks = new List<(DateOnly Date, List<string> Lines)>();
        foreach (var raw in lines)
        {
            var line = Spaces().Replace(raw.Replace(' ', ' '), " ").Trim();
            if (line.Length == 0) continue;
            var m = DateStart().Match(line);
            if (m.Success && CsvImport.ParseDate(m.Groups[1].Value) is { } d)
            {
                blocks.Add((d, [line[m.Length..].Trim()]));
                continue;
            }
            if (blocks.Count > 0 && blocks[^1].Lines.Count < 6) blocks[^1].Lines.Add(line);
        }

        var result = new List<Transaction>();
        var errors = new List<string>();
        decimal? prevBalance = null;
        foreach (var (date, blockLines) in blocks)
        {
            var text = string.Join(" ", blockLines);
            var norm = Categories.Normalize(text);
            if (SkipWords.Any(w => norm.Contains(w))) { prevBalance = LastAmount(text) ?? prevBalance; continue; }
            // pomijamy drugą datę (data księgowania) na początku linii
            text = DateStart().Replace(text, "").Trim();
            var amounts = AmountRx().Matches(text).Select(x => (Match: x, Value: CsvImport.ParseAmount(x.Groups[1].Value.Replace('−', '-')))).Where(x => x.Value is not null).ToList();
            if (amounts.Count == 0) { errors.Add($"{date:dd.MM.yyyy}: brak kwoty w „{Short(text)}”."); continue; }

            var amount = amounts[0].Value!.Value;
            decimal? balance = amounts.Count >= 2 ? amounts[^1].Value : null;
            var signed = amounts[0].Match.Groups[1].Value.TrimStart().StartsWith('-') || amounts[0].Match.Groups[1].Value.TrimStart().StartsWith('−') || amounts[0].Match.Groups[1].Value.TrimStart().StartsWith('+');
            if (!signed)
            {
                if (prevBalance is { } pb && balance is { } b && Math.Abs(b - pb) == Math.Abs(amount)) amount = b > pb ? Math.Abs(amount) : -Math.Abs(amount);
                else amount = IncomeWords.Any(w => norm.Contains(w)) ? Math.Abs(amount) : -Math.Abs(amount);
            }
            if (balance is not null) prevBalance = balance;

            var description = text;
            foreach (var a in amounts.OrderByDescending(a => a.Match.Index)) description = description.Remove(a.Match.Index, a.Match.Length);
            description = Spaces().Replace(description.Replace('|', ' '), " ").Trim(' ', '-');
            var currency = amounts[0].Match.Groups[2].Value is var c && c.Length == 3 ? c : "PLN";
            if (amount == 0) continue;
            result.Add(new Transaction { Date = date, Amount = amount, Currency = currency, Description = description, Account = account, SubAccount = sub });
        }
        return new(result, errors);
    }

    static decimal? LastAmount(string text) =>
        AmountRx().Matches(text).Select(m => CsvImport.ParseAmount(m.Groups[1].Value.Replace('−', '-'))).LastOrDefault(v => v is not null);

    static string Short(string s) => s.Length > 50 ? s[..50] + "…" : s;
}
