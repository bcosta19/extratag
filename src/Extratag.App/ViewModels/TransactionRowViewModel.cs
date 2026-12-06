using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Extratag.Core.Domain;
using Extratag.Core.Reports;
using Extratag.Core.Tagging;

namespace Extratag.App.ViewModels;

/// <summary>Uma linha da lista de lançamentos.</summary>
public sealed partial class TransactionRowViewModel : ObservableObject
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly IRowActions? _actions;
    private readonly string _searchKey;

    public TransactionRowViewModel(Transaction model, IEnumerable<TagViewModel> tags, IRowActions actions)
    {
        Model = model;
        Tags = new ObservableCollection<TagViewModel>(tags);
        _searchKey = DescriptionNormalizer.Normalize(model.Description);

        // Atribui antes de guardar as ações, para a carga inicial não disparar uma gravação.
        IsIgnored = model.IsIgnored;
        _actions = actions;
    }

    public Transaction Model { get; }

    public ObservableCollection<TagViewModel> Tags { get; }

    public string DateText => Model.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public string Description => Model.Description;

    public string AmountText => Money.WithSign(Model.Amount);

    public bool IsIncome => Model.Amount > 0;

    public string SourceText => Model.SourceKind switch
    {
        DocumentKind.CreditCardBill => $"Fatura · {Model.SourceFile}",
        _ => $"Extrato · {Model.SourceFile}",
    };

    /// <summary>Fora dos totais e do gráfico. A mudança é salva na hora.</summary>
    [ObservableProperty]
    public partial bool IsIgnored { get; set; }

    partial void OnIsIgnoredChanged(bool value)
    {
        Model.IsIgnored = value;
        _actions?.IgnoredChanged(this);
    }

    public void InvertAmount()
    {
        Model.Amount = -Model.Amount;
        OnPropertyChanged(nameof(AmountText));
        OnPropertyChanged(nameof(IsIncome));
    }

    // ── Sugestão do modelo ───────────────────────────────────────────────

    /// <summary>Etiqueta que o modelo sugere para esta linha, ou null. Só existe em linhas sem etiqueta.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuggestion), nameof(SuggestionLabel), nameof(SuggestionColorSlot), nameof(SuggestionTip), nameof(DismissSuggestionTip))]
    public partial TagViewModel? SuggestedTag { get; private set; }

    /// <summary>Probabilidade (0 a 1) que o modelo dá à sugestão.</summary>
    public float SuggestionConfidence { get; private set; }

    public bool HasSuggestion => SuggestedTag is not null;

    /// <summary>O ponto de interrogação deixa claro que ainda não foi aplicada.</summary>
    public string SuggestionLabel => SuggestedTag is null ? "" : $"{SuggestedTag.Name}?";

    public int SuggestionColorSlot => SuggestedTag?.ColorSlot ?? Tag.NeutralColorSlot;

    public string SuggestionTip => SuggestedTag is null ? ""
        : $"Sugestão do modelo: {SuggestedTag.Name} ({SuggestionConfidence.ToString("P0", PtBr)} de confiança). Clique para aceitar.";

    public string DismissSuggestionTip => SuggestedTag is null ? "" : $"Recusar a sugestão {SuggestedTag.Name} para este lançamento";

    public void SetSuggestion(TagViewModel? tag, float confidence)
    {
        SuggestionConfidence = tag is null ? 0 : confidence;
        if (SuggestedTag == tag)
            OnPropertyChanged(nameof(SuggestionTip));
        else
            SuggestedTag = tag;
    }

    [RelayCommand]
    private Task AcceptSuggestionAsync() => _actions?.AcceptSuggestionAsync(this) ?? Task.CompletedTask;

    [RelayCommand]
    private void DismissSuggestion() => _actions?.DismissSuggestion(this);

    // ── Etiquetas ────────────────────────────────────────────────────────

    public bool HasTag(int tagId) => Tags.Any(t => t.Id == tagId);

    public void AddTag(TagViewModel tag)
    {
        if (HasTag(tag.Id))
            return;
        Tags.Add(tag);
        Model.Tags.Add(tag.Model);
        // Com etiqueta de verdade, a sugestão perde o sentido.
        SetSuggestion(null, 0);
    }

    public void RemoveTag(TagViewModel tag)
    {
        var existing = Tags.FirstOrDefault(t => t.Id == tag.Id);
        if (existing is null)
            return;
        Tags.Remove(existing);
        Model.Tags.RemoveAll(t => t.Id == tag.Id);
    }

    /// <summary>A busca encontra pela descrição ou pelo nome de uma etiqueta, sem ligar para acentos.</summary>
    public bool Matches(string normalizedQuery) =>
        _searchKey.Contains(normalizedQuery, StringComparison.Ordinal)
        || Tags.Any(t => DescriptionNormalizer.Normalize(t.Name).Contains(normalizedQuery, StringComparison.Ordinal));
}
