using System.Text.Json;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api;

public record ImportResponse(int Added, int Duplicates, int Transfers, IReadOnlyList<string> Errors, CsvPreview? NeedsMapping,
    int TooOld = 0, DateOnly? Cutoff = null);
public record PersonInput(Guid? Id, string Name);
public record HouseholdInput(HouseholdMode Mode, int YearsLimit, IReadOnlyList<PersonInput> People);
public record HouseholdDto(bool Configured, HouseholdMode Mode, int YearsLimit, IReadOnlyList<Person> People, DateOnly Cutoff);
public record CategoryChange(string CategoryId, string? RulePhrase);
public record RuleInput(string Phrase, string CategoryId);
public record AccountInfo(string Account, int Count, DateOnly From, DateOnly To, Guid? PersonId = null, string? PersonName = null);
public record MonthView(MonthSummary Summary, IReadOnlyList<Insight> Insights, IReadOnlyList<Subscription> Subscriptions,
    IReadOnlyList<MonthTrend> Trend, IReadOnlyList<CategoryAverage> Averages);
public record CategoryAverage(string CategoryId, string Name, string Icon, decimal MonthlyAverage, bool Essential);
public record TxDto(Guid Id, DateOnly Date, decimal Amount, string Currency, string Description, string Counterparty, string Account,
    string CategoryId, bool CategoryManual, bool IsTransfer, IReadOnlyList<SplitPart>? Parts = null);
public record AnswerInput(IReadOnlyList<Guid> TransactionIds, string CategoryId, string? RulePhrase, decimal? RuleAmount);
public record SplitInput(IReadOnlyList<SplitPart> Parts);
public record DismissInput(string Key);
public record PersonStats(string Name, decimal Expenses, IReadOnlyList<CategoryAmount> Categories);
public record CategoryAmount(string CategoryId, decimal Amount);
public record StatsResponse(StatsView Stats, IReadOnlyList<PersonStats> People);
public record PlanEntry(string Key, string Title, string Detail, decimal Yearly, string? CategoryId, bool Chosen);
public record PlanResponse(IReadOnlyList<PlanEntry> Items, decimal ChosenYearly, decimal ChosenMonthly);
public record PlanInput(string Key);
public record ForecastSettingsDto(int WindowMonths, int Years, decimal? Goal);
public record ForecastResponse(ForecastSettingsDto Settings, ForecastResult Result, IReadOnlyList<FixedPayment> Fixed);
public record OneOffInput(Guid TransactionId, bool Included);
public record FixedEndInput(string Key, DateOnly? End);
public record ManualFixedInput(string Name, decimal Monthly, DateOnly? Start, DateOnly? End);
public record MerchantInfo(string Phrase, string Name, int Count, decimal Total);
public record PhrasesInput(IReadOnlyList<string> Phrases, string? Answer);
public record SuggestionDto(string Phrase, string Name, string CategoryId, string Confidence, string Note, int Count, decimal Total);
public record ParseResponse(IReadOnlyList<SuggestionDto> Suggestions, IReadOnlyList<string> Errors);
public record ApplyItem(string Phrase, string CategoryId);
public record ApplyInput(IReadOnlyList<ApplyItem> Items);

public static class Endpoints
{
    public const int MaxFileBytes = 10 * 1024 * 1024;

    public static void MapBudgetEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/categories", () => Categories.All);

        api.MapGet("/household", async (Db db, TimeProvider clock) =>
        {
            var h = await db.HouseholdAsync();
            var today = Today(clock);
            return h is null
                ? new HouseholdDto(false, HouseholdMode.Single, Household.DefaultYears, [], today.AddYears(-Household.DefaultYears))
                : new HouseholdDto(true, h.Mode, h.YearsLimit, h.People, h.Cutoff(today));
        });

