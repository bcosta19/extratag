namespace Extratag.Core.Domain;

/// <summary>Etiqueta que o usuário dá a um lançamento para dizer a finalidade do gasto (Mercado, Transporte...).</summary>
public sealed class Tag
{
    /// <summary>Quantidade de cores da paleta categórica. Etiquetas além disso ficam cinza.</summary>
    public const int PaletteSize = 8;

    /// <summary>Cor neutra usada quando as cores da paleta acabam.</summary>
    public const int NeutralColorSlot = -1;

    public int Id { get; set; }

    public string Name { get; set; } = "";

    /// <summary>
    /// Posição na paleta categórica (0 a <see cref="PaletteSize"/> - 1), ou
    /// <see cref="NeutralColorSlot"/>. Guardar a posição, e não a cor, deixa a
    /// interface escolher a variante certa para tema claro ou escuro.
    /// </summary>
    public int ColorSlot { get; set; }

    public List<Transaction> Transactions { get; set; } = [];
}
