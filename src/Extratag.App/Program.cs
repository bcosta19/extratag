using Avalonia;

namespace Extratag.App;

internal static class Program
{
    // Não use APIs do Avalonia antes de AppMain: o framework ainda não foi inicializado.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Também usado pelo previewer de XAML das IDEs.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
