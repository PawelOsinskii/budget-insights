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
    [InlineData("", "PODATEK OD ODSETEK", "", "taxes")]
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

    // ——— Podatki, ZUS, świadczenia (dane wymyślone) ———

    [Theory]
    [InlineData("PRZELEW ZEWNĘTRZNY DO ZUS", "WPŁATA DO ZUS", "ZAKŁAD UBEZPIECZEŃ SPOŁECZNYCH", -1600, "taxes")]   // nie „Ubezpieczenia”
    [InlineData("PRZELEW PODATKOWY", "N1234567890 26M03 VAT-7", "URZĄD SKARBOWY CENTRUM ROZLICZENIOWE", -900, "taxes")]
    [InlineData("PRZELEW PODATKOWY", "N1234567890 26M03 PIT-28", "URZĄD SKARBOWY", -400, "taxes")]
    [InlineData("OBCIĄŻENIE", "PODATEK OD ODSETEK", "", -3, "taxes")]
    [InlineData("OBCIĄŻENIE", "ODSETKI DEBETOWE", "", -12, "fees")]
    [InlineData("PRZELEW PRZYCH. RODZINNY", "Świadczenie ZUS Św. wychowawcze", "ZUS Centrum Obsługi Świadczeń dla Rodzin", 800, "benefits")]
    [InlineData("PRZELEW PRZYCHODZĄCY", "Emerytura", "ZAKŁAD UBEZPIECZEŃ SPOŁECZNYCH", 2500, "benefits")]
    [InlineData("PRZELEW WYCHODZĄCY", "POLISA OC 123", "PZU SA", -600, "insurance")]
    public void Taxes_zus_and_benefits_have_their_own_categories(string kind, string desc, string party, decimal amount, string expected) =>
        Assert.Equal(expected, Cat(T(kind, desc, party, amount)));

    [Fact]
    public void Vat_account_moves_are_own_transfers() =>
        Assert.Equal(Categories.Transfer, Cat(T("PP/PRZELEW VAT PRZYCH. WŁASNY ZUS", "WPŁATA DO ZUS", "", 1600m)));

    [Fact]
    public void Money_from_your_own_revolut_is_a_transfer_not_income()
    {
        var own = T("PRZELEW WEWNĘTRZNY WYCHODZĄCY", "Przelew własny", "JAN PRZYKLADOWY", -100m);
        var revolut = T("PRZELEW NATYCHMIASTOWY PRZYCHODZ.", "JAN PRZYKLADOWY Wyslane", "Revolut Bank UAB", 2000m);
        var gift = T("PRZELEW NATYCHMIASTOWY PRZYCHODZ.", "ADAM NOWAK Wyslane", "Revolut Bank UAB", 50m);
        Categorizer.Apply([own, revolut, gift], [], ["Jan", "Maria"]);
        Assert.Equal(Categories.Transfer, revolut.CategoryId);
        Assert.NotEqual(Categories.Transfer, gift.CategoryId);
    }

    [Fact]
    public void Household_member_with_the_same_surname_is_an_own_transfer()
    {
        var own = T("PRZELEW WEWNĘTRZNY WYCHODZĄCY", "Przelew własny", "JAN PRZYKŁADOWY", -100m);
        var wife = T("PRZELEW PRZYCHODZĄCY", "na rachunki", "MARIA PRZYKŁADOWA UL. DŁUGA 1", 1000m);
        var sister = T("PRZELEW PRZYCHODZĄCY", "na urodziny", "ANNA PRZYKŁADOWA", 100m);   // nie domowniczka
        Categorizer.Apply([own, wife, sister], [], ["Jan", "Maria"]);
        Assert.Equal(Categories.Transfer, wife.CategoryId);
        Assert.Equal(Categories.PeopleIn, sister.CategoryId);
    }

    [Theory]
    [InlineData("PŁATNOŚĆ BLIK W INTERNECIE", "/OPT/X///// BPID:AB12CD Platnosc", "sklepzrybami.pl PayU S.A. ul. Prosta 1 Poznan", "sklepzrybami.pl")]
    [InlineData("PRZELEW DO INNEGO BANKU", "/OPT/X///// PayU XX123X", "PayU S.A. ul. Prosta 1 Poznan", "Innego Banku")]
    [InlineData("ZAKUP PRZY UŻYCIU KARTY", "", "KAWIARNIA POD LIPA KRAKOW", "Kawiarnia POD Lipa")]
    public void Display_names_skip_payment_processor_addresses_and_codes(string kind, string desc, string party, string expected) =>
        Assert.Equal(expected, Insights.Display(T(kind, desc, party, -20m)));

    [Theory]
    [InlineData("Helsinki", true)]
    [InlineData("Sklep Warszawa", true)]
    [InlineData("Kawiarnia Krakow", false)]
    public void Only_city_and_generic_names_are_vague(string name, bool vague) => Assert.Equal(vague, Insights.IsVague(name));

    [Fact]
    public void Incoming_payout_from_a_payment_company_is_not_a_person() =>
        Assert.Equal(Categories.Income, Cat(T("PRZELEW PRZYCHODZĄCY", "/OPF/AU/123 wyplata", "STICHTING CUSTODIAN WORLDPAY", 300m)));

    [Fact]
    public void Same_bank_transfer_from_an_employer_is_income_not_an_own_transfer()
    {
        var salary = T("PP/PRZELEW WEWNĘTRZNY PRZYCHODZĄCY", "Wynagrodzenie 03/2026", "FIRMA PRZYKŁADOWA SPÓŁKA AKCYJNA UL. DŁUGA 1", 9000m);
        var friend = T("PRZELEW WEWNĘTRZNY PRZYCHODZĄCY", "za bilety", "NOWAK ADAM UL. KRÓTKA 2", 300m);
        var own = T("PRZELEW WEWNĘTRZNY PRZYCHODZĄCY", "oszczędności", "PRZYKŁADOWY JAN UL. DŁUGA 1", 500m);
        var ownAgain = T("PRZELEW NA TELEFON", "BLIK", "JAN PRZYKŁADOWY", 200m);
        Categorizer.Apply([salary, friend, own, ownAgain], [], ["Jan", "Maria"]);
        Assert.Equal(Categories.Income, salary.CategoryId);
        Assert.Equal(Categories.PeopleIn, friend.CategoryId);
        Assert.Equal(Categories.Transfer, own.CategoryId);
        Assert.Equal(Categories.Transfer, ownAgain.CategoryId);   // nazwisko poznane z przelewu w obrębie banku
    }

    [Theory]
    [InlineData("EURO-NET SP. Z O.O. , WARSZAWA , 616", "shopping")]   // sklep RTV, nie bankomat Euronet
    [InlineData("BANKOMAT EURONET UL. PROSTA 1", "cash")]
    [InlineData("RESTORANAS PRIE TILTO , VILNIUS , 440", "restaurants")]
    [InlineData("SYSTEMBOLAGET 0101 , STOCKHOLM , 752", "bars")]
    [InlineData("GETYOURGUIDE DEUTSCHLA , BERLIN , 276", "fun")]
    [InlineData("BVG BERLIN AUTOMAT , BERLIN , 276", "transport")]
    public void Foreign_card_purchases_of_known_chains_and_common_words(string desc, string expected) =>
        Assert.Equal(expected, Cat(T("", desc, "", -30m)));
}
