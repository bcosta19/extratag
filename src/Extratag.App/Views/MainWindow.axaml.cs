using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Extratag.App.ViewModels;

namespace Extratag.App.Views;

public partial class MainWindow : Window
{
    private const int ChartRow = 3;
    private GridLength _expandedChartHeight = new(360);
    private MainWindowViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        // Arrastar e soltar PDFs em qualquer ponto da janela importa os arquivos.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        // Túnel: a janela vê a tecla antes da lista, que trataria o Enter como "selecionar".
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    // ── Gráfico recolhível ───────────────────────────────────────────────

    // Altura de linha de Grid não aceita binding (RowDefinition não recebe DataContext),
    // então a janela acompanha a propriedade do ViewModel e ajusta a linha aqui.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = DataContext as MainWindowViewModel;
        if (_viewModel is not null)
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainWindowViewModel.IsChartExpanded) || _viewModel is null)
            return;

        var row = RootGrid.RowDefinitions[ChartRow];
        if (_viewModel.IsChartExpanded)
        {
            row.Height = _expandedChartHeight;
        }
        else
        {
            // Guarda a altura que a pessoa escolheu arrastando o divisor, para voltar a ela.
            _expandedChartHeight = new GridLength(row.ActualHeight > 0 ? row.ActualHeight : 360);
            row.Height = GridLength.Auto;
        }
    }

    // ── Teclado ──────────────────────────────────────────────────────────

    /// <summary>Atalhos que dependem de onde está o foco.</summary>
    /// <remarks>
    /// Enter e Delete só valem com o foco na lista ou em lugar nenhum. Em lugar nenhum
    /// porque, no modo fila, a linha resolvida sai da lista e leva o foco junto, e a próxima
    /// tecla ainda precisa funcionar. Nos outros controles essas teclas já têm dono (criar
    /// etiqueta, apagar texto). Esc e Ctrl+Z valem em qualquer lugar menos nas caixas de texto,
    /// que usam essas teclas para elas mesmas.
    /// </remarks>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel)
            return;

        if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Z && e.KeyModifiers == KeyModifiers.Control && e.Source is not TextBox)
        {
            e.Handled = Run(viewModel.UndoCommand);
            return;
        }

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && e.Source is not TextBox)
        {
            e.Handled = Run(viewModel.ClearSelectionCommand);
            return;
        }

        if (e.KeyModifiers != KeyModifiers.None || !IsListOrNothingFocused(e.Source))
            return;

        e.Handled = e.Key switch
        {
            Key.Enter => Run(viewModel.AcceptSelectedSuggestionsCommand),
            Key.Delete => Run(viewModel.DeleteSelectedCommand),
            _ => false,
        };
    }

    private static bool Run(System.Windows.Input.ICommand command)
    {
        if (!command.CanExecute(null))
            return false;
        command.Execute(null);
        return true;
    }

    private bool IsListOrNothingFocused(object? source) =>
        source == this || (source is Visual visual && (visual == TransactionList || TransactionList.IsVisualAncestorOf(visual)));

    // ── Arrastar e soltar ────────────────────────────────────────────────

    private static void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = PdfPaths(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var paths = PdfPaths(e);
        if (paths.Count > 0 && DataContext is MainWindowViewModel viewModel)
            await viewModel.ImportFilesAsync(paths);
    }

    private static List<string> PdfPaths(DragEventArgs e) =>
        [.. (e.DataTransfer.TryGetFiles() ?? [])
            .Select(file => file.TryGetLocalPath())
            .OfType<string>()
            .Where(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))];
}
