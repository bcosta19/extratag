using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Extratag.App.Views;

/// <summary>Janela modal que pede a senha de um PDF. Fecha devolvendo a senha, ou null.</summary>
public partial class PasswordDialog : Window
{
    // O carregador de XAML e o previewer das IDEs exigem um construtor sem parâmetros.
    public PasswordDialog()
        : this("arquivo.pdf", previousAttemptFailed: false)
    {
    }

    public PasswordDialog(string fileName, bool previousAttemptFailed)
    {
        InitializeComponent();
        Heading.Text = previousAttemptFailed ? "Senha não confere" : "Este PDF tem senha";
        Message.Text = previousAttemptFailed
            ? $"A senha não abriu \"{fileName}\". Tente de novo."
            : $"\"{fileName}\" é protegido. Digite a senha para importar.";
        Opened += (_, _) => PasswordBox.Focus();
    }

    private void OnOpen(object? sender, RoutedEventArgs e) =>
        Close(string.IsNullOrEmpty(PasswordBox.Text) ? null : PasswordBox.Text);

    private void OnSkip(object? sender, RoutedEventArgs e) => Close(null);
}
