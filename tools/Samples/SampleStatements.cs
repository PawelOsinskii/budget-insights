using System.Globalization;
using System.Text;
using Domain;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using UglyToad.PdfPig.Content;

namespace Samples;

/// <summary>
/// Wymyślone wyciągi do testów i demo (osoba fikcyjna „Jan Przykładowy”). Dane są deterministyczne,
/// więc testy znają oczekiwane sumy. Formaty: CSV w stylu mBanku i Revoluta, PDF w stylu wyciągu PKO.
/// </summary>
public static class SampleStatements
{
    public static readonly DateOnly From = new(2026, 8, 1);
    public const int MonthCount = 4;

    /// <summary>Wszystkie operacje: wspólne źródło dla plików i oczekiwanych wyników.</summary>
    public static IReadOnlyList<Transaction> All()
    {
        var rnd = new Random(42);
        var list = new List<Transaction>();
        void Add(string account, DateOnly d, decimal amount, string party, string desc) =>
            list.Add(new Transaction { Account = account, Date = d, Amount = amount, Counterparty = party, Description = desc });

        for (var m = 0; m < MonthCount; m++)
        {
            var first = From.AddMonths(m);
            var days = DateTime.DaysInMonth(first.Year, first.Month);
            var last = m == MonthCount - 1;   // ostatni miesiąc: więcej restauracji (do wykrycia wzrostu)

            Add("mBank", first.AddDays(9), 8450.00m, "FIRMA PRZYKLADOWA SP Z O O", "WYNAGRODZENIE ZA " + first.ToString("MM/yyyy", CultureInfo.InvariantCulture));
            Add("mBank", first.AddDays(1), -2650.00m, "WSPOLNOTA MIESZKANIOWA", "CZYNSZ " + first.ToString("MM/yyyy", CultureInfo.InvariantCulture));
            Add("mBank", first.AddDays(14), -189.99m, "PGE OBROT SA", "ENERGIA ELEKTRYCZNA");
            Add("mBank", first.AddDays(4), -59.99m, "ORANGE POLSKA", "ABONAMENT TELEFON");
            Add("mBank", first.AddDays(2), -49.00m, "NETFLIX.COM", "PLATNOSC KARTA NETFLIX.COM");
            Add("mBank", first.AddDays(5), -23.99m, "SPOTIFY", "PLATNOSC KARTA SPOTIFY P1234");
            Add("Revolut", first.AddDays(7), -159.00m, "MULTISPORT BENEFIT", "Karnet sportowy");
            Add("mBank", first.AddDays(11), -1500.00m, "JAN PRZYKLADOWY", "PRZELEW WLASNY REVOLUT");
            Add("Revolut", first.AddDays(11), 1500.00m, "JAN PRZYKLADOWY", "Top-up from mBank");

            for (var i = 0; i < 9; i++) Add("mBank", first.AddDays(rnd.Next(days)), -Money(rnd, 8, 25), "ZABKA Z" + rnd.Next(1000, 9999) + " WARSZAWA", "PLATNOSC KARTA");
            for (var i = 0; i < 6; i++) Add("mBank", first.AddDays(rnd.Next(days)), -Money(rnd, 60, 260), i % 2 == 0 ? "BIEDRONKA 1234" : "LIDL SP Z O O", "PLATNOSC KARTA");
            for (var i = 0; i < (last ? 9 : 3); i++) Add("Revolut", first.AddDays(rnd.Next(days)), -Money(rnd, 70, 210), i % 2 == 0 ? "Pizzeria Napoli" : "Sushi Kado", "Card payment");
            for (var i = 0; i < 3; i++) Add("Revolut", first.AddDays(rnd.Next(days)), -Money(rnd, 40, 140), "Pub Pod Kogutem", "Card payment");
            for (var i = 0; i < 4; i++) Add("Revolut", first.AddDays(rnd.Next(days)), -Money(rnd, 15, 45), "Bolt", "Card payment");
            Add("PKO", first.AddDays(rnd.Next(days)), -Money(rnd, 180, 320), "ORLEN STACJA 77", "PLATNOSC KARTA");
            Add("PKO", first.AddDays(rnd.Next(days)), -Money(rnd, 50, 400), "ALLEGRO.PL", "ZAKUP W INTERNECIE");
            Add("PKO", first.AddDays(rnd.Next(days)), -Money(rnd, 40, 90), "CINEMA CITY", "BILETY");
            Add("PKO", first.AddDays(3), 300.00m, "JAN PRZYKLADOWY", "UZNANIE ZWROT OD ZNAJOMEGO");
        }
        return list.OrderBy(t => t.Date).ThenBy(t => t.Account).ToList();
    }

