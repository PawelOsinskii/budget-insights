using UglyToad.PdfPig;

namespace Api;

/// <summary>Tekst PDF jako linie (słowa grupowane po wysokości na stronie, od lewej do prawej).</summary>
public static class PdfText
{
    /// <summary>Odstęp (w punktach) uznawany za granicę kolumn.</summary>
    const double ColumnGap = 12;

    public static IReadOnlyList<string> Lines(byte[] pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        var lines = new List<string>();
        foreach (var page in doc.GetPages())
        {
            var rows = new List<(double Y, List<(double X, (string Text, double Right) Text)> Words)>();
            foreach (var w in page.GetWords().OrderByDescending(w => w.BoundingBox.Bottom))
            {
                var y = w.BoundingBox.Bottom;
                var row = rows.FirstOrDefault(r => Math.Abs(r.Y - y) < 3);
                var item = (w.BoundingBox.Left, (Text: w.Text, Right: w.BoundingBox.Right));
                if (row.Words is null) rows.Add((y, [item]));
                else row.Words.Add(item);
            }
            foreach (var r in rows.OrderByDescending(r => r.Y))
            {
                // Duża przerwa między słowami = inna kolumna: „|”, żeby liczba z opisu nie skleiła się z kwotą.
                var words = r.Words.OrderBy(w => w.X).ToList();
                var sb = new System.Text.StringBuilder(words[0].Text.Text);
                for (var i = 1; i < words.Count; i++)
                    sb.Append(words[i].X - words[i - 1].Text.Right > ColumnGap ? " | " : " ").Append(words[i].Text.Text);
                lines.Add(sb.ToString());
            }
        }
        return lines;
    }
}
