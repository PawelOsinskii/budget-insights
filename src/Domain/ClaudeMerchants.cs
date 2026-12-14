using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Domain;

/// <summary>Firma do rozpoznania: fraza (klucz reguły) i czytelna nazwa. Bez kwot, dat i numerów kont.</summary>
public record MerchantToIdentify(string Phrase, string Name);

/// <summary>Propozycja z odpowiedzi Claude po sprawdzeniu: znana fraza, istniejąca kategoria wydatku.</summary>
public record MerchantSuggestion(string Phrase, string Name, string CategoryId, string Confidence, string Note);

public record ClaudeParseResult(IReadOnlyList<MerchantSuggestion> Suggestions, IReadOnlyList<string> Errors);

/// <summary>
/// „Rozpoznaj z Claude”: prompt z samymi nazwami nieznanych firm (do wklejenia w aplikacji Claude) i odczyt odpowiedzi JSON.
/// Nic nie jest wysyłane automatycznie – użytkownik sam kopiuje prompt i wkleja odpowiedź.
/// </summary>
public static partial class ClaudeMerchants
{
    public const int MaxMerchants = 150;
    static readonly string[] Confidences = ["high", "medium", "low"];

    /// <summary>Kategorie, które Claude może zaproponować (wydatki, bez gotówki i przelewów własnych).</summary>
    public static IReadOnlyList<Category> Allowed =>
        Categories.All.Where(c => !c.Income && c.Id is not (Categories.Transfer or Categories.Cash)).ToList();

    public static string Prompt(IReadOnlyList<MerchantToIdentify> merchants)
    {
        var sb = new StringBuilder();
        sb.Append("Pomóż mi przypisać kategorie wydatków do nazw firm z mojego wyciągu bankowego (Polska).\n");
        sb.Append("Dla każdej nazwy ustal, co to najpewniej za firma lub usługa, i wybierz jedną kategorię z listy.\n");
        sb.Append("Jeśli nazwa to imię i nazwisko osoby prywatnej albo nie wiesz, co to jest – użyj \"other\" i confidence \"low\".\n\n");
        sb.Append("Kategorie (id – nazwa):\n");
        foreach (var c in Allowed) sb.Append($"- {c.Id} – {c.Name}\n");
        sb.Append("\nNazwy firm (id: nazwa):\n");
        for (var i = 0; i < merchants.Count; i++) sb.Append($"{i + 1}: {merchants[i].Name}\n");
        sb.Append("\nOdpowiedz WYŁĄCZNIE tablicą JSON, bez komentarzy, w formacie:\n");
        sb.Append("[{\"id\": 1, \"category\": \"restaurants\", \"name\": \"Pizzeria Napoli – restauracja\", \"confidence\": \"high\"}]\n");
        sb.Append("confidence: high / medium / low. name: krótko po polsku, co to jest.\n");
        return sb.ToString();
    }

    /// <summary>
    /// Odczyt odpowiedzi: wyszukuje tablicę JSON w tekście (także w bloku ```json), dopasowuje numery do listy z promptu,
    /// odrzuca nieznane kategorie, „other” i duplikaty – każdą z czytelnym błędem.
    /// </summary>
    public static ClaudeParseResult Parse(string answer, IReadOnlyList<MerchantToIdentify> merchants)
    {
        var errors = new List<string>();
        var json = ExtractArray(answer ?? "");
        if (json is null) return new([], ["Nie znaleziono w odpowiedzi tablicy JSON ([ … ]). Wklej całą odpowiedź Claude."]);
        JsonElement root;
        try { root = JsonDocument.Parse(json).RootElement; }
        catch (JsonException e) { return new([], [$"Odpowiedź nie jest poprawnym JSON-em: {e.Message}"]); }

        var allowed = Allowed.Select(c => c.Id).ToHashSet();
        var list = new List<MerchantSuggestion>();
        var seen = new HashSet<int>();
        var n = 0;
        foreach (var item in root.EnumerateArray())
        {
            n++;
            if (item.ValueKind != JsonValueKind.Object) { errors.Add($"Pozycja {n}: to nie jest obiekt."); continue; }
            var id = item.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number && idEl.TryGetInt32(out var v) ? v
                : item.TryGetProperty("id", out idEl) && idEl.ValueKind == JsonValueKind.String && int.TryParse(idEl.GetString(), out v) ? v : 0;
            if (id < 1 || id > merchants.Count) { errors.Add($"Pozycja {n}: nieznany numer firmy ({(idEl.ValueKind == JsonValueKind.Undefined ? "brak" : idEl.ToString())})."); continue; }
            var m = merchants[id - 1];
            if (!seen.Add(id)) { errors.Add($"{m.Name}: powtórzona odpowiedź – wzięto pierwszą."); continue; }
            var category = Str(item, "category").Trim().ToLowerInvariant();
            if (category == Categories.Other) continue;   // Claude nie wie – zostaje w „Do wyjaśnienia”
            if (!allowed.Contains(category)) { errors.Add($"{m.Name}: nieznana kategoria „{category}”."); continue; }
            var confidence = Str(item, "confidence").Trim().ToLowerInvariant();
            if (!Confidences.Contains(confidence)) confidence = "medium";
            var note = Str(item, "name").Trim();
            list.Add(new(m.Phrase, m.Name, category, confidence, note.Length > 120 ? note[..120] : note));
        }
        return new(list, errors);
    }

    static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>Pierwsza tablica JSON w tekście: z bloku kodu albo od pierwszego „[” do ostatniego „]”.</summary>
    static string? ExtractArray(string text)
    {
        var fence = Fence().Match(text);
        if (fence.Success) text = fence.Groups[1].Value;
        var start = text.IndexOf('[');
        var end = text.LastIndexOf(']');
        return start >= 0 && end > start ? text[start..(end + 1)] : null;
    }

    [GeneratedRegex(@"```(?:json)?\s*([\s\S]*?)```")]
    private static partial Regex Fence();
}
