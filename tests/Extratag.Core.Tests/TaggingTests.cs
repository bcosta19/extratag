using Extratag.Core.Domain;
using Extratag.Core.Tagging;

namespace Extratag.Core.Tests;

public class TaggingTests
{
    [Theory]
    [InlineData("Uber *Trip São Paulo", "UBER TRIP SAO PAULO")]
    [InlineData("  FARMÁCIA   São-João ", "FARMACIA SAO JOAO")]
    [InlineData("iFood*Restaurante", "IFOOD RESTAURANTE")]
    public void Normalize_removes_accents_case_and_punctuation(string input, string expected) =>
        Assert.Equal(expected, DescriptionNormalizer.Normalize(input));

    [Theory]
    [InlineData("Amazon Marketplace - Parcela 2/5", "AMAZON MARKETPLACE")]
    [InlineData("COMPRA DEBITO PADARIA PAO QUENTE", "DEBITO PADARIA PAO")]
    [InlineData("Uber *Trip 3", "UBER TRIP")]
    public void SuggestPattern_drops_numbers_and_generic_words(string input, string expected) =>
        Assert.Equal(expected, DescriptionNormalizer.SuggestPattern(input));

    [Theory]
    [InlineData("UBER", "Uber *Trip", true)]
    [InlineData("UBER", "UBEREATS LANCHE", false)]
    [InlineData("PADARIA PAO", "Compra no débito Padaria Pão Quente", true)]
    [InlineData("", "qualquer coisa", false)]
    public void Rule_matches_whole_words(string pattern, string description, bool expected) =>
        Assert.Equal(expected, new TagRule { Pattern = pattern }.Matches(description));
}
