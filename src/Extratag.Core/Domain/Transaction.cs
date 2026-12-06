namespace Extratag.Core.Domain;

/// <summary>Um lançamento extraído de um extrato bancário ou de uma fatura de cartão.</summary>
public sealed class Transaction
{
    public int Id { get; set; }

    public DateOnly Date { get; set; }

    public string Description { get; set; } = "";

    /// <summary>
    /// Valor já normalizado: negativo é saída (gasto), positivo é entrada.
    /// Na fatura a compra vem sem sinal no PDF e vira negativa aqui, para que
    /// extrato e fatura somem na mesma convenção.
    /// </summary>
    public decimal Amount { get; set; }

    public DocumentKind SourceKind { get; set; }

    /// <summary>Nome do arquivo PDF de origem (sem o caminho).</summary>
    public string SourceFile { get; set; } = "";

    /// <summary>
    /// Fica fora dos totais e do gráfico. O caso típico é o pagamento da fatura
    /// no extrato: as compras já entram uma a uma pela própria fatura, e somar
    /// o pagamento também contaria o mesmo gasto duas vezes.
    /// </summary>
    public bool IsIgnored { get; set; }

    /// <summary>Identifica o lançamento para não importá-lo de novo se o mesmo PDF for lido duas vezes.</summary>
    public string Fingerprint { get; set; } = "";

    public DateTime ImportedAt { get; set; }

    public List<Tag> Tags { get; set; } = [];

    public bool IsExpense => Amount < 0;
}
