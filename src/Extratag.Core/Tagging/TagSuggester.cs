using System.Globalization;
using Extratag.Core.Domain;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Transforms.Text;

namespace Extratag.Core.Tagging;

/// <summary>Um lançamento como o modelo enxerga: a descrição e se o dinheiro entrou ou saiu.</summary>
public readonly record struct SuggestionInput(string Description, decimal Amount);

/// <summary>Exemplo de treino: um lançamento que o usuário já etiquetou.</summary>
public readonly record struct TagExample(string Description, decimal Amount, int TagId);

/// <summary>
/// Etiqueta sugerida, a probabilidade (0 a 1) que o modelo dá a ela e o quanto o lançamento
/// se parece (0 a 1) com o exemplo mais próximo dessa etiqueta.
/// </summary>
public readonly record struct TagSuggestion(int TagId, float Confidence, float Similarity);

/// <summary>
/// Sugere etiquetas aprendendo com as que o usuário já deu. É um classificador de texto
/// pequeno (ML.NET) que treina em segundos, no próprio computador, sem enviar nada.
/// </summary>
/// <remarks>
/// <para>
/// As regras automáticas comparam palavras inteiras: a regra "CONTA DE" não pega
/// "Pagamento de boleto Energia Sul". O modelo pega, porque aprendeu que "ENERGIA SUL"
/// aparece em lançamentos etiquetados como Contas. Ele olha palavras, pares de palavras e
/// pedaços de 3 letras, então também tolera grafias diferentes ("UBERTRIP", "UBER*TRIP").
/// </para>
/// <para>
/// Uma sugestão precisa passar por dois testes. O primeiro é o voto do modelo
/// (<see cref="TagSuggestion.Confidence"/>), que é <b>relativo</b>: ele só reparte a certeza
/// entre as etiquetas que conhece e nunca responde "nenhuma delas". Com três etiquetas,
/// "IOF compra internacional" ganharia Alimentação com 89% só porque "COMPRA" aparece em
/// "COMPRA DEBITO PADARIA". Por isso existe o segundo teste, <b>absoluto</b>
/// (<see cref="TagSuggestion.Similarity"/>): o lançamento tem de se parecer de verdade com
/// algum exemplo daquela etiqueta, e na mesma direção (entrada só se compara com entrada,
/// gasto com gasto). Sem a direção, "Transferência recebida pelo Pix" pareceria com
/// "Transferência enviada pelo Pix ... Aluguel" só pelas palavras em comum.
/// </para>
/// <para>
/// É só sugestão: nada é aplicado sem o usuário aceitar, e o gráfico só conta etiquetas
/// aceitas. Também não é seguro para várias threads: crie, use e descarte na mesma tarefa.
/// </para>
/// </remarks>
public sealed class TagSuggester
{
    /// <summary>Abaixo disso o modelo chutaria mais do que acertaria.</summary>
    public const int MinimumExamples = 6;

    /// <summary>Com uma etiqueta só, o modelo não tem contra o que comparar e sugeriria ela para tudo.</summary>
    public const int MinimumTags = 2;

    /// <summary>Probabilidade mínima para mostrar a sugestão. Abaixo disso, melhor não sugerir nada.</summary>
    public const float DefaultMinimumConfidence = 0.5f;

    /// <summary>
    /// Semelhança mínima (cosseno de 0 a 1) com algum exemplo da etiqueta sugerida. Medida
    /// nos PDFs de exemplo: sugestões certas ficaram de 0,53 para cima e as erradas até 0,38.
    /// </summary>
    public const float DefaultMinimumSimilarity = 0.45f;

    /// <summary>Palavras que aparecem em tudo e não dizem nada sobre a finalidade (em minúsculas, como o ML.NET compara).</summary>
    private static readonly string[] StopWords =
        ["a", "o", "as", "os", "e", "de", "da", "do", "das", "dos", "em", "no", "na", "nos", "nas", "pelo", "pela", "para", "com"];

    private readonly MLContext _ml;
    private readonly ITransformer _model;
    private readonly int[] _tagIdBySlot;
    private readonly ILookup<(int TagId, bool IsIncome), SparseVector> _examplesByTag;

    private TagSuggester(
        MLContext ml,
        ITransformer model,
        int[] tagIdBySlot,
        ILookup<(int TagId, bool IsIncome), SparseVector> examplesByTag,
        int exampleCount)
    {
        _ml = ml;
        _model = model;
        _tagIdBySlot = tagIdBySlot;
        _examplesByTag = examplesByTag;
        ExampleCount = exampleCount;
    }

