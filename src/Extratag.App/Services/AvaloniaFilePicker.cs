using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Extratag.App.Services;

/// <summary>Seletor nativo do sistema (Windows, portal do Linux ou macOS) via StorageProvider.</summary>
public sealed class AvaloniaFilePicker(TopLevel topLevel) : IFilePicker
{
    private static readonly FilePickerFileType Pdf = new("PDF")
    {
        Patterns = ["*.pdf", "*.PDF"],
        MimeTypes = ["application/pdf"],
        AppleUniformTypeIdentifiers = ["com.adobe.pdf"],
    };

    public async Task<IReadOnlyList<string>> PickPdfFilesAsync()
    {
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Escolha extratos e faturas em PDF",
            AllowMultiple = true,
            FileTypeFilter = [Pdf],
        });

        return [.. files.Select(file => file.TryGetLocalPath()).OfType<string>()];
    }
}
