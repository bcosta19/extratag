using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Extratag.Core.Tagging;

namespace Extratag.App.ViewModels;

// Etiquetas, regras automáticas e ações sobre os lançamentos (excluir, inverter sinal).
// Quase toda ação mostra um aviso com "Desfazer", que guarda o necessário para voltar atrás.
public sealed partial class MainWindowViewModel
{
    [ObservableProperty]
    public partial string? NewTagName { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateRuleCommand))]
    public partial string? NewRulePattern { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateRuleCommand))]
    public partial TagViewModel? NewRuleTag { get; set; }

    // ── Etiquetas ────────────────────────────────────────────────────────

    /// <summary>
    /// Clique numa etiqueta: se falta em algum selecionado, aplica a todos; se todos já
    /// têm, retira de todos.
    /// </summary>
    private Task ToggleTagOnSelectionAsync(TagViewModel tag) => ToggleTagOnSelectionAsync(tag, justCreated: false);

    private async Task ToggleTagOnSelectionAsync(TagViewModel tag, bool justCreated)
    {
        var selected = SelectedRows();
        if (selected.Count == 0)
        {
            Notify("Selecione lançamentos na lista primeiro: clique numa linha ou marque a caixa à esquerda dela.");
            return;
        }

        var apply = selected.Any(row => !row.HasTag(tag.Id));
        var changed = selected.Where(row => row.HasTag(tag.Id) != apply).ToList();
        var count = Plural(changed.Count, "lançamento", "lançamentos");
        var message = (apply, justCreated) switch
        {
            // Criar etiqueta com linhas selecionadas também aplica: o aviso deixa isso claro.
            (true, true) => $"Etiqueta \"{tag.Name}\" criada e aplicada a {count} selecionados.",
            (true, false) => $"{tag.Name} aplicada a {count}.",
            _ => $"{tag.Name} retirada de {count}.",
        };
        Notify(
            message,
            undo: async () =>
            {
                await SetTagAsync(changed, tag, !apply);
                SelectRows(changed);
            });
        await SetTagAsync(changed, tag, apply);
    }

    private async Task SetTagAsync(IReadOnlyList<TransactionRowViewModel> rows, TagViewModel tag, bool apply)
    {
        foreach (var row in rows)
        {
            if (apply)
                row.AddTag(tag);
            else
                row.RemoveTag(tag);
        }

        AfterTagsChanged();
        var ids = rows.Select(r => r.Model.Id).ToList();
        await PersistAsync(() => _store.SetTagAsync(ids, tag.Id, apply), "Não consegui salvar a etiqueta");
    }

    /// <summary>Atalho Alt+1…9: aplica ou retira a etiqueta nessa posição.</summary>
    [RelayCommand]
    private Task ToggleTagByShortcutAsync(string? position) =>
        int.TryParse(position, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= Tags.Count
            ? ToggleTagOnSelectionAsync(Tags[number - 1])
            : Task.CompletedTask;

    /// <summary>Cria a etiqueta (ou reaproveita uma de mesmo nome) e já aplica à seleção.</summary>
    [RelayCommand]
    private async Task CreateTagAsync()
    {
        var name = NewTagName?.Trim();
        if (string.IsNullOrEmpty(name))
            return;

        var tag = Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        var isNew = tag is null;
        if (tag is null)
        {
            try
            {
                tag = AddTagViewModel(await _store.CreateTagAsync(name));
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                Notify(ex.Message);
                return;
            }
        }

        NewTagName = "";
        NewRuleTag ??= tag;
        var selected = SelectedRows();
        if (selected.Count > 0 && selected.Any(row => !row.HasTag(tag.Id)))
        {
            await ToggleTagOnSelectionAsync(tag, justCreated: isNew);
            return;
        }

        AfterTagsChanged();
        if (isNew)
        {
            var shortcut = tag.ShortcutHint.Length > 0 ? $" (ou {tag.ShortcutHint})" : "";
            Notify($"Etiqueta \"{tag.Name}\" criada. Selecione lançamentos e clique nela{shortcut} para aplicar.");
        }
    }

    private async Task DeleteTagAsync(TagViewModel tag)
    {
        // Guarda o que a exclusão vai apagar, para o "Desfazer".
        var position = Tags.IndexOf(tag);
        var taggedRows = _allRows.Where(r => r.HasTag(tag.Id)).ToList();
        var rules = Rules.Where(r => r.Tag.Id == tag.Id).ToList();

        foreach (var row in _allRows)
        {
            row.RemoveTag(tag);
            if (row.SuggestedTag == tag)
                row.SetSuggestion(null, 0);
        }

        foreach (var rule in rules)
            Rules.Remove(rule);

        Tags.Remove(tag);
        _tagsById.Remove(tag.Id);
        if (NewRuleTag == tag)
            NewRuleTag = Tags.FirstOrDefault();
        RenumberTags();

        AfterTagsChanged();
        Notify($"Etiqueta \"{tag.Name}\" excluída.", undo: () => RestoreTagAsync(tag, position, taggedRows, rules));
        await PersistAsync(() => _store.DeleteTagAsync(tag.Id), "Não consegui excluir a etiqueta");
    }

    private async Task RestoreTagAsync(TagViewModel tag, int position, List<TransactionRowViewModel> taggedRows, List<TagRuleViewModel> rules)
    {
        // Aqui não dá para ser otimista: se o banco recusar (outra etiqueta já tem o nome),
        // a tela não pode mostrar uma etiqueta que não existe.
        var ids = taggedRows.Select(r => r.Model.Id).ToList();
        if (!await PersistAsync(() => _store.RestoreTagAsync(tag.Model, ids, [.. rules.Select(r => r.Model)]), "Não consegui desfazer"))
            return;

        Tags.Insert(Math.Min(position, Tags.Count), tag);
        _tagsById[tag.Id] = tag;
        RenumberTags();
        foreach (var row in taggedRows.Where(_allRows.Contains))
            row.AddTag(tag);
        foreach (var rule in rules)
            Rules.Add(rule);
        NewRuleTag ??= tag;

        AfterTagsChanged();
        Notify($"Etiqueta \"{tag.Name}\" restaurada.");
    }

    // ── Lançamentos ──────────────────────────────────────────────────────

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteSelectedAsync()
    {
        var selected = SelectedRows();
        if (selected.Count == 0)
            return;

        var index = FirstSelectedIndex();
        foreach (var row in selected)
            _allRows.Remove(row);

        RefreshRows(keepIndex: index);
        RefreshChart();
        ScheduleSuggestionRefresh();
        Notify(
            selected.Count == 1 ? "1 lançamento excluído." : $"{Plural(selected.Count, "lançamento", "lançamentos")} excluídos.",
            undo: () => RestoreRowsAsync(selected));
        var ids = selected.Select(r => r.Model.Id).ToList();
        await PersistAsync(() => _store.DeleteTransactionsAsync(ids), "Não consegui excluir");
    }

    private async Task RestoreRowsAsync(List<TransactionRowViewModel> rows)
    {
        List<int> restored = [];
        if (!await PersistAsync(async () => restored = await _store.RestoreTransactionsAsync([.. rows.Select(r => r.Model)]), "Não consegui desfazer"))
            return;

        // Lançamentos que voltaram por outro caminho (reimportação) ficam de fora para não duplicar.
        var back = rows.Where(r => restored.Contains(r.Model.Id)).ToList();
        foreach (var row in back)
        {
            foreach (var gone in row.Tags.Where(t => !_tagsById.ContainsKey(t.Id)).ToList())
                row.RemoveTag(gone);
            _allRows.Add(row);
        }

        _allRows.Sort(CompareRows);
        RefreshRows();
        SelectRows(back);
        RefreshChart();
        ScheduleSuggestionRefresh();
        Notify(back.Count == 1 ? "1 lançamento restaurado." : $"{Plural(back.Count, "lançamento", "lançamentos")} restaurados.");
    }

    /// <summary>
    /// Corrige o sinal quando o parser errou a direção. Acontece em extratos com colunas
    /// separadas de crédito e débito sem sinal, em que o valor da entrada não tem pista no texto.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task InvertSignAsync()
    {
        var selected = SelectedRows();
        Notify(
            $"Sinal invertido em {Plural(selected.Count, "lançamento", "lançamentos")}.",
            undo: async () =>
            {
                await InvertAsync(selected);
                SelectRows(selected);
            });
        await InvertAsync(selected);
    }

    private async Task InvertAsync(IReadOnlyList<TransactionRowViewModel> rows)
    {
        foreach (var row in rows)
            row.InvertAmount();

        UpdateSelectionState();
        RefreshChart();
        // A direção (entrada ou gasto) entra no modelo de sugestões.
        ScheduleSuggestionRefresh();
        var ids = rows.Select(r => r.Model.Id).ToList();
        await PersistAsync(() => _store.InvertAmountsAsync(ids), "Não consegui salvar");
    }

    private void OnRowIgnoredChanged(TransactionRowViewModel row)
    {
        // A linha continua na lista mesmo no filtro "sem etiqueta": sumir ao clicar na
        // caixa seria confuso. A contagem do filtro é que muda.
        if (row.IsIgnored)
            row.SetSuggestion(null, 0);
        UpdateCounts();
        UpdateSelectionState();
        RefreshChart();
        ScheduleSuggestionRefresh();
        _ = PersistAsync(() => _store.SetIgnoredAsync(row.Model.Id, row.IsIgnored), "Não consegui salvar");
    }

    // ── Regras automáticas ───────────────────────────────────────────────

    /// <summary>
    /// Abre o formulário de regra. Com lançamento selecionado, já propõe o trecho
    /// característico da descrição dele (ex.: "UBER" de "UBER *TRIP 1234").
    /// </summary>
    [RelayCommand]
    private void StartRule()
    {
        if (SelectedRows().FirstOrDefault() is { } row)
        {
            NewRulePattern = DescriptionNormalizer.SuggestPattern(row.Description);
            // Etiqueta proposta: a que a linha já tem ou, se não tiver, a sugerida.
            if ((row.Tags.FirstOrDefault() ?? row.SuggestedTag) is { } tag)
                NewRuleTag = tag;
        }

        NewRuleTag ??= Tags.FirstOrDefault();
    }

    private bool CanCreateRule() => !string.IsNullOrWhiteSpace(NewRulePattern) && NewRuleTag is not null;

    [RelayCommand(CanExecute = nameof(CanCreateRule))]
    private async Task CreateRuleAsync()
    {
        var pattern = DescriptionNormalizer.Normalize(NewRulePattern ?? "");
        if (pattern.Length == 0 || NewRuleTag is null)
        {
            Notify("Para criar uma regra, escreva um trecho da descrição e escolha a etiqueta.");
            return;
        }

        var tag = NewRuleTag;
        try
        {
            await _writeGate.WaitAsync();
            var (rule, taggedIds) = await _store.AddRuleAsync(pattern, tag.Id);
            var tagged = taggedIds.ToHashSet();
            var taggedRows = _allRows.Where(r => tagged.Contains(r.Model.Id)).ToList();
            foreach (var row in taggedRows)
                row.AddTag(tag);

            // A regra pode já existir (mesmo trecho e etiqueta): aí o "Desfazer" não a apaga.
            var created = Rules.All(r => r.Model.Id != rule.Id) ? AddRuleViewModel(rule) : null;

            NewRulePattern = "";
            AfterTagsChanged();
            Notify(
                $"Regra \"{pattern}\" → {tag.Name}: {Plural(taggedRows.Count, "lançamento etiquetado", "lançamentos etiquetados")} agora, e os próximos importados também serão.",
                undo: () => UndoRuleAsync(created, tag, taggedRows));
        }
        catch (Exception ex)
        {
            Notify($"Não consegui criar a regra: {ex.Message}");
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task UndoRuleAsync(TagRuleViewModel? created, TagViewModel tag, List<TransactionRowViewModel> taggedRows)
    {
        if (created is not null)
            Rules.Remove(created);
        foreach (var row in taggedRows)
            row.RemoveTag(tag);
        AfterTagsChanged();

        if (created is not null)
            await PersistAsync(() => _store.DeleteRuleAsync(created.Model.Id), "Não consegui desfazer");
        var ids = taggedRows.Select(r => r.Model.Id).ToList();
        await PersistAsync(() => _store.SetTagAsync(ids, tag.Id, apply: false), "Não consegui desfazer");
    }

    private async Task DeleteRuleAsync(TagRuleViewModel rule)
    {
        Rules.Remove(rule);
        Notify($"Regra \"{rule.Pattern}\" excluída. As etiquetas que ela já aplicou continuam.");
        await PersistAsync(() => _store.DeleteRuleAsync(rule.Model.Id), "Não consegui excluir a regra");
    }
}
