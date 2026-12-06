namespace Extratag.Core.Domain;

/// <summary>Tipo do documento de onde os lançamentos vieram.</summary>
public enum DocumentKind
{
    /// <summary>Deixa o parser decidir olhando o conteúdo do PDF.</summary>
    Auto = 0,

    /// <summary>Extrato de conta: valor com sinal negativo (ou "D") é saída.</summary>
    BankStatement = 1,

    /// <summary>Fatura de cartão: valor sem sinal é compra, valor negativo é pagamento ou estorno.</summary>
    CreditCardBill = 2,
}
