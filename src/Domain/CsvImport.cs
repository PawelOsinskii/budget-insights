using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Domain;

/// <summary>Które kolumny CSV są czym (numery od 0). Amount albo para Debit/Credit.</summary>
public record CsvMapping(int Date, int Description, int? Amount = null, int? Counterparty = null, int? Debit = null, int? Credit = null,
    int? Currency = null, int HeaderRow = 0, int? Kind = null, int? SubAccount = null);

public record CsvPreview(char Delimiter, IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<string>> Rows, CsvMapping? Guess);
public record ImportResult(IReadOnlyList<Transaction> Transactions, IReadOnlyList<string> Errors);

/// <summary>Import CSV z dowolnego banku: wykrywanie separatora, wiersza nagłówka i kolumn po nazwach, polski zapis liczb i dat.</summary>
public static partial class CsvImport
{
    static readonly string[] DateNames = ["data operacji", "data transakcji", "data", "date", "started date", "completed date", "data ksiegowania"];
    static readonly string[] AmountNames = ["kwota", "amount", "kwota operacji", "kwota transakcji", "wartosc"];
    static readonly string[] DescNames = ["opis", "tytul", "tytul operacji", "opis operacji", "description", "szczegoly"];
    static readonly string[] PartyNames = ["kontrahent", "odbiorca", "nadawca", "nadawca / odbiorca", "nadawca/odbiorca", "dane kontrahenta", "odbiorca/zleceniodawca"];
    static readonly string[] DebitNames = ["obciazenia", "wydatki", "debit", "wyplaty"];
    static readonly string[] CreditNames = ["uznania", "wplywy", "credit", "wplaty"];
    static readonly string[] CurrencyNames = ["waluta", "currency"];
    static readonly string[] KindNames = ["rodzaj transakcji", "typ transakcji", "rodzaj operacji", "typ operacji", "type", "opis operacji"];
    /// <summary>Nasz rachunek (nie kontrahenta – „#Numer konta” w mBanku i „Na konto/Z konta” w Millennium to konto drugiej strony).</summary>
    static readonly string[] SubAccountNames = ["numer rachunku/karty", "numer rachunku", "nr rachunku", "rachunek/karta"];

