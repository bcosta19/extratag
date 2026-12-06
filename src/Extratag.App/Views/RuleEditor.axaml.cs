using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Extratag.App.ViewModels;

namespace Extratag.App.Views;

public partial class RuleEditor : UserControl
{
    public RuleEditor()
    {
        InitializeComponent();
        PatternBox.KeyDown += OnPatternKeyDown;
    }

    // O conteúdo de um Flyout entra na árvore visual cada vez que ele abre: é a hora de
    // pôr o cursor no campo, com o texto proposto já selecionado para digitar por cima.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        PatternBox.Focus();
        PatternBox.SelectAll();
    }

    private void OnPatternKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not MainWindowViewModel viewModel)
            return;

        e.Handled = true;
        if (viewModel.CreateRuleCommand.CanExecute(null))
        {
            viewModel.CreateRuleCommand.Execute(null);
            ClosePopup();
        }
    }

    // O botão executa o comando pelo binding; o clique só fecha o formulário.
    private void OnCreate(object? sender, RoutedEventArgs e) => ClosePopup();

    private void OnCancel(object? sender, RoutedEventArgs e) => ClosePopup();

    /// <summary>Fecha o Flyout: fechar o Popup que o contém avisa o Flyout.</summary>
    private void ClosePopup() => this.FindLogicalAncestorOfType<Popup>()?.Close();
}
