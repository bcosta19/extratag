using System.Text.RegularExpressions;
using Extratag.Core.Domain;
using Extratag.Core.Tagging;

namespace Extratag.Core.Parsing;

/// <summary>Um lançamento reconhecido numa linha do PDF, antes de ir para o banco.</summary>
/// <param name="Amount">Já normalizado: negativo é gasto.</param>
/// <param name="SuggestIgnore">Parece pagamento de fatura; deve ficar fora dos totais.</param>
public sealed record ParsedTransaction(DateOnly Date, string Description, decimal Amount, bool SuggestIgnore, string RawLine);

public sealed record ParseResult(DocumentKind Kind, DateOnly ReferenceDate, IReadOnlyList<ParsedTransaction> Transactions);

/// <summary>
/// Separa os lançamentos de um extrato ou fatura a partir das linhas de texto do PDF.
/// </summary>
/// <remarks>
/// Cada banco tem um layout, então o parser não depende de um modelo específico. Ele usa
/// regras que valem para a maioria dos documentos brasileiros:
/// <list type="bullet">
/// <item>lançamento = linha que começa com data e tem pelo menos um valor "0,00";</item>
/// <item>no extrato, com dois valores na linha, o segundo é o saldo; na fatura, o último é o valor em reais;</item>
/// <item>extratos agrupados por dia têm a data numa linha e os lançamentos nas seguintes;</item>
/// <item>linhas de resumo (saldo, total, pagamento mínimo...) são descartadas.</item>
/// </list>
/// </remarks>
public static partial class StatementParser
{
    private static readonly string[] CardSignals =
        ["FATURA", "VENCIMENTO", "PAGAMENTO MINIMO", "LIMITE TOTAL", "LIMITE DE CREDITO", "MELHOR DIA DE COMPRA", "CARTAO"];

    private static readonly string[] StatementSignals =
        ["EXTRATO", "SALDO ANTERIOR", "SALDO DO DIA", "SALDO FINAL", "SALDO DISPONIVEL", "AGENCIA", "CONTA CORRENTE"];

    // Linhas de resumo do documento, que têm valor mas não são lançamentos. A regra olha o
    // começo da descrição e frases de resumo inteiras ("TOTAL DA FATURA", "SALDO ANTERIOR"),
    // nunca a palavra solta: "PIX ENVIADO TOTAL ENERGIES" e "TOTAL ENERGIES" são gastos.
    [GeneratedRegex(@"^(SALDO|SUBTOTAL|VENCIMENTO|LIMITE|PAGAMENTO MINIMO|VALOR (TOTAL|MINIMO)|FATURA ANTERIOR|PROXIMAS? FATURAS?)\b|^TOTAL( (DA|DE|DO|DAS|DOS|EM|NO|NA|GERAL|PARCIAL|FINAL|A PAGAR)\b|$)|\b(SALDO|LIMITE) DISPONIVEL\b")]
    private static partial Regex SummaryLineRegex();

    // Pagamento da fatura do cartão: no extrato é a saída que paga a fatura; na fatura é o crédito desse pagamento.
    [GeneratedRegex(@"\bPAG(AMENTO|TO)?\b.*\b(FATURA|CARTAO)\b|\bFATURA\b.*\bPAG|^PAGAMENTO (RECEBIDO|EM)\b")]
    private static partial Regex InvoicePaymentRegex();

    // Entradas no extrato quando o PDF não traz sinal.
    [GeneratedRegex(@"\b(RECEB\w*|SALARIO|DEPOSITO|ESTORNO|RENDIMENTOS?|RESGATE|DEVOLUCAO|REEMBOLSO|PROVENTOS?|CREDITO)\b")]
    private static partial Regex IncomeRegex();

    // Créditos na fatura quando o PDF não traz sinal.
    [GeneratedRegex(@"\b(ESTORNO|CASHBACK|REEMBOLSO|DEVOLUCAO)\b|^PAGAMENTO (RECEBIDO|EM)\b")]
    private static partial Regex CardCreditRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    // Datas que sobram no começo da descrição (alguns bancos repetem a data do movimento).
    [GeneratedRegex(@"^(\d{1,2}/\d{1,2}(/\d{2,4})?\s+)+")]
    private static partial Regex LeadingDatesRegex();

