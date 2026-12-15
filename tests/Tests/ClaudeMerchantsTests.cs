using Domain;
using Xunit;

public class ClaudeMerchantsTests
{
    static readonly MerchantToIdentify[] List = [new("pizzeria napoli", "Pizzeria Napoli"), new("abc studio", "ABC Studio"), new("jan kowalski", "Jan Kowalski")];

    [Fact]
    public void Prompt_has_names_and_categories_but_no_amounts_or_phrases()
    {
        var p = ClaudeMerchants.Prompt(List);
        Assert.Contains("1: Pizzeria Napoli", p);
        Assert.Contains("3: Jan Kowalski", p);
        Assert.Contains("- restaurants – Restauracje i kawiarnie", p);
        Assert.DoesNotContain("- income", p);
        Assert.DoesNotContain("- cash", p);
        Assert.DoesNotContain("zł", p);
        Assert.Contains("osoby prywatnej", p);
    }

    [Fact]
    public void Answer_in_code_block_with_text_around_is_read()
    {
        var answer = """
            Oto kategorie:
            ```json
            [{"id": 1, "category": "restaurants", "name": "Pizzeria", "confidence": "high"},
             {"id": "2", "category": "sport", "name": "Studio fitness", "confidence": "medium"},
             {"id": 3, "category": "other", "confidence": "low"}]
            ```
            Daj znać, jeśli coś poprawić.
            """;
        var r = ClaudeMerchants.Parse(answer, List);
        Assert.Empty(r.Errors);
        Assert.Equal(3, r.Suggestions.Count);   // „other” też – po zapisie ta firma nie wraca do pytań
        Assert.Equal([("restaurants", "high"), ("sport", "medium"), ("other", "low")], r.Suggestions.Select(s => (s.CategoryId, s.Confidence)));
    }

    [Fact]
    public void Bad_items_give_readable_errors_and_good_ones_stay()
    {
        var r = ClaudeMerchants.Parse("""[{"id": 1, "category": "jedzenie"}, {"id": 9, "category": "sport"}, {"id": 2, "category": "sport", "confidence": "pewne"}, {"id": 2, "category": "fun"}, "x"]""", List);
        Assert.Equal(["abc studio"], r.Suggestions.Select(s => s.Phrase));
        Assert.Equal("medium", r.Suggestions[0].Confidence);
        Assert.Contains(r.Errors, e => e.Contains("Pizzeria Napoli: nieznana kategoria „jedzenie”"));
        Assert.Contains(r.Errors, e => e.Contains("nieznany numer firmy (9)"));
        Assert.Contains(r.Errors, e => e.Contains("ABC Studio: powtórzona"));
        Assert.Contains(r.Errors, e => e.Contains("Pozycja 5: to nie jest obiekt"));
    }

    [Theory]
    [InlineData("Nie wiem, co to za firmy.", "Nie znaleziono")]
    [InlineData("[{\"id\": 1, ", "Nie znaleziono")]
    [InlineData("[{\"id\": 1,}]", "nie jest poprawnym JSON")]
    public void Not_json_answers_are_rejected(string answer, string error) =>
        Assert.Contains(error, Assert.Single(ClaudeMerchants.Parse(answer, List).Errors));
}
