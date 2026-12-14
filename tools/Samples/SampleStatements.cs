using System.Globalization;
using System.Text;
using Domain;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Samples;

/// <summary>
/// Wymyślona rodzina „Jan i Maria Przykładowi” – dane do testów, demo i plików w samples/. Deterministyczne (stałe ziarno),
/// więc testy znają wynik. Cztery konta w czterech formatach:
/// mBank (CSV, Jan), Revolut (CSV, Jan), PKO (PDF, Maria), Millennium (CSV z kolumnami obciążenia/uznania, Maria).
/// Zaplanowane scenariusze: dwie identyczne kawy tego samego dnia, cotygodniowa gotówka i BLIK na korepetycje,
/// przelewy Jan → Maria i Jan → Revolut (wewnętrzne), wakacje w lipcu, w ostatnim miesiącu więcej restauracji.
/// </summary>
public class SampleFamily(DateOnly lastMonth, int months)
{
    public const string Jan = "Jan", Maria = "Maria";
    public const string MBank = "mBank – Jan", Revolut = "Revolut – Jan", Pko = "PKO – Maria", Millennium = "Millennium – Maria";
    public static readonly IReadOnlyDictionary<string, string> Owners = new Dictionary<string, string>
    {
        [MBank] = Jan, [Revolut] = Jan, [Pko] = Maria, [Millennium] = Maria,
    };

    /// <summary>Dane do testów i plików w repozytorium: sierpień 2024 – listopad 2026 (28 miesięcy).</summary>
    public static readonly SampleFamily Default = new(new DateOnly(2026, 11, 1), 28);

    public DateOnly From { get; } = new DateOnly(lastMonth.Year, lastMonth.Month, 1).AddMonths(-(months - 1));
    public DateOnly To { get; } = new DateOnly(lastMonth.Year, lastMonth.Month, 1).AddMonths(1).AddDays(-1);
    public DateOnly LastMonth { get; } = new(lastMonth.Year, lastMonth.Month, 1);

    IReadOnlyList<Transaction>? cache;

    /// <summary>Wszystkie operacje. Przelewy wewnętrzne mają IsTransfer = true (oczekiwany wynik po imporcie).</summary>
    public IReadOnlyList<Transaction> All() => cache ??= Build();

