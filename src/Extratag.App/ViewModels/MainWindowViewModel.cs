using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Controls.Selection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Extratag.App.Services;
using Extratag.Core.Domain;
using Extratag.Core.Import;
using Extratag.Core.Persistence;
using Extratag.Core.Reports;
using Extratag.Core.Tagging;

namespace Extratag.App.ViewModels;

/// <summary>Quais lançamentos a lista mostra.</summary>
public enum ListFilter
{
    All,

    /// <summary>Sem etiqueta e dentro dos totais: o que ainda falta etiquetar.</summary>
    Untagged,

    /// <summary>Com sugestão do modelo esperando resposta.</summary>
    Suggested,
}

/// <summary>
/// Estado e ações da janela principal.
/// </summary>
/// <remarks>
/// <para>
/// A classe é <c>partial</c> e está dividida por assunto: este arquivo cuida da carga,
/// da importação, da lista e da seleção; os outros são <c>.Tagging</c> (etiquetas, regras
/// e lançamentos), <c>.Suggestions</c> (modelo de sugestões), <c>.Notifications</c> (avisos
/// com "Desfazer"), <c>.Chart</c> (gráfico e totais) e <c>.Onboarding</c> (primeiros passos
/// e dados de exemplo).
/// </para>
/// <para>
/// As mudanças são otimistas: a memória e o gráfico são atualizados na hora e a gravação
/// no SQLite vem em seguida, numa fila (<see cref="_writeGate"/>) para as escritas não se
/// atropelarem. É isso que deixa o gráfico "em tempo real" enquanto você etiqueta.
/// </para>
/// </remarks>
public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly LedgerStore _store;
    private readonly ImportService _importer;
    private readonly IFilePicker _filePicker;
    private readonly IPasswordPrompt _passwordPrompt;
    private readonly IDemoData _demoData;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly List<TransactionRowViewModel> _allRows = [];
    private readonly Dictionary<int, TagViewModel> _tagsById = [];
    private bool _suppressSelectionUpdates;
    private bool? _allVisibleSelected = false;

    /// <summary>Última senha que abriu um PDF. Fica só na memória: nunca é gravada.</summary>
    private string? _lastPassword;

    public MainWindowViewModel(
        LedgerStore store,
        ImportService importer,
        IFilePicker filePicker,
        IPasswordPrompt passwordPrompt,
        IDemoData demoData)
    {
        _store = store;
        _importer = importer;
        _filePicker = filePicker;
        _passwordPrompt = passwordPrompt;
        _demoData = demoData;
        Selection.SelectionChanged += (_, _) =>
        {
            if (!_suppressSelectionUpdates)
                UpdateSelectionState();
        };
    }

    // ── Coleções exibidas ────────────────────────────────────────────────

    public ObservableCollection<TagViewModel> Tags { get; } = [];

    public ObservableCollection<TagRuleViewModel> Rules { get; } = [];

    /// <summary>Seleção múltipla da lista (caixa de seleção, Ctrl/Shift + clique, Ctrl+A).</summary>
    public SelectionModel<TransactionRowViewModel> Selection { get; } = new() { SingleSelect = false };

    [ObservableProperty]
    public partial IReadOnlyList<TransactionRowViewModel> VisibleRows { get; private set; } = [];

    // ── Janela e barra superior ──────────────────────────────────────────

    /// <summary>Modo de demonstração: banco temporário com dados fictícios, apagado ao fechar.</summary>
    public bool IsDemo { get; init; }

    public string WindowTitle => IsDemo
        ? "Extratag — demonstração com dados fictícios"
        : "Extratag — gastos etiquetados";

    [ObservableProperty]
    public partial ImportKindOption SelectedImportKind { get; set; } = ImportKindOption.All[0];

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    // ── Lista: busca e filtro ────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchText))]
    public partial string? SearchText { get; set; }

    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilterAll), nameof(IsFilterUntagged), nameof(IsFilterSuggested), nameof(IsQueueFilter))]
    public partial ListFilter Filter { get; set; }

    public bool IsFilterAll => Filter == ListFilter.All;

    public bool IsFilterUntagged => Filter == ListFilter.Untagged;

    public bool IsFilterSuggested => Filter == ListFilter.Suggested;

    /// <summary>
    /// "Modo fila": nos filtros "sem etiqueta" e "com sugestão" a linha resolvida sai da lista
    /// e a seleção pula para a próxima. Dá para etiquetar tudo em sequência pelo teclado.
    /// </summary>
    public bool IsQueueFilter => Filter != ListFilter.All;

    [ObservableProperty]
    public partial int AllCount { get; private set; }

    [ObservableProperty]
    public partial int UntaggedCount { get; private set; }

    [ObservableProperty]
    public partial int SuggestedCount { get; private set; }

    /// <summary>Sugestões na lista visível (com busca, pode ser menos que <see cref="SuggestedCount"/>).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptAllSuggestionsCommand))]
    [NotifyPropertyChangedFor(nameof(AcceptAllSuggestionsLabel))]
    public partial int VisibleSuggestedCount { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; } = true;

    /// <summary>Há lançamentos, mas o filtro ou a busca atual não mostra nenhum.</summary>
    [ObservableProperty]
    public partial bool IsFilteredEmpty { get; private set; }

    [ObservableProperty]
    public partial string FilteredEmptyTitle { get; private set; } = "";

    [ObservableProperty]
    public partial string FilteredEmptyText { get; private set; } = "";

    partial void OnSearchTextChanged(string? value) => RefreshRows();

    // Em "sem etiqueta" a primeira linha já vem selecionada para etiquetar pelo teclado. Em
    // "com sugestão" não: sem seleção, a barra mostra o botão "Aceitar as N sugestões".
    partial void OnFilterChanged(ListFilter value) => RefreshRows(keepIndex: value == ListFilter.Untagged ? 0 : null);

    [RelayCommand]
    private void ShowFilter(ListFilter filter) => Filter = filter;

    [RelayCommand]
    private void ClearSearch() => SearchText = "";

    // ── Seleção ──────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteSelectedCommand), nameof(InvertSignCommand), nameof(ClearSelectionCommand))]
    public partial bool HasSelection { get; private set; }

    [ObservableProperty]
    public partial string SelectionSummary { get; private set; } = "";

    [ObservableProperty]
    public partial string SelectionCountText { get; private set; } = "";

    [ObservableProperty]
    public partial string SelectionTotalText { get; private set; } = "";

    /// <summary>
    /// Caixa "selecionar todos" no cabeçalho da lista: true com todas as linhas visíveis
    /// selecionadas, false com nenhuma e null (traço) com parte delas.
    /// </summary>
    public bool? AllVisibleSelected
    {
        get => _allVisibleSelected;
        set
        {
            // Clicar na caixa: marcada seleciona tudo o que está visível; desmarcada limpa.
            if (value == true)
                Selection.SelectAll();
            else if (value == false)
                Selection.Clear();

            // Avisa mesmo sem mudança, para a caixa voltar ao estado real (lista vazia, por exemplo).
            OnPropertyChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ClearSelection() => Selection.Clear();

    // ── Carga inicial ────────────────────────────────────────────────────

    public async Task LoadAsync()
    {
        try
        {
            await _store.InitializeAsync();

            foreach (var tag in await _store.LoadTagsAsync())
                AddTagViewModel(tag);

            foreach (var rule in await _store.LoadRulesAsync())
                AddRuleViewModel(rule);

            foreach (var transaction in await _store.LoadTransactionsAsync())
                _allRows.Add(CreateRow(transaction));

            NewRuleTag = Tags.FirstOrDefault();
            RefreshRows();
            RefreshChart();
            ScheduleSuggestionRefresh();
            if (_allRows.Count > 0 && !IsDemo)
                Notify($"{Plural(_allRows.Count, "lançamento carregado", "lançamentos carregados")} de {_store.DatabasePath}");
        }
        catch (Exception ex)
        {
            Notify($"Não consegui abrir o banco de dados: {ex.Message}", sticky: true);
        }
    }

    // ── Importação ───────────────────────────────────────────────────────

    [RelayCommand]
    private async Task ImportAsync()
    {
        var files = await _filePicker.PickPdfFilesAsync();
        if (files.Count > 0)
            await ImportFilesAsync(files);
    }

    /// <summary>Importa uma lista de PDFs (botão, arrastar e soltar ou linha de comando).</summary>
    /// <returns>Quantos lançamentos novos entraram.</returns>
    public async Task<int> ImportFilesAsync(IReadOnlyList<string> paths)
    {
        if (IsBusy)
            return 0;

        IsBusy = true;
        var messages = new List<string>();
        var inserted = 0;
        try
        {
            var rules = Rules.Select(r => r.Model).ToList();
            foreach (var path in paths)
            {
                Notify($"Lendo {Path.GetFileName(path)}…", sticky: true);
                try
                {
                    var result = await ImportWithPasswordAsync(path, rules);
                    if (result is null)
                    {
                        messages.Add($"{Path.GetFileName(path)}: pulado (PDF com senha)");
                        continue;
                    }

                    if (!result.Succeeded)
                    {
                        messages.Add($"{result.FileName}: {result.Error}");
                        continue;
                    }

                    foreach (var transaction in result.Inserted)
                        _allRows.Add(CreateRow(transaction));
                    inserted += result.Inserted.Count;

                    var kind = result.Kind == DocumentKind.CreditCardBill ? "fatura" : "extrato";
                    var duplicates = result.Duplicates > 0 ? $", {result.Duplicates} já existiam" : "";
                    messages.Add($"{result.FileName} ({kind}): {result.Inserted.Count} novos{duplicates}");
                }
                catch (Exception ex)
                {
                    // Um arquivo com problema (ou falha ao gravar) não interrompe os outros.
                    messages.Add($"{Path.GetFileName(path)}: erro inesperado: {ex.Message}");
                }
            }

            _allRows.Sort(CompareRows);
            RefreshRows();
            RefreshChart();
            ScheduleSuggestionRefresh();
        }
        finally
        {
            IsBusy = false;
            Notify(string.Join("   •   ", messages));
        }

        return inserted;
    }

    /// <summary>
    /// Tenta sem senha; se o PDF pedir, tenta a última senha que funcionou e, por fim,
    /// pergunta (quantas vezes a pessoa quiser). Null: a pessoa pulou o arquivo.
    /// </summary>
    private async Task<ImportFileResult?> ImportWithPasswordAsync(string path, IReadOnlyList<TagRule> rules)
    {
        string? password = null;
        var result = await _importer.ImportAsync(path, SelectedImportKind.Value, password, rules);
        if (result.NeedsPassword && _lastPassword is not null)
        {
            password = _lastPassword;
            result = await _importer.ImportAsync(path, SelectedImportKind.Value, password, rules);
        }

        while (result.NeedsPassword)
        {
            password = await _passwordPrompt.AskAsync(result.FileName, previousAttemptFailed: password is not null);
            if (password is null)
                return null;
            result = await _importer.ImportAsync(path, SelectedImportKind.Value, password, rules);
        }

        if (result.Succeeded && password is not null)
            _lastPassword = password;
        return result;
    }

    // ── Atualizações derivadas ───────────────────────────────────────────

    private void AfterTagsChanged()
    {
        // Modo fila: a linha etiquetada sai da lista e a seleção pula para a próxima.
        if (IsQueueFilter)
            RefreshRows(keepIndex: QueueIndex());
        else
            UpdateCounts();

        UpdateSelectionState();
        RefreshChart();
        ScheduleSuggestionRefresh();
    }

    private bool IsVisibleInFilter(TransactionRowViewModel row) => Filter switch
    {
        ListFilter.Untagged => row.Tags.Count == 0 && !row.IsIgnored,
        ListFilter.Suggested => row.HasSuggestion,
        _ => true,
    };

    /// <summary>Remonta a lista visível a partir do filtro e da busca.</summary>
    /// <param name="keepIndex">Seleciona a linha nesta posição (modo fila).</param>
    /// <param name="keepSelection">Mantém selecionadas as linhas que continuarem visíveis.</param>
    private void RefreshRows(int? keepIndex = null, bool keepSelection = false)
    {
        var previouslySelected = keepSelection ? SelectedRows().ToHashSet() : null;
        var query = DescriptionNormalizer.Normalize(SearchText ?? "");
        IEnumerable<TransactionRowViewModel> rows = _allRows.Where(IsVisibleInFilter);
        if (query.Length > 0)
            rows = rows.Where(r => r.Matches(query));

        _suppressSelectionUpdates = true;
        try
        {
            VisibleRows = [.. rows];
            Selection.Clear();
            if (previouslySelected is { Count: > 0 })
            {
                for (var i = 0; i < VisibleRows.Count; i++)
                {
                    if (previouslySelected.Contains(VisibleRows[i]))
                        Selection.Select(i);
                }
            }
            else if (keepIndex is int index && index >= 0 && VisibleRows.Count > 0)
            {
                Selection.Select(Math.Min(index, VisibleRows.Count - 1));
            }
        }
        finally
        {
            _suppressSelectionUpdates = false;
        }

        UpdateCounts();
        UpdateSelectionState();
    }

    /// <summary>Contagens dos filtros e o texto de "lista vazia".</summary>
    private void UpdateCounts()
    {
        AllCount = _allRows.Count;
        UntaggedCount = _allRows.Count(r => r.Tags.Count == 0 && !r.IsIgnored);
        SuggestedCount = _allRows.Count(r => r.HasSuggestion);
        VisibleSuggestedCount = VisibleRows.Count(r => r.HasSuggestion);
        IsEmpty = _allRows.Count == 0;
        IsFilteredEmpty = !IsEmpty && VisibleRows.Count == 0;

        (FilteredEmptyTitle, FilteredEmptyText) = (HasSearchText, Filter) switch
        {
            (true, _) => ($"Nada encontrado para \"{SearchText}\"", "A busca olha a descrição e o nome das etiquetas, sem ligar para acentos."),
            (_, ListFilter.Untagged) => ("Tudo etiquetado", "Nenhum lançamento sem etiqueta. Importe mais PDFs ou volte para Todos."),
            (_, ListFilter.Suggested) => ("Nenhuma sugestão agora", SuggestionInfo),
            _ => ("", ""),
        };
    }

    private void UpdateSelectionState()
    {
        var selected = SelectedRows();
        foreach (var tag in Tags)
        {
            var count = selected.Count(row => row.HasTag(tag.Id));
            tag.SelectionState = count == 0 ? TagSelectionState.None
                : count == selected.Count ? TagSelectionState.All
                : TagSelectionState.Some;
        }

        HasSelection = selected.Count > 0;
        SelectionCountText = selected.Count == 1 ? "1 selecionado" : $"{selected.Count} selecionados";
        SelectionTotalText = Money.WithSign(selected.Sum(r => r.Model.Amount));
        SelectionSummary = selected.Count switch
        {
            0 => "Selecione lançamentos na lista para etiquetar.",
            1 => $"1 lançamento selecionado · {SelectionTotalText}",
            _ => $"{selected.Count} lançamentos selecionados · {SelectionTotalText}",
        };

        _allVisibleSelected = selected.Count == 0 ? false
            : selected.Count == VisibleRows.Count ? true
            : null;
        OnPropertyChanged(nameof(AllVisibleSelected));

        UpdateSelectionSuggestion(selected);
    }

    // ── Auxiliares ───────────────────────────────────────────────────────

    private TransactionRowViewModel CreateRow(Transaction transaction)
    {
        // As etiquetas vindas do banco são cópias soltas; troca pelas instâncias canônicas.
        var tags = transaction.Tags.Select(t => _tagsById.GetValueOrDefault(t.Id)).OfType<TagViewModel>().ToList();
        transaction.Tags = [.. tags.Select(t => t.Model)];
        return new TransactionRowViewModel(transaction, tags, this);
    }

    private TagViewModel AddTagViewModel(Tag tag)
    {
        var viewModel = new TagViewModel(tag, ToggleTagOnSelectionAsync, DeleteTagAsync, ToggleChartFilter) { Position = Tags.Count };
        Tags.Add(viewModel);
        _tagsById[tag.Id] = viewModel;
        return viewModel;
    }

    private TagRuleViewModel? AddRuleViewModel(TagRule rule)
    {
        if (!_tagsById.TryGetValue(rule.TagId, out var tag))
            return null;

        var viewModel = new TagRuleViewModel(rule, tag, DeleteRuleAsync);
        Rules.Add(viewModel);
        return viewModel;
    }

    private void RenumberTags()
    {
        for (var i = 0; i < Tags.Count; i++)
            Tags[i].Position = i;
    }

    private List<TransactionRowViewModel> SelectedRows() => [.. Selection.SelectedItems.OfType<TransactionRowViewModel>()];

    private int FirstSelectedIndex() => Selection.SelectedIndexes.Count > 0 ? Selection.SelectedIndexes.Min() : 0;

    /// <summary>
    /// Onde a seleção continua no modo fila: na posição da primeira linha selecionada. Sem
    /// seleção (sugestão aceita pelo clique no chip), continua sem seleção.
    /// </summary>
    private int? QueueIndex() => Selection.SelectedIndexes.Count > 0 ? Selection.SelectedIndexes.Min() : null;

    /// <summary>Seleciona exatamente estas linhas (as que estiverem visíveis). Usado pelo "Desfazer".</summary>
    private void SelectRows(IEnumerable<TransactionRowViewModel> rows)
    {
        var wanted = rows.ToHashSet();
        _suppressSelectionUpdates = true;
        try
        {
            Selection.Clear();
            for (var i = 0; i < VisibleRows.Count; i++)
            {
                if (wanted.Contains(VisibleRows[i]))
                    Selection.Select(i);
            }
        }
        finally
        {
            _suppressSelectionUpdates = false;
        }

        UpdateSelectionState();
    }

    private static int CompareRows(TransactionRowViewModel a, TransactionRowViewModel b)
    {
        var byDate = b.Model.Date.CompareTo(a.Model.Date);
        return byDate != 0 ? byDate : a.Model.Id.CompareTo(b.Model.Id);
    }

    public void Dispose()
    {
        _suggestionDelay?.Cancel();
        _suggestionDelay?.Dispose();
        _toastTimer?.Cancel();
        _toastTimer?.Dispose();
        _writeGate.Dispose();
    }

    /// <summary>Grava na fila de escritas. Em caso de erro avisa na tela e devolve false.</summary>
    private async Task<bool> PersistAsync(Func<Task> write, string failureMessage)
    {
        await _writeGate.WaitAsync();
        try
        {
            await write();
            return true;
        }
        catch (Exception ex)
        {
            Notify($"{failureMessage}: {ex.Message}");
            return false;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private static string Plural(int count, string singular, string plural) =>
        $"{count.ToString("N0", PtBr)} {(count == 1 ? singular : plural)}";

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], PtBr) + text[1..];
}
