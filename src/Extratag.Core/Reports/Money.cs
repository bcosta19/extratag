using System.Globalization;

namespace Extratag.Core.Reports;

/// <summary>Formatação de valores em reais, sempre no padrão brasileiro.</summary>
public static class Money
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"R$ 1.234,56" (valor absoluto).</summary>
    public static string Format(decimal value) => $"R$ {Math.Abs(value).ToString("#,##0.00", PtBr)}";

    /// <summary>"−R$ 50,00" ou "+R$ 6.500,00": o sinal fica visível, não só a cor.</summary>
    public static string WithSign(decimal value) => value switch
    {
        < 0 => $"−{Format(value)}",
        > 0 => $"+{Format(value)}",
        _ => Format(value),
    };

    /// <summary>Rótulo de eixo: valores redondos, por extenso abaixo de 10 mil e compactos acima ("R$ 12 mil").</summary>
    public static string Axis(double value, double axisMax) =>
        axisMax >= 10_000
            ? $"R$ {(value / 1000).ToString("#,##0.#", PtBr)} mil"
            : $"R$ {value.ToString("#,##0", PtBr)}";
}
