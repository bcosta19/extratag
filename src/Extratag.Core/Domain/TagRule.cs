using Extratag.Core.Tagging;

namespace Extratag.Core.Domain;

/// <summary>Regra automática: "se a descrição contém <see cref="Pattern"/>, aplica a etiqueta".</summary>
public sealed class TagRule
{
    public int Id { get; set; }

    /// <summary>Trecho já normalizado por <see cref="DescriptionNormalizer.Normalize"/> (maiúsculas, sem acento).</summary>
    public string Pattern { get; set; } = "";

    public int TagId { get; set; }

    public Tag? Tag { get; set; }

    /// <summary>
    /// Compara palavras inteiras: a regra "UBER" pega "UBER TRIP" mas não "UBEREATS".
    /// </summary>
    public bool Matches(string description) =>
        Pattern.Length > 0
        && $" {DescriptionNormalizer.Normalize(description)} ".Contains($" {Pattern} ", StringComparison.Ordinal);
}
