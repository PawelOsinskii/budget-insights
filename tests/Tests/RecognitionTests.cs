using Domain;
using Xunit;

/// <summary>Rozpoznawanie na wierszach jak z eksportu Millennium (rodzaj operacji, rachunek) – dane wymyślone.</summary>
public class RecognitionTests
{
    static Transaction T(string kind, string desc, string party, decimal amount, string sub = "1111") =>
        new() { Id = Guid.NewGuid(), Date = new DateOnly(2026, 5, 10), Kind = kind, Description = desc, Counterparty = party, Amount = amount, Account = "Millennium", SubAccount = sub };

    static string Cat(Transaction t, params string[] names)
    {
        Categorizer.Apply([t], [], names);
        return t.CategoryId!;
    }

    [Theory]
    [InlineData("MOBILE SERVICE SP. Z O.O. POZNAŃ", "other")]   // nie „obi” (dom)
    [InlineData("BANKOMAT UL. KINOMANÓW 5 KRAKÓW", "cash")]                           // nie „kino”
    [InlineData("TOTALIZATOR SPORTOWY", "gambling")]                                          // nie „total” (paliwo)
    [InlineData("DISPLAY SERVICE", "other")]                                                  // nie „play”
    [InlineData("PLUSK BASENY", "sport")]                                                     // nie „plus”
    public void Short_phrases_match_whole_words_only(string party, string expected) =>
        Assert.Equal(expected, Cat(T("PŁATNOŚĆ KARTĄ", "", party, -20m)));

    [Theory]
    [InlineData("WCZEŚN.SPŁ.KARTY:", "", "")]
    [InlineData("PRZELEW WEWNĘTRZNY WYCHODZĄCY", "Przelew własny", "KOWALSKI JAN")]
    [InlineData("OPERACJE NA LOKATACH", "Zasil.lokaty 1234 Zlec. KOWALSKI J", "")]
    [InlineData("WYMIANA WALUTY OBCIĄŻENIE", "Wymiana waluty w Kantorze", "")]
    [InlineData("", "Revolut**1234* , Dublin , 372", "")]
    public void Own_transfers_are_not_expenses(string kind, string desc, string party)
    {
        var t = T(kind, desc, party, -500m);
        Assert.Equal(Categories.Transfer, Cat(t));
        Assert.True(t.IsTransfer);
        Assert.False(t.IsExpense);
    }

    [Fact]
    public void Transfer_from_yourself_learned_from_own_transfers_is_a_transfer()
    {
        var own = T("PRZELEW WEWNĘTRZNY PRZYCHODZĄCY", "Przelew własny", "KOWALSKI JAN UL DŁUGA 1 00-001 WARSZAWA", 300m);
        var fromOtherBank = T("PRZELEW NA TELEFON", "PRZELEW ŚRODKÓW", "JAN KOWALSKI", 1000m);
        var fromFriend = T("PRZELEW NA TELEFON", "Przelew na telefon BLIK", "ANNA NOWAK", 200m);
        Categorizer.Apply([own, fromOtherBank, fromFriend], []);
        Assert.Equal(Categories.Transfer, fromOtherBank.CategoryId);
        Assert.Equal(Categories.PeopleIn, fromFriend.CategoryId);
    }

    [Fact]
    public void Full_name_from_household_settings_marks_transfers_to_yourself() =>
        Assert.Equal(Categories.Transfer, Cat(T("PRZELEW DO INNEGO BANKU", "Przelew", "Kowalski Jan", -800m), "Jan Kowalski"));

