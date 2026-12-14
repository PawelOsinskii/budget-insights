using System.Text.Json;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api;

public record ImportResponse(int Added, int Duplicates, int Transfers, IReadOnlyList<string> Errors, CsvPreview? NeedsMapping);
public record CategoryChange(string CategoryId, string? RulePhrase);
public record RuleInput(string Phrase, string CategoryId);
public record AccountInfo(string Account, int Count, DateOnly From, DateOnly To);
public record MonthView(MonthSummary Summary, IReadOnlyList<Insight> Insights, IReadOnlyList<Subscription> Subscriptions,
    IReadOnlyList<MonthTrend> Trend, IReadOnlyList<CategoryAverage> Averages);
public record CategoryAverage(string CategoryId, string Name, string Icon, decimal MonthlyAverage, bool Essential);
public record TxDto(Guid Id, DateOnly Date, decimal Amount, string Currency, string Description, string Counterparty, string Account,
    string CategoryId, bool CategoryManual, bool IsTransfer);

public static class Endpoints
{
    public const int MaxFileBytes = 10 * 1024 * 1024;

    public static void MapBudgetEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/categories", () => Categories.All);

        api.MapGet("/accounts", async (Db db) =>
            (await db.Transactions.AsNoTracking().GroupBy(t => t.Account)
                .Select(g => new { g.Key, Count = g.Count(), From = g.Min(t => t.Date), To = g.Max(t => t.Date) }).ToListAsync())
            .Select(a => new AccountInfo(a.Key, a.Count, a.From, a.To)).OrderBy(a => a.Account));

