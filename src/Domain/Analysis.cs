using System.Globalization;

namespace Domain;

public record CategoryTotal(string CategoryId, string Name, string Icon, decimal Amount, int Count, decimal Share);
public record DayPoint(DateOnly Date, decimal Expenses, decimal CumulativeBalance);
public record MonthSummary(int Year, int Month, decimal Income, decimal Expenses, decimal Balance, decimal SavingsRate,
    IReadOnlyList<CategoryTotal> Categories, IReadOnlyList<DayPoint> Days);
public record MonthTrend(int Year, int Month, decimal Income, decimal Expenses, decimal Balance);

/// <summary>Podsumowania miesięcy. Wydatki podawane jako kwoty dodatnie; przelewy własne pominięte.</summary>
public static class Budget
{
    public static string MonthName(int year, int month) =>
        new DateTime(year, month, 1).ToString("LLLL yyyy", new CultureInfo("pl-PL"));

    public static MonthSummary Month(IEnumerable<Transaction> all, int year, int month)
    {
        var list = all.Where(t => t.Date.Year == year && t.Date.Month == month && !t.IsTransfer).ToList();
        var income = list.Where(t => t.IsIncome).Sum(t => t.Amount);
        var expenses = -list.Where(t => t.IsExpense).Sum(t => t.Amount);
        var cats = list.Where(t => t.IsExpense).GroupBy(t => t.CategoryId ?? Categories.Other)
            .Select(g =>
            {
                var c = Categories.Get(g.Key);
                var sum = -g.Sum(t => t.Amount);
                return new CategoryTotal(c.Id, c.Name, c.Icon, sum, g.Count(), expenses == 0 ? 0 : Math.Round(sum / expenses, 4));
            })
            .OrderByDescending(c => c.Amount).ToList();

        var days = new List<DayPoint>();
        var running = 0m;
        for (var d = new DateOnly(year, month, 1); d.Month == month; d = d.AddDays(1))
        {
            var today = list.Where(t => t.Date == d).ToList();
            running += today.Sum(t => t.Amount);
            days.Add(new DayPoint(d, -today.Where(t => t.IsExpense).Sum(t => t.Amount), running));
        }
        var balance = income - expenses;
        return new MonthSummary(year, month, income, expenses, balance, income == 0 ? 0 : Math.Round(balance / income, 4), cats, days);
    }

    /// <summary>Miesiące, w których są operacje (od najstarszego).</summary>
    public static IReadOnlyList<(int Year, int Month)> Months(IEnumerable<Transaction> all) =>
        all.Select(t => (t.Date.Year, t.Date.Month)).Distinct().OrderBy(m => m.Year).ThenBy(m => m.Month).ToList();

    public static IReadOnlyList<MonthTrend> Trend(IEnumerable<Transaction> all)
    {
        var list = all.ToList();
        return Months(list).Select(m => Month(list, m.Year, m.Month)).Select(s => new MonthTrend(s.Year, s.Month, s.Income, s.Expenses, s.Balance)).ToList();
    }
}

/// <summary>Przelewy między własnymi kontami: ta sama kwota z przeciwnym znakiem na innym koncie (albo rachunku w tym samym wyciągu) w ciągu 3 dni.</summary>
public static class Transfers
{
    /// <summary>
    /// Przelew własny: wydatek i wpływ na tę samą kwotę na innym koncie, najwyżej 3 dni różnicy.
    /// Wpływy indeksowane po kwocie (kolejność jak w liście) – liniowo także przy dziesiątkach tysięcy operacji.
    /// </summary>
    public static int Detect(IReadOnlyList<Transaction> all)
    {
        var marked = 0;
        var incoming = all.Where(t => t.Amount > 0 && !t.IsTransfer).GroupBy(t => t.Amount).ToDictionary(g => g.Key, g => g.ToList());
        var outgoing = all.Where(t => t.Amount < 0 && !t.IsTransfer).OrderBy(t => t.Date).ToList();
        foreach (var o in outgoing)
        {
            if (!incoming.TryGetValue(-o.Amount, out var candidates)) continue;
            var pair = candidates.FirstOrDefault(i => !i.IsTransfer && (i.Account != o.Account || i.SubAccount != o.SubAccount) && Math.Abs(i.Date.DayNumber - o.Date.DayNumber) <= 3);
            if (pair is null) continue;
            o.IsTransfer = pair.IsTransfer = true;
            o.CategoryId = pair.CategoryId = Categories.Transfer;
            marked += 2;
        }
        return marked;
    }
}
