namespace Extratag.App.ViewModels;

/// <summary>
/// O que uma linha da lista pede à janela principal. Uma interface em vez de vários
/// delegates soltos no construtor: fica explícito quem atende e o que cada um faz.
/// </summary>
public interface IRowActions
{
    /// <summary>A caixa "ignorar" mudou: refaz totais e grava.</summary>
    void IgnoredChanged(TransactionRowViewModel row);

    /// <summary>Clique na sugestão: vira etiqueta.</summary>
    Task AcceptSuggestionAsync(TransactionRowViewModel row);

    /// <summary>✕ na sugestão: recusa para este lançamento.</summary>
    void DismissSuggestion(TransactionRowViewModel row);
}