    /// <summary>Quantos exemplos entraram no treino (um lançamento com duas etiquetas conta duas vezes).</summary>
    public int ExampleCount { get; }

    /// <summary>Quantas etiquetas diferentes o modelo conhece.</summary>
    public int TagCount => _tagIdBySlot.Length;

    /// <summary>
    /// Transforma os lançamentos etiquetados em exemplos de treino. Chame na thread da
    /// interface: as listas de etiquetas só podem ser lidas por quem as altera.
    /// </summary>
    public static List<TagExample> ExamplesFrom(IEnumerable<Transaction> transactions) =>
        [.. transactions.SelectMany(t => t.Tags.Select(tag => new TagExample(t.Description, t.Amount, tag.Id)))];

    public static bool HasEnoughData(IReadOnlyCollection<TagExample> examples) =>
        examples.Count >= MinimumExamples && examples.Select(e => e.TagId).Distinct().Skip(MinimumTags - 1).Any();

    /// <summary>Treina um modelo novo, ou devolve null se ainda não há exemplos suficientes.</summary>
    public static TagSuggester? Train(IReadOnlyCollection<TagExample> examples)
    {
        if (!HasEnoughData(examples))
            return null;

        // Semente fixa: os mesmos exemplos sempre geram o mesmo modelo (e os testes não oscilam).
        var ml = new MLContext(seed: 0);
        var data = ml.Data.LoadFromEnumerable(examples.Select(e => ToRow(e.Description, e.Amount, e.TagId)));

        var textOptions = new TextFeaturizingEstimator.Options
        {
            // Números mudam de um mês para outro (parcela 2/6, datas, códigos) e só atrapalham.
            KeepNumbers = false,
            // Sem isso o "DE" de "CONTA DE LUZ" faz "LOJA DE ELETRONICOS" parecer uma conta.
            // A lista é nossa porque as listas prontas do FeaturizeText não incluem português.
            StopWordsRemoverOptions = new CustomStopWordsRemovingEstimator.Options { StopWords = StopWords },
            // Palavras soltas e pares de palavras ("ENERGIA", "ENERGIA SUL")...
            WordFeatureExtractor = new WordBagEstimator.Options { NgramLength = 2, UseAllLengths = true },
            // ...e trechos de 3 letras, para reconhecer grafias diferentes da mesma loja.
            CharFeatureExtractor = new WordBagEstimator.Options { NgramLength = 3, UseAllLengths = false },
        };

        // O pipeline do ML.NET é uma linha de montagem: cada etapa lê colunas e cria outras.
        // O classificador é uma regressão logística multiclasse ("máxima entropia") otimizada por
        // L-BFGS. A primeira versão usava SDCA, que não convergia quando o mesmo texto aparece
        // com duas etiquetas (um lançamento com duas etiquetas vira dois exemplos iguais) e
        // chegava a passar 30 s treinando. Com L2 o problema tem uma única solução e o L-BFGS
        // chega nela em poucas dezenas de passos.
        var pipeline = ml.Transforms.Conversion.MapValueToKey(nameof(ModelRow.Label))
            .Append(ml.Transforms.Text.FeaturizeText("TextFeatures", textOptions, nameof(ModelRow.Text)))
            .Append(ml.Transforms.Concatenate("Features", "TextFeatures", nameof(ModelRow.IsIncome)))
            .Append(ml.MulticlassClassification.Trainers.LbfgsMaximumEntropy(
                new Microsoft.ML.Trainers.LbfgsMaximumEntropyMulticlassTrainer.Options
                {
                    LabelColumnName = nameof(ModelRow.Label),
                    FeatureColumnName = "Features",
                    // Regularização: puxa os pesos para perto de zero para o modelo não decorar os
                    // poucos exemplos. Só L2 (L1 zera pesos e, com tão poucos dados, apagaria
                    // palavras úteis). 0,01 ficou no meio da faixa que passa nos testes de
                    // calibração (0,001 também passa; 0,1 já perde acertos).
                    L1Regularization = 0,
                    L2Regularization = 0.01f,
                    // Uma thread: com várias, a ordem das contas muda e o resultado varia um pouco.
                    NumberOfThreads = 1,
                }));

        var model = pipeline.Fit(data);

        // A coluna Score traz uma probabilidade por etiqueta; os "slot names" dizem qual é qual.
        var slotNames = default(VBuffer<ReadOnlyMemory<char>>);
        model.GetOutputSchema(data.Schema)["Score"].GetSlotNames(ref slotNames);
        var tagIdBySlot = slotNames.DenseValues()
            .Select(name => int.Parse(name.Span, CultureInfo.InvariantCulture))
            .ToArray();

        // Guarda o "retrato" de cada exemplo (as mesmas características que o modelo viu) para
        // depois medir o quanto um lançamento novo se parece com eles.
        var vectors = ml.Data.CreateEnumerable<ScoredRow>(model.Transform(data), reuseRowObject: false)
            .Select(row => SparseVector.From(row.TextFeatures));
        var examplesByTag = examples.Zip(vectors).ToLookup(pair => (pair.First.TagId, pair.First.Amount > 0), pair => pair.Second);

        return new TagSuggester(ml, model, tagIdBySlot, examplesByTag, examples.Count);
    }

