using System.Net;
using System.Net.Http.Json;
using Api;
using Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Samples;
using Xunit;

/// <summary>Stały „dziś” w testach: 14.12.2026.</summary>
public class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

/// <summary>Każdy test na osobnym pliku bazy SQLite (w katalogu tymczasowym).</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    readonly string path = Path.Combine(Path.GetTempPath(), $"budget-test-{Guid.NewGuid():N}.db");
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("DbPath", path);
        builder.ConfigureServices(s => s.AddSingleton<TimeProvider>(new FixedClock(Now)));
    }
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(path); } catch (IOException) { }
    }
}

public class ApiTests : IDisposable
{
    static readonly SampleFamily F = SampleFamily.Default;
    readonly ApiFactory factory = new();
    readonly HttpClient http;
    public ApiTests() => http = factory.CreateClient();
    public void Dispose() => factory.Dispose();

    record Setup(Guid Jan, Guid Maria);

    async Task<Setup> Family(int years = 2)
    {
        var res = await http.PutAsJsonAsync("/api/household", new HouseholdInput(HouseholdMode.Family, years, [new(null, "Jan"), new(null, "Maria")]));
        res.EnsureSuccessStatusCode();
        var h = (await http.GetFromJsonAsync<HouseholdDto>("/api/household"))!;
        return new(h.People.Single(p => p.Name == "Jan").Id, h.People.Single(p => p.Name == "Maria").Id);
    }

