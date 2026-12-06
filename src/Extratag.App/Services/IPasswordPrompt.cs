namespace Extratag.App.Services;

/// <summary>
/// Pede a senha de um PDF protegido, só quando a importação descobre que precisa dela.
/// Interface pelo mesmo motivo do <see cref="IFilePicker"/>: o ViewModel não conhece janelas.
/// </summary>
public interface IPasswordPrompt
{
    /// <summary>Devolve a senha digitada, ou null se a pessoa preferir pular o arquivo.</summary>
    /// <param name="fileName">Arquivo que pediu senha, para mostrar na pergunta.</param>
    /// <param name="previousAttemptFailed">A última senha tentada não abriu o PDF.</param>
    Task<string?> AskAsync(string fileName, bool previousAttemptFailed);
}
