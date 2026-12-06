using Extratag.Core.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Extratag.Core.Persistence;

/// <summary>
/// Acesso ao banco local. Cada operação abre um <see cref="LedgerDbContext"/> curto,
/// que é o uso recomendado do EF Core: o contexto não vive junto com a janela.
/// </summary>
public sealed class LedgerStore
{
    private readonly DbContextOptions<LedgerDbContext> _options;

    public LedgerStore(string databasePath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        DatabasePath = databasePath;
        _options = new DbContextOptionsBuilder<LedgerDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;
    }

    public string DatabasePath { get; }

    /// <summary>
    /// Local padrão do banco: %APPDATA%\Extratag no Windows, ~/.config/Extratag no Linux.
    /// A variável de ambiente EXTRATAG_DB troca o arquivo (útil para demonstração e testes).
    /// </summary>
    public static string DefaultDatabasePath =>
        Environment.GetEnvironmentVariable("EXTRATAG_DB") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Extratag", "extratag.db");

    private LedgerDbContext Open() => new(_options);

    /// <summary>
    /// Apaga o arquivo do banco (usado pelo modo de demonstração, que trabalha num banco
    /// temporário). Antes fecha as conexões que o pool do SQLite mantém abertas, senão o
    /// Windows não deixa apagar.
    /// </summary>
    public void DeleteDatabaseFiles()
    {
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            var path = DatabasePath + suffix;
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    /// <summary>Cria o banco na primeira execução.</summary>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var db = Open();
        await db.Database.EnsureCreatedAsync(ct);
    }

