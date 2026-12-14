using Domain;
using Xunit;

public class CategorizerTests
{
    static Transaction Tx(string party, decimal amount = -10m, string desc = "") => new() { Counterparty = party, Description = desc, Amount = amount };

    [Theory]
    [InlineData("ŻABKA Z1234 WARSZAWA", "groceries")]
    [InlineData("Pizzeria Napoli", "restaurants")]
    [InlineData("Pub Pod Kogutem", "bars")]
    [InlineData("STACJA 77 | 200,00", "other")]
    [InlineData("MULTISPORT BENEFIT", "sport")]
    [InlineData("CINEMA CITY", "fun")]
    [InlineData("Bolt", "transport")]
    [InlineData("NETFLIX.COM", "subscriptions")]
    [InlineData("ORLEN STACJA 77", "fuel")]
    public void Default_rules_categorize_popular_merchants(string party, string expected) =>
        Assert.Equal(expected, Categorizer.For(Tx(party), []));

    [Fact]
    public void Rule_phrase_respects_word_boundaries() =>
        Assert.Equal(Categories.Other, Categorizer.For(Tx("REPUBLIKA KOSMETYKI"), []));

    [Fact]
    public void User_rule_wins_over_default() =>
        Assert.Equal("sport", Categorizer.For(Tx("ŻABKA przy hali sportowej"), [new CategoryRule("hali sportowej", "sport")]));

    [Fact]
    public void Longest_matching_phrase_wins() =>
        Assert.Equal("restaurants", Categorizer.For(Tx("UBER EATS"), []));   // „uber eats” dłuższe niż „uber”

    [Fact]
    public void Unknown_income_and_expense_get_fallbacks()
    {
        Assert.Equal(Categories.Income, Categorizer.For(Tx("KTOŚ", 200m), []));
        Assert.Equal(Categories.Other, Categorizer.For(Tx("KTOŚ", -200m), []));
    }

    [Fact]
    public void Manual_category_is_not_overwritten()
    {
        var t = Tx("ŻABKA");
        t.CategoryId = "gifts";
        t.CategoryManual = true;
        Categorizer.Apply([t], []);
        Assert.Equal("gifts", t.CategoryId);
    }

    [Fact]
    public void Suggested_phrase_is_merchant_without_numbers() =>
        Assert.Equal("zabka warszawa", Categorizer.SuggestPhrase(Tx("ŻABKA Z1234 WARSZAWA")));

    [Theory]
    [InlineData("ZABKA Z8237 WARSZAWA PLATNOSC KARTA", "Zabka Warszawa")]
    [InlineData("NETFLIX.COM PLATNOSC KARTA NETFLIX.COM", "Netflix.com")]
    [InlineData("Pizzeria Napoli", "Pizzeria Napoli")]
    public void Display_name_drops_card_noise_and_numbers(string text, string expected) =>
        Assert.Equal(expected, Insights.Display(new Transaction { Description = text }));
}
