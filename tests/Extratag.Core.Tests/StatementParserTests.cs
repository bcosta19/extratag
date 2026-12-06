using Extratag.Core.Domain;
using Extratag.Core.Parsing;

namespace Extratag.Core.Tests;

public class StatementParserTests
{
    private static readonly DateOnly Today = new(2027, 2, 1);

    [Fact]
    public void Card_bill_turns_purchases_into_expenses_and_payments_into_ignored_credits()
    {
        string[] lines =
        [
            "Fatura do cartão de crédito",
            "Vencimento: 15/01/2027   Total da fatura: R$ 1.234,56",
            "Limite total: R$ 8.000,00",
            "06 DEZ Supermercado Bom Preço 312,45",
            "10 DEZ Pagamento em 10 DEZ -1.850,00",
            "24 DEZ Steam Purchase USD 19,99 109,35",
            "03 JAN Farmácia São João 45,80",
            "Total da fatura 1.234,56",
        ];

        var result = StatementParser.Parse(lines, DocumentKind.Auto, Today);

        Assert.Equal(DocumentKind.CreditCardBill, result.Kind);
        Assert.Collection(result.Transactions,
            t =>
            {
                Assert.Equal(new DateOnly(2026, 12, 6), t.Date);
                Assert.Equal("Supermercado Bom Preço", t.Description);
                Assert.Equal(-312.45m, t.Amount);
                Assert.False(t.SuggestIgnore);
            },
            t =>
            {
                Assert.Equal(1850.00m, t.Amount);
                Assert.True(t.SuggestIgnore);
            },
            t =>
            {
                // Com dólar e real na linha, vale o último valor (em reais).
                Assert.Equal("Steam Purchase USD", t.Description);
                Assert.Equal(-109.35m, t.Amount);
            },
            t =>
            {
                // Janeiro, mês do vencimento: ano seguinte ao das compras de dezembro.
                Assert.Equal(new DateOnly(2027, 1, 3), t.Date);
                Assert.Equal(-45.80m, t.Amount);
            });
    }

    [Fact]
    public void Statement_uses_first_value_and_ignores_balance_column_and_summary_lines()
    {
        string[] lines =
        [
            "Extrato de conta corrente - Agência 0001",
            "Data Lançamento Valor (R$) Saldo (R$)",
            "01/11/2026 SALDO ANTERIOR 3.200,00",
            "03/11/2026 PIX RECEBIDO MARIA SILVA 150,00 3.350,00",
            "05/11/2026 PIX ENVIADO ALUGUEL -2.200,00 1.150,00",
            "07/11/2026 PAGAMENTO FATURA CARTAO -1.000,00 150,00",
            "30/11/2026 SALDO FINAL 150,00",
        ];

        var result = StatementParser.Parse(lines, DocumentKind.Auto, Today);

        Assert.Equal(DocumentKind.BankStatement, result.Kind);
        Assert.Equal(
            [("PIX RECEBIDO MARIA SILVA", 150.00m, false), ("PIX ENVIADO ALUGUEL", -2200.00m, false), ("PAGAMENTO FATURA CARTAO", -1000.00m, true)],
            result.Transactions.Select(t => (t.Description, t.Amount, t.SuggestIgnore)));
    }

    [Fact]
    public void Statement_grouped_by_day_carries_the_date_to_the_lines_below()
    {
        string[] lines =
        [
            "Extrato da conta - Agência 0001",
            "03 OUT 2026 Total de entradas + 150,00",
            "Transferência recebida pelo Pix Maria Silva 150,00",
            "05 OUT 2026 Total de saídas - 2.218,50",
            "Transferência enviada pelo Pix João Souza - Aluguel 2.200,00",
            "Compra no débito Padaria Pão Quente 18,50",
            "Saldo final do período R$ 5.432,10",
        ];

        var result = StatementParser.Parse(lines, DocumentKind.Auto, Today);

        Assert.Equal(
            [
                (new DateOnly(2026, 10, 3), "Transferência recebida pelo Pix Maria Silva", 150.00m),
                (new DateOnly(2026, 10, 5), "Transferência enviada pelo Pix João Souza - Aluguel", -2200.00m),
                (new DateOnly(2026, 10, 5), "Compra no débito Padaria Pão Quente", -18.50m),
            ],
            result.Transactions.Select(t => (t.Date, t.Description, t.Amount)));
    }

    [Fact]
    public void Card_bill_never_carries_dates_to_undated_lines()
    {
        string[] lines = ["Fatura do cartão - Vencimento 15/12/2026", "06 NOV Uber *Trip 23,90", "Limite disponível 5.000,00", "Encargos 12,00"];

        var result = StatementParser.Parse(lines, DocumentKind.Auto, Today);

        Assert.Single(result.Transactions);
    }

    [Fact]
    public void Forced_kind_overrides_detection()
    {
        string[] lines = ["06/11/2026 LOJA X 50,00"];

        var asCard = StatementParser.Parse(lines, DocumentKind.CreditCardBill, Today);
        var asStatement = StatementParser.Parse(lines, DocumentKind.BankStatement, Today);

        Assert.Equal(-50.00m, asCard.Transactions[0].Amount);
        Assert.Equal(-50.00m, asStatement.Transactions[0].Amount);
    }

    [Theory]
    [InlineData("06/11/2026 ESTORNO LOJA X 50,00", 50.00)]
    [InlineData("06/11/2026 CASHBACK 3,20", 3.20)]
    [InlineData("06/11/2026 LOJA X 50,00", -50.00)]
    public void Card_bill_reads_unsigned_credits_by_keyword(string line, double expected)
    {
        var result = StatementParser.Parse([line], DocumentKind.CreditCardBill, Today);

        Assert.Equal((decimal)expected, result.Transactions[0].Amount);
    }

    [Fact]
    public void Repeated_date_at_the_start_of_the_description_is_removed()
    {
        var result = StatementParser.Parse(["05/12 05/12 COMPRA MERCADO 80,00 D"], DocumentKind.BankStatement, Today);

        Assert.Equal("COMPRA MERCADO", result.Transactions[0].Description);
        Assert.Equal(-80.00m, result.Transactions[0].Amount);
    }

    [Theory]
    [InlineData("05/11/2026 PIX ENVIADO TOTAL ENERGIES -200,00 1.000,00")]
    [InlineData("05/11/2026 TOTAL ENERGIES POSTO 23 -200,00 1.000,00")]
    [InlineData("05/11/2026 COMPRA SALDO DE ESTOQUE LTDA -200,00 1.000,00")]
    public void Summary_words_inside_a_description_do_not_drop_the_transaction(string line)
    {
        var result = StatementParser.Parse([line], DocumentKind.BankStatement, Today);

        Assert.Equal(-200.00m, Assert.Single(result.Transactions).Amount);
    }

    [Theory]
    [InlineData("05/11/2026 TOTAL DA FATURA 1.234,56")]
    [InlineData("05/11/2026 Total de saídas - 2.218,50")]
    [InlineData("05/11/2026 TOTAL 1.234,56")]
    [InlineData("05/11/2026 SUBTOTAL 1.234,56")]
    [InlineData("05/11/2026 Saldo do dia 1.234,56")]
    [InlineData("05/11/2026 Limite disponível 5.000,00")]
    [InlineData("05/11/2026 Valor mínimo 120,00")]
    public void Summary_lines_are_dropped(string line)
    {
        var result = StatementParser.Parse([line], DocumentKind.BankStatement, Today);

        Assert.Empty(result.Transactions);
    }
}