    static decimal Money(Random r, int min, int max) => Math.Round(min + (decimal)r.NextDouble() * (max - min), 2);

    static readonly CultureInfo Pl = new("pl-PL");
    static string Pln(decimal v) => v.ToString("0.00", Pl);

    /// <summary>CSV w stylu mBanku: nagłówek po kilku liniach informacji, separator „;”, przecinek dziesiętny.</summary>
    public static string MBankCsv()
    {
        var sb = new StringBuilder();
        sb.Append("mBank S.A. Bankowość Detaliczna;\n");
        sb.Append("Lista operacji;\n");
        sb.Append("Za okres:;" + From.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ";" + From.AddMonths(MonthCount).AddDays(-1).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ";\n");
        sb.Append('\n');
        sb.Append("#Data operacji;#Opis operacji;#Rachunek;#Kategoria;#Kwota;\n");
        foreach (var t in All().Where(t => t.Account == "mBank"))
            sb.Append(FormattableString.Invariant($"{t.Date:yyyy-MM-dd};\"{t.Counterparty}  {t.Description}\";\"eKonto 1234\";\"Bez kategorii\";{Pln(t.Amount)} PLN;\n"));
        return sb.ToString();
    }

    /// <summary>CSV w stylu Revoluta: przecinek jako separator, kropka dziesiętna, data z godziną.</summary>
    public static string RevolutCsv()
    {
        var sb = new StringBuilder("Type,Product,Started Date,Completed Date,Description,Amount,Fee,Currency,State,Balance\n");
        foreach (var t in All().Where(t => t.Account == "Revolut"))
            sb.Append(FormattableString.Invariant($"CARD_PAYMENT,Current,{t.Date:yyyy-MM-dd} 12:30:00,{t.Date:yyyy-MM-dd} 14:00:00,{t.Counterparty},{t.Amount.ToString("0.00", CultureInfo.InvariantCulture)},0.00,PLN,COMPLETED,0.00\n"));
        return sb.ToString();
    }

    /// <summary>Wyciąg PDF w stylu PKO: data, opis, kwota bez znaku przy obciążeniach w osobnej kolumnie i saldo.</summary>
    public static byte[] PkoPdf()
    {
        var b = new PdfDocumentBuilder();
        var font = b.AddStandard14Font(Standard14Font.Helvetica);
        var bold = b.AddStandard14Font(Standard14Font.HelveticaBold);
        var tx = All().Where(t => t.Account == "PKO").ToList();
        var balance = 2000m;
        var lines = new List<(string Date, string Desc, string Amount, string Balance)>();
        foreach (var t in tx)
        {
            balance += t.Amount;
            lines.Add((t.Date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), $"{t.Description} {t.Counterparty}", Pln(Math.Abs(t.Amount)), Pln(balance)));
        }
        const int perPage = 30;
        for (var p = 0; p * perPage < Math.Max(lines.Count, 1); p++)
        {
            var page = b.AddPage(PageSize.A4);
            var y = 800.0;
            page.AddText("PKO BP - wyciag z rachunku (dane przykladowe)", 13, new PdfPoint(40, y), bold);
            y -= 22;
            if (p == 0) { page.AddText($"Saldo poczatkowe {Pln(2000m)}", 9, new PdfPoint(40, y), font); y -= 18; }
            page.AddText("Data", 9, new PdfPoint(40, y), bold);
            page.AddText("Opis operacji", 9, new PdfPoint(110, y), bold);
            page.AddText("Kwota", 9, new PdfPoint(400, y), bold);
            page.AddText("Saldo", 9, new PdfPoint(480, y), bold);
            y -= 16;
            foreach (var l in lines.Skip(p * perPage).Take(perPage))
            {
                page.AddText(l.Date, 9, new PdfPoint(40, y), font);
                page.AddText(l.Desc, 9, new PdfPoint(110, y), font);
                page.AddText(l.Amount, 9, new PdfPoint(400, y), font);
                page.AddText(l.Balance, 9, new PdfPoint(480, y), font);
                y -= 15;
            }
        }
        return b.Build();
    }

    /// <summary>Zapisuje pliki przykładowe do folderu (do repo / ręcznego wypróbowania aplikacji).</summary>
    public static void WriteAll(string dir)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "mbank-przyklad.csv"), MBankCsv(), new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(dir, "revolut-przyklad.csv"), RevolutCsv());
        File.WriteAllBytes(Path.Combine(dir, "pko-przyklad.pdf"), PkoPdf());
    }
}
