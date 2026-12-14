using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api;

public class RuleRow
{
    public int Id { get; set; }
    public string Phrase { get; set; } = "";
    public string CategoryId { get; set; } = "";
}

public class Db(DbContextOptions<Db> options) : DbContext(options)
{
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<RuleRow> Rules => Set<RuleRow>();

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
