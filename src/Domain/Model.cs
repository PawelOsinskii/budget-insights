namespace Domain;

/// <summary>Jedna operacja z wyciągu. Kwota ujemna – wydatek, dodatnia – wpływ.</summary>
public class Transaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "PLN";
    public string Description { get; set; } = "";
    public string Counterparty { get; set; } = "";
    /// <summary>Konto / bank, z którego pochodzi wyciąg (np. „mBank – konto osobiste”).</summary>
    public string Account { get; set; } = "";
    /// <summary>Rachunek lub karta w obrębie jednego wyciągu (np. Millennium: konto, karta kredytowa, oszczędnościowe – w jednym pliku).</summary>
    public string SubAccount { get; set; } = "";
    /// <summary>Rodzaj operacji z banku (np. „PRZELEW NA TELEFON”, „PŁATNOŚĆ KARTĄ”, „WCZEŚN.SPŁ.KARTY”).</summary>
    public string Kind { get; set; } = "";
    public string? CategoryId { get; set; }
    /// <summary>Kategoria ustawiona ręcznie – reguły jej nie nadpisują.</summary>
    public bool CategoryManual { get; set; }
    /// <summary>Przelew między własnymi kontami – nie liczy się do wpływów ani wydatków.</summary>
    public bool IsTransfer { get; set; }

    public bool IsExpense => Amount < 0 && !IsTransfer;
    public bool IsIncome => Amount > 0 && !IsTransfer;
    /// <summary>Tekst, po którym działają reguły i rozpoznawanie kontrahenta.</summary>
    public string Text => $"{Counterparty} {Description} {Kind}".Trim();
}

public record Category(string Id, string Name, string Icon, bool Income = false, bool Essential = false);

/// <summary>Reguła: jeśli tekst operacji zawiera frazę, ustaw kategorię.</summary>
/// <summary>Reguła: fraza w opisie → kategoria. Z kwotą – tylko operacje na dokładnie tę kwotę (np. co tydzień 200 zł gotówki = korepetycje).</summary>
public record CategoryRule(string Phrase, string CategoryId, decimal? Amount = null);

/// <summary>Część podzielonej operacji (np. 400 zł gotówki: 200 zł jedzenie + 200 zł korepetycje). Kwota dodatnia.</summary>
public record SplitPart(string CategoryId, decimal Amount);
