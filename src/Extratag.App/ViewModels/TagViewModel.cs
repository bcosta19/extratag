using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Extratag.Core.Domain;

namespace Extratag.App.ViewModels;

/// <summary>Situação de uma etiqueta em relação aos lançamentos selecionados.</summary>
public enum TagSelectionState
{
    None,
    Some,
    All,
}

/// <summary>
/// Uma etiqueta na tela. As ações (aplicar, excluir, filtrar) são delegadas ao
/// <see cref="MainWindowViewModel"/>, que conhece a seleção e o banco; assim o XAML
/// dentro de um DataTemplate só precisa enxergar o próprio item.
/// </summary>
public sealed partial class TagViewModel : ObservableObject
{
    private readonly Func<TagViewModel, Task> _toggleOnSelection;
    private readonly Func<TagViewModel, Task> _delete;
    private readonly Action<TagViewModel> _toggleChartFilter;

    public TagViewModel(Tag model, Func<TagViewModel, Task> toggleOnSelection, Func<TagViewModel, Task> delete, Action<TagViewModel> toggleChartFilter)
    {
        Model = model;
        _toggleOnSelection = toggleOnSelection;
        _delete = delete;
        _toggleChartFilter = toggleChartFilter;
    }

    public Tag Model { get; }

    public int Id => Model.Id;

    public string Name => Model.Name;

    public int ColorSlot => Model.ColorSlot;

    /// <summary>Posição na lista (0, 1, 2...), usada no atalho Alt+1…9.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortcutHint))]
    public partial int Position { get; set; }

    public string ShortcutHint => Position < 9 ? $"Alt+{Position + 1}" : "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnAllSelected), nameof(IsOnSomeSelected), nameof(StateGlyph))]
    public partial TagSelectionState SelectionState { get; set; }

    public bool IsOnAllSelected => SelectionState == TagSelectionState.All;

    public bool IsOnSomeSelected => SelectionState == TagSelectionState.Some;

    /// <summary>Marca visível além da cor: ✓ em todos, – em parte.</summary>
    public string StateGlyph => SelectionState switch
    {
        TagSelectionState.All => "✓ ",
        TagSelectionState.Some => "– ",
        _ => "",
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilterGlyph))]
    public partial bool IsInChartFilter { get; set; }

    public string FilterGlyph => IsInChartFilter ? "✓ " : "";

    [ObservableProperty]
    public partial int UsageCount { get; set; }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ToggleOnSelectionAsync() => _toggleOnSelection(this);

    [RelayCommand]
    private Task DeleteAsync() => _delete(this);

    [RelayCommand]
    private void ToggleChartFilter() => _toggleChartFilter(this);

    public override string ToString() => Name;
}
