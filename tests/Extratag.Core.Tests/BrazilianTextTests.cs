using Extratag.Core.Parsing;

namespace Extratag.Core.Tests;

public class BrazilianTextTests
{
    [Theory]
    [InlineData("COMPRA PADARIA 18,50", 18.50, "")]
    [InlineData("PIX ENVIADO -2.200,00", 2200.00, "-")]
    [InlineData("Pix enviado -R$ 50,00", 50.00, "-")]
    [InlineData("Pix enviado R$ -50,00", 50.00, "-")]
    [InlineData("TED 1.234.567,89 C", 1234567.89, "+")]
    [InlineData("TARIFA 32,90 D", 32.90, "-")]
    [InlineData("TARIFA 32,90-", 32.90, "-")]
    [InlineData("Pagamento em 10 NOV −1.850,00", 1850.00, "-")]
    [InlineData("Estorno +15,00", 15.00, "+")]
    public void FindMoney_reads_value_and_sign(string line, double expected, string sign)
    {
        var token = Assert.Single(BrazilianText.FindMoney(line));

        Assert.Equal((decimal)expected, token.Value);
        Assert.Equal(sign switch { "-" => SignHint.Negative, "+" => SignHint.Positive, _ => SignHint.None }, token.Sign);
    }

    [Theory]
    [InlineData("Juros de 12,50% ao mês")]   // porcentagem não é dinheiro
    [InlineData("Parcela 2/10 da compra")]    // parcela não é dinheiro
    [InlineData("Cartão final 4321")]
    [InlineData("05/12/2026")]
    public void FindMoney_ignores_things_that_are_not_money(string line) =>
        Assert.Empty(BrazilianText.FindMoney(line));

    [Fact]
    public void FindMoney_ignores_values_that_overflow_decimal() =>
        Assert.Empty(BrazilianText.FindMoney("CODIGO 123456789012345678901234567890,00"));

    [Fact]
    public void FindMoney_does_not_read_a_separator_dash_as_minus_sign()
    {
        var token = Assert.Single(BrazilianText.FindMoney("Amazon Marketplace - 89,90"));

        Assert.Equal(SignHint.None, token.Sign);
    }

    [Fact]
    public void FindMoney_returns_value_and_balance_in_order()
    {
        var tokens = BrazilianText.FindMoney("05/11/2026 PIX ENVIADO ALUGUEL -2.200,00 7.650,00");

        Assert.Equal([2200.00m, 7650.00m], tokens.Select(t => t.Value));
    }

    [Theory]
    [InlineData("05/12/2026 PIX", 2026, 12, 5)]
    [InlineData("05/12/26 PIX", 2026, 12, 5)]
    [InlineData("05/12 PIX", 2026, 12, 5)]
    [InlineData("06 DEZ Uber", 2026, 12, 6)]
    [InlineData("6 dez. Uber", 2026, 12, 6)]
    [InlineData("06/DEZ Uber", 2026, 12, 6)]
    [InlineData("03 de março de 2026 Pix", 2026, 3, 3)]
    [InlineData("10 JAN Farmácia", 2027, 1, 10)]
    public void TryParseLeadingDate_reads_brazilian_formats(string line, int year, int month, int day)
    {
        var reference = new DateOnly(2027, 1, 15); // ex.: vencimento de uma fatura

        Assert.True(BrazilianText.TryParseLeadingDate(line, reference, out var date, out _));
        Assert.Equal(new DateOnly(year, month, day), date);
    }

    [Theory]
    [InlineData("10 MARIA SILVA 50,00")] // "MAR" no começo de um nome não é março
    [InlineData("31/02 DATA INVALIDA")]
    [InlineData("PIX 05/12")]
    [InlineData("01/01/0000 ANO ZERO")]
    public void TryParseLeadingDate_rejects_non_dates(string line) =>
        Assert.False(BrazilianText.TryParseLeadingDate(line, new DateOnly(2026, 12, 31), out _, out _));

    [Fact]
    public void FindLatestFullDate_ignores_dates_after_the_ceiling()
    {
        string[] lines = ["Período: 01/11/2026 a 30/11/2026", "Emitido em 5 de dezembro de 2026", "Cartão válido até 01/2031 e 10/10/2031"];

        var latest = BrazilianText.FindLatestFullDate(lines, new DateOnly(2027, 12, 5));

        Assert.Equal(new DateOnly(2026, 12, 5), latest);
    }
}
