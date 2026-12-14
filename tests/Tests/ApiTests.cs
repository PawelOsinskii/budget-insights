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
}
