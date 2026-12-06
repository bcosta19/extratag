using Extratag.Core.Domain;
using Extratag.Core.Reports;

namespace Extratag.App.ViewModels;

/// <summary>Opção do seletor "tipo de documento" na importação.</summary>
public sealed record ImportKindOption(string Label, DocumentKind Value)
{
    public static IReadOnlyList<ImportKindOption> All { get; } =
    [
        new("Automático (recomendado)", DocumentKind.Auto),
        new("Extrato bancário", DocumentKind.BankStatement),
        new("Fatura de cartão", DocumentKind.CreditCardBill),
    ];

    public override string ToString() => Label;
}

/// <summary>Opção do seletor "agrupar por" do gráfico.</summary>
public sealed record GranularityOption(string Label, Granularity Value)
{
    public static IReadOnlyList<GranularityOption> All { get; } =
    [
        new("Mês", Granularity.Month),
        new("Semana", Granularity.Week),
        new("Dia", Granularity.Day),
    ];

    public override string ToString() => Label;
}

/// <summary>Uma linha da lista "gastos por etiqueta" ao lado do gráfico.</summary>
public sealed record TagTotalViewModel(string Name, int ColorSlot, string TotalText, string CountText, double Fraction);

/// <summary>Uma linha da lista de atalhos (botão "?").</summary>
public sealed record ShortcutViewModel(string Keys, string Action)
{
    public static IReadOnlyList<ShortcutViewModel> All { get; } =
    [
        new("Clique", "Seleciona um lançamento"),
        new("Ctrl/Shift + clique", "Seleciona vários (ou use a caixa à esquerda)"),
        new("Ctrl+A", "Seleciona todos da lista"),
        new("Esc", "Limpa a seleção"),
        new("Alt+1 … Alt+9", "Aplica ou retira a etiqueta daquela posição"),
        new("Enter", "Aceita a sugestão dos selecionados"),
        new("Delete", "Exclui os selecionados"),
        new("Ctrl+Z", "Desfaz a última ação"),
        new("Ctrl+F", "Vai para a busca"),
        new("Botão direito", "Na etiqueta do painel: excluir"),
    ];
}
