using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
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
using Extratag.SampleData;
using Microsoft.Data.Sqlite;

namespace Extratag.App.Tests;

/// <summary>
/// Teste de ponta a ponta que captura a janela e a posição dos controles destacados no
/// GIF do README. O seletor de arquivos devolve apenas os PDFs fictícios.
/// </summary>
public sealed class ReadmeTourTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("extratag-tour-").FullName;
    private readonly string _frames = Path.Combine(AppContext.BaseDirectory, "screenshots", "tour");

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

        var files = new List<string>();
        foreach (var (name, content) in SamplePdfFactory.DemoSet())
        {
            var path = Path.Combine(_directory, name);
            File.WriteAllBytes(path, content);
            files.Add(path);
        }
        var store = new LedgerStore(Path.Combine(_directory, "tour.db"));
        var viewModel = new MainWindowViewModel(store, new ImportService(store), new SampleFilePicker(files), new NoPasswordPrompt(), new EmbeddedDemoData())
        {
            // Espera o treino real no ponto do roteiro em que as sugestões precisam aparecer.
            SuggestionRefreshDelay = null,
            ToastDuration = null,
        };
        var window = new MainWindow { DataContext = viewModel, Width = 1180, Height = 840 };
        try
        {
            window.Show();
            await viewModel.LoadAsync();
            var chart = window.FindDescendantOfType<ColumnChart>()!;
            chart.AnimationDuration = TimeSpan.Zero;
            var import = ButtonFor(window, viewModel.ImportCommand);
            Frame(window, "importar", import);
            Click(window, import);
            await viewModel.ImportCommand.ExecutionTask!;
            Assert.True(viewModel.AllCount > 100);
            Pump();

            var search = window.FindControl<TextBox>("SearchBox")!;
            Frame(window, "lancamentos", search);
            viewModel.DismissToastCommand.Execute(null);
            var list = window.FindControl<ListBox>("TransactionList")!;
            var tagName = window.GetVisualDescendants().OfType<TextBox>()
                .Single(c => AutomationProperties.GetName(c) == "Nome da nova etiqueta");
            var createTag = ButtonFor(window, viewModel.CreateTagCommand);
            foreach (var (tag, query, frame) in new[] { ("Transporte", "uber", "transporte"), ("Mercado", "supermercado", "mercado") })
            {
                Assert.True(search.Focus());
                Frame(window, $"{frame}-0");
                window.KeyTextInput(query);
                Pump();
                var checkboxes = Enumerable.Range(0, 3).Select(row =>
                    list.ContainerFromIndex(row)!.GetVisualDescendants().OfType<CheckBox>()
                        .First(c => AutomationProperties.GetName(c) == "Selecionar lançamento")).ToArray();
                for (var i = 0; i < checkboxes.Length; i++)
                {
                    Frame(window, $"{frame}-{i + 1}");
                    Click(window, checkboxes[i]);
                }
                Assert.Equal(3, viewModel.Selection.SelectedItems.Count);
                Assert.True(tagName.Focus());
                Frame(window, $"{frame}-4");
                window.KeyTextInput(tag);
                Frame(window, frame, [search, .. checkboxes, tagName, createTag]);
                Click(window, createTag);
                await viewModel.CreateTagCommand.ExecutionTask!;
                Assert.Contains("criada e aplicada a 3", viewModel.Status, StringComparison.Ordinal);
                viewModel.DismissToastCommand.Execute(null);
                Pump();
                Click(window, ButtonFor(window, viewModel.ClearSearchCommand));
            }

            await viewModel.RefreshSuggestionsAsync();
            Pump();
            var suggestedFilter = ButtonFor(window, viewModel.ShowFilterCommand, ListFilter.Suggested);
            Click(window, suggestedFilter);
            // O README promete 18 sugestões a partir de 6 exemplos, todas certas.
            Assert.Equal(18, viewModel.SuggestedCount);
            Assert.Equal(18, viewModel.VisibleRows.Count);
            Assert.All(viewModel.VisibleRows, r => Assert.Equal(
                r.Description.StartsWith("Uber", StringComparison.Ordinal) ? "Transporte" : "Mercado",
                r.SuggestedTag?.Name));
            var suggestionInfo = window.GetVisualDescendants().OfType<TextBlock>()
                .Single(c => c.IsEffectivelyVisible && c.Text == viewModel.SuggestionInfo);
            Frame(window, "sugestoes", suggestedFilter, suggestionInfo);

            var accepted = viewModel.VisibleRows[0];
            Assert.Equal("Transporte", accepted.SuggestedTag?.Name);
            var accept = ButtonFor(list, accepted.AcceptSuggestionCommand);
            Frame(window, "aceitar", accept);
            Click(window, accept);
            await accepted.AcceptSuggestionCommand.ExecutionTask!;
            Assert.Single(accepted.Tags);
            Assert.Equal(17, viewModel.SuggestedCount);

            var refused = viewModel.VisibleRows[0];
            Assert.Equal("Mercado", refused.SuggestedTag?.Name);
            Pump();
            var dismiss = ButtonFor(list, refused.DismissSuggestionCommand);
            Frame(window, "recusar", dismiss);
            Click(window, dismiss);
            Assert.Empty(refused.Tags);
            Assert.Equal(16, viewModel.SuggestedCount);

            Assert.False(viewModel.HasSelection);
            var acceptAll = ButtonFor(window, viewModel.AcceptAllSuggestionsCommand);
            Frame(window, "lote", acceptAll);
            Click(window, acceptAll);
            await viewModel.AcceptAllSuggestionsCommand.ExecutionTask!;
            await viewModel.RefreshSuggestionsAsync();
            Assert.Equal(0, viewModel.SuggestedCount);
            Assert.True(viewModel.IsFilteredEmpty);
            Frame(window, "revisado", ButtonFor(window, viewModel.UndoCommand));

            Click(window, ButtonFor(window, viewModel.ShowFilterCommand, ListFilter.All));
            viewModel.DismissToastCommand.Execute(null);
            var transport = viewModel.Tags.Single(t => t.Name == "Transporte");
            var chartFilter = ButtonFor(window, transport.ToggleChartFilterCommand);
            Click(window, chartFilter);
            Assert.True(transport.UsageCount > 10);
            Assert.True(transport.IsInChartFilter);
            Frame(window, "grafico", chartFilter);
        }
        finally
        {
            window.Close();
        }
    }

    private static Button ButtonFor(Control root, ICommand command, object? parameter = null) =>
        root.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Command == command
            && Equals(b.CommandParameter, parameter));

    private static void Click(Window window, Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Pump();
    }

    private void Frame(Window window, string name, params Control[] highlights)
    {
        Pump();
        using var bitmap = window.CaptureRenderedFrame();
        Assert.NotNull(bitmap);
        bitmap.Save(Path.Combine(_frames, $"{name}.png"), PngBitmapEncoderOptions.Default);

        // Coordenadas da própria janela, para os destaques acompanharem mudanças de layout.
        var bounds = highlights.Select(control =>
        {
            Assert.True(control.IsEffectivelyVisible);
            var origin = control.TranslatePoint(default, window)!.Value;
            return FormattableString.Invariant($"{origin.X:F0} {origin.Y:F0} {origin.X + control.Bounds.Width:F0} {origin.Y + control.Bounds.Height:F0}");
        });
        File.WriteAllLines(Path.Combine(_frames, $"{name}.focus"), bounds);
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private sealed class SampleFilePicker(IReadOnlyList<string> files) : IFilePicker
    {
        public Task<IReadOnlyList<string>> PickPdfFilesAsync() => Task.FromResult(files);
    }

    private sealed class NoPasswordPrompt : IPasswordPrompt
    {
        public Task<string?> AskAsync(string fileName, bool previousAttemptFailed) => Task.FromResult<string?>(null);
    }
}
