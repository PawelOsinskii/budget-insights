using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api;

public class RuleRow
{
    public int Id { get; set; }
    public string Phrase { get; set; } = "";
    public string CategoryId { get; set; } = "";
    /// <summary>Tylko operacje na tę kwotę (np. 200 zł gotówki co tydzień = korepetycje).</summary>
    public decimal? Amount { get; set; }
}

/// <summary>Część podzielonej operacji.</summary>
public class SplitRow
{
    public int Id { get; set; }
    public Guid TransactionId { get; set; }
    public string CategoryId { get; set; } = "";
    public decimal Amount { get; set; }
}

/// <summary>Pozycja wybrana do planu oszczędzania (kwota z chwili wyboru).</summary>
public class PlanRow
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public decimal Yearly { get; set; }
    public DateOnly Added { get; set; }
}

/// <summary>Ustawienia prognozy oszczędności (jeden wiersz, Id = 1).</summary>
public class ForecastSettingsRow
{
    public int Id { get; set; } = 1;
    public int WindowMonths { get; set; } = 6;
    public int Years { get; set; } = 2;
    public decimal? Goal { get; set; }
}

/// <summary>Jednorazowy wydatek, który użytkownik mimo wszystko wlicza do tempa oszczędzania.</summary>
public class IncludedOneOffRow
{
    public Guid TransactionId { get; set; }
}

/// <summary>Stała płatność w prognozie: data ostatniej raty wykrytej płatności albo płatność dopisana ręcznie.</summary>
public class FixedRow
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string CategoryId { get; set; } = "";
    public decimal Monthly { get; set; }
    public DateOnly? Start { get; set; }
    public DateOnly? End { get; set; }
    public bool Manual { get; set; }
}

/// <summary>Pytanie z „Do wyjaśnienia”, na które odpowiedziano „Zostaw tak”.</summary>
public class DismissedRow
{
    public string Key { get; set; } = "";
}

/// <summary>Ustawienia budżetu (jeden wiersz, Id = 1).</summary>
public class HouseholdRow
{
    public int Id { get; set; } = 1;
    public HouseholdMode Mode { get; set; }
    public int YearsLimit { get; set; } = Household.DefaultYears;
}

public class PersonRow
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public int Order { get; set; }
}

/// <summary>Konto (nazwa nadawana przy imporcie) i jego właściciel.</summary>
public class AccountRow
{
    public string Name { get; set; } = "";
    public Guid? PersonId { get; set; }
}

public class Db(DbContextOptions<Db> options) : DbContext(options)
{
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<RuleRow> Rules => Set<RuleRow>();
    public DbSet<HouseholdRow> Households => Set<HouseholdRow>();
    public DbSet<PersonRow> People => Set<PersonRow>();
    public DbSet<AccountRow> Accounts => Set<AccountRow>();
    public DbSet<SplitRow> Splits => Set<SplitRow>();
    public DbSet<DismissedRow> Dismissed => Set<DismissedRow>();
    public DbSet<PlanRow> Plan => Set<PlanRow>();
    public DbSet<ForecastSettingsRow> ForecastSettings => Set<ForecastSettingsRow>();
    public DbSet<IncludedOneOffRow> IncludedOneOffs => Set<IncludedOneOffRow>();
    public DbSet<FixedRow> Fixed => Set<FixedRow>();

    public async Task<Household?> HouseholdAsync()
    {
        var h = await Households.AsNoTracking().FirstOrDefaultAsync();
        if (h is null) return null;
        var people = await People.AsNoTracking().OrderBy(p => p.Order).Select(p => new Person(p.Id, p.Name)).ToListAsync();
        return new Household { Mode = h.Mode, YearsLimit = h.YearsLimit, People = people };
    }

    /// <summary>Konto → osoba (null = konto bez przypisanej osoby).</summary>
    public async Task<Dictionary<string, Guid?>> OwnersAsync() =>
        await Accounts.AsNoTracking().ToDictionaryAsync(a => a.Name, a => a.PersonId);

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Transaction>(e =>
        {
            e.HasKey(x => x.Id);
            e.Ignore(x => x.IsExpense);
            e.Ignore(x => x.IsIncome);
            e.Ignore(x => x.Text);
            e.Property(x => x.Amount).HasConversion<double>();   // SQLite nie ma decimal; kwoty mają 2 miejsca, zaokrąglane przy odczycie
            e.HasIndex(x => x.Date);
        });
        b.Entity<HouseholdRow>().Property(x => x.Mode).HasConversion<string>();
        b.Entity<AccountRow>().HasKey(x => x.Name);
        b.Entity<DismissedRow>().HasKey(x => x.Key);
        b.Entity<PlanRow>(e => { e.HasKey(x => x.Key); e.Property(x => x.Yearly).HasConversion<double>(); });
        b.Entity<SplitRow>(e => { e.Property(x => x.Amount).HasConversion<double>(); e.HasIndex(x => x.TransactionId); });
        b.Entity<RuleRow>().Property(x => x.Amount).HasConversion<double?>();
        b.Entity<ForecastSettingsRow>().Property(x => x.Goal).HasConversion<double?>();
        b.Entity<IncludedOneOffRow>().HasKey(x => x.TransactionId);
        b.Entity<FixedRow>(e => { e.HasKey(x => x.Key); e.Property(x => x.Monthly).HasConversion<double>(); });
    }

    public async Task<List<Transaction>> AllAsync()
    {
        var list = await Transactions.AsNoTracking().ToListAsync();
        foreach (var t in list) t.Amount = Math.Round(t.Amount, 2);
        return list;
    }

    public async Task<IReadOnlyList<CategoryRule>> UserRulesAsync() =>
        (await Rules.AsNoTracking().ToListAsync()).Select(r => new CategoryRule(r.Phrase, r.CategoryId, r.Amount)).ToList();

    public async Task<Dictionary<Guid, IReadOnlyList<SplitPart>>> SplitsAsync() =>
        (await Splits.AsNoTracking().ToListAsync()).GroupBy(s => s.TransactionId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<SplitPart>)g.OrderBy(s => s.Id).Select(s => new SplitPart(s.CategoryId, Math.Round(s.Amount, 2))).ToList());
}
