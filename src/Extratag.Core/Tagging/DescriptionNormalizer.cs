using System.Globalization;
using System.Text;

namespace Extratag.Core.Tagging;

/// <summary>
/// Deixa descrições comparáveis: "Uber *Trip São Paulo" e "UBER TRIP SAO PAULO"
/// viram a mesma coisa. É a base das regras automáticas e da detecção de duplicados.
/// </summary>
public static class DescriptionNormalizer
{
    private static readonly HashSet<string> NoiseWords = ["PARC", "PARCELA", "PARCELADO", "COMPRA", "NO", "DE", "DA", "DO"];

    /// <summary>Maiúsculas, sem acentos, apenas letras e dígitos separados por um espaço.</summary>
    public static string Normalize(string text)
    {
        // FormD separa "ã" em "a" + til; o til (NonSpacingMark) é descartado.
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;

        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;

            if (char.IsLetterOrDigit(c))
            {
                if (pendingSpace && builder.Length > 0)
                    builder.Append(' ');
                builder.Append(char.ToUpperInvariant(c));
                pendingSpace = false;
            }
            else
            {
                pendingSpace = true;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Sugere o trecho de uma regra a partir de uma descrição: tira números (parcelas,
    /// datas, códigos) e palavras genéricas e fica com as três primeiras palavras.
    /// O usuário pode encurtar a sugestão antes de salvar.
    /// </summary>
    public static string SuggestPattern(string description)
    {
        var words = Normalize(description)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !word.Any(char.IsDigit) && !NoiseWords.Contains(word) && word.Length > 1)
            .Take(3);

        return string.Join(' ', words);
    }
}
