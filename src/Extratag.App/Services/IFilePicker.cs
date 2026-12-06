namespace Extratag.App.Services;

/// <summary>
/// Abre o seletor de arquivos. É uma interface para o ViewModel não depender da janela
/// (e para os testes poderem trocar por uma versão falsa).
/// </summary>
public interface IFilePicker
{
    Task<IReadOnlyList<string>> PickPdfFilesAsync();
}