        api.MapPut("/household", async (HouseholdInput input, Db db, TimeProvider clock) =>
        {
            var people = input.People.Select(p => new Person(p.Id ?? Guid.NewGuid(), p.Name?.Trim() ?? "")).ToList();
            var h = new Household { Mode = input.Mode, YearsLimit = input.YearsLimit, People = people };
            var errors = h.Validate();
            if (errors.Count > 0) return Results.BadRequest(new { error = string.Join(" ", errors) });
            var removed = (await db.People.ToListAsync()).Where(old => people.All(p => p.Id != old.Id)).ToList();
            var used = await db.Accounts.Where(a => a.PersonId != null).Select(a => a.PersonId).ToListAsync();
            var blocked = removed.FirstOrDefault(r => used.Contains(r.Id));
            if (blocked is not null) return Results.BadRequest(new { error = $"Osoba „{blocked.Name}” ma wczytane konta – najpierw usuń jej konta w zakładce Import." });

            var row = await db.Households.FirstOrDefaultAsync();
            if (row is null) db.Households.Add(row = new HouseholdRow());
            row.Mode = h.Mode;
            row.YearsLimit = h.YearsLimit;
            db.People.RemoveRange(removed);
            for (var i = 0; i < people.Count; i++)
            {
                var existing = await db.People.FindAsync(people[i].Id);
                if (existing is null) db.People.Add(new PersonRow { Id = people[i].Id, Name = people[i].Name, Order = i });
                else { existing.Name = people[i].Name; existing.Order = i; }
            }
            await db.SaveChangesAsync();
            // Starsze niż nowy limit – usuwamy, żeby baza nie rosła ponad wybrany zakres
            var cutoff = h.Cutoff(Today(clock));
            var removedOld = await db.Transactions.Where(t => t.Date < cutoff).ExecuteDeleteAsync();
            return Results.Ok(new { removedOld });
        });

        api.MapGet("/accounts", async (Db db) =>
        {
            var owners = await db.OwnersAsync();
            var people = (await db.HouseholdAsync())?.People ?? [];
            return (await db.Transactions.AsNoTracking().GroupBy(t => t.Account)
                    .Select(g => new { g.Key, Count = g.Count(), From = g.Min(t => t.Date), To = g.Max(t => t.Date) }).ToListAsync())
                .Select(a =>
                {
                    var pid = owners.GetValueOrDefault(a.Key);
                    return new AccountInfo(a.Key, a.Count, a.From, a.To, pid, people.FirstOrDefault(p => p.Id == pid)?.Name);
                })
                .OrderBy(a => a.PersonName).ThenBy(a => a.Account);
        });

        // Import: PDF albo CSV (rozpoznane po zawartości). CSV bez rozpoznanych kolumn → podgląd do ręcznego wskazania.
        api.MapPost("/import", async (HttpRequest req, Db db, TimeProvider clock) =>
        {
            if (!req.HasFormContentType) return Results.BadRequest(new { error = "Wyślij plik w formularzu." });
            var form = await req.ReadFormAsync();
            var file = form.Files.GetFile("file");
            var account = form["account"].ToString().Trim();
            if (file is null || file.Length == 0) return Results.BadRequest(new { error = "Wybierz plik wyciągu." });
            if (file.Length > MaxFileBytes) return Results.BadRequest(new { error = "Plik jest za duży (najwyżej 10 MB)." });
            if (account.Length == 0) return Results.BadRequest(new { error = "Podaj nazwę konta, np. „mBank – osobiste”." });
            if (account.Length > 60) return Results.BadRequest(new { error = "Nazwa konta może mieć najwyżej 60 znaków." });
            var household = await db.HouseholdAsync();
            if (household is null) return Results.BadRequest(new { error = "Najpierw wybierz, czy budżet jest dla jednej osoby, czy dla rodziny." });
            Guid? personId = null;
            if (household.Mode == HouseholdMode.Family)
            {
                if (!Guid.TryParse(form["personId"], out var pid) || household.People.All(p => p.Id != pid))
                    return Results.BadRequest(new { error = "Wybierz, czyje to konto." });
                personId = pid;
            }
            var accountRow = await db.Accounts.FindAsync(account);
            if (accountRow is not null && accountRow.PersonId != personId)
            {
                var owner = household.People.FirstOrDefault(p => p.Id == accountRow.PersonId)?.Name ?? "inna osoba";
                return Results.BadRequest(new { error = $"Konto „{account}” należy do: {owner}. Wybierz tę osobę albo inną nazwę konta." });
            }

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

            var cutoff = household.Cutoff(Today(clock));
            var plan = ImportFilter.Plan(parsed.Transactions, (await db.AllAsync()).Where(t => t.Account == account), cutoff);
            if (accountRow is null) db.Accounts.Add(new AccountRow { Name = account, PersonId = personId });
            db.Transactions.AddRange(plan.ToAdd);
            await db.SaveChangesAsync();
            var transfers = await Recalculate(db);
            return Results.Ok(new ImportResponse(plan.ToAdd.Count, plan.Duplicates, transfers, parsed.Errors, null, plan.TooOld, cutoff));
        }).DisableAntiforgery();