    public async Task<List<Transaction>> LoadTransactionsAsync(CancellationToken ct = default)
    {
        await using var db = Open();
        return await db.Transactions
            .AsNoTracking()
            .Include(t => t.Tags)
            .OrderByDescending(t => t.Date)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);
    }

    public async Task<List<Tag>> LoadTagsAsync(CancellationToken ct = default)
    {
        await using var db = Open();
        return await db.Tags.AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct);
    }

    public async Task<List<TagRule>> LoadRulesAsync(CancellationToken ct = default)
    {
        await using var db = Open();
        return await db.TagRules.AsNoTracking().Include(r => r.Tag).OrderBy(r => r.Pattern).ToListAsync(ct);
    }

    /// <summary>
    /// Cria a etiqueta com a primeira cor livre da paleta, na ordem fixa. A cor de uma
    /// etiqueta nunca muda depois, mesmo que outras sejam apagadas.
    /// </summary>
    public async Task<Tag> CreateTagAsync(string name, CancellationToken ct = default)
    {
        name = name.Trim();
        if (name.Length == 0)
            throw new ArgumentException("O nome da etiqueta não pode ficar vazio.", nameof(name));

        await using var db = Open();
        if (await db.Tags.AnyAsync(t => t.Name == name, ct))
            throw new InvalidOperationException($"Já existe a etiqueta \"{name}\".");

        var usedSlots = await db.Tags.Select(t => t.ColorSlot).ToListAsync(ct);
        var freeSlot = Enumerable.Range(0, Tag.PaletteSize).Where(slot => !usedSlots.Contains(slot)).DefaultIfEmpty(Tag.NeutralColorSlot).First();

        var tag = new Tag { Name = name, ColorSlot = freeSlot };
        db.Tags.Add(tag);
        await db.SaveChangesAsync(ct);
        return tag;
    }

    /// <summary>Apaga a etiqueta; o SQLite remove em cascata os vínculos com lançamentos e as regras dela.</summary>
    public async Task DeleteTagAsync(int tagId, CancellationToken ct = default)
    {
        await using var db = Open();
        await db.Tags.Where(t => t.Id == tagId).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// Desfaz a exclusão de uma etiqueta: ela volta com o mesmo Id, nome e cor, nos mesmos
    /// lançamentos e com as mesmas regras. Lançamentos que não existem mais são pulados.
    /// </summary>
    public async Task RestoreTagAsync(Tag tag, IReadOnlyCollection<int> transactionIds, IReadOnlyList<TagRule> rules, CancellationToken ct = default)
    {
        await using var db = Open();
        var restored = new Tag
        {
            Id = tag.Id,
            Name = tag.Name,
            ColorSlot = tag.ColorSlot,
            Transactions = await db.Transactions.Where(t => transactionIds.Contains(t.Id)).ToListAsync(ct),
        };

        db.Tags.Add(restored);
        db.TagRules.AddRange(rules.Select(r => new TagRule { Id = r.Id, Pattern = r.Pattern, TagId = tag.Id }));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Aplica (ou retira) uma etiqueta de vários lançamentos de uma vez.</summary>
    public async Task SetTagAsync(IReadOnlyCollection<int> transactionIds, int tagId, bool apply, CancellationToken ct = default)
    {
        await using var db = Open();
        var tag = await db.Tags.FindAsync([tagId], ct) ?? throw new InvalidOperationException("Etiqueta não encontrada.");
        var transactions = await db.Transactions
            .Include(t => t.Tags)
            .Where(t => transactionIds.Contains(t.Id))
            .ToListAsync(ct);

        foreach (var transaction in transactions)
        {
            var hasTag = transaction.Tags.Any(t => t.Id == tagId);
            if (apply && !hasTag)
                transaction.Tags.Add(tag);
            else if (!apply && hasTag)
                transaction.Tags.RemoveAll(t => t.Id == tagId);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task SetIgnoredAsync(int transactionId, bool ignored, CancellationToken ct = default)
    {
        await using var db = Open();
        await db.Transactions
            .Where(t => t.Id == transactionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.IsIgnored, ignored), ct);
    }

    /// <summary>Troca o sinal dos valores (corrige entrada lida como saída e vice-versa).</summary>
    public async Task InvertAmountsAsync(IReadOnlyCollection<int> transactionIds, CancellationToken ct = default)
    {
        await using var db = Open();
        var transactions = await db.Transactions.Where(t => transactionIds.Contains(t.Id)).ToListAsync(ct);
        foreach (var transaction in transactions)
            transaction.Amount = -transaction.Amount;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Devolve ao banco lançamentos excluídos, com o mesmo Id e as mesmas etiquetas (o
    /// "Desfazer" da exclusão). Pula os que voltaram por outro caminho, como uma reimportação
    /// do mesmo PDF, e etiquetas que deixaram de existir. Retorna os Ids restaurados.
    /// </summary>
    public async Task<List<int>> RestoreTransactionsAsync(IReadOnlyList<Transaction> deleted, CancellationToken ct = default)
    {
        await using var db = Open();

        var fingerprints = deleted.Select(t => t.Fingerprint).ToList();
        var existing = (await db.Transactions
                .Where(t => fingerprints.Contains(t.Fingerprint))
                .Select(t => t.Fingerprint)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        var tagIds = deleted.SelectMany(t => t.Tags).Select(t => t.Id).Distinct().ToList();
        var tags = await db.Tags.Where(t => tagIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);

        // Cópias novas: os objetos originais continuam sendo usados pela interface e não
        // podem passar a ser rastreados por este contexto.
        var copies = deleted
            .Where(t => !existing.Contains(t.Fingerprint))
            .Select(t => new Transaction
            {
                Id = t.Id,
                Date = t.Date,
                Description = t.Description,
                Amount = t.Amount,
                SourceKind = t.SourceKind,
                SourceFile = t.SourceFile,
                IsIgnored = t.IsIgnored,
                Fingerprint = t.Fingerprint,
                ImportedAt = t.ImportedAt,
                Tags = [.. t.Tags.Where(tag => tags.ContainsKey(tag.Id)).Select(tag => tags[tag.Id])],
            })
            .ToList();

        db.Transactions.AddRange(copies);
        await db.SaveChangesAsync(ct);
        return [.. copies.Select(c => c.Id)];
    }

    public async Task DeleteTransactionsAsync(IReadOnlyCollection<int> transactionIds, CancellationToken ct = default)
    {
        await using var db = Open();
        await db.Transactions.Where(t => transactionIds.Contains(t.Id)).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// Grava os lançamentos que ainda não existem (pela <see cref="Transaction.Fingerprint"/>)
    /// e devolve só os que entraram. As etiquetas em <see cref="Transaction.Tags"/> são
    /// referências por Id (vindas das regras) e não são criadas de novo.
    /// </summary>
    public async Task<List<Transaction>> AddTransactionsAsync(IReadOnlyList<Transaction> candidates, CancellationToken ct = default)
    {
        await using var db = Open();

        var fingerprints = candidates.Select(c => c.Fingerprint).ToList();
        var existing = (await db.Transactions
                .Where(t => fingerprints.Contains(t.Fingerprint))
                .Select(t => t.Fingerprint)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        var fresh = candidates.Where(c => !existing.Contains(c.Fingerprint)).ToList();
        if (fresh.Count == 0)
            return fresh;

        var tagIds = fresh.SelectMany(t => t.Tags).Select(t => t.Id).Distinct().ToList();
        var tags = await db.Tags.Where(t => tagIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        foreach (var transaction in fresh)
            transaction.Tags = [.. transaction.Tags.Where(t => tags.ContainsKey(t.Id)).Select(t => tags[t.Id])];

        db.Transactions.AddRange(fresh);
        await db.SaveChangesAsync(ct);
        return fresh;
    }

    /// <summary>
    /// Salva a regra e já aplica a etiqueta aos lançamentos existentes que casam com ela.
    /// Devolve os Ids dos lançamentos que ganharam a etiqueta.
    /// </summary>
    public async Task<(TagRule Rule, List<int> TaggedIds)> AddRuleAsync(string pattern, int tagId, CancellationToken ct = default)
    {
        await using var db = Open();
        var tag = await db.Tags.FindAsync([tagId], ct) ?? throw new InvalidOperationException("Etiqueta não encontrada.");

        var rule = await db.TagRules.FirstOrDefaultAsync(r => r.Pattern == pattern && r.TagId == tagId, ct);
        if (rule is null)
        {
            rule = new TagRule { Pattern = pattern, TagId = tagId, Tag = tag };
            db.TagRules.Add(rule);
        }

        // A comparação normaliza a descrição em C#, então o filtro roda em memória.
        // Para um histórico pessoal (milhares de linhas) isso é instantâneo.
        var candidates = await db.Transactions.Include(t => t.Tags).ToListAsync(ct);
        var tagged = new List<int>();
        foreach (var transaction in candidates.Where(t => rule.Matches(t.Description) && t.Tags.All(x => x.Id != tagId)))
        {
            transaction.Tags.Add(tag);
            tagged.Add(transaction.Id);
        }

        await db.SaveChangesAsync(ct);
        return (rule, tagged);
    }

    public async Task DeleteRuleAsync(int ruleId, CancellationToken ct = default)
    {
        await using var db = Open();
        await db.TagRules.Where(r => r.Id == ruleId).ExecuteDeleteAsync(ct);
    }
}
