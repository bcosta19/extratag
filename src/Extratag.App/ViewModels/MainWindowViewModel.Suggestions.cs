using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Extratag.Core.Domain;
using Extratag.Core.Tagging;

namespace Extratag.App.ViewModels;

// Sugestões de etiqueta: um modelo pequeno (ML.NET) treinado no próprio computador com as
// etiquetas que a pessoa já deu. Sugestão nunca vira etiqueta sozinha: precisa ser aceita.
public sealed partial class MainWindowViewModel : IRowActions
{
    private CancellationTokenSource? _suggestionDelay;
    private int _suggestionGeneration;

    /// <summary>
    /// Sugestões recusadas nesta sessão (lançamento, etiqueta). Ficam só na memória: ao
    /// reabrir o app, o modelo pode sugerir de novo.
    /// </summary>
    private readonly HashSet<(int TransactionId, int TagId)> _dismissed = [];

    /// <summary>
    /// Espera depois da última etiqueta antes de treinar de novo, para não treinar a cada
    /// tecla quando a pessoa etiqueta em sequência. Null desliga o treino automático (testes).
    /// </summary>
    public TimeSpan? SuggestionRefreshDelay { get; set; } = TimeSpan.FromMilliseconds(800);

    [ObservableProperty]
    public partial string SuggestionInfo { get; private set; } = NotEnoughExamplesText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptSelectedSuggestionsCommand))]
    public partial bool HasSelectionSuggestions { get; private set; }

    /// <summary>Texto do botão da barra de ações: "Aceitar Contas" ou "Aceitar 3 sugestões".</summary>
    [ObservableProperty]
    public partial string AcceptSuggestionLabel { get; private set; } = "";

    [ObservableProperty]
    public partial string AcceptSuggestionTip { get; private set; } = "";

    /// <summary>Todas as sugestões da seleção apontam para a mesma etiqueta (aí mostramos a cor dela).</summary>
    [ObservableProperty]
    public partial bool HasUniformSelectionSuggestion { get; private set; }

    [ObservableProperty]
    public partial int SelectionSuggestionColorSlot { get; private set; } = Tag.NeutralColorSlot;

    public string AcceptAllSuggestionsLabel => VisibleSuggestedCount == 1 ? "Aceitar a sugestão" : $"Aceitar as {VisibleSuggestedCount} sugestões";

    private static string NotEnoughExamplesText =>
        $"Etiquete pelo menos {TagSuggester.MinimumExamples} lançamentos, com {TagSuggester.MinimumTags} etiquetas diferentes, e o Extratag começa a sugerir etiquetas para os outros.";

    /// <summary>Agenda um novo treino; cada chamada adia a anterior (debounce).</summary>
    private void ScheduleSuggestionRefresh()
    {
        if (SuggestionRefreshDelay is not { } delay)
            return;

        _suggestionDelay?.Cancel();
        _suggestionDelay?.Dispose();
        _suggestionDelay = new CancellationTokenSource();
        _ = RefreshSuggestionsAfterAsync(delay, _suggestionDelay.Token);
    }

    private async Task RefreshSuggestionsAfterAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
            await RefreshSuggestionsAsync();
        }
        catch (OperationCanceledException)
        {
            // A pessoa etiquetou de novo antes do prazo; outra rodada já foi agendada.
        }
    }

    /// <summary>
    /// Treina o modelo com as etiquetas atuais e atualiza a sugestão de cada linha sem etiqueta.
    /// </summary>
    public async Task RefreshSuggestionsAsync()
    {
        var generation = ++_suggestionGeneration;

        // Fotografia dos dados, tirada aqui na thread da interface: o treino roda em outra
        // thread e não pode ler listas que a interface continua alterando.
        var examples = TagSuggester.ExamplesFrom(_allRows.Select(r => r.Model));
        // Linhas fora dos totais (pagamento de fatura, por exemplo) não recebem sugestão:
        // etiquetá-las não muda nada no gráfico e só poluiria a lista.
        var pending = _allRows.Where(r => r.Tags.Count == 0 && !r.IsIgnored).ToList();
        var inputs = pending.Select(r => new SuggestionInput(r.Description, r.Model.Amount)).ToList();

        TagSuggester? suggester;
        IReadOnlyList<TagSuggestion?> suggestions;
        try
        {
            // Task.Run: treinar leva de centenas de milissegundos a alguns segundos, e a
            // interface não pode travar enquanto isso.
            (suggester, suggestions) = await Task.Run(() =>
            {
                var trained = TagSuggester.Train(examples);
                return (trained, trained?.Suggest(inputs) ?? []);
            });
        }
        catch (Exception ex)
        {
            // Sugestão é um extra: se o modelo falhar, o resto do app segue normal.
            SuggestionInfo = $"Não consegui gerar sugestões: {ex.Message}";
            return;
        }

        // Enquanto treinava, outra rodada pode ter começado com dados mais novos: esta perde a vez.
        if (generation != _suggestionGeneration)
            return;

        var fresh = new Dictionary<TransactionRowViewModel, (TagViewModel Tag, float Confidence)>();
        for (var i = 0; i < pending.Count; i++)
        {
            // Durante o treino a linha pode ter ganhado etiqueta ou saído dos totais, ou a
            // etiqueta pode ter sido excluída. E o que a pessoa recusou não volta.
            if (suggestions[i] is { } suggestion && pending[i].Tags.Count == 0 && !pending[i].IsIgnored
                && _tagsById.TryGetValue(suggestion.TagId, out var tag)
                && !_dismissed.Contains((pending[i].Model.Id, tag.Id)))
                fresh[pending[i]] = (tag, suggestion.Confidence);
        }

        foreach (var row in _allRows)
        {
            if (fresh.TryGetValue(row, out var pick))
                row.SetSuggestion(pick.Tag, pick.Confidence);
            else
                row.SetSuggestion(null, 0);
        }

        SuggestionInfo = suggester is null
            ? NotEnoughExamplesText
            : $"Aprendendo com {Plural(suggester.ExampleCount, "exemplo", "exemplos")} de {suggester.TagCount} etiquetas, só neste computador: {Plural(fresh.Count, "sugestão", "sugestões")} na lista.";
        AfterSuggestionsChanged(keepSelection: true);
    }

    /// <summary>
    /// Sugestões mudaram: atualiza contagens e, no filtro "com sugestão", a própria lista.
    /// </summary>
    private void AfterSuggestionsChanged(bool keepSelection = false)
    {
        if (Filter == ListFilter.Suggested)
        {
            if (keepSelection)
                RefreshRows(keepSelection: true);
            else
                RefreshRows(keepIndex: QueueIndex());
        }
        else
        {
            UpdateCounts();
            UpdateSelectionState();
        }
    }

    private void UpdateSelectionSuggestion(List<TransactionRowViewModel> selected)
    {
        var suggested = selected.Where(r => r.HasSuggestion).ToList();
        var uniformTag = suggested.Select(r => r.SuggestedTag).Distinct().Count() == 1 ? suggested[0].SuggestedTag : null;
        HasSelectionSuggestions = suggested.Count > 0;
        HasUniformSelectionSuggestion = uniformTag is not null;
        SelectionSuggestionColorSlot = uniformTag?.ColorSlot ?? Tag.NeutralColorSlot;
        AcceptSuggestionLabel = uniformTag is not null ? $"Aceitar {uniformTag.Name}" : $"Aceitar {suggested.Count} sugestões";
        AcceptSuggestionTip = suggested.Count switch
        {
            0 => "",
            1 => $"Sugestão do modelo: {uniformTag!.Name} ({suggested[0].SuggestionConfidence.ToString("P0", PtBr)} de confiança). Enter também aceita.",
            _ when uniformTag is not null => $"Aplica {uniformTag.Name} aos {suggested.Count} lançamentos com essa sugestão. Enter também aceita.",
            _ => $"Aplica a etiqueta sugerida a cada um dos {suggested.Count} lançamentos. Enter também aceita.",
        };
    }

    /// <summary>Enter na lista (ou o botão da barra de ações): aceita as sugestões das linhas selecionadas.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectionSuggestions))]
    private Task AcceptSelectedSuggestionsAsync() => AcceptSuggestionsAsync(SelectedRows());

    /// <summary>Botão do filtro "com sugestão": aceita tudo o que está na lista.</summary>
    [RelayCommand(CanExecute = nameof(CanAcceptAll))]
    private Task AcceptAllSuggestionsAsync() => AcceptSuggestionsAsync([.. VisibleRows.Where(r => r.HasSuggestion)]);

    private bool CanAcceptAll() => VisibleSuggestedCount > 0;

    private async Task AcceptSuggestionsAsync(IReadOnlyList<TransactionRowViewModel> rows)
    {
        var accepted = rows
            .Where(r => r.Tags.Count == 0 && r.SuggestedTag is not null)
            .Select(r => (Row: r, Tag: r.SuggestedTag!, Confidence: r.SuggestionConfidence))
            .ToList();
        if (accepted.Count == 0)
            return;

        foreach (var (row, tag, _) in accepted)
            row.AddTag(tag);

        AfterTagsChanged();
        Notify(
            accepted.Count == 1 ? $"Sugestão aceita: {accepted[0].Tag.Name}." : $"{accepted.Count} sugestões aceitas.",
            undo: async () =>
            {
                foreach (var (row, tag, confidence) in accepted)
                {
                    row.RemoveTag(tag);
                    row.SetSuggestion(tag, confidence);
                }

                AfterTagsChanged();
                SelectRows(accepted.Select(a => a.Row));
                foreach (var group in accepted.GroupBy(a => a.Tag))
                {
                    var ids = group.Select(a => a.Row.Model.Id).ToList();
                    await PersistAsync(() => _store.SetTagAsync(ids, group.Key.Id, apply: false), "Não consegui desfazer");
                }
            });

        // Uma gravação por etiqueta, com todos os lançamentos que a receberam.
        foreach (var group in accepted.GroupBy(a => a.Tag))
        {
            var ids = group.Select(a => a.Row.Model.Id).ToList();
            await PersistAsync(() => _store.SetTagAsync(ids, group.Key.Id, apply: true), "Não consegui salvar a etiqueta");
        }
    }

    /// <summary>✕ ao lado da sugestão: recusa só para este lançamento.</summary>
    private void DismissSuggestion(TransactionRowViewModel row)
    {
        if (row.SuggestedTag is not { } tag)
            return;

        var confidence = row.SuggestionConfidence;
        _dismissed.Add((row.Model.Id, tag.Id));
        row.SetSuggestion(null, 0);
        AfterSuggestionsChanged();
        Notify($"Sugestão \"{tag.Name}\" descartada para este lançamento.", undo: () =>
        {
            _dismissed.Remove((row.Model.Id, tag.Id));
            if (row.Tags.Count == 0 && _allRows.Contains(row))
                row.SetSuggestion(tag, confidence);
            AfterSuggestionsChanged();
            SelectRows([row]);
            return Task.CompletedTask;
        });
    }

    // Implementação explícita: as linhas chamam estes métodos pela interface, e eles não
    // aparecem como membros públicos do ViewModel (nem ficam visíveis para o XAML).
    void IRowActions.IgnoredChanged(TransactionRowViewModel row) => OnRowIgnoredChanged(row);

    Task IRowActions.AcceptSuggestionAsync(TransactionRowViewModel row) => AcceptSuggestionsAsync([row]);

    void IRowActions.DismissSuggestion(TransactionRowViewModel row) => DismissSuggestion(row);
}
