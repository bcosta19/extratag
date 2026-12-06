using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Extratag.App.Controls;

/// <summary>Barra horizontal fina (8px, pontas arredondadas) que mostra uma fração de 0 a 1.</summary>
public sealed class MeterBar : Control
{
    public static readonly StyledProperty<double> FractionProperty =
        AvaloniaProperty.Register<MeterBar, double>(nameof(Fraction));

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<MeterBar, IBrush?>(nameof(Fill), Brushes.SteelBlue);

    public static readonly StyledProperty<IBrush?> TrackProperty =
        AvaloniaProperty.Register<MeterBar, IBrush?>(nameof(Track), Brushes.LightGray);

    static MeterBar()
    {
        AffectsRender<MeterBar>(FractionProperty, FillProperty, TrackProperty);
    }

    public double Fraction { get => GetValue(FractionProperty); set => SetValue(FractionProperty, value); }

    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(0, 8);

    public override void Render(DrawingContext context)
    {
        var height = Bounds.Height;
        var radius = height / 2;
        context.DrawRectangle(Track, null, new RoundedRect(new Rect(Bounds.Size), radius));

        var width = Bounds.Width * Math.Clamp(Fraction, 0, 1);
        if (width > 0)
            context.DrawRectangle(Fill, null, new RoundedRect(new Rect(0, 0, Math.Max(width, height), height), radius));
    }
}
