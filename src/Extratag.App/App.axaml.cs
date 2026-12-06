using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Extratag.App.Services;
using Extratag.App.ViewModels;
using Extratag.App.Views;
using Extratag.Core.Import;
using Extratag.Core.Persistence;

namespace Extratag.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Raiz de composição: o único lugar que sabe quais implementações concretas usar.
    /// O resto do código recebe as dependências pelo construtor.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? [];

            // --demo: banco temporário com os PDFs fictícios já importados, apagado ao fechar.
            // Bom para experimentar sem misturar nada com os seus dados.
            var isDemo = args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
            var databasePath = isDemo
                ? Path.Combine(Path.GetTempPath(), $"extratag-demo-{Guid.NewGuid():N}.db")
                : LedgerStore.DefaultDatabasePath;

            var store = new LedgerStore(databasePath);
            var window = new MainWindow();
            var viewModel = new MainWindowViewModel(
                store,
                new ImportService(store),
                new AvaloniaFilePicker(window),
                new DialogPasswordPrompt(window),
                new EmbeddedDemoData())
            {
                IsDemo = isDemo,
            };
            window.DataContext = viewModel;

            // PDFs passados na linha de comando são importados ao abrir ("Abrir com..." ou dotnet run -- arquivo.pdf).
            var startupFiles = args.Where(arg => arg.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)).ToList();
            window.Opened += async (_, _) =>
            {
                await viewModel.LoadAsync();
                if (isDemo)
                    await viewModel.ImportDemoAsync();
                if (startupFiles.Count > 0)
                    await viewModel.ImportFilesAsync(startupFiles);
            };

            desktop.Exit += (_, _) =>
            {
                viewModel.Dispose();
                if (isDemo)
                    store.DeleteDatabaseFiles();
            };
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
