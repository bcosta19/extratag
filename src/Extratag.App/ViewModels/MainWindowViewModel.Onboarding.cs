using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Extratag.Core.Tagging;

namespace Extratag.App.ViewModels;

/// <summary>Um item do cartão "Primeiros passos".</summary>
public sealed record FirstStepViewModel(int Number, string Text, bool IsDone, bool IsCurrent)
{
    public string Marker => IsDone ? "✓" : Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

// Primeiros passos (o caminho até as sugestões aparecerem) e os dados de exemplo.
public sealed partial class MainWindowViewModel
{
    [ObservableProperty]
    public partial IReadOnlyList<FirstStepViewModel> FirstSteps { get; private set; } = [];

    [ObservableProperty]
    public partial string FirstStepsProgress { get; private set; } = "";

    [ObservableProperty]
    public partial bool ShowFirstSteps { get; private set; } = true;

    private bool _firstStepsDismissed;

    /// <summary>Recalcula o cartão. Chamado junto com o gráfico, depois de qualquer mudança nos dados.</summary>
    private void UpdateFirstSteps()
    {
        var examples = TagSuggester.ExamplesFrom(_allRows.Select(r => r.Model));
        var tagsUsed = examples.Select(e => e.TagId).Distinct().Count();
        var done = new[]
        {
            _allRows.Count > 0,
            Tags.Count >= TagSuggester.MinimumTags,
            TagSuggester.HasEnoughData(examples),
        };
        var current = Array.IndexOf(done, false);
        var texts = new[]
        {
            "Importe PDFs de extratos ou faturas",
            $"Crie {TagSuggester.MinimumTags} etiquetas (ex.: Mercado, Transporte)",
            $"Etiquete {TagSuggester.MinimumExamples} lançamentos com as duas ({Math.Min(examples.Count, TagSuggester.MinimumExamples)} de {TagSuggester.MinimumExamples}"
                + (tagsUsed < TagSuggester.MinimumTags && examples.Count >= TagSuggester.MinimumExamples ? ", falta usar a outra" : "") + ")",
        };

        FirstSteps = [.. texts.Select((text, i) => new FirstStepViewModel(i + 1, text, done[i], i == current))];
        FirstStepsProgress = $"{done.Count(d => d)} de {done.Length}";
        ShowFirstSteps = !_firstStepsDismissed && current >= 0;
    }

    [RelayCommand]
    private void DismissFirstSteps()
    {
        _firstStepsDismissed = true;
        ShowFirstSteps = false;
    }

    /// <summary>Importa os PDFs fictícios que vêm dentro do app.</summary>
    [RelayCommand]
    public async Task ImportDemoAsync()
    {
        var inserted = await ImportFilesAsync(_demoData.WriteSamples());
        if (inserted == 0)
            return;

        Notify(IsDemo
            ? $"Demonstração: {Plural(inserted, "lançamento fictício", "lançamentos fictícios")}, num banco temporário que é apagado ao fechar."
            : $"{Plural(inserted, "lançamento fictício importado", "lançamentos fictícios importados")}. Para começar com os seus, selecione tudo (Ctrl+A) e exclua.");
    }
}
