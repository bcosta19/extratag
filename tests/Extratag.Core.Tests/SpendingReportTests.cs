using Extratag.Core.Domain;
using Extratag.Core.Reports;

namespace Extratag.Core.Tests;

public class SpendingReportTests
{
    private static readonly Tag Market = new() { Id = 1, Name = "Mercado", ColorSlot = 0 };
    private static readonly Tag Transport = new() { Id = 2, Name = "Transporte", ColorSlot = 1 };

    private static readonly List<Transaction> Sample =
    [
        Tx("2026-09-03", -100, Market),
        Tx("2026-09-20", -50, Transport),
        Tx("2026-11-02", -30, Market, Transport),
        Tx("2026-11-05", -20),
        Tx("2026-11-05", 6500),                    // entrada: não é gasto
        Tx("2026-11-09", -1800, ignored: true),    // pagamento de fatura ignorado
    ];

    [Fact]
    public void ByPeriod_sums_expenses_per_month_and_fills_empty_months()
    {
        var buckets = SpendingReport.ByPeriod(Sample, SpendingFilter.All, Granularity.Month);

        Assert.Equal(
            [(new DateOnly(2026, 9, 1), 150m), (new DateOnly(2026, 10, 1), 0m), (new DateOnly(2026, 11, 1), 50m)],
            buckets.Select(b => (b.Start, b.Total)));
    }

    [Fact]
    public void Tag_filter_keeps_transactions_with_any_selected_tag()
    {
        var filter = new SpendingFilter(new HashSet<int> { Market.Id }, IncludeUntagged: false);

        Assert.Equal(130m, SpendingReport.TotalExpenses(Sample, filter));
    }

    [Fact]
    public void Untagged_filter_selects_transactions_without_tags()
    {
        var filter = new SpendingFilter(new HashSet<int>(), IncludeUntagged: true);

        Assert.Equal(20m, SpendingReport.TotalExpenses(Sample, filter));
    }

    [Fact]
    public void ByTag_counts_a_transaction_in_each_of_its_tags_and_lists_untagged()
    {
        var totals = SpendingReport.ByTag(Sample, SpendingFilter.All, [Market, Transport]);

        Assert.Equal(
            [("Mercado", 130m), ("Transporte", 80m), (SpendingReport.UntaggedName, 20m)],
            totals.Select(t => (t.Name, t.Total)));
    }

    [Fact]
    public void ByTag_with_filter_shows_only_the_filtered_tags()
    {
        var filter = new SpendingFilter(new HashSet<int> { Transport.Id }, IncludeUntagged: false);

        var totals = SpendingReport.ByTag(Sample, filter, [Market, Transport]);

        Assert.Equal([("Transporte", 80m)], totals.Select(t => (t.Name, t.Total)));
    }

    [Fact]
    public void Week_starts_on_monday()
    {
        // 05/12/2026 é um sábado.
        Assert.Equal(new DateOnly(2026, 11, 30), SpendingReport.PeriodStart(new DateOnly(2026, 12, 5), Granularity.Week));
    }

    [Fact]
    public void Income_ignores_ignored_transactions()
    {
        Assert.Equal(6500m, SpendingReport.TotalIncome(Sample, SpendingFilter.All));
    }

    private static Transaction Tx(string date, decimal amount, params Tag[] tags) => Tx(date, amount, false, tags);

    private static Transaction Tx(string date, decimal amount, bool ignored, params Tag[] tags) => new()
    {
        Date = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture),
        Amount = amount,
        IsIgnored = ignored,
        Tags = [.. tags],
    };
}