        // Przykładowe dane (fikcyjna rodzina, ostatnie 23 miesiące) – do wypróbowania aplikacji. Tylko przy pustej bazie.
        api.MapPost("/demo", async (Db db, TimeProvider clock) =>
        {
            if (await db.Transactions.AnyAsync()) return Results.BadRequest(new { error = "Przykładowe dane można wczytać tylko do pustej bazy." });
            var today = Today(clock);
            var family = new Samples.SampleFamily(today.AddMonths(-1), 23);
            db.People.RemoveRange(db.People);
            db.Households.RemoveRange(db.Households);
            db.Accounts.RemoveRange(db.Accounts);
            var jan = new PersonRow { Name = Samples.SampleFamily.Jan, Order = 0 };
            var maria = new PersonRow { Name = Samples.SampleFamily.Maria, Order = 1 };
            db.People.AddRange(jan, maria);
            db.Households.Add(new HouseholdRow { Mode = HouseholdMode.Family, YearsLimit = Household.DefaultYears });
            foreach (var (account, owner) in Samples.SampleFamily.Owners)
                db.Accounts.Add(new AccountRow { Name = account, PersonId = owner == Samples.SampleFamily.Jan ? jan.Id : maria.Id });
            var mbank = family.MBankCsv();
            var revolut = family.RevolutCsv();
            var millennium = family.MillenniumCsv();
            db.Transactions.AddRange(CsvImport.Read(mbank, CsvImport.Preview(mbank).Guess!, Samples.SampleFamily.MBank).Transactions);
            db.Transactions.AddRange(CsvImport.Read(revolut, CsvImport.Preview(revolut).Guess!, Samples.SampleFamily.Revolut).Transactions);
            db.Transactions.AddRange(CsvImport.Read(millennium, CsvImport.Preview(millennium).Guess!, Samples.SampleFamily.Millennium).Transactions);
            db.Transactions.AddRange(PdfStatement.Read(PdfText.Lines(family.PkoPdf()), Samples.SampleFamily.Pko).Transactions);
            await db.SaveChangesAsync();
            await Recalculate(db);
            return Results.Ok(new { added = await db.Transactions.CountAsync() });
        });

        // Przykładowe pliki wyciągów do pobrania (żeby zobaczyć obsługiwane formaty).
        api.MapGet("/samples/{name}", (string name) =>
        {
            var f = Samples.SampleFamily.Default;
            return name switch
            {
                "mbank.csv" => Results.File(System.Text.Encoding.UTF8.GetBytes(f.MBankCsv()), "text/csv", "mbank-jan.csv"),
                "revolut.csv" => Results.File(System.Text.Encoding.UTF8.GetBytes(f.RevolutCsv()), "text/csv", "revolut-jan.csv"),
                "millennium.csv" => Results.File(System.Text.Encoding.UTF8.GetBytes(f.MillenniumCsv()), "text/csv", "millennium-maria.csv"),
                "pko.pdf" => Results.File(f.PkoPdf(), "application/pdf", "pko-maria.pdf"),
                _ => Results.NotFound(),
            };
        });

