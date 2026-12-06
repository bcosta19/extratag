using Avalonia.Controls;
using Extratag.App.Views;

namespace Extratag.App.Services;

/// <summary>Pergunta a senha numa janela modal sobre a janela principal.</summary>
public sealed class DialogPasswordPrompt(Window owner) : IPasswordPrompt
{
    public Task<string?> AskAsync(string fileName, bool previousAttemptFailed) =>
        new PasswordDialog(fileName, previousAttemptFailed).ShowDialog<string?>(owner);
}