    async Task<HttpResponseMessage> Post(byte[] bytes, string name, string account, Guid? person, string? mapping = null)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", name }, { new StringContent(account), "account" } };
        if (person is not null) form.Add(new StringContent(person.ToString()!), "personId");
        if (mapping is not null) form.Add(new StringContent(mapping), "mapping");
        return await http.PostAsync("/api/import", form);
    }

    async Task<ImportResponse> Upload(byte[] bytes, string name, string account, Guid? person, string? mapping = null)
    {
        var res = await Post(bytes, name, account, person, mapping);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ImportResponse>())!;
    }

    static byte[] Utf8(string s) => System.Text.Encoding.UTF8.GetBytes(s);

    async Task<Setup> ImportFamily()
    {
        var p = await Family();
        await Upload(Utf8(F.MBankCsv()), "mbank.csv", SampleFamily.MBank, p.Jan);
        await Upload(Utf8(F.RevolutCsv()), "revolut.csv", SampleFamily.Revolut, p.Jan);
        await Upload(F.PkoPdf(), "pko.pdf", SampleFamily.Pko, p.Maria);
        await Upload(Utf8(F.MillenniumCsv()), "millennium.csv", SampleFamily.Millennium, p.Maria);
        return p;
    }

    [Fact]
    public async Task Import_requires_household_setup_first()
    {
        var res = await Post(Utf8(F.RevolutCsv()), "r.csv", "Revolut", null);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("jednej osoby, czy dla rodziny", await res.Content.ReadAsStringAsync());
        Assert.False((await http.GetFromJsonAsync<HouseholdDto>("/api/household"))!.Configured);
    }

    [Fact]
    public async Task Family_import_needs_person_and_account_keeps_its_owner()
    {
        var p = await Family();
        Assert.Contains("czyje to konto", await (await Post(Utf8(F.RevolutCsv()), "r.csv", "Revolut", null)).Content.ReadAsStringAsync());
        await Upload(Utf8(F.RevolutCsv()), "r.csv", "Revolut", p.Jan);
        var wrong = await Post(Utf8(F.RevolutCsv()), "r.csv", "Revolut", p.Maria);
        Assert.Contains("należy do: Jan", await wrong.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Operations_older_than_two_years_are_skipped_with_count()
    {
        var p = await Family();
        var r = await Upload(F.PkoPdf(), "pko.pdf", SampleFamily.Pko, p.Maria);
        var cutoff = new DateOnly(2024, 12, 14);
        Assert.Equal(cutoff, r.Cutoff);
        Assert.Equal(F.All().Count(t => t.Account == SampleFamily.Pko && t.Date < cutoff), r.TooOld);
        Assert.True(r.TooOld > 0);
        var months = (await http.GetFromJsonAsync<List<MonthTrend>>("/api/months"))!;
        Assert.Equal((2024, 12), (months[0].Year, months[0].Month));
    }

    [Fact]
    public async Task Overlapping_statements_count_each_operation_once()
    {
        var p = await Family();
        await Upload(Utf8(F.MBankCsv(to: new DateOnly(2026, 10, 15))), "a.csv", SampleFamily.MBank, p.Jan);
        var second = await Upload(Utf8(F.MBankCsv(from: new DateOnly(2026, 9, 1))), "b.csv", SampleFamily.MBank, p.Jan);
        Assert.True(second.Duplicates > 0);
        var tx = (await http.GetFromJsonAsync<List<TxDto>>("/api/transactions"))!;
        var expected = F.All().Where(t => t.Account == SampleFamily.MBank && t.Date >= new DateOnly(2024, 12, 14)).ToList();
        Assert.Equal(expected.Count, tx.Count);
        Assert.Equal(2, tx.Count(t => t.Date == new DateOnly(2026, 11, 5) && t.Amount == -12m));   // obie kawy
    }

    [Fact]
    public async Task Family_month_view_and_person_filter()
    {
        var p = await ImportFamily();
        var family = (await http.GetFromJsonAsync<MonthView>("/api/months/2026/11"))!;
        Assert.Equal(8450m + 6200m, family.Summary.Income);
        Assert.Contains(family.Insights, i => i.Kind == "growth" && i.CategoryId == "restaurants");

        var maria = (await http.GetFromJsonAsync<MonthView>($"/api/months/2026/11?person={p.Maria}"))!;
        Assert.Equal(6200m, maria.Summary.Income);
        var expected = -F.All().Where(t => SampleFamily.Owners[t.Account] == "Maria" && t.Date.Year == 2026 && t.Date.Month == 11 && t.IsExpense).Sum(t => t.Amount);
        Assert.Equal(expected, maria.Summary.Expenses);
        var accounts = (await http.GetFromJsonAsync<List<AccountInfo>>("/api/accounts"))!;
        Assert.Equal(["Jan", "Jan", "Maria", "Maria"], accounts.Select(a => a.PersonName));
    }

    [Fact]
    public async Task Same_file_twice_adds_nothing()
    {
        var p = await Family();
        var first = await Upload(F.PkoPdf(), "pko.pdf", SampleFamily.Pko, p.Maria);
        var again = await Upload(F.PkoPdf(), "pko.pdf", SampleFamily.Pko, p.Maria);
        Assert.Equal(0, again.Added);
        Assert.Equal(first.Added, again.Duplicates);
    }

    [Fact]
    public async Task Csv_without_known_headers_asks_for_mapping_then_imports()
    {
        await http.PutAsJsonAsync("/api/household", new HouseholdInput(HouseholdMode.Single, 2, []));
        var csv = "Kiedy;Co;Ile\n01.11.2026;ŻABKA;-12,50\n02.11.2026;Pensja;5000,00\n"u8.ToArray();
        var first = await Upload(csv, "x.csv", "Inny bank", null);
        Assert.Equal(["Kiedy", "Co", "Ile"], first.NeedsMapping!.Header);
        var second = await Upload(csv, "x.csv", "Inny bank", null, """{"date":0,"description":1,"amount":2,"headerRow":0}""");
        Assert.Equal(2, second.Added);
        var tx = await http.GetFromJsonAsync<List<TxDto>>("/api/transactions?year=2026&month=11");
        Assert.Contains(tx!, t => t.CategoryId == "groceries" && t.Amount == -12.50m);
    }

    [Fact]
    public async Task Manual_category_with_rule_recategorizes_similar_operations()
    {
        await ImportFamily();
        var one = (await http.GetFromJsonAsync<List<TxDto>>("/api/transactions?q=pizzeria"))!.First();
        Assert.Equal("restaurants", one.CategoryId);
        (await http.PutAsJsonAsync($"/api/transactions/{one.Id}/category", new CategoryChange("fun", "pizzeria napoli"))).EnsureSuccessStatusCode();
        Assert.All((await http.GetFromJsonAsync<List<TxDto>>("/api/transactions?q=pizzeria"))!, t => Assert.Equal("fun", t.CategoryId));
    }

    [Theory]
    [InlineData("", "konto", "Wybierz plik")]
    [InlineData("abc", "", "Podaj nazwę konta")]
    public async Task Validation_errors_are_readable(string content, string account, string error)
    {
        using var form = new MultipartFormDataContent { { new StringContent(account), "account" } };
        if (content.Length > 0) form.Add(new ByteArrayContent(Utf8(content)), "file", "a.csv");
        var res = await http.PostAsync("/api/import", form);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains(error, await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Household_validation_and_person_with_accounts_cannot_be_removed()
    {
        var bad = await http.PutAsJsonAsync("/api/household", new HouseholdInput(HouseholdMode.Family, 2, [new(null, "Jan")]));
        Assert.Contains("co najmniej dwóch", await bad.Content.ReadAsStringAsync());
        var p = await Family();
        await Upload(Utf8(F.RevolutCsv()), "r.csv", SampleFamily.Revolut, p.Jan);
        var res = await http.PutAsJsonAsync("/api/household", new HouseholdInput(HouseholdMode.Family, 2, [new(p.Maria, "Maria"), new(null, "Ola")]));
        Assert.Contains("„Jan” ma wczytane konta", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Shorter_limit_removes_older_operations()
    {
        await ImportFamily();
        var h = (await http.GetFromJsonAsync<HouseholdDto>("/api/household"))!;
        var res = await http.PutAsJsonAsync("/api/household", new HouseholdInput(HouseholdMode.Family, 1, h.People.Select(p => new PersonInput(p.Id, p.Name)).ToList()));
        res.EnsureSuccessStatusCode();
        var months = (await http.GetFromJsonAsync<List<MonthTrend>>("/api/months"))!;
        Assert.Equal((2025, 12), (months[0].Year, months[0].Month));
    }

    [Fact]
    public async Task Demo_family_loads_only_into_empty_database()
    {
        (await http.PostAsync("/api/demo", null)).EnsureSuccessStatusCode();
        var h = (await http.GetFromJsonAsync<HouseholdDto>("/api/household"))!;
        Assert.Equal(HouseholdMode.Family, h.Mode);
        Assert.Equal(4, (await http.GetFromJsonAsync<List<AccountInfo>>("/api/accounts"))!.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync("/api/demo", null)).StatusCode);
        var pdf = await http.GetByteArrayAsync("/api/samples/pko.pdf");
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public async Task Deleting_an_account_removes_its_operations()
    {
        await ImportFamily();
        await http.DeleteAsync("/api/accounts/" + Uri.EscapeDataString(SampleFamily.Pko));
        var accounts = (await http.GetFromJsonAsync<List<AccountInfo>>("/api/accounts"))!;
        Assert.DoesNotContain(accounts, a => a.Account == SampleFamily.Pko);
    }

    [Fact]
    public async Task Questions_find_weekly_cash_and_weekly_blik_of_the_family()
    {
        await ImportFamily();
        var qs = (await http.GetFromJsonAsync<List<Question>>("/api/questions"))!;
        var cash = Assert.Single(qs, q => q.Kind == "recurring" && q.Phrase == "bankomat pko");
        Assert.Equal((200m, "co tydzień"), (cash.Amount, cash.Cadence));
        var blik = Assert.Single(qs, q => q.Kind == "recurring" && q.Phrase == "anna nowak");
        Assert.Equal("Co tydzień przelew 150,00 zł do: Anna Nowak", blik.Title);
        Assert.True(qs.SequenceEqual(qs.OrderByDescending(q => q.Total)));
    }

    [Fact]
    public async Task Answer_with_rule_and_amount_moves_all_past_and_future_payments()
    {
        await ImportFamily();
        var qs = (await http.GetFromJsonAsync<List<Question>>("/api/questions"))!;
        var cash = qs.Single(q => q.Phrase == "bankomat pko");
        var res = await http.PostAsJsonAsync("/api/questions/answer", new AnswerInput(cash.TransactionIds, "education", cash.Phrase, cash.Amount));
        res.EnsureSuccessStatusCode();
        Assert.DoesNotContain((await http.GetFromJsonAsync<List<Question>>("/api/questions"))!, q => q.Phrase == "bankomat pko");
        var nov = (await http.GetFromJsonAsync<MonthView>("/api/months/2026/11"))!;
        Assert.Equal(800m, nov.Summary.Categories.Single(c => c.CategoryId == "education").Amount);   // 4 × 200 zł
        Assert.Contains((await http.GetFromJsonAsync<List<RuleRow>>("/api/rules"))!, r => r.Phrase == "bankomat pko" && r.Amount == 200m);

        // Nowy wyciąg z kolejną wypłatą 200 zł – reguła łapie ją sama; 300 zł zostaje gotówką
        var h = (await http.GetFromJsonAsync<HouseholdDto>("/api/household"))!;
        var csv = "Data;Opis;Kwota\n01.12.2026;BANKOMAT PKO 0123 WYPLATA;-200,00\n02.12.2026;BANKOMAT PKO 0123 WYPLATA;-300,00\n";
        await Upload(Utf8(csv), "grudzien.csv", "Gotówka – Maria", h.People.Single(p => p.Name == "Maria").Id);
        var dec = (await http.GetFromJsonAsync<List<TxDto>>("/api/transactions?year=2026&month=12"))!;
        Assert.Equal("education", dec.Single(t => t.Amount == -200m).CategoryId);
        Assert.Equal("cash", dec.Single(t => t.Amount == -300m).CategoryId);
    }

    [Fact]
    public async Task Split_cash_withdrawal_counts_in_two_categories_and_can_be_undone()
    {
        await Family();
        var h = (await http.GetFromJsonAsync<HouseholdDto>("/api/household"))!;
        await Upload(Utf8("Data;Opis;Kwota\n03.11.2026;BANKOMAT EURONET;-400,00\n"), "x.csv", "Konto", h.People[0].Id);
        Assert.Empty((await http.GetFromJsonAsync<List<Question>>("/api/questions"))!);   // jednorazowa gotówka – bez pytania
        var id = Assert.Single((await http.GetFromJsonAsync<List<TxDto>>("/api/transactions"))!).Id;

        var bad = await http.PutAsJsonAsync($"/api/transactions/{id}/split", new SplitInput([new("groceries", 300), new("education", 50)]));
        Assert.Contains("razem dać 400,00 zł", await bad.Content.ReadAsStringAsync());
        (await http.PutAsJsonAsync($"/api/transactions/{id}/split", new SplitInput([new("groceries", 250), new("education", 150)]))).EnsureSuccessStatusCode();

        var month = (await http.GetFromJsonAsync<MonthView>("/api/months/2026/11"))!;
        Assert.Equal([("groceries", 250m), ("education", 150m)], month.Summary.Categories.Select(c => (c.CategoryId, c.Amount)));
        Assert.Empty((await http.GetFromJsonAsync<List<Question>>("/api/questions"))!);
        var tx = Assert.Single((await http.GetFromJsonAsync<List<TxDto>>("/api/transactions"))!);
        Assert.Equal(2, tx.Parts!.Count);

        (await http.PutAsJsonAsync($"/api/transactions/{id}/split", new SplitInput([]))).EnsureSuccessStatusCode();
        Assert.Equal("cash", Assert.Single((await http.GetFromJsonAsync<MonthView>("/api/months/2026/11"))!.Summary.Categories).CategoryId);
    }

    [Fact]
    public async Task Dismissed_question_is_not_asked_again_and_answers_are_validated()
    {
        await ImportFamily();
        var q = (await http.GetFromJsonAsync<List<Question>>("/api/questions"))!.First();
        var income = await http.PostAsJsonAsync("/api/questions/answer", new AnswerInput(q.TransactionIds, "income", null, null));
        Assert.Contains("kategorię wydatku", await income.Content.ReadAsStringAsync());
        (await http.PostAsJsonAsync("/api/questions/dismiss", new DismissInput(q.Key))).EnsureSuccessStatusCode();
        Assert.DoesNotContain((await http.GetFromJsonAsync<List<Question>>("/api/questions"))!, x => x.Key == q.Key);
    }

    [Fact]
    public async Task Stats_show_heatmap_july_anomaly_and_both_people()
    {
        var p = await ImportFamily();
        var r = (await http.GetFromJsonAsync<StatsResponse>("/api/stats"))!;
        Assert.Equal(12, r.Stats.Months.Count);
        Assert.All(r.Stats.Heat, h => Assert.Equal(12, h.Values.Count));
        Assert.Contains(r.Stats.Anomalies, a => a.Year == 2026 && a.Month == 7 && a.Causes[0].CategoryId == "travel");
        Assert.Equal(["Jan", "Maria"], r.People.Select(x => x.Name).Order());
        Assert.True(Math.Abs(r.Stats.AverageExpenses - r.People.Sum(x => x.Expenses)) <= 0.05m);

        var maria = (await http.GetFromJsonAsync<StatsResponse>($"/api/stats?person={p.Maria}"))!;
        Assert.Empty(maria.People);
        Assert.True(maria.Stats.AverageExpenses < r.Stats.AverageExpenses);
    }

    [Fact]
    public async Task Savings_plan_keeps_chosen_items_and_sums_them()
    {
        await ImportFamily();
        var plan = (await http.GetFromJsonAsync<PlanResponse>("/api/plan"))!;
        Assert.Equal(0m, plan.ChosenYearly);
        var netflix = plan.Items.Single(i => i.Key == "sub:netflix.com");
        var cut = plan.Items.Single(i => i.Key == "cut:bars");
        await http.PostAsJsonAsync("/api/plan", new PlanInput(netflix.Key));
        var after = (await (await http.PostAsJsonAsync("/api/plan", new PlanInput(cut.Key))).Content.ReadFromJsonAsync<PlanResponse>())!;
        Assert.Equal(netflix.Yearly + cut.Yearly, after.ChosenYearly);
        Assert.Equal(Math.Round(after.ChosenYearly / 12, 2), after.ChosenMonthly);
        Assert.Equal(new[] { netflix.Key, cut.Key }.Order(), after.Items.Where(i => i.Chosen).Select(i => i.Key).Order());

        var removed = (await (await http.DeleteAsync("/api/plan?key=" + Uri.EscapeDataString(netflix.Key))).Content.ReadFromJsonAsync<PlanResponse>())!;
        Assert.Equal(cut.Yearly, removed.ChosenYearly);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/plan", new PlanInput("nie:ma"))).StatusCode);
    }

    [Fact]
    public async Task Claude_flow_prompt_without_amounts_parse_preview_and_rules()
    {
        await ImportFamily();
        var unknown = (await http.GetFromJsonAsync<List<MerchantInfo>>("/api/claude/merchants"))!;
        Assert.Equal(["pracownia glinka", "rozany zakatek", "smaki jozefa"], unknown.Select(m => m.Phrase).Order());
        Assert.DoesNotContain(unknown, m => m.Phrase == "anna nowak");   // przelewy do osoby – w „Do wyjaśnienia”, nie do Claude

        var phrases = unknown.Select(m => m.Phrase).ToList();
        var prompt = (await (await http.PostAsJsonAsync("/api/claude/prompt", new PhrasesInput(phrases, null))).Content.ReadFromJsonAsync<Dictionary<string, string>>())!["prompt"];
        foreach (var m in unknown) Assert.Contains(m.Name, prompt);
        Assert.DoesNotContain(",", string.Join("", prompt.Split('\n').Where(l => l.Length > 0 && char.IsDigit(l[0]))));   // przy nazwach nie ma kwot
        Assert.DoesNotContain("zł", prompt);

        var n = unknown.Select((m, i) => (m.Phrase, Id: i + 1)).ToDictionary(x => x.Phrase, x => x.Id);
        var answer = $$"""
            ```json
            [{"id": {{n["smaki jozefa"]}}, "category": "groceries", "name": "Lokalna piekarnia", "confidence": "high"},
             {"id": {{n["pracownia glinka"]}}, "category": "kids", "name": "Zajęcia z gliny", "confidence": "medium"},
             {"id": {{n["rozany zakatek"]}}, "category": "kwiaty"}]
            ```
            """;
        var parsed = (await (await http.PostAsJsonAsync("/api/claude/parse", new PhrasesInput(phrases, answer))).Content.ReadFromJsonAsync<ParseResponse>())!;
        Assert.Equal(2, parsed.Suggestions.Count);
        Assert.Contains(parsed.Errors, e => e.Contains("nieznana kategoria „kwiaty”"));
        Assert.All(parsed.Suggestions, x => Assert.True(x.Count > 0 && x.Total > 0));

        var apply = await http.PostAsJsonAsync("/api/claude/apply", new ApplyInput(parsed.Suggestions.Select(x => new ApplyItem(x.Phrase, x.CategoryId)).ToList()));
        apply.EnsureSuccessStatusCode();
        var bakery = (await http.GetFromJsonAsync<List<TxDto>>("/api/transactions?q=smaki"))!;
        Assert.NotEmpty(bakery);
        Assert.All(bakery, t => Assert.Equal("groceries", t.CategoryId));
        Assert.Equal(["rozany zakatek"], (await http.GetFromJsonAsync<List<MerchantInfo>>("/api/claude/merchants"))!.Select(m => m.Phrase));
    }

    [Fact]
    public async Task Claude_endpoints_validate_input()
    {
        await ImportFamily();
        Assert.Contains("Zaznacz co najmniej jedną", await (await http.PostAsJsonAsync("/api/claude/prompt", new PhrasesInput(["nie ma takiej"], null))).Content.ReadAsStringAsync());
        Assert.Contains("Wklej odpowiedź", await (await http.PostAsJsonAsync("/api/claude/parse", new PhrasesInput(["smaki jozefa"], " "))).Content.ReadAsStringAsync());
        Assert.Contains("Nieznana kategoria", await (await http.PostAsJsonAsync("/api/claude/apply", new ApplyInput([new("smaki jozefa", "income")]))).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Forecast_pace_skips_holiday_loan_end_raises_pace_and_goal_is_found()
    {
        await ImportFamily();
        var f = (await http.GetFromJsonAsync<ForecastResponse>("/api/forecast"))!;
        Assert.Equal(new ForecastSettingsDto(6, 2, null), f.Settings);
        Assert.Equal(24, f.Result.Points.Count);
        Assert.True(f.Result.Pace.Monthly > 0);
        var loan = Assert.Single(f.Fixed, x => x.Name.Contains("Santander", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((1150m, "loans", false), (loan.Monthly, loan.CategoryId, loan.Manual));

        // Okno 12 miesięcy obejmuje lipcowe wakacje: rezerwacja jest jednorazowa i nie psuje tempa
        f = (await (await http.PutAsJsonAsync("/api/forecast/settings", new ForecastSettingsDto(12, 2, 50_000))).Content.ReadFromJsonAsync<ForecastResponse>())!;
        Assert.Contains(f.Result.Pace.OneOffs, o => o.CategoryId == "travel" && !o.Included);
        Assert.True(f.Result.Pace.Average < f.Result.Pace.Monthly);
        Assert.NotNull(f.Result.GoalBase);

        var before = f.Result.BaseTotal;
        f = (await (await http.PutAsJsonAsync("/api/forecast/fixed", new FixedEndInput(loan.Key, new DateOnly(2027, 6, 1)))).Content.ReadFromJsonAsync<ForecastResponse>())!;
        var step = Assert.Single(f.Result.Steps);
        Assert.Equal((new DateOnly(2027, 7, 1), 1150m), (step.Month, step.Change));
        Assert.Equal(before + 17 * 1150m, f.Result.BaseTotal);   // 07.2027–11.2028 bez raty
        Assert.Equal(new DateOnly(2027, 6, 1), f.Fixed.Single(x => x.Key == loan.Key).End);

        // Ręczna rata obniża tempo, usunięcie przywraca
        f = (await (await http.PostAsJsonAsync("/api/forecast/fixed", new ManualFixedInput("Rata za laptop", 300, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 1)))).Content.ReadFromJsonAsync<ForecastResponse>())!;
        Assert.Equal(before + 17 * 1150m - 12 * 300m, f.Result.BaseTotal);
        var manual = f.Fixed.Single(x => x.Manual);
        f = (await (await http.DeleteAsync($"/api/forecast/fixed?key={manual.Key}")).Content.ReadFromJsonAsync<ForecastResponse>())!;
        Assert.DoesNotContain(f.Fixed, x => x.Manual);

        // Plan oszczędzania podnosi drugą linię
        var plan = (await http.GetFromJsonAsync<PlanResponse>("/api/plan"))!;
        await http.PostAsJsonAsync("/api/plan", new PlanInput(plan.Items[0].Key));
        f = (await http.GetFromJsonAsync<ForecastResponse>("/api/forecast"))!;
        Assert.Equal(f.Result.BaseTotal + 24 * f.Result.PlanMonthly, f.Result.PlanTotal);
        Assert.True(f.Result.PlanMonthly > 0);
    }

    [Fact]
    public async Task Forecast_input_is_validated()
    {
        await ImportFamily();
        async Task<string> Err(HttpResponseMessage r) { Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode); return await r.Content.ReadAsStringAsync(); }
        Assert.Contains("3, 6 albo 12", await Err(await http.PutAsJsonAsync("/api/forecast/settings", new ForecastSettingsDto(4, 2, null))));
        Assert.Contains("1, 2, 3 albo 5", await Err(await http.PutAsJsonAsync("/api/forecast/settings", new ForecastSettingsDto(6, 10, null))));
        Assert.Contains("Cel musi", await Err(await http.PutAsJsonAsync("/api/forecast/settings", new ForecastSettingsDto(6, 2, -5))));
        Assert.Contains("Nie ma takiej", await Err(await http.PutAsJsonAsync("/api/forecast/fixed", new FixedEndInput("fix:nic", new DateOnly(2027, 1, 1)))));
        Assert.Contains("Ostatnia rata nie może", await Err(await http.PutAsJsonAsync("/api/forecast/fixed", new FixedEndInput(
            (await http.GetFromJsonAsync<ForecastResponse>("/api/forecast"))!.Fixed.First(x => x.Name.Contains("Santander", StringComparison.OrdinalIgnoreCase)).Key, new DateOnly(2025, 1, 1)))));
        Assert.Contains("Podaj, od kiedy", await Err(await http.PostAsJsonAsync("/api/forecast/fixed", new ManualFixedInput("Rata", 100, null, null))));
    }
}