    /// <summary>
    /// Uma sugestão por item, na mesma ordem; null quando o modelo não tem confiança suficiente
    /// ou o lançamento não se parece com nenhum exemplo da etiqueta.
    /// </summary>
    public IReadOnlyList<TagSuggestion?> Suggest(
        IReadOnlyList<SuggestionInput> items,
        float minimumConfidence = DefaultMinimumConfidence,
        float minimumSimilarity = DefaultMinimumSimilarity)
    {
        if (items.Count == 0)
            return [];

        // Tudo de uma vez (Transform) em vez de um PredictionEngine por item: mais rápido em lote.
        var data = _ml.Data.LoadFromEnumerable(items.Select(i => ToRow(i.Description, i.Amount, tagId: null)));
        var scored = _model.Transform(data);

        var suggestions = new List<TagSuggestion?>(items.Count);
        foreach (var (row, item) in _ml.Data.CreateEnumerable<ScoredRow>(scored, reuseRowObject: false).Zip(items))
        {
            var best = 0;
            for (var slot = 1; slot < row.Score.Length; slot++)
            {
                if (row.Score[slot] > row.Score[best])
                    best = slot;
            }

            var tagId = _tagIdBySlot[best];
            var confidence = row.Score[best];
            var vector = SparseVector.From(row.TextFeatures);
            var similarity = _examplesByTag[(tagId, item.Amount > 0)].Select(vector.Cosine).DefaultIfEmpty(0).Max();

            suggestions.Add(confidence >= minimumConfidence && similarity >= minimumSimilarity
                ? new TagSuggestion(tagId, confidence, similarity)
                : null);
        }

        return suggestions;
    }

    private static ModelRow ToRow(string description, decimal amount, int? tagId) => new()
    {
        Text = DescriptionNormalizer.Normalize(description),
        IsIncome = amount > 0 ? 1f : 0f,
        // O rótulo vira texto porque é assim que o ML.NET devolve os nomes das classes.
        Label = tagId?.ToString(CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>Formato de uma linha para o ML.NET: cada propriedade vira uma coluna.</summary>
    private sealed class ModelRow
    {
        public string Text { get; set; } = "";

        /// <summary>1 para entrada, 0 para saída: "PIX RECEBIDO" e "PIX ENVIADO" raramente têm a mesma finalidade.</summary>
        public float IsIncome { get; set; }

        public string Label { get; set; } = "";
    }

    private sealed class ScoredRow
    {
        /// <summary>Características do texto, uma posição por palavra/par/trecho do vocabulário do treino.</summary>
        public VBuffer<float> TextFeatures { get; set; }

        public float[] Score { get; set; } = [];
    }

    /// <summary>
    /// Vetor esparso: guarda só as posições diferentes de zero. Um lançamento usa umas
    /// dezenas de características entre milhares, então isso economiza memória e conta.
    /// </summary>
    private readonly record struct SparseVector(int[] Indices, float[] Values, float Length)
    {
        public static SparseVector From(VBuffer<float> buffer)
        {
            var indices = new List<int>();
            var values = new List<float>();
            foreach (var (index, value) in buffer.Items())
            {
                if (value != 0)
                {
                    indices.Add(index);
                    values.Add(value);
                }
            }

            var length = MathF.Sqrt(values.Sum(v => v * v));
            return new SparseVector([.. indices], [.. values], length);
        }

        /// <summary>Cosseno: 1 = mesmas características nas mesmas proporções, 0 = nada em comum.</summary>
        public float Cosine(SparseVector other)
        {
            if (Length == 0 || other.Length == 0)
                return 0;

            // Os índices vêm em ordem crescente: percorre os dois ao mesmo tempo, como num merge.
            float dot = 0;
            int i = 0, j = 0;
            while (i < Indices.Length && j < other.Indices.Length)
            {
                if (Indices[i] == other.Indices[j])
                    dot += Values[i++] * other.Values[j++];
                else if (Indices[i] < other.Indices[j])
                    i++;
                else
                    j++;
            }

            return dot / (Length * other.Length);
        }
    }
}
