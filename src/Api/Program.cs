using Api;
using Domain;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Baza na Twoim komputerze, poza repozytorium (domyślnie %LOCALAPPDATA%\BudgetInsights\budget.db).
var dbPath = builder.Configuration["DbPath"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BudgetInsights", "budget.db");
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
builder.Services.AddDbContext<Db>(o => o.UseSqlite($"Data Source={dbPath}"));
// „Dziś” można ustawić na stałe (testy E2E: --Today 2026-12-14), inaczej zegar systemowy
var fixedToday = builder.Configuration["Today"];
builder.Services.AddSingleton<TimeProvider>(fixedToday is { Length: > 0 }
    ? new Api.FixedDayClock(DateOnly.Parse(fixedToday, System.Globalization.CultureInfo.InvariantCulture))
    : TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Db>();
    db.Database.Migrate();
    // nowa wersja może lepiej rozpoznawać operacje – przelicz kategorie wgranych już wyciągów
    await Endpoints.Recalculate(db);
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapBudgetEndpoints();
app.MapFallbackToFile("index.html");
app.Run();

public partial class Program;