        // Import: PDF albo CSV (rozpoznane po zawartości). CSV bez rozpoznanych kolumn → podgląd do ręcznego wskazania.
        api.MapPost("/import", async (HttpRequest req, Db db) =>
        {
            if (!req.HasFormContentType) return Results.BadRequest(new { error = "Wyślij plik w formularzu." });
            var form = await req.ReadFormAsync();
            var file = form.Files.GetFile("file");
            var account = form["account"].ToString().Trim();
            if (file is null || file.Length == 0) return Results.BadRequest(new { error = "Wybierz plik wyciągu." });
            if (file.Length > MaxFileBytes) return Results.BadRequest(new { error = "Plik jest za duży (najwyżej 10 MB)." });
            if (account.Length == 0) return Results.BadRequest(new { error = "Podaj nazwę konta, np. „mBank – osobiste”." });
            if (account.Length > 60) return Results.BadRequest(new { error = "Nazwa konta może mieć najwyżej 60 znaków." });

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var bytes = ms.ToArray();
            ImportResult parsed;
            if (bytes.Length > 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F')
            {
                try { parsed = PdfStatement.Read(PdfText.Lines(bytes), account); }
                catch (Exception) { return Results.BadRequest(new { error = "Nie udało się odczytać PDF-u (może jest zaszyfrowany albo to skan)." }); }
            }
            else
            {
                var text = CsvImport.Decode(bytes);
                CsvMapping? mapping = null;
                var mappingJson = form["mapping"].ToString();
                if (mappingJson.Length > 0)
                    mapping = JsonSerializer.Deserialize<CsvMapping>(mappingJson, JsonSerializerOptions.Web);
                mapping ??= CsvImport.Preview(text).Guess;
                if (mapping is null) return Results.Ok(new ImportResponse(0, 0, 0, [], CsvImport.Preview(text)));
                parsed = CsvImport.Read(text, mapping, account);
            }
            if (parsed.Transactions.Count == 0 && parsed.Errors.Count == 0)
                return Results.BadRequest(new { error = "Nie znaleziono żadnych operacji w pliku." });

            var existing = (await db.AllAsync()).Select(CsvImport.Key).ToHashSet();
            var fresh = parsed.Transactions.Where(t => existing.Add(CsvImport.Key(t))).ToList();
            db.Transactions.AddRange(fresh);
            await db.SaveChangesAsync();
            var transfers = await Recalculate(db);
            return Results.Ok(new ImportResponse(fresh.Count, parsed.Transactions.Count - fresh.Count, transfers, parsed.Errors, null));
        }).DisableAntiforgery();

        // Przykładowe dane (osoba fikcyjna) – do wypróbowania aplikacji bez własnych wyciągów. Tylko przy pustej bazie.
        api.MapPost("/demo", async (Db db) =>
        {
            if (await db.Transactions.AnyAsync()) return Results.BadRequest(new { error = "Przykładowe dane można wczytać tylko do pustej bazy." });
            var mbank = Samples.SampleStatements.MBankCsv();
            var revolut = Samples.SampleStatements.RevolutCsv();
            db.Transactions.AddRange(CsvImport.Read(mbank, CsvImport.Preview(mbank).Guess!, "mBank (przykład)").Transactions);
            db.Transactions.AddRange(CsvImport.Read(revolut, CsvImport.Preview(revolut).Guess!, "Revolut (przykład)").Transactions);
            db.Transactions.AddRange(PdfStatement.Read(PdfText.Lines(Samples.SampleStatements.PkoPdf()), "PKO (przykład)").Transactions);
            await db.SaveChangesAsync();
            await Recalculate(db);
            return Results.Ok(new { added = await db.Transactions.CountAsync() });
        });

        // Przykładowe pliki wyciągów do pobrania (żeby zobaczyć, jak wygląda obsługiwany format).
        api.MapGet("/samples/{name}", (string name) => name switch
        {
            "mbank.csv" => Results.File(System.Text.Encoding.UTF8.GetBytes(Samples.SampleStatements.MBankCsv()), "text/csv", "mbank-przyklad.csv"),
            "revolut.csv" => Results.File(System.Text.Encoding.UTF8.GetBytes(Samples.SampleStatements.RevolutCsv()), "text/csv", "revolut-przyklad.csv"),
            "pko.pdf" => Results.File(Samples.SampleStatements.PkoPdf(), "application/pdf", "pko-przyklad.pdf"),
            _ => Results.NotFound(),
        });

        api.MapGet("/months", async (Db db) => Budget.Trend(await db.AllAsync()));

        api.MapGet("/months/{year:int}/{month:int}", async (int year, int month, Db db) =>
        {
            if (month is < 1 or > 12) return Results.BadRequest(new { error = "Niepoprawny miesiąc." });
            var all = await db.AllAsync();
            return Results.Ok(new MonthView(Budget.Month(all, year, month), Insights.For(all, year, month), Insights.Subscriptions(all),
                Budget.Trend(all), Averages(all)));
        });

        api.MapGet("/transactions", async (int? year, int? month, string? category, string? q, Db db) =>
        {
            IEnumerable<Transaction> list = await db.AllAsync();
            if (year is not null) list = list.Where(t => t.Date.Year == year);
            if (month is not null) list = list.Where(t => t.Date.Month == month);
            if (!string.IsNullOrWhiteSpace(category)) list = list.Where(t => t.CategoryId == category);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var n = Categories.Normalize(q).Trim();
                list = list.Where(t => Categories.Normalize(t.Text).Contains(n));
            }
            return list.OrderByDescending(t => t.Date).ThenBy(t => t.Amount).Select(Dto);
        });

        // Ręczna zmiana kategorii; z RulePhrase – zapis reguły i przeliczenie pozostałych operacji.
        api.MapPut("/transactions/{id:guid}/category", async (Guid id, CategoryChange input, Db db) =>
        {
            if (Categories.All.All(c => c.Id != input.CategoryId)) return Results.BadRequest(new { error = "Nieznana kategoria." });
            var t = await db.Transactions.FindAsync(id);
            if (t is null) return Results.NotFound();
            t.CategoryId = input.CategoryId;
            t.CategoryManual = true;
            t.IsTransfer = input.CategoryId == Categories.Transfer;
            var phrase = input.RulePhrase?.Trim();
            if (!string.IsNullOrEmpty(phrase))
            {
                if (phrase.Length < 3) return Results.BadRequest(new { error = "Fraza reguły musi mieć co najmniej 3 znaki." });
                db.Rules.Add(new RuleRow { Phrase = phrase, CategoryId = input.CategoryId });
            }
            await db.SaveChangesAsync();
            await Recalculate(db);
            return Results.Ok(Dto(t));
        });

