using System.Globalization;
using Extratag.Core.Domain;

namespace Extratag.Core.Reports;

public enum Granularity
{
    Day,
    Week,
    Month,
}

/// <summary>Total de gastos de um período (dia, semana ou mês).</summary>
public sealed record SpendingBucket(DateOnly Start, decimal Total, int Count);

/// <summary>Total de gastos de uma etiqueta. <see cref="TagId"/> nulo representa "Sem etiqueta".</summary>
public sealed record TagTotal(int? TagId, string Name, int ColorSlot, decimal Total, int Count);

/// <summary>
/// Quais lançamentos entram no gráfico. Sem nenhuma etiqueta marcada, entram todos.
/// </summary>
public sealed record SpendingFilter(IReadOnlySet<int> TagIds, bool IncludeUntagged)
{
    public static SpendingFilter All { get; } = new(new HashSet<int>(), false);

    public bool IsEmpty => TagIds.Count == 0 && !IncludeUntagged;

    public bool Accepts(Transaction transaction) =>
        IsEmpty
        || (transaction.Tags.Count == 0
            ? IncludeUntagged
            : transaction.Tags.Any(tag => TagIds.Contains(tag.Id)));
}

/// <summary>Agregações que alimentam o gráfico e os totais. Funções puras: fáceis de testar.</summary>
public static class SpendingReport
{
    /// <summary>Limite de barras ao preencher períodos vazios (evita milhares de dias com uma data errada).</summary>
    private const int MaxFilledBuckets = 1000;

    public const string UntaggedName = "Sem etiqueta";

    /// <summary>Gastos que contam: saídas, não ignoradas e aceitas pelo filtro.</summary>
    public static IEnumerable<Transaction> Expenses(IEnumerable<Transaction> transactions, SpendingFilter filter) =>
        transactions.Where(t => t.IsExpense && !t.IsIgnored && filter.Accepts(t));

    public static decimal TotalExpenses(IEnumerable<Transaction> transactions, SpendingFilter filter) =>
        -Expenses(transactions, filter).Sum(t => t.Amount);

    public static decimal TotalIncome(IEnumerable<Transaction> transactions, SpendingFilter filter) =>
        transactions.Where(t => !t.IsExpense && !t.IsIgnored && filter.Accepts(t)).Sum(t => t.Amount);

    /// <summary>
    /// Gastos por período, em ordem cronológica. Períodos sem gasto entram com zero
    /// para o eixo do tempo não pular meses.
    /// </summary>
    public static IReadOnlyList<SpendingBucket> ByPeriod(IEnumerable<Transaction> transactions, SpendingFilter filter, Granularity granularity)
    {
        var groups = Expenses(transactions, filter)
            .GroupBy(t => PeriodStart(t.Date, granularity))
            .ToDictionary(g => g.Key, g => new SpendingBucket(g.Key, -g.Sum(t => t.Amount), g.Count()));

        if (groups.Count == 0)
            return [];

        var first = groups.Keys.Min();
        var last = groups.Keys.Max();
        var buckets = new List<SpendingBucket>();
        for (var period = first; period <= last; period = Next(period, granularity))
        {
            // Uma data absurda (ex.: ano lido errado) geraria milhares de barras vazias;
            // nesse caso mostra só os períodos que têm gasto.
            if (buckets.Count == MaxFilledBuckets)
                return [.. groups.Values.OrderBy(b => b.Start)];

            buckets.Add(groups.GetValueOrDefault(period) ?? new SpendingBucket(period, 0, 0));
        }

        return buckets;
    }

    /// <summary>
    /// Gastos por etiqueta, do maior para o menor. Um lançamento com duas etiquetas conta
    /// nas duas. Com filtro ativo, só aparecem as etiquetas do filtro.
    /// </summary>
    public static IReadOnlyList<TagTotal> ByTag(IEnumerable<Transaction> transactions, SpendingFilter filter, IReadOnlyList<Tag> tags)
    {
        var totals = new Dictionary<int, (decimal Total, int Count)>();

        foreach (var transaction in Expenses(transactions, filter))
        {
            var keys = transaction.Tags.Count == 0
                ? [0]
                : transaction.Tags.Select(t => t.Id).Where(id => filter.IsEmpty || filter.TagIds.Contains(id));

            foreach (var key in keys)
            {
                var current = totals.GetValueOrDefault(key);
                totals[key] = (current.Total - transaction.Amount, current.Count + 1);
            }
        }

        var byId = tags.ToDictionary(t => t.Id);
        return [.. totals.Select(pair => ToTagTotal(pair.Key, pair.Value.Total, pair.Value.Count)).OrderByDescending(t => t.Total)];

        TagTotal ToTagTotal(int key, decimal total, int count) =>
            key == 0 || !byId.TryGetValue(key, out var tag)
                ? new TagTotal(null, UntaggedName, Tag.NeutralColorSlot, total, count)
                : new TagTotal(tag.Id, tag.Name, tag.ColorSlot, total, count);
    }

    public static DateOnly PeriodStart(DateOnly date, Granularity granularity) => granularity switch
    {
        Granularity.Day => date,
        // Semana começando na segunda-feira, como no calendário brasileiro de trabalho.
        Granularity.Week => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
        _ => new DateOnly(date.Year, date.Month, 1),
    };

    private static DateOnly Next(DateOnly period, Granularity granularity) => granularity switch
    {
        Granularity.Day => period.AddDays(1),
        Granularity.Week => period.AddDays(7),
        _ => period.AddMonths(1),
    };

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Rótulo curto do eixo: "05/12", "sem. 01/12", "dez/26".</summary>
    public static string ShortLabel(DateOnly start, Granularity granularity) => granularity switch
    {
        Granularity.Day => start.ToString("dd/MM", PtBr),
        Granularity.Week => start.ToString("dd/MM", PtBr),
        _ => start.ToString("MMM/yy", PtBr).Replace(".", "", StringComparison.Ordinal),
    };

    /// <summary>Título do tooltip: "5 de dezembro de 2026", "semana de 01/12/2026", "dezembro de 2026".</summary>
    public static string LongLabel(DateOnly start, Granularity granularity) => granularity switch
    {
        Granularity.Day => start.ToString("d 'de' MMMM 'de' yyyy", PtBr),
        Granularity.Week => $"semana de {start.ToString("dd/MM/yyyy", PtBr)}",
        _ => start.ToString("MMMM 'de' yyyy", PtBr),
    };
}
