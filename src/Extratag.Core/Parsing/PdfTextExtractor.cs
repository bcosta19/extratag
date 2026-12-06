using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Extratag.Core.Parsing;

/// <summary>
/// Extrai o texto de um PDF linha a linha, preservando a ordem visual.
/// </summary>
/// <remarks>
/// Um PDF não guarda "linhas": guarda palavras soltas com coordenadas. Aqui as palavras
/// são agrupadas pela linha de base (baseline) e ordenadas da esquerda para a direita,
/// o que reconstrói as linhas da tabela de lançamentos.
/// </remarks>
public static class PdfTextExtractor
{
    public static IReadOnlyList<string> ExtractLines(string path, string? password = null)
    {
        using var document = PdfDocument.Open(path, Options(password));
        return ExtractLines(document);
    }

    public static IReadOnlyList<string> ExtractLines(byte[] pdf, string? password = null)
    {
        using var document = PdfDocument.Open(pdf, Options(password));
        return ExtractLines(document);
    }

    private static ParsingOptions Options(string? password) =>
        string.IsNullOrEmpty(password) ? new ParsingOptions() : new ParsingOptions { Password = password };

    private static List<string> ExtractLines(PdfDocument document)
    {
        var lines = new List<string>();
        foreach (var page in document.GetPages())
            lines.AddRange(GroupIntoLines(page.GetWords()));
        return lines;
    }

    private static IEnumerable<string> GroupIntoLines(IEnumerable<Word> words)
    {
        var rows = new List<List<Word>>();

        // No PDF o eixo Y cresce para cima: ordenar do maior para o menor lê a página de cima para baixo.
        foreach (var word in words.Where(w => !string.IsNullOrWhiteSpace(w.Text)).OrderByDescending(Baseline))
        {
            var current = rows.Count > 0 ? rows[^1] : null;
            if (current is not null && Math.Abs(Baseline(current[0]) - Baseline(word)) <= Tolerance(current[0], word))
                current.Add(word);
            else
                rows.Add([word]);
        }

        return rows.Select(row => string.Join(' ', row.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)));
    }

    // A baseline não muda com letras que descem (g, p, ç), ao contrário da borda inferior da caixa.
    private static double Baseline(Word word) =>
        word.Letters.Count > 0 ? word.Letters[0].StartBaseLine.Y : word.BoundingBox.Bottom;

    private static double Tolerance(Word a, Word b) =>
        Math.Max(1.5, Math.Min(a.BoundingBox.Height, b.BoundingBox.Height) * 0.4);
}