        api.MapGet("/months", async (Guid? person, Db db) => Budget.Trend(await Scope(db, person)));

        // Statystyki ostatnich 12 miesięcy: mapa cieplna, nietypowe miesiące; w rodzinie – kto ile wydaje
        api.MapGet("/stats", async (Guid? person, Db db) =>
        {
            var all = await Scope(db, person);
            var people = new List<PersonStats>();
            var h = await db.HouseholdAsync();
            if (person is null && h is { Mode: HouseholdMode.Family })
            {
                var owners = (await db.OwnersAsync()).Where(o => o.Value is not null)
                    .ToDictionary(o => o.Key, o => h.People.FirstOrDefault(p => p.Id == o.Value)?.Name ?? "?");
                people = Stats.People(all, owners)
                    .Select(p => new PersonStats(p.Name, p.Expenses, p.Categories.Select(c => new CategoryAmount(c.CategoryId, c.Amount)).ToList())).ToList();
            }
            return new StatsResponse(Stats.For(all), people);
        });

        // Plan oszczędzania: propozycje z danych + zaznaczone pozycje (zostają, nawet gdy propozycja zniknie)
        api.MapGet("/plan", async (Guid? person, Db db) => await Plan(db, person));
        api.MapPost("/plan", async (PlanInput input, Guid? person, Db db, TimeProvider clock) =>
        {
            var item = SavingsPlan.Candidates(await Scope(db, person)).FirstOrDefault(p => p.Key == input.Key);
            if (item is null) return Results.BadRequest(new { error = "Nie ma takiej propozycji." });
            if (await db.Plan.FindAsync(item.Key) is null)
                db.Plan.Add(new PlanRow { Key = item.Key, Title = item.Title, Yearly = item.Yearly, Added = Today(clock) });
            await db.SaveChangesAsync();
            return Results.Ok(await Plan(db, person));
        });
        api.MapDelete("/plan", async (string key, Guid? person, Db db) =>
        {
            await db.Plan.Where(p => p.Key == key).ExecuteDeleteAsync();
            return Results.Ok(await Plan(db, person));
        });

        api.MapGet("/months/{year:int}/{month:int}", async (int year, int month, Guid? person, Db db) =>
        {
            if (month is < 1 or > 12) return Results.BadRequest(new { error = "Niepoprawny miesiąc." });
            var all = await Scope(db, person);
            return Results.Ok(new MonthView(Budget.Month(all, year, month), Insights.For(all, year, month), Insights.Subscriptions(all),
                Budget.Trend(all), Averages(all)));
        });

