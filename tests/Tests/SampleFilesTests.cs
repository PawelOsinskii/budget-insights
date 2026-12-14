using Api;
using Samples;
using Xunit;

/// <summary>
/// Pliki w samples/ (do obejrzenia w repozytorium i wypróbowania aplikacji) muszą odpowiadać generatorowi.
/// Odświeżenie: UPDATE_SAMPLES=1 dotnet test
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
        var f = SampleFamily.Default;
        var dir = Dir();
        if (Environment.GetEnvironmentVariable("UPDATE_SAMPLES") == "1") f.WriteAll(dir);
        static string Text(string s) => s.ReplaceLineEndings("\n");
        Assert.Equal(Text(f.MBankCsv()), Text(File.ReadAllText(Path.Combine(dir, "mbank-jan.csv"))));
        Assert.Equal(Text(f.RevolutCsv()), Text(File.ReadAllText(Path.Combine(dir, "revolut-jan.csv"))));
        Assert.Equal(Text(f.MillenniumCsv()), Text(File.ReadAllText(Path.Combine(dir, "millennium-maria.csv"))));
        // PDF zawiera datę utworzenia – porównujemy odczytany tekst
        Assert.Equal(PdfText.Lines(f.PkoPdf()), PdfText.Lines(File.ReadAllBytes(Path.Combine(dir, "pko-maria.pdf"))));
    }
}
