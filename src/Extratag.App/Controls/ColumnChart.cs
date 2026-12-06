using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Extratag.Core.Reports;

namespace Extratag.App.Controls;

/// <summary>
/// Gráfico de colunas desenhado direto no <see cref="DrawingContext"/>.
/// </summary>
/// <remarks>
/// Um controle próprio em vez de uma biblioteca de gráficos: zero dependência, e serve de
/// exemplo de como o Avalonia renderiza. O fluxo é: propriedades (StyledProperty) mudam,
/// <c>AffectsRender</c> invalida o desenho e o Avalonia chama <see cref="Render"/> de novo.
/// Especificação visual: colunas finas (até 24px) com topo arredondado e base reta,
/// grade discreta de 1px, valores do eixo redondos, tooltip ao passar o mouse e o maior
/// valor rotulado no topo da coluna.
/// </remarks>
public sealed class ColumnChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<ChartPoint>?> PointsProperty =
        AvaloniaProperty.Register<ColumnChart, IReadOnlyList<ChartPoint>?>(nameof(Points));

    public static readonly StyledProperty<IBrush?> BarBrushProperty =
        AvaloniaProperty.Register<ColumnChart, IBrush?>(nameof(BarBrush), Brushes.SteelBlue);

    public static readonly StyledProperty<IBrush?> BarHoverBrushProperty =
        AvaloniaProperty.Register<ColumnChart, IBrush?>(nameof(BarHoverBrush), Brushes.RoyalBlue);

    public static readonly StyledProperty<IBrush?> HoverBandBrushProperty =
        AvaloniaProperty.Register<ColumnChart, IBrush?>(nameof(HoverBandBrush));

    public static readonly StyledProperty<IBrush?> GridBrushProperty =
        AvaloniaProperty.Register<ColumnChart, IBrush?>(nameof(GridBrush), Brushes.LightGray);

    public static readonly StyledProperty<IBrush?> BaselineBrushProperty =
        AvaloniaProperty.Register<ColumnChart, IBrush?>(nameof(BaselineBrush), Brushes.Gray);

    public static readonly StyledProperty<IBrush?> LabelBrushProperty =
        AvaloniaProperty.Register<ColumnChart, IBrush?>(nameof(LabelBrush), Brushes.Gray);

    public static readonly StyledProperty<IBrush?> TextBrushProperty =
        AvaloniaProperty.Register<ColumnChart, IBrush?>(nameof(TextBrush), Brushes.Black);

    public static readonly StyledProperty<IBrush?> TooltipBackgroundProperty =
        AvaloniaProperty.Register<ColumnChart, IBrush?>(nameof(TooltipBackground), Brushes.White);

    public static readonly StyledProperty<IBrush?> TooltipBorderBrushProperty =
        AvaloniaProperty.Register<ColumnChart, IBrush?>(nameof(TooltipBorderBrush), Brushes.LightGray);

    public static readonly StyledProperty<string> EmptyTextProperty =
        AvaloniaProperty.Register<ColumnChart, string>(nameof(EmptyText), "Sem dados");

    /// <summary>Duração da transição quando os dados mudam. Zero desliga a animação (usado nos testes).</summary>
    public static readonly StyledProperty<TimeSpan> AnimationDurationProperty =
        AvaloniaProperty.Register<ColumnChart, TimeSpan>(nameof(AnimationDuration), TimeSpan.FromMilliseconds(260));

    private const double MaxBarWidth = 24;
    private const double CornerRadius = 4;
    private const double AxisFontSize = 11;
    private const double TooltipFontSize = 12;

    // Estado da animação: valores e máximo do eixo de onde a transição parte e para onde vai.
    private double[] _from = [];
    private double[] _to = [];
    private double _fromMax = 1;
    private double _toMax = 1;
    private double _progress = 1;
    private TimeSpan? _animationStart;
    private bool _frameRequested;
    private int _hoverIndex = -1;

    static ColumnChart()
    {
        AffectsRender<ColumnChart>(BarBrushProperty, BarHoverBrushProperty, HoverBandBrushProperty, GridBrushProperty,
            BaselineBrushProperty, LabelBrushProperty, TextBrushProperty, TooltipBackgroundProperty,
            TooltipBorderBrushProperty, EmptyTextProperty);
    }

    public IReadOnlyList<ChartPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public IBrush? BarBrush { get => GetValue(BarBrushProperty); set => SetValue(BarBrushProperty, value); }

    public IBrush? BarHoverBrush { get => GetValue(BarHoverBrushProperty); set => SetValue(BarHoverBrushProperty, value); }

    public IBrush? HoverBandBrush { get => GetValue(HoverBandBrushProperty); set => SetValue(HoverBandBrushProperty, value); }

    public IBrush? GridBrush { get => GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }

    public IBrush? BaselineBrush { get => GetValue(BaselineBrushProperty); set => SetValue(BaselineBrushProperty, value); }

    public IBrush? LabelBrush { get => GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }

    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    public IBrush? TooltipBackground { get => GetValue(TooltipBackgroundProperty); set => SetValue(TooltipBackgroundProperty, value); }

    public IBrush? TooltipBorderBrush { get => GetValue(TooltipBorderBrushProperty); set => SetValue(TooltipBorderBrushProperty, value); }

    public string EmptyText { get => GetValue(EmptyTextProperty); set => SetValue(EmptyTextProperty, value); }

    public TimeSpan AnimationDuration { get => GetValue(AnimationDurationProperty); set => SetValue(AnimationDurationProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PointsProperty)
            StartTransition();
    }

    /// <summary>
    /// Parte dos valores que estão na tela agora. Se a quantidade de colunas mudou
    /// (ex.: trocou mês por semana), as colunas novas crescem a partir do zero.
    /// </summary>
    private void StartTransition()
    {
        var points = Points ?? [];
        var current = CurrentValues();
        var target = points.Select(p => p.Value).ToArray();

        _from = current.Length == target.Length ? current : new double[target.Length];
        _fromMax = current.Length == target.Length ? CurrentMax() : NiceScale(target.DefaultIfEmpty(0).Max()).Max;
        _to = target;
        _toMax = NiceScale(target.DefaultIfEmpty(0).Max()).Max;
        _hoverIndex = Math.Min(_hoverIndex, target.Length - 1);

        if (AnimationDuration <= TimeSpan.Zero || TopLevel.GetTopLevel(this) is null)
        {
            _progress = 1;
            InvalidateVisual();
            return;
        }

        _progress = 0;
        _animationStart = null;
        RequestFrame();
    }

    private void RequestFrame()
    {
        if (_frameRequested || TopLevel.GetTopLevel(this) is not { } topLevel)
            return;
        _frameRequested = true;
        topLevel.RequestAnimationFrame(OnAnimationFrame);
    }

    private void OnAnimationFrame(TimeSpan timestamp)
    {
        _frameRequested = false;
        _animationStart ??= timestamp;
        var elapsed = (timestamp - _animationStart.Value).TotalMilliseconds;
        _progress = Math.Clamp(elapsed / AnimationDuration.TotalMilliseconds, 0, 1);
        InvalidateVisual();
        if (_progress < 1)
            RequestFrame();
    }

    // Easing "ease-out cubic": começa rápido e desacelera no fim.
    private double Eased => 1 - Math.Pow(1 - _progress, 3);

    private double[] CurrentValues()
    {
        var t = Eased;
        var values = new double[_to.Length];
        for (var i = 0; i < values.Length; i++)
            values[i] = _from.Length == _to.Length ? _from[i] + ((_to[i] - _from[i]) * t) : _to[i] * t;
        return values;
    }

    private double CurrentMax() => _fromMax + ((_toMax - _fromMax) * Eased);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var layout = ComputeLayout();
        var index = layout is null ? -1 : layout.Value.SlotAt(e.GetPosition(this));
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverIndex = -1;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        // Fundo transparente "pintado" para o controle receber eventos de mouse em toda a área.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        var points = Points ?? [];
        if (points.Count == 0 || points.All(p => p.Value <= 0))
        {
            var empty = Text(EmptyText, 13, LabelBrush);
            context.DrawText(empty, new Point((Bounds.Width - empty.Width) / 2, (Bounds.Height - empty.Height) / 2));
            return;
        }

        if (ComputeLayout() is not { } layout)
            return;

        DrawGridAndAxis(context, layout);
        var values = CurrentValues();
        DrawBars(context, layout, values);
        DrawXLabels(context, layout, points);

        if (_hoverIndex >= 0 && _hoverIndex < points.Count)
            DrawTooltip(context, layout, points[_hoverIndex], values[_hoverIndex]);
        else
            DrawMaxLabel(context, layout, points, values);
    }

    private void DrawGridAndAxis(DrawingContext context, ChartLayout layout)
    {
        var gridPen = new Pen(GridBrush, 1);
        var (_, step) = NiceScale(_toMax);
        var max = layout.Max;

        for (var tick = 0.0; tick <= max + (step / 2); tick += step)
        {
            var y = Snap(layout.YFor(tick));
            if (tick > 0)
                context.DrawLine(gridPen, new Point(layout.Plot.Left, y), new Point(layout.Plot.Right, y));

            var label = Text(Money.Axis(tick, _toMax), AxisFontSize, LabelBrush);
            context.DrawText(label, new Point(layout.Plot.Left - label.Width - 8, y - (label.Height / 2)));
        }

        var baseline = Snap(layout.Plot.Bottom);
        context.DrawLine(new Pen(BaselineBrush, 1), new Point(layout.Plot.Left, baseline), new Point(layout.Plot.Right, baseline));
    }

    private void DrawBars(DrawingContext context, ChartLayout layout, double[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            var slot = layout.SlotRect(i);
            if (i == _hoverIndex && HoverBandBrush is not null)
                context.FillRectangle(HoverBandBrush, slot);

            var top = layout.YFor(values[i]);
            var height = layout.Plot.Bottom - top;
            if (height < 0.5)
                continue;

            var x = slot.Left + ((slot.Width - layout.BarWidth) / 2);
            var rect = new Rect(x, top, layout.BarWidth, height);
            var radius = Math.Min(CornerRadius, Math.Min(layout.BarWidth / 2, height));
            var corner = new Vector(radius, radius);

            // Topo arredondado, base reta apoiada na linha de base.
            var shape = new RoundedRect(rect, corner, corner, default, default);
            context.DrawRectangle(i == _hoverIndex ? BarHoverBrush : BarBrush, null, shape);
        }
    }

    private void DrawXLabels(DrawingContext context, ChartLayout layout, IReadOnlyList<ChartPoint> points)
    {
        var labels = points.Select(p => Text(p.Label, AxisFontSize, LabelBrush)).ToList();
        var widest = labels.Max(l => l.Width);

        // Pula rótulos quando não cabem todos lado a lado.
        var every = Math.Max(1, (int)Math.Ceiling((widest + 10) / layout.SlotWidth));
        for (var i = 0; i < labels.Count; i += every)
        {
            var slot = layout.SlotRect(i);
            var x = Math.Clamp(slot.Center.X - (labels[i].Width / 2), 0, Bounds.Width - labels[i].Width);
            context.DrawText(labels[i], new Point(x, layout.Plot.Bottom + 6));
        }
    }

    /// <summary>Rótulo seletivo: só o maior valor ganha número em cima da coluna.</summary>
    private void DrawMaxLabel(DrawingContext context, ChartLayout layout, IReadOnlyList<ChartPoint> points, double[] values)
    {
        if (_progress < 1)
            return;

        var index = Array.IndexOf(values, values.Max());
        var text = Text(Money.Format((decimal)points[index].Value), AxisFontSize, TextBrush, FontWeight.SemiBold);
        var center = layout.SlotRect(index).Center.X;
        var x = Math.Clamp(center - (text.Width / 2), layout.Plot.Left, Bounds.Width - text.Width);
        var y = Math.Max(0, layout.YFor(values[index]) - text.Height - 4);
        context.DrawText(text, new Point(x, y));
    }

    private void DrawTooltip(DrawingContext context, ChartLayout layout, ChartPoint point, double value)
    {
        var title = Text(point.Title, TooltipFontSize, TextBrush, FontWeight.SemiBold);
        var detail = Text(point.Detail, TooltipFontSize, LabelBrush);
        const double padding = 8;
        var width = Math.Max(title.Width, detail.Width) + (padding * 2);
        var height = title.Height + detail.Height + 2 + (padding * 2);

        // Fica acima da coluna, sem sair da área do controle.
        var slot = layout.SlotRect(_hoverIndex);
        var x = Math.Clamp(slot.Center.X - (width / 2), 0, Math.Max(0, Bounds.Width - width));
        var y = Math.Clamp(layout.YFor(value) - height - 8, 0, Math.Max(0, Bounds.Height - height));
        var box = new Rect(x, y, width, height);

        context.DrawRectangle(TooltipBackground, new Pen(TooltipBorderBrush, 1), new RoundedRect(box, 6));
        context.DrawText(title, new Point(x + padding, y + padding));
        context.DrawText(detail, new Point(x + padding, y + padding + title.Height + 2));
    }

    private ChartLayout? ComputeLayout()
    {
        var count = _to.Length;
        if (count == 0 || Bounds.Width < 80 || Bounds.Height < 60)
            return null;

        var max = Math.Max(CurrentMax(), 1);
        var widestTick = Text(Money.Axis(_toMax, _toMax), AxisFontSize, LabelBrush).Width;
        var labelHeight = Text("0", AxisFontSize, LabelBrush).Height;

        var plot = new Rect(
            x: widestTick + 14,
            y: labelHeight + 8, // espaço para o rótulo do maior valor
            width: Math.Max(10, Bounds.Width - widestTick - 22),
            height: Math.Max(10, Bounds.Height - (labelHeight * 2) - 18));

        var slotWidth = plot.Width / count;
        var barWidth = Math.Clamp(slotWidth * 0.6, 1, MaxBarWidth);
        return new ChartLayout(plot, slotWidth, barWidth, max, count);
    }

    /// <summary>Escala "bonita" para o eixo: passos de 1, 2 ou 5 × 10ⁿ, com 4 divisões.</summary>
    private static (double Max, double Step) NiceScale(double maxValue)
    {
        if (maxValue <= 0)
            return (1, 0.25);

        var rawStep = maxValue / 4;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(rawStep)));
        var normalized = rawStep / magnitude;
        var nice = normalized <= 1 ? 1 : normalized <= 2 ? 2 : normalized <= 2.5 ? 2.5 : normalized <= 5 ? 5 : 10;
        var step = nice * magnitude;
        return (Math.Ceiling(maxValue / step) * step, step);
    }

    // Linhas de 1px ficam nítidas quando caem no meio do pixel.
    private static double Snap(double y) => Math.Round(y) + 0.5;

    private FormattedText Text(string text, double size, IBrush? brush, FontWeight weight = FontWeight.Normal) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, weight), size, brush ?? Brushes.Gray);

    private readonly record struct ChartLayout(Rect Plot, double SlotWidth, double BarWidth, double Max, int Count)
    {
        public double YFor(double value) => Plot.Bottom - (Math.Clamp(value / Max, 0, 1) * Plot.Height);

        public Rect SlotRect(int index) => new(Plot.Left + (SlotWidth * index), Plot.Top, SlotWidth, Plot.Height);

        /// <summary>A área de clique é a faixa inteira da coluna, maior que a própria barra.</summary>
        public int SlotAt(Point point)
        {
            if (point.X < Plot.Left || point.X > Plot.Right || point.Y < 0 || point.Y > Plot.Bottom)
                return -1;
            return Math.Clamp((int)((point.X - Plot.Left) / SlotWidth), 0, Count - 1);
        }
    }
}
