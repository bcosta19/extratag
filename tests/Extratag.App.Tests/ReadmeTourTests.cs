using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Extratag.App.Controls;
using Extratag.App.Services;
using Extratag.App.ViewModels;
using Extratag.App.Views;
using Extratag.Core.Import;
using Extratag.Core.Persistence;
using Microsoft.Data.Sqlite;

namespace Extratag.App.Tests;

/// <summary>
/// O caminho de quem abre o app pela primeira vez, do estado vazio às sugestões. Cada
/// etapa vira um quadro em screenshots/tour/, e tools/update-readme-media.sh junta os quadros
/// no GIF do README. Também é um teste de ponta a ponta do fluxo principal.
/// </summary>
public sealed class ReadmeTourTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("extratag-tour-").FullName;
    private readonly string _frames = Path.Combine(AppContext.BaseDirectory, "screenshots", "tour");
    private int _frame;

    public void Dispose()
    {
        // O pool do SQLite mantém o arquivo aberto depois do Dispose; no Windows isso impede apagar a pasta.
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    [AvaloniaFact]
    public async Task From_empty_to_accepted_suggestions()
    {
        if (Directory.Exists(_frames))
            Directory.Delete(_frames, recursive: true);
        Directory.CreateDirectory(_frames);
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;

        var store = new LedgerStore(Path.Combine(_directory, "tour.db"));
        var viewModel = new MainWindowViewModel(store, new ImportService(store), new NoFilePicker(), new NoPasswordPrompt(), new EmbeddedDemoData())
        {
            SuggestionRefreshDelay = null,
            ToastDuration = null,
        };
        var window = new MainWindow { DataContext = viewModel, Width = 1360, Height = 880 };
        window.Show();
        window.FindDescendantOfType<ColumnChart>()!.AnimationDuration = TimeSpan.Zero;
        await viewModel.LoadAsync();
        Frame(window);

        // 1. Dados de exemplo.
        await viewModel.ImportDemoCommand.ExecuteAsync(null);
        Frame(window);

        // 2. Duas etiquetas, como no roteiro do README: busca, seleciona três linhas e digita
        //    o nome da etiqueta nova (Enter cria e já aplica aos selecionados).
        foreach (var (tag, search) in new[] { ("Transporte", "uber"), ("Mercado", "supermercado") })
        {
            viewModel.SearchText = search;
            viewModel.Selection.SelectRange(0, 2);
            viewModel.NewTagName = tag;
            Frame(window);
            await viewModel.CreateTagCommand.ExecuteAsync(null);
            Assert.Contains("criada e aplicada a 3", viewModel.Status, StringComparison.Ordinal);
            Frame(window);
        }

        // 3. O modelo treina e as sugestões aparecem.
        viewModel.SearchText = "";
        viewModel.DismissToastCommand.Execute(null);
        await viewModel.RefreshSuggestionsAsync();
        viewModel.Filter = ListFilter.Suggested;
        viewModel.Selection.Clear();
        Pump();
        // O README promete isto: 18 sugestões a partir de 6 exemplos, todas certas.
        Assert.Equal(18, viewModel.SuggestedCount);
        Assert.All(viewModel.VisibleRows, r => Assert.Equal(
            r.Description.StartsWith("Uber", StringComparison.Ordinal) ? "Transporte" : "Mercado",
            r.SuggestedTag?.Name));
        Frame(window);

        // 4. Aceitar todas.
        await viewModel.AcceptAllSuggestionsCommand.ExecuteAsync(null);
        Assert.Equal(0, viewModel.SuggestedCount);
        Frame(window);

        // 5. Gráfico filtrado pela etiqueta. Antes, o novo treino que o app faria sozinho
        //    logo depois de aceitar (aqui o treino automático está desligado).
        await viewModel.RefreshSuggestionsAsync();
        viewModel.Filter = ListFilter.All;
        viewModel.DismissToastCommand.Execute(null);
        viewModel.Tags.Single(t => t.Name == "Transporte").ToggleChartFilterCommand.Execute(null);
        Pump();
        var chart = window.FindDescendantOfType<ColumnChart>()!;
        window.MouseMove(chart.TranslatePoint(new Point(chart.Bounds.Width * 0.62, chart.Bounds.Height * 0.6), window)!.Value, RawInputModifiers.None);
        Pump();
        Frame(window);

        Assert.True(viewModel.Tags.Single(t => t.Name == "Transporte").UsageCount > 10);
    }

    private void Frame(Window window)
    {
        Pump();
        window.CaptureRenderedFrame()?.Save(Path.Combine(_frames, $"{++_frame:00}.png"), PngBitmapEncoderOptions.Default);
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private sealed class NoFilePicker : IFilePicker
    {
        public Task<IReadOnlyList<string>> PickPdfFilesAsync() => Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class NoPasswordPrompt : IPasswordPrompt
    {
        public Task<string?> AskAsync(string fileName, bool previousAttemptFailed) => Task.FromResult<string?>(null);
    }
}