    public static string Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1250).GetString(bytes);   // starsze eksporty polskich banków
        }
    }

    public static IReadOnlyList<IReadOnlyList<string>> Parse(string text, char delimiter)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                // Cudzysłów kończy pole tylko przed separatorem / końcem linii. Banki potrafią nie podwoić cudzysłowu
                // w nazwie („RESTAURACJA "U KOWALA”) – wtedy to zwykły znak, a nie koniec pola (inaczej znika reszta pliku).
                else if (c == '"' && (i + 1 == text.Length || text[i + 1] == delimiter || text[i + 1] == '\r' || text[i + 1] == '\n')) quoted = false;
                else cell.Append(c);
            }
            else if (c == '"' && cell.ToString().Trim().Length == 0) quoted = true;
            else if (c == delimiter) { row.Add(cell.ToString().Trim()); cell.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString().Trim()); cell.Clear();
                if (row.Any(x => x.Length > 0)) rows.Add(row);
                row = [];
            }
            else cell.Append(c);
        }
        row.Add(cell.ToString().Trim());
        if (row.Any(x => x.Length > 0)) rows.Add(row);
        return rows;
    }

    public static char DetectDelimiter(string text)
    {
        var lines = text.Split('\n').Take(200).ToList();   // mBank ma przed tabelą ok. 40 linii wstępu (także z tabulatorami)
        return new[] { ';', ',', '\t', '|' }.OrderByDescending(d => lines.Count(l => l.Count(c => c == d) >= 2) * 1000 + lines.Sum(l => l.Count(c => c == d))).First();
    }

    public static CsvPreview Preview(string text)
    {
        var d = DetectDelimiter(text);
        var rows = Parse(text, d);
        var guess = Guess(rows);
        var headerIndex = guess?.HeaderRow ?? 0;
        var header = rows.Count > headerIndex ? rows[headerIndex] : [];
        return new CsvPreview(d, header, rows.Skip(headerIndex + 1).Take(10).ToList(), guess);
    }

    /// <summary>Szuka wiersza nagłówka (wśród pierwszych 80 – mBank ma długi wstęp) i kolumn po nazwach.</summary>
    public static CsvMapping? Guess(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        for (var r = 0; r < Math.Min(rows.Count, 80); r++)
        {
            var h = rows[r].Select(x => Categories.Normalize(x).Trim().Trim('#', ':').Trim()).ToList();
            int? Find(string[] names) { foreach (var n in names) { var i = h.FindIndex(x => x == n); if (i >= 0) return i; } foreach (var n in names) { var i = h.FindIndex(x => x.StartsWith(n)); if (i >= 0) return i; } return null; }
            var date = Find(DateNames);
            var amount = Find(AmountNames);
            var debit = Find(DebitNames);
            var credit = Find(CreditNames);
            var desc = Find(DescNames);
            var party = Find(PartyNames);
            if (date is null || (amount is null && (debit is null || credit is null)) || (desc is null && party is null)) continue;
            return new CsvMapping(date.Value, desc ?? party!.Value, amount, desc is null ? null : party, amount is null ? debit : null,
                amount is null ? credit : null, Find(CurrencyNames), r, Find(KindNames) is { } k && k != (desc ?? party) ? k : null,
                FindExact(h, SubAccountNames));
        }
        return null;
    }

    public static ImportResult Read(string text, CsvMapping m, string account)
    {
        var rows = Parse(text, DetectDelimiter(text));
        var fileAccount = FileAccountId(string.Join("\n", rows.Take(m.HeaderRow).Select(r => string.Join(" ", r))));
        var list = new List<Transaction>();
        var errors = new List<string>();
        for (var r = m.HeaderRow + 1; r < rows.Count; r++)
        {
            var row = rows[r];
            string Cell(int? i) => i is { } x && x < row.Count ? row[x] : "";
            var dateText = Cell(m.Date);
            if (dateText.Length == 0) continue;
            if (ParseDate(dateText) is not { } date) { errors.Add($"Wiersz {r + 1}: nie rozpoznano daty „{dateText}”."); continue; }
            decimal? amount = m.Amount is not null ? ParseAmount(Cell(m.Amount))
                : (ParseAmount(Cell(m.Credit)) ?? 0) - Math.Abs(ParseAmount(Cell(m.Debit)) ?? 0);
            if (amount is null) { errors.Add($"Wiersz {r + 1}: nie rozpoznano kwoty."); continue; }
            if (amount == 0) continue;
            var currency = Cell(m.Currency).Trim().ToUpperInvariant();
            list.Add(new Transaction
            {
                Date = date,
                Amount = amount.Value,
                Currency = currency.Length == 3 ? currency : "PLN",
                Description = Clean(Cell(m.Description)),
                Counterparty = Clean(Cell(m.Counterparty)),
                Kind = Clean(Cell(m.Kind)),
                SubAccount = m.SubAccount is null ? fileAccount : SubAccountId(Cell(m.SubAccount)),
                Account = account,
            });
        }
        return new(list, errors);
    }

    /// <summary>Tylko dokładna nazwa kolumny („Na konto/Z konta” to konto kontrahenta, nie nasze).</summary>
    static int? FindExact(List<string> header, string[] names)
    {
        foreach (var n in names) { var i = header.FindIndex(x => x == n); if (i >= 0) return i; }
        return null;
    }

    /// <summary>Krótki identyfikator rachunku: ostatnie 4 cyfry („PL22 1160 … 0739” → „0739”, „4249 XXXX XXXX 1234” → „1234”).</summary>
    public static string SubAccountId(string s)
    {
        var digits = new string(s.Where(char.IsDigit).ToArray());
        return digits.Length >= 4 ? digits[^4..] : Clean(s);
    }

    /// <summary>
    /// Rachunek, którego dotyczy cały plik – z nagłówka („#Numer rachunku”, „Nr rachunku/karty: 25 1020 …”): ostatnie 4 cyfry.
    /// Dzięki temu pliki z różnych banków wgrane pod jedną nazwą konta nadal są różnymi rachunkami (przelewy własne między nimi).
    /// </summary>
    public static string FileAccountId(string header)
    {
        var m = FileAccountRegex().Match(header);
        return m.Success ? SubAccountId(m.Value) : "";
    }

    [GeneratedRegex(@"(?:PL\s?)?\b\d{2}(?:\s?\d{4}){6}\b")] private static partial Regex FileAccountRegex();

    static string Clean(string s) => SpacesRegex().Replace(s, " ").Trim();

    static readonly string[] DateFormats = ["dd.MM.yyyy", "yyyy-MM-dd", "dd-MM-yyyy", "dd/MM/yyyy", "yyyy.MM.dd", "yyyy/MM/dd", "d.M.yyyy"];

    public static DateOnly? ParseDate(string s)
    {
        s = s.Trim();
        if (s.Length > 10 && (s[10] == ' ' || s[10] == 'T')) s = s[..10];   // „2026-11-03 14:22:10”
        return DateOnly.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    /// <summary>„-1 234,56”, „1.234,56 PLN”, „-1234.56”, „+25,00” → liczba.</summary>
    public static decimal? ParseAmount(string s)
    {
        s = AmountCleanRegex().Replace(s, "");
        if (s.Length == 0) return null;
        var lastComma = s.LastIndexOf(',');
        var lastDot = s.LastIndexOf('.');
        if (lastComma > lastDot) s = s.Replace(".", "").Replace(',', '.');
        else if (lastDot > lastComma && lastComma >= 0) s = s.Replace(",", "");
        return decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    [GeneratedRegex(@"[^\d,.\-+]")] private static partial Regex AmountCleanRegex();
    [GeneratedRegex(@"\s+")] private static partial Regex SpacesRegex();

    /// <summary>Klucz do wykrywania duplikatów przy ponownym wgraniu tego samego wyciągu.</summary>
    public static string Key(Transaction t) => $"{t.Account}|{t.Date:yyyy-MM-dd}|{t.Amount:0.00}|{Categories.Normalize($"{t.Counterparty} {t.Description}").Trim()}";
}
