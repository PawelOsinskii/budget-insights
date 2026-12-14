using System.Net;
using System.Net.Http.Json;
using Api;
using Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Samples;
using Xunit;

/// <summary>Każdy test na osobnym pliku bazy SQLite (w katalogu tymczasowym).</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    readonly string path = Path.Combine(Path.GetTempPath(), $"budget-test-{Guid.NewGuid():N}.db");
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) => builder.UseSetting("DbPath", path);
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(path); } catch (IOException) { }
    }
}

public class ApiTests : IDisposable
{
    readonly ApiFactory factory = new();
    readonly HttpClient http;
    public ApiTests() => http = factory.CreateClient();
    public void Dispose() => factory.Dispose();

    async Task<ImportResponse> Upload(byte[] bytes, string name, string account, string? mapping = null)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", name }, { new StringContent(account), "account" } };
        if (mapping is not null) form.Add(new StringContent(mapping), "mapping");
        var res = await http.PostAsync("/api/import", form);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ImportResponse>())!;
    }

    async Task ImportSamples()
    {
        await Upload(System.Text.Encoding.UTF8.GetBytes(SampleStatements.MBankCsv()), "mbank.csv", "mBank");
        await Upload(System.Text.Encoding.UTF8.GetBytes(SampleStatements.RevolutCsv()), "revolut.csv", "Revolut");
        await Upload(SampleStatements.PkoPdf(), "pko.pdf", "PKO");
    }

    [Fact]
    public async Task Import_of_three_statements_gives_month_view_with_insights()
    {
        await ImportSamples();
        var months = await http.GetFromJsonAsync<List<MonthTrend>>("/api/months");
        Assert.Equal([8, 9, 10, 11], months!.Select(m => m.Month));

        var view = await http.GetFromJsonAsync<MonthView>("/api/months/2026/11");
        Assert.Equal(8750m, view!.Summary.Income);   // pensja + zwrot, bez przelewu własnego
        Assert.Contains(view.Insights, i => i.Kind == "growth" && i.CategoryId == "restaurants");
        Assert.Contains(view.Subscriptions, s => s.Name.Contains("Netflix"));
    }

    [Fact]
    public async Task Same_file_twice_adds_no_duplicates()
    {
        var bytes = SampleStatements.PkoPdf();
        var first = await Upload(bytes, "pko.pdf", "PKO");
        var again = await Upload(bytes, "pko.pdf", "PKO");
        Assert.True(first.Added > 0);
        Assert.Equal(0, again.Added);
        Assert.Equal(first.Added, again.Duplicates);
    }

    [Fact]
    public async Task Csv_without_known_headers_asks_for_mapping_then_imports()
    {
        var csv = "Kiedy;Co;Ile\n01.11.2026;ŻABKA;-12,50\n02.11.2026;Pensja;5000,00\n"u8.ToArray();
        var first = await Upload(csv, "x.csv", "Inny bank");
        Assert.NotNull(first.NeedsMapping);
        Assert.Equal(["Kiedy", "Co", "Ile"], first.NeedsMapping!.Header);

        var second = await Upload(csv, "x.csv", "Inny bank", """{"date":0,"description":1,"amount":2,"headerRow":0}""");
        Assert.Equal(2, second.Added);
        var tx = await http.GetFromJsonAsync<List<TxDto>>("/api/transactions?year=2026&month=11");
        Assert.Contains(tx!, t => t.CategoryId == "groceries" && t.Amount == -12.50m);
    }

    [Fact]
    public async Task Manual_category_with_rule_recategorizes_similar_operations()
    {
        await ImportSamples();
        var tx = await http.GetFromJsonAsync<List<TxDto>>("/api/transactions?q=pizzeria");
        var one = tx!.First();
        Assert.Equal("restaurants", one.CategoryId);
        var res = await http.PutAsJsonAsync($"/api/transactions/{one.Id}/category", new CategoryChange("fun", "pizzeria napoli"));
        res.EnsureSuccessStatusCode();
        var after = await http.GetFromJsonAsync<List<TxDto>>("/api/transactions?q=pizzeria");
        Assert.All(after!, t => Assert.Equal("fun", t.CategoryId));
        Assert.Single((await http.GetFromJsonAsync<List<RuleRow>>("/api/rules"))!);
    }

    [Theory]
    [InlineData("", "konto", "Wybierz plik")]
    [InlineData("abc", "", "Podaj nazwę konta")]
    public async Task Validation_errors_are_readable(string content, string account, string error)
    {
        using var form = new MultipartFormDataContent { { new StringContent(account), "account" } };
        if (content.Length > 0) form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(content)), "file", "a.csv");
        var res = await http.PostAsync("/api/import", form);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains(error, await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Deleting_an_account_removes_its_operations()
    {
        await ImportSamples();
        await http.DeleteAsync("/api/accounts/PKO");
        var accounts = await http.GetFromJsonAsync<List<AccountInfo>>("/api/accounts");
        Assert.Equal(["mBank", "Revolut"], accounts!.Select(a => a.Account));
    }

    [Fact]
    public async Task Demo_data_loads_only_into_empty_database()
    {
        (await http.PostAsync("/api/demo", null)).EnsureSuccessStatusCode();
        Assert.Equal(3, (await http.GetFromJsonAsync<List<AccountInfo>>("/api/accounts"))!.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync("/api/demo", null)).StatusCode);
        var pdf = await http.GetByteArrayAsync("/api/samples/pko.pdf");
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
