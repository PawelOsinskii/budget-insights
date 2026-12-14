using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api;

public class RuleRow
{
    public int Id { get; set; }
    public string Phrase { get; set; } = "";
    public string CategoryId { get; set; } = "";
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
    }

    public async Task<List<Transaction>> AllAsync()
    {
        var list = await Transactions.AsNoTracking().ToListAsync();
        foreach (var t in list) t.Amount = Math.Round(t.Amount, 2);
        return list;
    }

    public async Task<IReadOnlyList<CategoryRule>> UserRulesAsync() =>
        await Rules.AsNoTracking().Select(r => new CategoryRule(r.Phrase, r.CategoryId)).ToListAsync();
}