    [Theory]
    [InlineData("PRZELEW NA TELEFON", "Przelew BLIK na telefon", "adam", -120, "people")]
    [InlineData("PRZELEW DO INNEGO BANKU", "Za bilety", "Grzegorz Przykładowy", -300, "fun")]       // słowo z opisu wygrywa
    [InlineData("PRZELEW DO INNEGO BANKU", "Rozliczenie", "Grzegorz Przykładowy", -300, "people")]
    [InlineData("PRZELEW PRZYCHODZĄCY", "Wynagrodzenie 05/2026", "FIRMA PRZYKŁAD SP. Z O.O.", 6000, "income")]
    [InlineData("PRZELEW PRZYCHODZĄCY", "Za kolację", "Ola", 80, "people_in")]
    [InlineData("PRZELEW ZEWNĘTRZNY PRZYCHODZĄCY", "Zapłata FA 9/2026", "TICKETING SERVICE SP. Z O.O.", 5000, "income")]   // wpływ, nie zakup biletów
    [InlineData("BLIK P2P-WYCHODZĄCY", "PRZELEW ŚRODKÓW", "", -100, "people")]
    [InlineData("PRZELEW DO INNEGO BANKU", "Faktura 12", "USŁUGI REMONTOWE SP. Z O.O.", -900, "other")]
    public void Transfers_between_private_people_get_their_own_categories(string kind, string desc, string party, int amount, string expected) =>
        Assert.Equal(expected, Cat(T(kind, desc, party, amount)));

    [Theory]
    [InlineData("OPŁATA ZA PARKING", "", "SKYCASH", "fuel")]
    [InlineData("ZAKUP BILETU MIEJSKIEGO", "Warszawa", "", "transport")]
    [InlineData("WYPŁATA GOTÓWKI", "ul Długa 1 Warszawa", "", "cash")]
    [InlineData("", "ODSETKI DEBETOWE", "", "fees")]
    [InlineData("", "PODATEK OD ODSETEK", "", "fees")]
    [InlineData("BLIK TRANSAKCJA HAZARD", "", "Zakłady", "gambling")]
    [InlineData("SPŁATA BLIK PŁACĘ PÓŹNIEJ", "", "", "loans")]
    [InlineData("", "LUFTHANSA 1234567, FRANKFURT , 276", "", "travel")]
    [InlineData("", "LOT 0123456 WAW", "", "travel")]
    [InlineData("", "CASTORAMA KRAKOW", "", "home")]
    [InlineData("", "ZARA , KRAKOW", "", "shopping")]
    [InlineData("", "zooplus.pl", "", "pets")]
    [InlineData("", "PZU SA RONDO 1", "", "insurance")]
    [InlineData("", "EVENTIM KONCERT", "", "fun")]
    public void Bank_operation_kinds_and_popular_merchants_are_recognized(string kind, string desc, string party, string expected) =>
        Assert.Equal(expected, Cat(T(kind, desc, party, -50m)));

    [Fact]
    public void Income_rule_never_categorizes_an_expense() =>
        Assert.NotEqual(Categories.Income, Cat(T("", "ZWROT TOWARU – dopłata", "SKLEP", -30m)));

    [Fact]
    public void Card_and_account_in_one_file_pair_as_own_transfer()
    {
        var fromAccount = T("PRZELEW", "Spłata", "", -250m, sub: "0739");
        var toCard = T("", "Wpłata", "", 250m, sub: "1234");
        Assert.Equal(2, Transfers.Detect([fromAccount, toCard]));
    }

    [Fact]
    public void Private_names_never_go_to_claude()
    {
        var list = new[]
        {
            T("PRZELEW NA TELEFON", "Przelew BLIK na telefon", "Krzysztof Przykładowy", -50m),
            T("PRZELEW DO INNEGO BANKU", "Przelew", "Ewa Testowa", -70m),
            T("PŁATNOŚĆ KARTĄ", "PRACOWNIA GLINKA , WARSZAWA", "", -90m),
        };
        Categorizer.Apply(list, []);
        var unknown = Questions.For(list).Where(q => q.Kind == "unknown").Select(q => q.Title).ToList();
        Assert.Equal(["Pracownia Glinka Warszawa"], unknown);
    }
}
