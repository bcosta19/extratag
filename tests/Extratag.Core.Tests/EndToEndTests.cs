using Extratag.Core.Domain;
using Extratag.Core.Import;
using Extratag.Core.Parsing;
using Extratag.Core.Persistence;
using Extratag.SampleData;
using Microsoft.Data.Sqlite;

namespace Extratag.Core.Tests;

/// <summary>Do PDF ao banco: usa os PDFs fictícios do gerador de exemplos.</summary>
public sealed class EndToEndTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 5);
    private readonly string _directory = Directory.CreateTempSubdirectory("extratag-tests-").FullName;

    public void Dispose()
    {
        // O pool do SQLite mantém o arquivo aberto depois do Dispose; no Windows isso impede apagar a pasta.
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Card_bill_pdf_is_extracted_and_parsed()
    {
        var lines = PdfTextExtractor.ExtractLines(SamplePdfFactory.CreditCardBill(2026, 11));

        var result = StatementParser.Parse(lines, DocumentKind.Auto, Today);

        Assert.Equal(DocumentKind.CreditCardBill, result.Kind);
        // 3 assinaturas + 4 mercados + 4 Uber + 12 compras + parcela + Steam + IOF + o crédito do pagamento anterior
        Assert.Equal(27, result.Transactions.Count);
        Assert.Single(result.Transactions, t => t.SuggestIgnore && t.Amount > 0);
        Assert.Contains(result.Transactions, t => t.Description == "Steam Purchase USD" && t.Amount == -109.35m);
        Assert.All(result.Transactions, t => Assert.InRange(t.Date, new DateOnly(2026, 11, 6), new DateOnly(2026, 12, 5)));
    }

    [Fact]
    public void Statement_pdf_ignores_the_balance_column()
    {
        var lines = PdfTextExtractor.ExtractLines(SamplePdfFactory.BankStatement(2026, 11));

        var result = StatementParser.Parse(lines, DocumentKind.Auto, Today);

        Assert.Equal(DocumentKind.BankStatement, result.Kind);
        Assert.Equal(15, result.Transactions.Count);
        Assert.Contains(result.Transactions, t => t.Description == "SALARIO EMPRESA XYZ LTDA" && t.Amount == 6500m);
        Assert.Contains(result.Transactions, t => t.Description == "PIX ENVIADO ALUGUEL JOAO SOUZA" && t.Amount == -2200m);
    }

    [Fact]
    public void Grouped_statement_pdf_reads_unsigned_lines_by_group()
    {
        var lines = PdfTextExtractor.ExtractLines(SamplePdfFactory.GroupedStatement(2026, 10));

        var result = StatementParser.Parse(lines, DocumentKind.Auto, Today);

        Assert.Equal(DocumentKind.BankStatement, result.Kind);
        Assert.Equal(12, result.Transactions.Count);
        Assert.Contains(result.Transactions, t => t.Description.EndsWith("Salario", StringComparison.Ordinal) && t.Amount == 6500m);
        Assert.Contains(result.Transactions, t => t.Description == "Pagamento de fatura" && t.Amount < 0 && t.SuggestIgnore);
        Assert.All(result.Transactions, t => Assert.Equal(10, t.Date.Month));
    }

    [Fact]
    public async Task Importing_the_same_pdf_twice_does_not_duplicate()
    {
        var (store, import) = await CreateStoreAsync();
        var pdf = WriteSample("fatura.pdf", SamplePdfFactory.CreditCardBill(2026, 10));

        var first = await import.ImportAsync(pdf, DocumentKind.Auto, null, [], TestContext.Current.CancellationToken);
        var second = await import.ImportAsync(pdf, DocumentKind.Auto, null, [], TestContext.Current.CancellationToken);

        Assert.True(first.Succeeded);
        Assert.Equal(first.Found, first.Inserted.Count);
        Assert.Empty(second.Inserted);
        Assert.Equal(first.Found, second.Duplicates);
        Assert.Equal(first.Found, (await store.LoadTransactionsAsync(TestContext.Current.CancellationToken)).Count);
    }

    [Fact]
    public void Same_transaction_in_different_documents_is_not_a_duplicate()
    {
        var date = new DateOnly(2026, 11, 5);
        var checking = new TransactionFingerprint(["Extrato conta 1111-1", "05/11/2026 PIX ENVIADO MARIA -50,00"]);
        var savings = new TransactionFingerprint(["Extrato conta 2222-2", "05/11/2026 PIX ENVIADO MARIA -50,00"]);
        var checkingAgain = new TransactionFingerprint(["Extrato conta 1111-1", "05/11/2026 PIX ENVIADO MARIA -50,00"]);

        var key = checking.Next(DocumentKind.BankStatement, date, "PIX ENVIADO MARIA", -50m);

        Assert.NotEqual(key, savings.Next(DocumentKind.BankStatement, date, "PIX ENVIADO MARIA", -50m));
        Assert.Equal(key, checkingAgain.Next(DocumentKind.BankStatement, date, "PIX ENVIADO MARIA", -50m));
    }

    [Fact]
    public async Task Rules_tag_existing_transactions_and_future_imports()
    {
        var ct = TestContext.Current.CancellationToken;
        var (store, import) = await CreateStoreAsync();
        await import.ImportAsync(WriteSample("set.pdf", SamplePdfFactory.CreditCardBill(2026, 9)), DocumentKind.Auto, null, [], ct);
        var transport = await store.CreateTagAsync("Assinaturas", ct);

        var (_, tagged) = await store.AddRuleAsync("NETFLIX", transport.Id, ct);
        var rules = await store.LoadRulesAsync(ct);
        var october = await import.ImportAsync(WriteSample("out.pdf", SamplePdfFactory.CreditCardBill(2026, 10)), DocumentKind.Auto, null, rules, ct);

        var all = await store.LoadTransactionsAsync(ct);
        Assert.NotEmpty(tagged);
        Assert.Contains(october.Inserted, t => t.Tags.Any(x => x.Id == transport.Id));
        Assert.All(all.Where(t => t.Description == "Netflix.com"), t => Assert.Contains(t.Tags, x => x.Id == transport.Id));
    }

    [Fact]
    public async Task Tags_get_palette_colors_in_order_and_deleting_cascades()
    {
        var ct = TestContext.Current.CancellationToken;
        var (store, import) = await CreateStoreAsync();
        var result = await import.ImportAsync(WriteSample("nov.pdf", SamplePdfFactory.BankStatement(2026, 11)), DocumentKind.Auto, null, [], ct);
        var market = await store.CreateTagAsync("Mercado", ct);
        var home = await store.CreateTagAsync("Casa", ct);
        await store.SetTagAsync([.. result.Inserted.Select(t => t.Id)], market.Id, apply: true, ct);
        await store.AddRuleAsync("PADARIA", market.Id, ct);

        await store.DeleteTagAsync(market.Id, ct);

        Assert.Equal((0, 1), (market.ColorSlot, home.ColorSlot));
        Assert.All(await store.LoadTransactionsAsync(ct), t => Assert.Empty(t.Tags));
        Assert.Empty(await store.LoadRulesAsync(ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CreateTagAsync("casa", ct));
    }

    [Fact]
    public async Task Deleted_transactions_come_back_with_the_same_ids_and_tags()
    {
        var ct = TestContext.Current.CancellationToken;
        var (store, import) = await CreateStoreAsync();
        await import.ImportAsync(WriteSample("nov.pdf", SamplePdfFactory.BankStatement(2026, 11)), DocumentKind.Auto, null, [], ct);
        var home = await store.CreateTagAsync("Casa", ct);
        await store.AddRuleAsync("ALUGUEL", home.Id, ct);
        var deleted = (await store.LoadTransactionsAsync(ct)).Where(t => t.Description.Contains("ALUGUEL", StringComparison.Ordinal)).ToList();

        await store.DeleteTransactionsAsync([.. deleted.Select(t => t.Id)], ct);
        var restored = await store.RestoreTransactionsAsync(deleted, ct);
        var again = await store.RestoreTransactionsAsync(deleted, ct);

        var all = await store.LoadTransactionsAsync(ct);
        Assert.Equal(deleted.Select(t => t.Id).Order(), restored.Order());
        Assert.Empty(again); // já estavam de volta: nada duplicado
        Assert.All(all.Where(t => restored.Contains(t.Id)), t => Assert.Equal([home.Id], t.Tags.Select(x => x.Id)));
    }

    [Fact]
    public async Task Deleted_tag_comes_back_with_its_color_links_and_rules()
    {
        var ct = TestContext.Current.CancellationToken;
        var (store, import) = await CreateStoreAsync();
        await import.ImportAsync(WriteSample("nov.pdf", SamplePdfFactory.BankStatement(2026, 11)), DocumentKind.Auto, null, [], ct);
        await store.CreateTagAsync("Mercado", ct);
        var home = await store.CreateTagAsync("Casa", ct);
        var (rule, taggedIds) = await store.AddRuleAsync("ALUGUEL", home.Id, ct);

        await store.DeleteTagAsync(home.Id, ct);
        await store.RestoreTagAsync(home, taggedIds, [rule], ct);

        var tag = Assert.Single(await store.LoadTagsAsync(ct), t => t.Name == "Casa");
        Assert.Equal((home.Id, home.ColorSlot), (tag.Id, tag.ColorSlot));
        Assert.Equal(rule.Id, Assert.Single(await store.LoadRulesAsync(ct)).Id);
        var tagged = (await store.LoadTransactionsAsync(ct)).Where(t => t.Tags.Any(x => x.Id == home.Id)).Select(t => t.Id);
        Assert.Equal(taggedIds.Order(), tagged.Order());
    }

    [Fact]
    public async Task Demo_database_files_can_be_deleted_after_use()
    {
        var (store, import) = await CreateStoreAsync();
        await import.ImportAsync(WriteSample("nov.pdf", SamplePdfFactory.BankStatement(2026, 11)), DocumentKind.Auto, null, [], TestContext.Current.CancellationToken);

        store.DeleteDatabaseFiles();

        Assert.False(File.Exists(store.DatabasePath));
    }

    [Fact]
    public async Task Unreadable_file_returns_an_error_instead_of_throwing()
    {
        var (_, import) = await CreateStoreAsync();
        var path = WriteSample("quebrado.pdf", "isto não é um PDF"u8.ToArray());

        var result = await import.ImportAsync(path, DocumentKind.Auto, null, [], TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Error);
    }

    private async Task<(LedgerStore Store, ImportService Import)> CreateStoreAsync()
    {
        var store = new LedgerStore(Path.Combine(_directory, $"{Guid.NewGuid():N}.db"));
        await store.InitializeAsync(TestContext.Current.CancellationToken);
        return (store, new ImportService(store, new FixedClock(Today)));
    }

    private string WriteSample(string name, byte[] content)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private sealed class FixedClock(DateOnly today) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(today.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
    }
}