        api.MapGet("/transactions", async (int? year, int? month, string? category, string? q, Guid? person, Db db) =>
        {
            IEnumerable<Transaction> list = await Scope(db, person, expand: false);
            if (year is not null) list = list.Where(t => t.Date.Year == year);
            if (month is not null) list = list.Where(t => t.Date.Month == month);
            if (!string.IsNullOrWhiteSpace(category)) list = list.Where(t => t.CategoryId == category);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var n = Categories.Normalize(q).Trim();
                list = list.Where(t => Categories.Normalize(t.Text).Contains(n));
            }
            var splits = await db.SplitsAsync();
            return list.OrderByDescending(t => t.Date).ThenBy(t => t.Amount).Select(t => Dto(t) with { Parts = splits.GetValueOrDefault(t.Id) });
        });

        // Kolejka „Do wyjaśnienia”: gotówka, powtarzalne płatności, nieznani kontrahenci
        api.MapGet("/questions", async (Guid? person, Db db) =>
        {
            var dismissed = (await db.Dismissed.AsNoTracking().Select(d => d.Key).ToListAsync()).ToHashSet();
            return Questions.For(await Scope(db, person, expand: false), dismissed);
        });

        api.MapPost("/questions/answer", async (AnswerInput input, Db db) =>
        {
            var c = Categories.All.FirstOrDefault(x => x.Id == input.CategoryId);
            if (c is null || c.Income || c.Id == Categories.Transfer) return Results.BadRequest(new { error = "Wybierz kategorię wydatku." });
            if (input.TransactionIds.Count == 0) return Results.BadRequest(new { error = "Brak operacji." });
            var phrase = input.RulePhrase?.Trim();
            if (phrase is { Length: > 0 and < 3 }) return Results.BadRequest(new { error = "Fraza reguły musi mieć co najmniej 3 znaki." });
            if (input.RuleAmount is <= 0) return Results.BadRequest(new { error = "Kwota reguły musi być większa od zera." });
            var ids = input.TransactionIds.ToHashSet();
            var list = await db.Transactions.Where(t => ids.Contains(t.Id)).ToListAsync();
            if (list.Count != ids.Count) return Results.NotFound();
            foreach (var t in list) { t.CategoryId = c.Id; t.CategoryManual = true; }
            if (phrase is { Length: > 0 }) db.Rules.Add(new RuleRow { Phrase = phrase, CategoryId = c.Id, Amount = input.RuleAmount });
            await db.SaveChangesAsync();
            await Recalculate(db);
            return Results.Ok(new { updated = list.Count });
        });

        api.MapPost("/questions/dismiss", async (DismissInput input, Db db) =>
        {
            if (string.IsNullOrWhiteSpace(input.Key) || input.Key.Length > 200) return Results.BadRequest(new { error = "Niepoprawne pytanie." });
            if (await db.Dismissed.FindAsync(input.Key) is null) db.Dismissed.Add(new DismissedRow { Key = input.Key });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Prognoza oszczędności: tempo z ostatnich miesięcy, końce rat, plan, cel
        api.MapGet("/forecast", async (Guid? person, Db db, TimeProvider clock) => await ForecastOf(db, person, Today(clock)));

        api.MapPut("/forecast/settings", async (ForecastSettingsDto input, Guid? person, Db db, TimeProvider clock) =>
        {
            if (!Forecast.Windows.Contains(input.WindowMonths)) return Results.BadRequest(new { error = "Tempo liczymy z 3, 6 albo 12 miesięcy." });
            if (!Forecast.Horizons.Contains(input.Years)) return Results.BadRequest(new { error = "Prognoza na 1, 2, 3 albo 5 lat." });
            if (input.Goal is <= 0 or > 100_000_000) return Results.BadRequest(new { error = "Cel musi być kwotą większą od zera." });
            var row = await db.ForecastSettings.FindAsync(1);
            if (row is null) db.ForecastSettings.Add(row = new ForecastSettingsRow());
            (row.WindowMonths, row.Years, row.Goal) = (input.WindowMonths, input.Years, input.Goal is { } g ? Math.Round(g, 2) : null);
            await db.SaveChangesAsync();
            return Results.Ok(await ForecastOf(db, person, Today(clock)));
        });

        api.MapPut("/forecast/oneoff", async (OneOffInput input, Guid? person, Db db, TimeProvider clock) =>
        {
            var row = await db.IncludedOneOffs.FindAsync(input.TransactionId);
            if (input.Included && row is null) db.IncludedOneOffs.Add(new IncludedOneOffRow { TransactionId = input.TransactionId });
            if (!input.Included && row is not null) db.IncludedOneOffs.Remove(row);
            await db.SaveChangesAsync();
            return Results.Ok(await ForecastOf(db, person, Today(clock)));
        });

        api.MapPut("/forecast/fixed", async (FixedEndInput input, Guid? person, Db db, TimeProvider clock) =>
        {
            var today = Today(clock);
            var row = await db.Fixed.FindAsync(input.Key);
            if (row is { Manual: true })
            {
                var changed = new FixedPayment(row.Key, row.Name, row.CategoryId, row.Monthly, null, row.Start, input.End, true);
                if (Forecast.Validate(changed) is { } e) return Results.BadRequest(new { error = e });
                row.End = input.End;
            }
            else
            {
                var detected = Forecast.Detected(await Scope(db, person), today).FirstOrDefault(f => f.Key == input.Key);
                if (detected is null) return Results.BadRequest(new { error = "Nie ma takiej stałej płatności." });
                if (Forecast.Validate(detected with { End = input.End }) is { } e) return Results.BadRequest(new { error = e });
                if (input.End is null) { if (row is not null) db.Fixed.Remove(row); }
                else
                {
                    if (row is null) db.Fixed.Add(row = new FixedRow { Key = detected.Key });
                    (row.Name, row.CategoryId, row.Monthly, row.End) = (detected.Name, detected.CategoryId, detected.Monthly, input.End);
                }
            }
            await db.SaveChangesAsync();
            return Results.Ok(await ForecastOf(db, person, today));
        });

        api.MapPost("/forecast/fixed", async (ManualFixedInput input, Guid? person, Db db, TimeProvider clock) =>
        {
            var p = new FixedPayment($"man:{Guid.NewGuid():N}", (input.Name ?? "").Trim(), "loans", Math.Round(input.Monthly, 2), null, input.Start, input.End, true);
            if (Forecast.Validate(p) is { } e) return Results.BadRequest(new { error = e });
            db.Fixed.Add(new FixedRow { Key = p.Key, Name = p.Name, CategoryId = p.CategoryId, Monthly = p.Monthly, Start = p.Start, End = p.End, Manual = true });
            await db.SaveChangesAsync();
            return Results.Ok(await ForecastOf(db, person, Today(clock)));
        });

        api.MapDelete("/forecast/fixed", async (string key, Guid? person, Db db, TimeProvider clock) =>
        {
            await db.Fixed.Where(f => f.Key == key).ExecuteDeleteAsync();
            return Results.Ok(await ForecastOf(db, person, Today(clock)));
        });

        // „Rozpoznaj z Claude”: nieznane firmy → prompt (same nazwy) → odpowiedź → podgląd → reguły
        api.MapGet("/claude/merchants", async (Guid? person, Db db) => await Unknown(db, person));

        api.MapPost("/claude/prompt", async (PhrasesInput input, Guid? person, Db db) =>
        {
            var chosen = await Chosen(db, person, input.Phrases);
            if (chosen.Count == 0) return Results.BadRequest(new { error = "Zaznacz co najmniej jedną firmę." });
            return Results.Ok(new { prompt = ClaudeMerchants.Prompt(chosen.Select(m => new MerchantToIdentify(m.Phrase, m.Name)).ToList()) });
        });

        api.MapPost("/claude/parse", async (PhrasesInput input, Guid? person, Db db) =>
        {
            var chosen = await Chosen(db, person, input.Phrases);
            if (chosen.Count == 0) return Results.BadRequest(new { error = "Zaznacz co najmniej jedną firmę." });
            if (string.IsNullOrWhiteSpace(input.Answer)) return Results.BadRequest(new { error = "Wklej odpowiedź Claude." });
            if (input.Answer.Length > 200_000) return Results.BadRequest(new { error = "Odpowiedź jest za długa." });
            var r = ClaudeMerchants.Parse(input.Answer, chosen.Select(m => new MerchantToIdentify(m.Phrase, m.Name)).ToList());
            var info = chosen.ToDictionary(m => m.Phrase);
            return Results.Ok(new ParseResponse(
                r.Suggestions.Select(x => new SuggestionDto(x.Phrase, x.Name, x.CategoryId, x.Confidence, x.Note, info[x.Phrase].Count, info[x.Phrase].Total)).ToList(), r.Errors));
        });

        api.MapPost("/claude/apply", async (ApplyInput input, Db db) =>
        {
            var allowed = ClaudeMerchants.Allowed.Select(c => c.Id).ToHashSet();
            var items = input.Items.Where(i => !string.IsNullOrWhiteSpace(i.Phrase)).ToList();
            if (items.Count == 0) return Results.BadRequest(new { error = "Nic nie zaznaczono." });
            if (items.Any(i => !allowed.Contains(i.CategoryId))) return Results.BadRequest(new { error = "Nieznana kategoria." });
            if (items.Any(i => i.Phrase.Trim().Length < 3)) return Results.BadRequest(new { error = "Fraza reguły musi mieć co najmniej 3 znaki." });
            var rules = await db.Rules.ToListAsync();
            foreach (var i in items)
            {
                var phrase = i.Phrase.Trim();
                if (i.CategoryId == Categories.Other)
                {
                    // Claude też nie wie – zostaje w „Inne” i nie pytamy więcej
                    if (await db.Dismissed.FindAsync($"unk:{phrase}") is null) db.Dismissed.Add(new DismissedRow { Key = $"unk:{phrase}" });
                    continue;
                }
                var existing = rules.FirstOrDefault(r => r.Amount is null && string.Equals(r.Phrase, phrase, StringComparison.OrdinalIgnoreCase));
                if (existing is not null) existing.CategoryId = i.CategoryId;
                else db.Rules.Add(new RuleRow { Phrase = phrase, CategoryId = i.CategoryId });
            }
            await db.SaveChangesAsync();
            await Recalculate(db);
            var skipped = items.Count(i => i.CategoryId == Categories.Other);
            return Results.Ok(new { rules = items.Count - skipped, skipped });
        });

        // Podział operacji na kategorie (np. gotówka); pusta lista – cofnięcie podziału
        api.MapPut("/transactions/{id:guid}/split", async (Guid id, SplitInput input, Db db) =>
        {
            var t = await db.Transactions.FindAsync(id);
            if (t is null) return Results.NotFound();
            await db.Splits.Where(x => x.TransactionId == id).ExecuteDeleteAsync();
            if (input.Parts.Count == 0)
            {
                t.CategoryManual = false;
                await db.SaveChangesAsync();
                await Recalculate(db);
                return Results.Ok(Dto(t));
            }
            var parts = input.Parts.Select(p => p with { Amount = Math.Round(p.Amount, 2) }).ToList();
            var errors = Questions.ValidateSplit(t, parts);
            if (errors.Count > 0) return Results.BadRequest(new { error = string.Join(" ", errors) });
            db.Splits.AddRange(parts.Select(p => new SplitRow { TransactionId = id, CategoryId = p.CategoryId, Amount = p.Amount }));
            t.CategoryId = parts.MaxBy(p => p.Amount)!.CategoryId;
            t.CategoryManual = true;
            await db.SaveChangesAsync();
            return Results.Ok(Dto(t) with { Parts = parts });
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

        api.MapGet("/savings", async (string category, decimal percent, Guid? person, Db db) =>
            percent is < 0 or > 100 ? Results.BadRequest(new { error = "Procent od 0 do 100." })
                : Results.Ok(new { yearly = Insights.YearlySaving(await Scope(db, person), category, percent) }));

        // Usunięcie danych konta (np. błędnie wgrany wyciąg) albo wszystkiego.
        api.MapDelete("/accounts/{account}", async (string account, Db db) =>
        {
            var ids = await db.Transactions.Where(t => t.Account == account).Select(t => t.Id).ToListAsync();
            await db.Splits.Where(x => ids.Contains(x.TransactionId)).ExecuteDeleteAsync();
            var removed = await db.Transactions.Where(t => t.Account == account).ExecuteDeleteAsync();
            await db.Accounts.Where(a => a.Name == account).ExecuteDeleteAsync();
            await Recalculate(db);
            return Results.Ok(new { removed });
        });
    }

    /// <summary>Nieznane firmy (kategoria „Inne”, bez gotówki i powtarzalnych przelewów do osób) – od największej sumy.</summary>
    static async Task<List<MerchantInfo>> Unknown(Db db, Guid? person) =>
        Questions.For(await Scope(db, person, expand: false), (await db.Dismissed.AsNoTracking().Select(d => d.Key).ToListAsync()).ToHashSet())
            .Where(q => q.Kind == "unknown")
            .Take(ClaudeMerchants.MaxMerchants).Select(q => new MerchantInfo(q.Phrase, q.Title, q.Count, q.Total)).ToList();

    static async Task<List<MerchantInfo>> Chosen(Db db, Guid? person, IReadOnlyList<string> phrases)
    {
        var set = phrases.ToHashSet();
        return (await Unknown(db, person)).Where(m => set.Contains(m.Phrase)).ToList();
    }

    static async Task<ForecastResponse> ForecastOf(Db db, Guid? person, DateOnly today)
    {
        var settings = await db.ForecastSettings.AsNoTracking().FirstOrDefaultAsync() ?? new ForecastSettingsRow();
        var all = await Scope(db, person);
        var rows = await db.Fixed.AsNoTracking().ToListAsync();
        var ends = rows.Where(r => !r.Manual).ToDictionary(r => r.Key, r => r.End);
        var fixedPayments = Forecast.Detected(all, today).Select(f => f with { End = ends.GetValueOrDefault(f.Key) })
            .Concat(rows.Where(r => r.Manual).OrderBy(r => r.Start).Select(r =>
                new FixedPayment(r.Key, r.Name, r.CategoryId, Math.Round(r.Monthly, 2), null, r.Start, r.End, true)))
            .ToList();
        var included = (await db.IncludedOneOffs.AsNoTracking().Select(x => x.TransactionId).ToListAsync()).ToHashSet();
        var plan = await Plan(db, person);
        var goal = settings.Goal is { } g ? Math.Round(g, 2) : (decimal?)null;
        var result = Forecast.For(all, today, settings.WindowMonths, settings.Years, fixedPayments, included, plan.ChosenMonthly, goal);
        return new(new(settings.WindowMonths, settings.Years, goal), result, fixedPayments);
    }

    static async Task<PlanResponse> Plan(Db db, Guid? person)
    {
        var chosen = await db.Plan.AsNoTracking().ToListAsync();
        var keys = chosen.Select(c => c.Key).ToHashSet();
        var candidates = SavingsPlan.Candidates(await Scope(db, person));
        var items = candidates.Select(p => new PlanEntry(p.Key, p.Title, p.Detail, p.Yearly, p.CategoryId, keys.Contains(p.Key)))
            .Concat(chosen.Where(c => candidates.All(p => p.Key != c.Key))
                .Select(c => new PlanEntry(c.Key, c.Title, $"wybrane {c.Added:dd.MM.yyyy}", Math.Round(c.Yearly, 2), null, true)))
            .OrderByDescending(p => p.Chosen).ThenByDescending(p => p.Yearly).ToList();
        var yearly = items.Where(i => i.Chosen).Sum(i => i.Yearly);
        return new(items, yearly, Math.Round(yearly / 12, 2));
    }

    static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>Operacje całej rodziny albo jednej osoby (po właścicielach kont). Przelewy wewnętrzne są już oznaczone.</summary>
    /// <param name="expand">Do wyliczeń podzielone operacje zamieniają się w części (każda w swojej kategorii).</param>
    static async Task<List<Transaction>> Scope(Db db, Guid? person, bool expand = true)
    {
        var all = await db.AllAsync();
        if (person is not null)
        {
            var owners = await db.OwnersAsync();
            all = all.Where(t => owners.GetValueOrDefault(t.Account) == person).ToList();
        }
        return expand ? Questions.Expand(all, await db.SplitsAsync()) : all;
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
    internal static async Task<int> Recalculate(Db db)
    {
        var all = await db.Transactions.ToListAsync();
        foreach (var t in all.Where(t => !t.CategoryManual)) t.IsTransfer = false;
        var transfers = Transfers.Detect(all.Where(t => !t.CategoryManual).ToList());
        var names = (await db.HouseholdAsync())?.People.Select(p => p.Name) ?? [];
        Categorizer.Apply(all, await db.UserRulesAsync(), names);
        await db.SaveChangesAsync();
        return transfers;
    }
}
