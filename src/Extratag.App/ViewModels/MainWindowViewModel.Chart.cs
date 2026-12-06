using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Extratag.App.Controls;
using Extratag.Core.Reports;

namespace Extratag.App.ViewModels;

// Gráfico de gastos, totais do filtro e o filtro por etiqueta.
public sealed partial class MainWindowViewModel
{
    [ObservableProperty]
    public partial GranularityOption SelectedGranularity { get; set; } = GranularityOption.All[0];

    partial void OnSelectedGranularityChanged(GranularityOption value) => RefreshChart();

    /// <summary>Recolhido, o cartão do gráfico mostra só os totais e a lista ganha a altura.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChartToggleTip))]
    public partial bool IsChartExpanded { get; set; } = true;

    public string ChartToggleTip => IsChartExpanded ? "Recolher o gráfico (a lista fica maior)" : "Mostrar o gráfico";

    [RelayCommand]
    private void ToggleChart() => IsChartExpanded = !IsChartExpanded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChartFilterEmpty), nameof(UntaggedFilterGlyph))]
    public partial bool ChartIncludesUntagged { get; set; }

    public bool IsChartFilterEmpty => !ChartIncludesUntagged && Tags.All(t => !t.IsInChartFilter);

    public string UntaggedFilterGlyph => ChartIncludesUntagged ? "✓ " : "";

    [ObservableProperty]
    public partial IReadOnlyList<ChartPoint> ChartPoints { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TagTotalViewModel> TagTotals { get; private set; } = [];

    [ObservableProperty]
    public partial string TotalExpensesText { get; private set; } = Money.Format(0);

    [ObservableProperty]
    public partial string TotalIncomeText { get; private set; } = Money.Format(0);

    [ObservableProperty]
    public partial string ExpenseCountText { get; private set; } = "0";

    [ObservableProperty]
    public partial string UntaggedText { get; private set; } = "0";

    [ObservableProperty]
    public partial string ChartTitle { get; private set; } = "GASTOS POR MÊS";

    private void ToggleChartFilter(TagViewModel tag)
    {
        tag.IsInChartFilter = !tag.IsInChartFilter;
        OnPropertyChanged(nameof(IsChartFilterEmpty));
        RefreshChart();
    }

    [RelayCommand]
    private void ToggleUntaggedFilter()
    {
        ChartIncludesUntagged = !ChartIncludesUntagged;
        RefreshChart();
    }

    [RelayCommand]
    private void ClearChartFilter()
    {
        foreach (var tag in Tags)
            tag.IsInChartFilter = false;
        ChartIncludesUntagged = false;
        OnPropertyChanged(nameof(IsChartFilterEmpty));
        RefreshChart();
    }

    /// <summary>Recalcula gráfico, totais e contagens. É barato: agregação em memória.</summary>
    private void RefreshChart()
    {
        var filter = new SpendingFilter(
            Tags.Where(t => t.IsInChartFilter).Select(t => t.Id).ToHashSet(),
            ChartIncludesUntagged);
        var transactions = _allRows.Select(r => r.Model).ToList();
        var granularity = SelectedGranularity.Value;

        ChartPoints = [.. SpendingReport.ByPeriod(transactions, filter, granularity).Select(bucket => new ChartPoint(
            SpendingReport.ShortLabel(bucket.Start, granularity),
            (double)bucket.Total,
            Capitalize(SpendingReport.LongLabel(bucket.Start, granularity)),
            $"{Money.Format(bucket.Total)} · {Plural(bucket.Count, "lançamento", "lançamentos")}"))];

        var byTag = SpendingReport.ByTag(transactions, filter, [.. Tags.Select(t => t.Model)]);
        var largest = byTag.Count > 0 ? byTag[0].Total : 0;
        TagTotals = [.. byTag.Select(t => new TagTotalViewModel(
            t.Name,
            t.ColorSlot,
            Money.Format(t.Total),
            Plural(t.Count, "lançamento", "lançamentos"),
            largest == 0 ? 0 : (double)(t.Total / largest)))];

        var expenses = SpendingReport.Expenses(transactions, filter).ToList();
        TotalExpensesText = Money.Format(-expenses.Sum(t => t.Amount));
        TotalIncomeText = Money.Format(SpendingReport.TotalIncome(transactions, filter));
        ExpenseCountText = expenses.Count.ToString("N0", PtBr);
        UntaggedText = transactions.Count(t => t.IsExpense && !t.IsIgnored && t.Tags.Count == 0).ToString("N0", PtBr);
        ChartTitle = granularity switch
        {
            Granularity.Day => "GASTOS POR DIA",
            Granularity.Week => "GASTOS POR SEMANA",
            _ => "GASTOS POR MÊS",
        };

        foreach (var tag in Tags)
            tag.UsageCount = _allRows.Count(row => row.HasTag(tag.Id));
        OnPropertyChanged(nameof(IsChartFilterEmpty));
        UpdateFirstSteps();
    }
}
