using System.Diagnostics;
using System.Net.Http.Json;
using Api;
using Domain;
using Microsoft.Extensions.DependencyInjection;
using Samples;
using Xunit;
using Xunit.Abstractions;

/// <summary>
/// Wydajność przy największym zakresie: 5 lat historii rodziny z kilkoma kontami (~30 tys. operacji).
/// Limity są z zapasem (CI bywa wolniejsze) – test ma wyłapać błąd złożoności (np. porównywanie każdej operacji z każdą),
/// a nie mierzyć milisekundy.
/// </summary>
[Trait("Category", "Performance")]
public class PerformanceTests(ITestOutputHelper output)
{
    const int Months = 60;
    const int Copies = 8;   // 8 kopii danych rodziny ≈ 500 operacji miesięcznie

    /// <summary>~30 tys. operacji: dane rodziny z 5 lat powielone na kilka „gospodarstw” kont (każda kopia ma własne konta).</summary>
    internal static List<Transaction> Large()
    {
        var family = new SampleFamily(new DateOnly(2026, 11, 1), Months).All();
        return Enumerable.Range(0, Copies).SelectMany(k => family.Select(t => new Transaction
        {
            Id = Guid.NewGuid(), Date = t.Date, Amount = t.Amount + k * 0.01m * Math.Sign(t.Amount), Currency = "PLN",
            Description = t.Description, Counterparty = t.Counterparty, Account = $"{t.Account} #{k}",
        })).ToList();
    }

    T Time<T>(string what, Func<T> f, double maxSeconds)
    {
        var sw = Stopwatch.StartNew();
        var r = f();
        sw.Stop();
        output.WriteLine($"{what}: {sw.Elapsed.TotalMilliseconds:0} ms");
        Assert.True(sw.Elapsed.TotalSeconds < maxSeconds, $"{what} trwało {sw.Elapsed.TotalSeconds:0.0} s (limit {maxSeconds} s)");
        return r;
    }

    [Fact]
    public void Five_years_of_family_data_are_analysed_quickly()
    {
        var all = Large();
        output.WriteLine($"Operacji: {all.Count}");
        Assert.InRange(all.Count, 25_000, 40_000);

        var transfers = Time("Przelewy własne", () => Transfers.Detect(all), 2);
        Assert.Equal(all.Count(t => t.Description.Contains("PRZELEW WLASNY") || t.Description.Contains("Top-up") || t.Description.Contains("WSPOLNE WYDATKI")), transfers);
        Time("Kategorie", () => { Categorizer.Apply(all, [new("piekarnia jozefa", "groceries"), new("bankomat pko", "education", 200m)]); return 0; }, 2);
        Time("Przegląd miesiąca", () => Budget.Month(all, 2026, 11), 1);
        Time("Trend miesięcy", () => Budget.Trend(all), 1);
        Time("Podpowiedzi", () => Insights.For(all, 2026, 11), 2);
        Time("Statystyki 12 mies.", () => Stats.For(all), 2);
        Time("Do wyjaśnienia", () => Questions.For(all), 2);
        Time("Plan oszczędzania", () => SavingsPlan.Candidates(all), 3);
    }

    [Fact]
    public void Import_dedupe_of_large_overlapping_file_is_quick()
    {
        var all = Large();
        var plan = Time("Duplikaty przy ponownym imporcie", () => ImportFilter.Plan(all, all, new DateOnly(2020, 1, 1)), 2);
        Assert.Empty(plan.ToAdd);
        Assert.Equal(all.Count, plan.Duplicates);
    }

    [Fact]
    public async Task Api_answers_quickly_with_five_years_of_data()
    {
        using var factory = new ApiFactory();
        var http = factory.CreateClient();
        await http.PutAsJsonAsync("/api/household", new HouseholdInput(HouseholdMode.Family, 5, [new(null, "Jan"), new(null, "Maria")]));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Db>();
            var list = Large();
            Transfers.Detect(list);
            Categorizer.Apply(list, []);
            db.Transactions.AddRange(list);
            await db.SaveChangesAsync();
        }

        async Task Get(string url, double max)
        {
            var sw = Stopwatch.StartNew();
            (await http.GetAsync(url)).EnsureSuccessStatusCode();
            output.WriteLine($"GET {url}: {sw.Elapsed.TotalMilliseconds:0} ms");
            Assert.True(sw.Elapsed.TotalSeconds < max, $"{url} trwało {sw.Elapsed.TotalSeconds:0.0} s (limit {max} s)");
        }
        await Get("/api/months", 3);   // pierwsze zapytanie – także rozgrzewka
        await Get("/api/months/2026/11", 3);
        await Get("/api/stats", 3);
        await Get("/api/questions", 3);
        await Get("/api/plan", 3);
        await Get("/api/transactions?year=2026&month=11", 3);

        // Import 5-letniego wyciągu do pełnej bazy: duplikaty, przelewy i kategorie liczone od nowa
        var h = (await http.GetFromJsonAsync<HouseholdDto>("/api/household"))!;
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(new SampleFamily(new DateOnly(2026, 11, 1), Months).MBankCsv())), "file", "mbank.csv" },
            { new StringContent("mBank – nowe"), "account" }, { new StringContent(h.People[0].Id.ToString()), "personId" },
        };
        var import = Stopwatch.StartNew();
        (await http.PostAsync("/api/import", form)).EnsureSuccessStatusCode();
        output.WriteLine($"Import 5 lat mBank do pełnej bazy: {import.Elapsed.TotalMilliseconds:0} ms");
        Assert.True(import.Elapsed.TotalSeconds < 10, $"Import trwał {import.Elapsed.TotalSeconds:0.0} s");
    }
}
