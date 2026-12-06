using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Extratag.Core.Domain;
using Extratag.Core.Tagging;

namespace Extratag.Core.Import;

/// <summary>
/// Gera a "impressão digital" de um lançamento para detectar reimportação do mesmo PDF.
/// </summary>
/// <remarks>
/// A chave começa pela identidade do documento (um hash do texto extraído do PDF), então só
/// a reimportação do mesmo documento é descartada: dois gastos iguais vindos de PDFs
/// diferentes, como o mesmo valor pago no mesmo dia em duas contas, entram os dois. Usar o
/// texto em vez dos bytes do arquivo faz o mesmo extrato baixado de novo, que muda só os
/// metadados internos do PDF, continuar sendo reconhecido.
/// Dentro do documento, dois cafés iguais no mesmo dia são lançamentos diferentes, então a
/// chave também inclui a ordem de ocorrência (1º, 2º...).
/// </remarks>
public sealed class TransactionFingerprint(IReadOnlyList<string> documentLines)
{
    private readonly string _document = Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', documentLines))), 0, 16);

    private readonly Dictionary<string, int> _occurrences = new(StringComparer.Ordinal);

    public string Next(DocumentKind kind, DateOnly date, string description, decimal amount)
    {
        var key = string.Join('|',
            _document,
            (int)kind,
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DescriptionNormalizer.Normalize(description),
            amount.ToString("0.00", CultureInfo.InvariantCulture));

        var occurrence = _occurrences[key] = _occurrences.GetValueOrDefault(key) + 1;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{key}|{occurrence}"));
        return Convert.ToHexString(hash, 0, 16);
    }
}