    List<Transaction> Build()
    {
        var rnd = new Random(42);
        var extra = new Random(7);   // osobne ziarno: dodatki nie zmieniają reszty danych
        var index = 0;
        var list = new List<Transaction>();
        void Add(string account, DateOnly d, decimal amount, string party, string desc, bool transfer = false) =>
            list.Add(new Transaction { Account = account, Date = d, Amount = amount, Counterparty = party, Description = desc, IsTransfer = transfer });
        decimal Money(int min, int max) => Math.Round(min + (decimal)rnd.NextDouble() * (max - min), 2);

        for (var first = From; first <= LastMonth; first = first.AddMonths(1))
        {
            var days = DateTime.DaysInMonth(first.Year, first.Month);
            DateOnly Day(int d) => first.AddDays(Math.Min(d, days) - 1);
            DateOnly Any() => first.AddDays(rnd.Next(days));
            var last = first == LastMonth;
            var july = first.Month == 7;
            var tag = first.ToString("MM/yyyy", CultureInfo.InvariantCulture);
            index++;
            DateOnly AnyExtra() => first.AddDays(extra.Next(days));
            decimal MoneyExtra(int min, int max) => Math.Round(min + (decimal)extra.NextDouble() * (max - min), 2);

            // Jan – mBank
            Add(MBank, Day(10), 8450.00m, "FIRMA PRZYKLADOWA SP Z O O", "WYNAGRODZENIE ZA " + tag);
            Add(MBank, Day(2), -2650.00m, "WSPOLNOTA MIESZKANIOWA", "CZYNSZ " + tag);
            Add(MBank, Day(15), -189.99m, "PGE OBROT SA", "ENERGIA ELEKTRYCZNA");
            Add(MBank, Day(5), -59.99m, "ORANGE POLSKA", "ABONAMENT TELEFON");
            Add(MBank, Day(3), -49.00m, "NETFLIX.COM", "PLATNOSC KARTA NETFLIX.COM");
            Add(MBank, Day(6), -23.99m, "SPOTIFY", "PLATNOSC KARTA SPOTIFY P1234");
            Add(MBank, Day(12), -1500.00m, "JAN PRZYKLADOWY", "PRZELEW WLASNY REVOLUT", transfer: true);
            Add(MBank, Day(11), -1000.00m, "MARIA PRZYKLADOWA", "PRZELEW NA WSPOLNE WYDATKI", transfer: true);
            for (var i = 0; i < 9; i++) Add(MBank, Any(), -Money(8, 25), "ZABKA Z" + rnd.Next(1000, 9999) + " WARSZAWA", "PLATNOSC KARTA");
            for (var i = 0; i < 6; i++) Add(MBank, Any(), -Money(60, 260), i % 2 == 0 ? "BIEDRONKA 1234" : "LIDL SP Z O O", "PLATNOSC KARTA");
            if (last)   // dwie identyczne kawy tego samego dnia – obie mają zostać
            {
                Add(MBank, Day(5), -12.00m, "ZABKA Z1111 WARSZAWA", "PLATNOSC KARTA");
                Add(MBank, Day(5), -12.00m, "ZABKA Z1111 WARSZAWA", "PLATNOSC KARTA");
            }

            // Jan – Revolut
            Add(Revolut, Day(12), 1500.00m, "JAN PRZYKLADOWY", "Top-up from mBank", transfer: true);
            Add(Revolut, Day(8), -159.00m, "MULTISPORT BENEFIT", "Karnet sportowy");
            for (var i = 0; i < (last ? 9 : july ? 8 : 3); i++) Add(Revolut, Any(), -Money(70, 210), i % 2 == 0 ? "Pizzeria Napoli" : "Sushi Kado", "Card payment");
            for (var i = 0; i < 3; i++) Add(Revolut, Any(), -Money(40, 140), "Pub Pod Kogutem", "Card payment");
            for (var i = 0; i < 4; i++) Add(Revolut, Any(), -Money(15, 45), "Bolt", "Card payment");

            // Maria – PKO (PDF)
            Add(Pko, Day(10), 6200.00m, "SZKOLA PODSTAWOWA NR 7", "WYNAGRODZENIE");
            Add(Pko, Day(11), 1000.00m, "JAN PRZYKLADOWY", "UZNANIE PRZELEW NA WSPOLNE WYDATKI", transfer: true);
            foreach (var d in new[] { 4, 11, 18, 25 }) Add(Pko, Day(d), -200.00m, "BANKOMAT PKO 0123", "WYPLATA Z BANKOMATU");
            foreach (var d in new[] { 2, 9, 16, 23 }) Add(Pko, Day(d), -150.00m, "ANNA NOWAK", "PRZELEW NA TELEFON BLIK");
            Add(Pko, Any(), -Money(180, 320), "ORLEN STACJA 77", "PLATNOSC KARTA");
            Add(Pko, Any(), -Money(50, 400), "ALLEGRO.PL", "ZAKUP W INTERNECIE");
            Add(Pko, Any(), -Money(40, 90), "CINEMA CITY", "BILETY");
            if (july) Add(Pko, Day(5), -3200.00m, "BOOKING.COM HOTEL", "REZERWACJA URLOP");

            // Nieznane firmy (do „Do wyjaśnienia” i rozpoznania z Claude)
            for (var i = 0; i < 3; i++) Add(MBank, AnyExtra(), -MoneyExtra(8, 30), "PIEKARNIA U JOZEFA", "PLATNOSC KARTA");
            if (index % 2 == 0) Add(Revolut, AnyExtra(), -MoneyExtra(60, 150), "Kwiaciarnia Roza", "Card payment");
            if (index % 3 == 0) Add(Millennium, AnyExtra(), -MoneyExtra(120, 250), "PRACOWNIA CERAMIKI GLINKA", "ZAJECIA");

            // Maria – Millennium (CSV obciążenia / uznania)
            for (var i = 0; i < 4; i++) Add(Millennium, Any(), -Money(90, 320), "AUCHAN POLSKA", "ZAKUPY");
            Add(Millennium, Any(), -Money(30, 120), "ROSSMANN 455", "ZAKUPY");
            Add(Millennium, Any(), -Money(60, 250), "SMYK SKLEP", "ZAKUPY DLA DZIECI");
            Add(Millennium, Day(20), -29.99m, "HBO MAX", "SUBSKRYPCJA");
            Add(Millennium, Day(10), -1150m, "SANTANDER CONSUMER BANK", "RATA KREDYTU SAMOCHODOWEGO");
            Add(Millennium, Any(), -Money(80, 300), "ZALANDO SE", "ZAKUPY ONLINE");
        }
        return list.OrderBy(t => t.Date).ThenBy(t => t.Account).ToList();
    }

    static readonly CultureInfo Pl = new("pl-PL");
    static string Pln(decimal v) => v.ToString("0.00", Pl);
    static string D(DateOnly d, string f) => d.ToString(f, CultureInfo.InvariantCulture);

