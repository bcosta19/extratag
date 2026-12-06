using System.Globalization;

namespace Extratag.SampleData;

/// <summary>
/// Gera extratos e faturas fictícios, em três layouts diferentes, para demonstrar o
/// app e testar o parser sem usar documentos bancários reais. Os valores são
/// pseudoaleatórios com semente fixa: o mesmo mês sempre gera o mesmo PDF.
/// </summary>
public static class SamplePdfFactory
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly (string Description, decimal Min, decimal Max)[] CardMerchants =
    [
        ("99 *Pop", 9, 35),
        ("iFood *Restaurante Sabor Caseiro", 32, 95),
        ("Padaria Pão Quente", 8, 30),
        ("Farmácia São João", 18, 120),
        ("Posto Ipiranga Centro", 120, 260),
        ("Amazon Marketplace", 40, 310),
        ("Livraria Leitura", 35, 140),
        ("Cinema Cinépolis", 28, 70),
        ("Hortifruti Natural da Terra", 45, 130),
    ];

    private static readonly (string Description, decimal Amount)[] Subscriptions =
    [
        ("Netflix.com", 55.90m),
        ("Spotify Premium", 21.90m),
        ("Academia Corpo em Forma", 109.90m),
    ];

    /// <summary>Conjunto de demonstração: três extratos e três faturas, de setembro a novembro.</summary>
    public static IReadOnlyList<(string FileName, byte[] Content)> DemoSet(int year = 2026) =>
    [
        ("extrato-2026-09.pdf", BankStatement(year, 9)),
        ("extrato-2026-10-agrupado.pdf", GroupedStatement(year, 10)),
        ("extrato-2026-11.pdf", BankStatement(year, 11)),
        ("fatura-2026-09.pdf", CreditCardBill(year, 9)),
        ("fatura-2026-10.pdf", CreditCardBill(year, 10)),
        ("fatura-2026-11.pdf", CreditCardBill(year, 11)),
    ];

    /// <summary>
    /// Fatura de cartão com datas no formato "06 NOV" (sem ano), compras sem sinal e o
    /// crédito do pagamento anterior com sinal negativo. Fecha no dia 5 do mês seguinte.
    /// </summary>
    public static byte[] CreditCardBill(int year, int month)
    {
        var random = new Random(year * 100 + month);
        var opening = new DateOnly(year, month, 6);
        var closing = opening.AddMonths(1).AddDays(-1);
        var due = closing.AddDays(10);

        var purchases = new List<(DateOnly Date, string Description, decimal Amount)>();
        foreach (var (description, amount) in Subscriptions)
            purchases.Add((opening.AddDays(random.Next(0, 25)), description, amount));
        // Rotina fixa: mercado toda semana e algumas corridas de Uber; o resto é aleatório.
        for (var week = 0; week < 4; week++)
            purchases.Add((opening.AddDays((week * 7) + random.Next(0, 3)), "Supermercado Bom Preço", Money(random, 160, 380)));
        for (var i = 0; i < 4; i++)
            purchases.Add((opening.AddDays(random.Next(0, 30)), "Uber *Trip", Money(random, 12, 48)));
        for (var i = 0; i < 12; i++)
        {
            var (description, min, max) = CardMerchants[random.Next(CardMerchants.Length)];
            purchases.Add((opening.AddDays(random.Next(0, 30)), description, Money(random, min, max)));
        }

        purchases.Add((opening.AddDays(14), $"Loja de Eletrônicos - Parcela {month - 7}/6", 249.90m));
        purchases.Add((opening.AddDays(9), "Steam Purchase USD 19,99", 109.35m));
        purchases.Add((opening.AddDays(9), "IOF compra internacional", 3.83m));
        purchases.Sort((a, b) => a.Date.CompareTo(b.Date));

        var total = purchases.Sum(p => p.Amount);
        using var sheet = new PdfSheet();
        sheet.Title("Banco Exemplo")
            .Text("Fatura do cartão de crédito  •  final 4321")
            .Text($"Vencimento: {due:dd/MM/yyyy}        Total da fatura: R$ {Format(total)}")
            .Text($"Período: {opening:dd/MM/yyyy} a {closing:dd/MM/yyyy}        Limite total: R$ 8.000,00")
            .Text($"Pagamento mínimo: R$ {Format(Math.Round(total * 0.15m, 2))}")
            .Gap()
            .Row([(40, "Data"), (95, "Descrição")], [(540, "Valor (R$)")], bold: true);

        var paymentDate = opening.AddDays(4);
        sheet.Row([(40, ShortDate(paymentDate)), (95, $"Pagamento em {ShortDate(paymentDate)}")], [(540, "-" + Format(Money(random, 1500, 2600)))]);
        foreach (var (date, description, amount) in purchases)
            sheet.Row([(40, ShortDate(date)), (95, description)], [(540, Format(amount))]);

        return sheet
            .Gap()
            .Row([(95, "Total da fatura")], [(540, Format(total))], bold: true)
            .Gap()
            .Text("Documento fictício gerado para demonstração do Extratag.")
            .Build();
    }

    /// <summary>
    /// Extrato com data completa em todas as linhas, valor com sinal e uma coluna de saldo
    /// à direita (o parser precisa ignorar o saldo).
    /// </summary>
    public static byte[] BankStatement(int year, int month)
    {
        var random = new Random(year * 1000 + month);
        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1).AddDays(-1);

        var entries = new List<(DateOnly Date, string Description, decimal Amount)>
        {
            (start.AddDays(2), "PIX RECEBIDO MARIA SILVA", Money(random, 80, 200)),
            (start.AddDays(4), "SALARIO EMPRESA XYZ LTDA", 6500.00m),
            (start.AddDays(4), "PIX ENVIADO ALUGUEL JOAO SOUZA", -2200.00m),
            (start.AddDays(9), "PAGAMENTO FATURA CARTAO", -Money(random, 1500, 2600)),
            (start.AddDays(9), "CONTA DE LUZ ENERGIA SUL", -Money(random, 140, 230)),
            (start.AddDays(11), "CONTA DE AGUA SANEAMENTO", -Money(random, 70, 110)),
            (start.AddDays(14), "INTERNET FIBRA VELOZ", -99.90m),
            (start.AddDays(14), "TARIFA PACOTE SERVICOS", -32.90m),
            (start.AddDays(19), "RENDIMENTO POUPANCA", Money(random, 8, 20)),
            (start.AddDays(21), "PIX ENVIADO CONDOMINIO RESIDENCIAL", -Money(random, 480, 520)),
        };

        for (var i = 0; i < 5; i++)
            entries.Add((start.AddDays(random.Next(0, end.Day)), "COMPRA DEBITO PADARIA PAO QUENTE", -Money(random, 6, 25)));
        entries.Sort((a, b) => a.Date.CompareTo(b.Date));

        var balance = Money(random, 2500, 4000);
        using var sheet = new PdfSheet();
        sheet.Title("BANCO EXEMPLO S.A.")
            .Text("Extrato de conta corrente")
            .Text("Agência 0001    Conta corrente 12345-6")
            .Text($"Período: {start:dd/MM/yyyy} a {end:dd/MM/yyyy}")
            .Gap()
            .Row([(40, "Data"), (105, "Lançamento")], [(450, "Valor (R$)"), (540, "Saldo (R$)")], bold: true)
            .Row([(40, $"{start:dd/MM/yyyy}"), (105, "SALDO ANTERIOR")], [(540, Format(balance))]);

        foreach (var (date, description, amount) in entries)
        {
            balance += amount;
            sheet.Row([(40, $"{date:dd/MM/yyyy}"), (105, description)], [(450, Format(amount)), (540, Format(balance))]);
        }

        return sheet
            .Row([(40, $"{end:dd/MM/yyyy}"), (105, "SALDO FINAL")], [(540, Format(balance))], bold: true)
            .Gap()
            .Text("Documento fictício gerado para demonstração do Extratag.")
            .Build();
    }

    /// <summary>
    /// Extrato "agrupado por dia", como nos bancos digitais: uma linha com a data e o total
    /// do dia, e os lançamentos embaixo, sem data e sem sinal.
    /// </summary>
    public static byte[] GroupedStatement(int year, int month)
    {
        var random = new Random(year * 10000 + month);
        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1).AddDays(-1);

        var days = new SortedDictionary<DateOnly, List<(string Description, decimal Amount)>>
        {
            [start.AddDays(2)] = [("Transferência recebida pelo Pix  Maria Silva", Money(random, 80, 200))],
            [start.AddDays(4)] =
            [
                ("Transferência recebida  Empresa XYZ Ltda - Salário", 6500.00m),
                ("Transferência enviada pelo Pix  João Souza - Aluguel", -2200.00m),
            ],
            [start.AddDays(9)] =
            [
                ("Pagamento de fatura", -Money(random, 1500, 2600)),
                ("Pagamento de boleto  Energia Sul", -Money(random, 140, 230)),
            ],
            [start.AddDays(14)] = [("Pagamento de boleto  Internet Fibra Veloz", -99.90m)],
            [start.AddDays(21)] = [("Transferência enviada pelo Pix  Condomínio Residencial", -Money(random, 480, 520))],
        };

        for (var i = 0; i < 5; i++)
        {
            var day = start.AddDays(random.Next(0, end.Day));
            if (!days.TryGetValue(day, out var list))
                days[day] = list = [];
            list.Add(("Compra no débito  Padaria Pão Quente", -Money(random, 6, 25)));
        }

        using var sheet = new PdfSheet();
        sheet.Title("Banco Exemplo")
            .Text("Extrato da conta  •  Agência 0001  Conta 98765-4")
            .Text($"Período: {start:dd/MM/yyyy} a {end:dd/MM/yyyy}")
            .Text($"Saldo inicial R$ {Format(Money(random, 2500, 4000))}")
            .Gap();

        foreach (var (day, items) in days)
        {
            var label = day.ToString("dd MMM yyyy", PtBr).Replace(".", "", StringComparison.Ordinal).ToUpperInvariant();
            var outflow = items.Where(i => i.Amount < 0).Sum(i => -i.Amount);
            var inflow = items.Where(i => i.Amount > 0).Sum(i => i.Amount);
            if (inflow > 0)
                sheet.Row([(40, label), (150, "Total de entradas")], [(540, "+ " + Format(inflow))], bold: true);
            if (outflow > 0)
                sheet.Row([(40, label), (150, "Total de saídas")], [(540, "- " + Format(outflow))], bold: true);

            // Os lançamentos aparecem sem sinal: o grupo (entradas/saídas) é que diz a direção.
            foreach (var (description, amount) in items)
                sheet.Row([(55, description)], [(540, Format(Math.Abs(amount)))]);
            sheet.Gap();
        }

        return sheet
            .Text($"Saldo final do período R$ {Format(Money(random, 3000, 5000))}", bold: true)
            .Gap()
            .Text("Documento fictício gerado para demonstração do Extratag.")
            .Build();
    }

    private static decimal Money(Random random, decimal min, decimal max) =>
        Math.Round(min + (decimal)random.NextDouble() * (max - min), 2);

    private static string Format(decimal value) => value.ToString("#,##0.00", PtBr);

    private static string ShortDate(DateOnly date) =>
        date.ToString("dd MMM", PtBr).Replace(".", "", StringComparison.Ordinal).ToUpperInvariant();
}