    public static ParseResult Parse(IReadOnlyList<string> lines, DocumentKind kind, DateOnly today)
    {
        if (kind == DocumentKind.Auto)
            kind = DetectKind(lines);

        // Datas no futuro distante costumam ser lixo (ex.: "válido até 2030"), por isso o teto.
        var reference = BrazilianText.FindLatestFullDate(lines, today.AddYears(1)) ?? today;
        var transactions = new List<ParsedTransaction>();
        DateOnly? currentDate = null;

        foreach (var rawLine in lines)
        {
            var line = WhitespaceRegex().Replace(rawLine, " ").Trim();
            if (line.Length == 0)
                continue;

            var startsWithDate = BrazilianText.TryParseLeadingDate(line, reference, out var date, out var dateLength);
            if (startsWithDate)
                currentDate = date;

            var money = BrazilianText.FindMoney(line);
            if (money.Count == 0)
                continue;

            if (!startsWithDate)
            {
                // Só extratos agrupam lançamentos sob uma linha de data. Na fatura, linha
                // sem data e com valor é resumo ("Total da fatura R$ ...").
                if (kind != DocumentKind.BankStatement || currentDate is null)
                    continue;
                date = currentDate.Value;
            }

            var amountToken = PickAmount(money, kind);
            var description = CleanDescription(DescriptionSlice(line, dateLength, money, amountToken));
            if (!description.Any(char.IsLetter))
                continue;

            var normalized = DescriptionNormalizer.Normalize(description);
            if (SummaryLineRegex().IsMatch(normalized))
                continue;

            var amount = NormalizeAmount(amountToken, normalized, kind);
            if (amount == 0)
                continue;

            transactions.Add(new ParsedTransaction(date, description, amount, InvoicePaymentRegex().IsMatch(normalized), rawLine));
        }

        return new ParseResult(kind, reference, transactions);
    }

    /// <summary>Conta quantos sinais típicos de cada tipo de documento aparecem no texto.</summary>
    public static DocumentKind DetectKind(IEnumerable<string> lines)
    {
        var text = $" {DescriptionNormalizer.Normalize(string.Join(' ', lines))} ";
        var cardScore = CardSignals.Count(signal => text.Contains($" {signal} ", StringComparison.Ordinal));
        var statementScore = StatementSignals.Count(signal => text.Contains($" {signal} ", StringComparison.Ordinal));

        return cardScore > statementScore ? DocumentKind.CreditCardBill : DocumentKind.BankStatement;
    }

    private static MoneyToken PickAmount(IReadOnlyList<MoneyToken> money, DocumentKind kind) =>
        money.Count == 1 ? money[0]
        : kind == DocumentKind.CreditCardBill ? money[^1] // "USD 19,99  109,35": o último é o valor em reais
        : money[0];                                       // "-50,00  1.234,56": o seguinte é o saldo

    /// <summary>A descrição fica entre a data e o primeiro valor; se ali não houver texto, usa o que vem depois do valor.</summary>
    private static string DescriptionSlice(string line, int dateLength, IReadOnlyList<MoneyToken> money, MoneyToken amount)
    {
        var first = money[0];
        var before = first.Index > dateLength ? line[dateLength..first.Index] : "";
        if (before.Any(char.IsLetter))
            return before;

        var afterStart = amount.Index + amount.Length;
        return afterStart < line.Length ? line[afterStart..] : "";
    }

    private static string CleanDescription(string text)
    {
        var cleaned = LeadingDatesRegex().Replace(text.Trim(), "");
        cleaned = cleaned.Replace("R$", "", StringComparison.Ordinal);
        return WhitespaceRegex().Replace(cleaned, " ").Trim(' ', '-', '–', '—', '|', ':', ';', '•', '*');
    }

    private static decimal NormalizeAmount(MoneyToken token, string normalizedDescription, DocumentKind kind)
    {
        var value = token.Value;

        if (kind == DocumentKind.CreditCardBill)
        {
            // Na fatura, o que vem sem sinal é compra; o negativo é dinheiro voltando.
            var isCredit = token.Sign == SignHint.Negative
                || (token.Sign == SignHint.None && CardCreditRegex().IsMatch(normalizedDescription));
            return isCredit ? value : -value;
        }

        return token.Sign switch
        {
            SignHint.Negative => -value,
            SignHint.Positive => value,
            _ when InvoicePaymentRegex().IsMatch(normalizedDescription) => -value,
            _ when IncomeRegex().IsMatch(normalizedDescription) => value,
            _ => -value, // sem sinal nem pista de entrada, a maioria das linhas de extrato é saída
        };
    }
}
