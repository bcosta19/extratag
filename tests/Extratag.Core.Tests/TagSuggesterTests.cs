using Extratag.Core.Domain;
using Extratag.Core.Parsing;
using Extratag.Core.Tagging;
using Extratag.SampleData;

namespace Extratag.Core.Tests;

public class TagSuggesterTests
{
    private const int Market = 1;
    private const int Transport = 2;
    private const int Food = 3;
    private const int Subscriptions = 4;
    private const int Health = 5;
    private const int Leisure = 6;
    private const int Home = 7;
    private const int Bills = 8;
    private const int Salary = 9;
    private const int CardPayment = 10;
    private const int PixReceived = 11;

    /// <summary>
    /// Faz o papel do usuário que etiqueta: palavra-chave → etiqueta. Usado só para criar
    /// os exemplos e o gabarito; o modelo nunca vê esta tabela.
    /// </summary>
    private static readonly (string Keyword, int TagId)[] Oracle =
    [
        ("SUPERMERCADO", Market), ("HORTIFRUTI", Market), ("UBER", Transport), ("99", Transport), ("POSTO", Transport),
        ("IFOOD", Food), ("PADARIA", Food), ("NETFLIX", Subscriptions), ("SPOTIFY", Subscriptions),
        ("FARMACIA", Health), ("ACADEMIA", Health), ("CINEMA", Leisure), ("LIVRARIA", Leisure), ("STEAM", Leisure),
        ("ALUGUEL", Home), ("CONDOMINIO", Home), ("ENERGIA", Bills), ("AGUA", Bills), ("INTERNET", Bills),
        ("SALARIO", Salary), ("FATURA", CardPayment), ("MARIA SILVA", PixReceived),
    ];

    [Fact]
    public void Needs_enough_examples_and_at_least_two_tags()
    {
        TagExample[] oneTag = [.. Enumerable.Range(0, 10).Select(i => new TagExample($"UBER TRIP {i}", -20, Transport))];
        TagExample[] fewExamples = [new("UBER TRIP", -20, Transport), new("NETFLIX", -55, Subscriptions)];

        Assert.Null(TagSuggester.Train(oneTag));
        Assert.Null(TagSuggester.Train(fewExamples));
    }

    [Fact]
    public void Learns_from_one_layout_and_suggests_on_another()
    {
        // Treina com extratos e faturas "normais" e testa no extrato agrupado por dia, que
        // escreve tudo de outro jeito: "Pagamento de boleto Energia Sul" em vez de
        // "CONTA DE LUZ ENERGIA SUL". É aqui que regras de palavra inteira falham.
        var (training, grouped) = LoadSamples();
        var suggester = TagSuggester.Train(training)!;

        var suggestions = suggester.Suggest([.. grouped.Select(t => new SuggestionInput(t.Description, t.Amount))]);

        var graded = grouped.Zip(suggestions).Where(pair => OracleTag(pair.First.Description) is not null).ToList();
        var correct = graded.Count(pair => pair.Second?.TagId == OracleTag(pair.First.Description));
        Assert.True(graded.Count >= 10, $"Poucos lançamentos com gabarito: {graded.Count}");
        Assert.True(correct >= graded.Count * 0.9, $"Acertou {correct} de {graded.Count}");
        Assert.Equal(Bills, suggestions[grouped.FindIndex(t => t.Description.Contains("Energia Sul", StringComparison.Ordinal))]?.TagId);
    }

    [Theory]
    [InlineData("UBERTRIP SP", Transport)] // grafia diferente: os trechos de 3 letras resolvem
    [InlineData("Pagamento de boleto Internet Fibra Veloz", Bills)]
    [InlineData("XPTO QWERTY ZZZ", null)] // nunca visto: melhor não sugerir nada
    [InlineData("Loja de Eletrônicos", null)] // só o "de" em comum com "CONTA DE LUZ"
    public void Suggests_only_when_confident(string description, int? expectedTag)
    {
        var (training, _) = LoadSamples();
        var suggester = TagSuggester.Train(training)!;

        var suggestion = suggester.Suggest([new SuggestionInput(description, -50)])[0];

        Assert.Equal(expectedTag, suggestion?.TagId);
    }