        api.MapGet("/transactions/{id:guid}/suggested-rule", async (Guid id, Db db) =>
            await db.Transactions.FindAsync(id) is { } t ? Results.Ok(new { phrase = Categorizer.SuggestPhrase(t) }) : Results.NotFound());

        api.MapGet("/rules", async (Db db) => await db.Rules.AsNoTracking().OrderBy(r => r.Phrase).ToListAsync());

        api.MapPost("/rules", async (RuleInput input, Db db) =>
        {
            var phrase = input.Phrase?.Trim() ?? "";
            if (phrase.Length < 3) return Results.BadRequest(new { error = "Fraza reguły musi mieć co najmniej 3 znaki." });
            if (Categories.All.All(c => c.Id != input.CategoryId)) return Results.BadRequest(new { error = "Nieznana kategoria." });
            var row = new RuleRow { Phrase = phrase, CategoryId = input.CategoryId };
            db.Rules.Add(row);
            await db.SaveChangesAsync();
            await Recalculate(db);
            return Results.Ok(row);
        });

        api.MapDelete("/rules/{id:int}", async (int id, Db db) =>
        {
            var row = await db.Rules.FindAsync(id);
            if (row is null) return Results.NotFound();
            db.Rules.Remove(row);
            await db.SaveChangesAsync();
            await Recalculate(db);
            return Results.NoContent();
        });

        api.MapGet("/savings", async (string category, decimal percent, Db db) =>
            percent is < 0 or > 100 ? Results.BadRequest(new { error = "Procent od 0 do 100." })
                : Results.Ok(new { yearly = Insights.YearlySaving(await db.AllAsync(), category, percent) }));

        // Usunięcie danych konta (np. błędnie wgrany wyciąg) albo wszystkiego.
        api.MapDelete("/accounts/{account}", async (string account, Db db) =>
        {
            var removed = await db.Transactions.Where(t => t.Account == account).ExecuteDeleteAsync();
            await Recalculate(db);
            return Results.Ok(new { removed });
        });
    }

    static TxDto Dto(Transaction t) => new(t.Id, t.Date, t.Amount, t.Currency, t.Description, t.Counterparty, t.Account,
        t.CategoryId ?? Categories.Other, t.CategoryManual, t.IsTransfer);

    static IReadOnlyList<CategoryAverage> Averages(IReadOnlyList<Transaction> all)
    {
        var months = Math.Max(1, Budget.Months(all).Count);
        return all.Where(t => t.IsExpense).GroupBy(t => t.CategoryId ?? Categories.Other)
            .Select(g => { var c = Categories.Get(g.Key); return new CategoryAverage(c.Id, c.Name, c.Icon, Math.Round(-g.Sum(t => t.Amount) / months, 2), c.Essential); })
            .OrderByDescending(a => a.MonthlyAverage).ToList();
    }

    /// <summary>Po każdej zmianie: przelewy własne od nowa (bez ręcznych) i kategorie z reguł.</summary>
    static async Task<int> Recalculate(Db db)
    {
        var all = await db.Transactions.ToListAsync();
        foreach (var t in all.Where(t => !t.CategoryManual)) t.IsTransfer = false;
        var transfers = Transfers.Detect(all.Where(t => !t.CategoryManual).ToList());
        Categorizer.Apply(all, await db.UserRulesAsync());
        await db.SaveChangesAsync();
        return transfers;
    }
}
