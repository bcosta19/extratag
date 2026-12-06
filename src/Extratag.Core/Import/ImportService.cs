using Extratag.Core.Domain;
using Extratag.Core.Parsing;
using Extratag.Core.Persistence;
using UglyToad.PdfPig.Exceptions;

namespace Extratag.Core.Import;

/// <summary>Resultado da importação de um arquivo.</summary>
public sealed record ImportFileResult(
    string FilePath,
    DocumentKind Kind,
    int Found,
    IReadOnlyList<Transaction> Inserted,
    string? Error = null,
    bool NeedsPassword = false)
{
    public string FileName => Path.GetFileName(FilePath);

    public int Duplicates => Found - Inserted.Count;

    public bool Succeeded => Error is null;

    public static ImportFileResult Failed(string path, string error, bool needsPassword = false) =>
        new(path, DocumentKind.Auto, 0, [], error, needsPassword);
}

/// <summary>Junta as peças da importação: lê o PDF, separa os lançamentos, aplica as regras e grava.</summary>
public sealed class ImportService(LedgerStore store, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<ImportFileResult> ImportAsync(
        string path,
        DocumentKind kind,
        string? password,
        IReadOnlyList<TagRule> rules,
        CancellationToken ct = default)
    {
        IReadOnlyList<string> lines;
        try
        {
            // Ler PDF usa CPU; Task.Run tira esse trabalho da thread da interface.
            lines = await Task.Run(() => PdfTextExtractor.ExtractLines(path, password), ct);
        }
        catch (PdfDocumentEncryptedException)
        {
            var message = string.IsNullOrEmpty(password)
                ? "PDF protegido por senha."
                : "A senha informada não abriu o PDF.";
            return ImportFileResult.Failed(path, message, needsPassword: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ImportFileResult.Failed(path, $"Não consegui ler o PDF: {ex.Message}");
        }

        var now = _clock.GetLocalNow();
        var parsed = StatementParser.Parse(lines, kind, DateOnly.FromDateTime(now.DateTime));
        if (parsed.Transactions.Count == 0)
            return ImportFileResult.Failed(path, "Nenhum lançamento reconhecido. O PDF pode ser uma imagem escaneada (sem texto).");

        var fingerprint = new TransactionFingerprint(lines);
        var fileName = Path.GetFileName(path);
        var candidates = parsed.Transactions.Select(p => new Transaction
        {
            Date = p.Date,
            Description = p.Description,
            Amount = p.Amount,
            SourceKind = parsed.Kind,
            SourceFile = fileName,
            IsIgnored = p.SuggestIgnore,
            ImportedAt = now.UtcDateTime,
            Fingerprint = fingerprint.Next(parsed.Kind, p.Date, p.Description, p.Amount),
            Tags = [.. rules.Where(r => r.Matches(p.Description)).Select(r => r.TagId).Distinct().Select(id => new Tag { Id = id })],
        }).ToList();

        var inserted = await store.AddTransactionsAsync(candidates, ct);
        return new ImportFileResult(path, parsed.Kind, candidates.Count, inserted);
    }
}
