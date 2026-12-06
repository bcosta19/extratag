using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Extratag.Core.Domain;

namespace Extratag.App.Converters;

/// <summary>
/// Converte a posição de cor de uma etiqueta (<see cref="Tag.ColorSlot"/>) no pincel do
/// tema atual ("Tag0Brush"... definido em Styles/Palette.axaml).
/// </summary>
public sealed class TagColorConverter : IValueConverter
{
    public static TagColorConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value is int slot and >= 0 and < Tag.PaletteSize ? $"Tag{slot}Brush" : "TagNeutralBrush";
        var app = Application.Current;
        return app is not null && app.TryGetResource(key, app.ActualThemeVariant, out var resource) && resource is IBrush brush
            ? brush
            : Brushes.Gray;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
