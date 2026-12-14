using Api;
using Samples;
using Xunit;

/// <summary>
/// Pliki w folderze samples/ (do obejrzenia w repozytorium i wypróbowania aplikacji) muszą odpowiadać generatorowi.
/// Odświeżenie: ustaw zmienną UPDATE_SAMPLES=1 i uruchom testy.
/// </summary>
public class SampleFilesTests
{
    static string Dir()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "BudgetInsights.slnx"))) d = d.Parent;
        return Path.Combine(d!.FullName, "samples");
    }

    [Fact]
    public void Committed_sample_statements_match_the_generator()
    {
        var dir = Dir();
        if (Environment.GetEnvironmentVariable("UPDATE_SAMPLES") == "1") SampleStatements.WriteAll(dir);
        static string Text(string s) => s.ReplaceLineEndings("\n");
        Assert.Equal(Text(SampleStatements.MBankCsv()), Text(File.ReadAllText(Path.Combine(dir, "mbank-przyklad.csv"))));
        Assert.Equal(Text(SampleStatements.RevolutCsv()), Text(File.ReadAllText(Path.Combine(dir, "revolut-przyklad.csv"))));
        // PDF zawiera datę utworzenia – porównujemy odczytany tekst
        Assert.Equal(PdfText.Lines(SampleStatements.PkoPdf()), PdfText.Lines(File.ReadAllBytes(Path.Combine(dir, "pko-przyklad.pdf"))));
    }
}
