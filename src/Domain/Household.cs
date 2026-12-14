namespace Domain;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<HouseholdMode>))]
public enum HouseholdMode { Single, Family }

public record Person(Guid Id, string Name);

/// <summary>Kto korzysta z budżetu: jedna osoba albo rodzina (kilka osób, każda ze swoimi kontami).</summary>
public class Household
{
    public static readonly int[] AllowedYears = [1, 2, 3, 5];
    public const int DefaultYears = 2;
    public const int MaxPeople = 8;
    public const int MaxNameLength = 40;

    public HouseholdMode Mode { get; set; } = HouseholdMode.Single;
    public int YearsLimit { get; set; } = DefaultYears;
    public List<Person> People { get; set; } = [];

    /// <summary>Najstarsza data, którą bierzemy pod uwagę (dziś minus limit lat).</summary>
    public DateOnly Cutoff(DateOnly today) => today.AddYears(-YearsLimit);

    /// <summary>Błędy ustawień (puste = poprawne).</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (!AllowedYears.Contains(YearsLimit)) errors.Add("Zakres lat: 1, 2, 3 albo 5.");
        if (Mode == HouseholdMode.Family && People.Count < 2) errors.Add("Budżet rodzinny potrzebuje co najmniej dwóch osób.");
        if (Mode == HouseholdMode.Single && People.Count > 1) errors.Add("W budżecie jednej osoby może być tylko jedna osoba.");
        if (People.Count > MaxPeople) errors.Add($"Najwyżej {MaxPeople} osób.");
        if (People.Any(p => string.IsNullOrWhiteSpace(p.Name))) errors.Add("Podaj imię każdej osoby.");
        if (People.Any(p => p.Name.Trim().Length > MaxNameLength)) errors.Add($"Imię może mieć najwyżej {MaxNameLength} znaków.");
        if (People.Select(p => p.Name.Trim().ToLowerInvariant()).Distinct().Count() != People.Count) errors.Add("Imiona osób muszą się różnić.");
        return errors;
    }
}

public record ImportPlan(IReadOnlyList<Transaction> ToAdd, int Duplicates, int TooOld);

/// <summary>Które operacje z pliku dodać: bez starszych niż limit i bez tych, które już są w bazie.</summary>
public static class ImportFilter
{
    /// <summary>
    /// Duplikaty liczone po krotności: jeśli w pliku jest N takich samych operacji (konto, data, kwota, opis),
    /// a w bazie już M – dodajemy N − M. Dwie kawy po 12 zł tego samego dnia zostają dwiema, a ponownie wgrany
    /// albo nakładający się wyciąg niczego nie dubluje.
    /// </summary>
    public static ImportPlan Plan(IEnumerable<Transaction> incoming, IEnumerable<Transaction> existing, DateOnly cutoff)
    {
        var list = incoming.ToList();
        var tooOld = list.Count(t => t.Date < cutoff);
        var inDb = existing.GroupBy(CsvImport.Key).ToDictionary(g => g.Key, g => g.Count());
        var add = new List<Transaction>();
        var duplicates = 0;
        foreach (var g in list.Where(t => t.Date >= cutoff).GroupBy(CsvImport.Key))
        {
            var have = inDb.GetValueOrDefault(g.Key);
            var items = g.ToList();
            add.AddRange(items.Skip(have));
            duplicates += Math.Min(have, items.Count);
        }
        return new(add, duplicates, tooOld);
    }
}