    IEnumerable<Transaction> Of(string account, DateOnly? from, DateOnly? to) =>
        All().Where(t => t.Account == account && (from is null || t.Date >= from) && (to is null || t.Date <= to));

    /// <summary>mBank: kilka linii informacji nad nagłówkiem, „;”, przecinek dziesiętny, kwota z „PLN”.</summary>
    public string MBankCsv(DateOnly? from = null, DateOnly? to = null)
    {
        var sb = new StringBuilder();
        sb.Append("mBank S.A. Bankowość Detaliczna;\n");
        sb.Append("Lista operacji;\n");
        sb.Append($"Za okres:;{D(from ?? From, "dd.MM.yyyy")};{D(to ?? To, "dd.MM.yyyy")};\n");
        sb.Append('\n');
        sb.Append("#Data operacji;#Opis operacji;#Rachunek;#Kategoria;#Kwota;\n");
        foreach (var t in Of(MBank, from, to))
            sb.Append($"{D(t.Date, "yyyy-MM-dd")};\"{t.Counterparty}  {t.Description}\";\"eKonto 1234\";\"Bez kategorii\";{Pln(t.Amount)} PLN;\n");
        return sb.ToString();
    }

    /// <summary>Revolut: „,”, kropka dziesiętna, data z godziną.</summary>
    public string RevolutCsv(DateOnly? from = null, DateOnly? to = null)
    {
        var sb = new StringBuilder("Type,Product,Started Date,Completed Date,Description,Amount,Fee,Currency,State,Balance\n");
        foreach (var t in Of(Revolut, from, to))
            sb.Append($"CARD_PAYMENT,Current,{D(t.Date, "yyyy-MM-dd")} 12:30:00,{D(t.Date, "yyyy-MM-dd")} 14:00:00,{t.Counterparty},{t.Amount.ToString("0.00", CultureInfo.InvariantCulture)},0.00,PLN,COMPLETED,0.00\n");
        return sb.ToString();
    }

    /// <summary>Millennium (styl): osobne kolumny obciążeń i uznań, daty dd.MM.yyyy.</summary>
    public string MillenniumCsv(DateOnly? from = null, DateOnly? to = null)
    {
        var sb = new StringBuilder("Data transakcji;Data rozliczenia;Kontrahent;Opis;Obciążenia;Uznania;Waluta\n");
        foreach (var t in Of(Millennium, from, to))
            sb.Append($"{D(t.Date, "dd.MM.yyyy")};{D(t.Date, "dd.MM.yyyy")};\"{t.Counterparty}\";\"{t.Description}\";{(t.Amount < 0 ? Pln(-t.Amount) : "")};{(t.Amount > 0 ? Pln(t.Amount) : "")};PLN\n");
        return sb.ToString();
    }

    /// <summary>PKO (styl): PDF, kwota bez znaku w kolumnie, saldo po operacji.</summary>
    public byte[] PkoPdf(DateOnly? from = null, DateOnly? to = null)
    {
        var b = new PdfDocumentBuilder();
        var font = b.AddStandard14Font(Standard14Font.Helvetica);
        var bold = b.AddStandard14Font(Standard14Font.HelveticaBold);
        var balance = 5000m;
        var lines = new List<(string Date, string Desc, string Amount, string Balance)>();
        foreach (var t in Of(Pko, from, to))
        {
            balance += t.Amount;
            lines.Add((D(t.Date, "dd.MM.yyyy"), $"{t.Description} {t.Counterparty}", Pln(Math.Abs(t.Amount)), Pln(balance)));
        }
        const int perPage = 40;
        for (var p = 0; p * perPage < Math.Max(lines.Count, 1); p++)
        {
            var page = b.AddPage(PageSize.A4);
            var y = 800.0;
            page.AddText("PKO BP - wyciag z rachunku (dane przykladowe)", 13, new PdfPoint(40, y), bold);
            y -= 22;
            if (p == 0) { page.AddText($"Saldo poczatkowe {Pln(5000m)}", 9, new PdfPoint(40, y), font); y -= 18; }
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
                y -= 17;
            }
        }
        return b.Build();
    }

    /// <summary>Pliki do repozytorium: po jednym na konto, za cały okres.</summary>
    public void WriteAll(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.GetFiles(dir)) File.Delete(old);
        File.WriteAllText(Path.Combine(dir, "mbank-jan.csv"), MBankCsv(), new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(dir, "revolut-jan.csv"), RevolutCsv());
        File.WriteAllText(Path.Combine(dir, "millennium-maria.csv"), MillenniumCsv(), new UTF8Encoding(true));
        File.WriteAllBytes(Path.Combine(dir, "pko-maria.pdf"), PkoPdf());
    }
}