    [Fact]
    public void With_few_tags_unrelated_merchants_get_no_suggestion()
    {
        // O começo de todo mundo: três etiquetas, poucos exemplos. O voto do modelo empurraria
        // "IOF compra internacional" para Alimentação (89%) só pela palavra COMPRA; o teste de
        // semelhança e a direção (entrada x gasto) seguram isso.
        (string Keyword, int TagId)[] userTags = [("CONTA DE", Bills), ("ALUGUEL", Home), ("COMPRA DEBITO", Food)];
        var training = new List<TagExample>();
        var pending = new List<ParsedTransaction>();
        foreach (var transaction in LoadAll())
        {
            var normalized = DescriptionNormalizer.Normalize(transaction.Description);
            var tag = userTags.FirstOrDefault(t => normalized.Contains(t.Keyword, StringComparison.Ordinal));
            if (tag.Keyword is null)
                pending.Add(transaction);
            else
                training.Add(new TagExample(transaction.Description, transaction.Amount, tag.TagId));
        }

        var suggester = TagSuggester.Train(training)!;
        var suggestions = suggester.Suggest([.. pending.Select(t => new SuggestionInput(t.Description, t.Amount))]);
        int? SuggestionFor(string text) =>
            suggestions[pending.FindIndex(t => t.Description.Contains(text, StringComparison.Ordinal))]?.TagId;

        Assert.Equal(Bills, SuggestionFor("Energia Sul"));
        Assert.Equal(Food, SuggestionFor("Compra no debito Padaria"));
        Assert.Equal(Home, SuggestionFor("Condominio"));
        Assert.Null(SuggestionFor("IOF compra internacional"));
        Assert.Null(SuggestionFor("Farmacia"));
        Assert.Null(SuggestionFor("PIX RECEBIDO MARIA SILVA"));
        Assert.Null(SuggestionFor("TARIFA"));
    }

    [Fact]
    public void Same_examples_give_the_same_model()
    {
        var (training, grouped) = LoadSamples();
        var inputs = grouped.Select(t => new SuggestionInput(t.Description, t.Amount)).ToList();

        var first = TagSuggester.Train(training)!.Suggest(inputs, minimumConfidence: 0);
        var second = TagSuggester.Train(training)!.Suggest(inputs, minimumConfidence: 0);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Transaction_with_two_tags_becomes_two_examples()
    {
        var transaction = new Transaction
        {
            Description = "FARMACIA SAO JOAO",
            Amount = -40,
            Tags = [new Tag { Id = Health }, new Tag { Id = Market }],
        };

        var examples = TagSuggester.ExamplesFrom([transaction, new Transaction { Description = "SEM ETIQUETA" }]);

        Assert.Equal([Health, Market], examples.Select(e => e.TagId));
    }

    private static List<ParsedTransaction> LoadAll() =>
        [.. SamplePdfFactory.DemoSet().SelectMany(sample =>
            StatementParser.Parse(PdfTextExtractor.ExtractLines(sample.Content), DocumentKind.Auto, new DateOnly(2026, 12, 5)).Transactions)];

    private static (List<TagExample> Training, List<ParsedTransaction> Grouped) LoadSamples()
    {
        var training = new List<TagExample>();
        var grouped = new List<ParsedTransaction>();
        foreach (var (name, pdf) in SamplePdfFactory.DemoSet())
        {
            var result = StatementParser.Parse(PdfTextExtractor.ExtractLines(pdf), DocumentKind.Auto, new DateOnly(2026, 12, 5));
            if (name.Contains("agrupado", StringComparison.Ordinal))
            {
                grouped.AddRange(result.Transactions);
                continue;
            }

            foreach (var transaction in result.Transactions)
            {
                if (OracleTag(transaction.Description) is int tagId)
                    training.Add(new TagExample(transaction.Description, transaction.Amount, tagId));
            }
        }

        return (training, grouped);
    }

    private static int? OracleTag(string description)
    {
        var normalized = $" {DescriptionNormalizer.Normalize(description)} ";
        foreach (var (keyword, tagId) in Oracle)
        {
            if (normalized.Contains($" {keyword} ", StringComparison.Ordinal))
                return tagId;
        }

        return null;
    }
}
