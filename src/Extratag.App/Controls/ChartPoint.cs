namespace Extratag.App.Controls;

/// <summary>Uma coluna do gráfico.</summary>
/// <param name="Label">Rótulo curto no eixo X ("dez/26").</param>
/// <param name="Title">Primeira linha do tooltip ("Dezembro de 2026").</param>
/// <param name="Detail">Segunda linha do tooltip ("R$ 1.234,56 · 42 lançamentos").</param>
public sealed record ChartPoint(string Label, double Value, string Title, string Detail);
