using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(Extratag.App.Tests.TestAppBuilder))]

namespace Extratag.App.Tests;

/// <summary>
/// Sobe o app sem janela real. UseHeadlessDrawing = false mantém a renderização Skia,
/// então dá para capturar a imagem da janela como ela apareceria na tela.
/// </summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont();
}
