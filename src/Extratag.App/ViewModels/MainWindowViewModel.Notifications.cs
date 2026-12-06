using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Extratag.App.ViewModels;

// Aviso no rodapé da lista ("toast"), com botão "Desfazer" quando a ação permite.
// Desfazer é mais gentil que pedir confirmação: a ação acontece na hora e quem errou volta
// atrás com um clique (ou Ctrl+Z). Só a última ação pode ser desfeita.
public sealed partial class MainWindowViewModel
{
    private Func<Task>? _undo;
    private CancellationTokenSource? _toastTimer;

    /// <summary>Quanto tempo o aviso fica na tela. Null: até ser fechado (usado nos testes).</summary>
    public TimeSpan? ToastDuration { get; set; } = TimeSpan.FromSeconds(6);

    /// <summary>Texto do último aviso (resultado da importação, erro, ação feita).</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsToastVisible { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    public partial bool CanUndo { get; private set; }

    /// <summary>Mostra um aviso, opcionalmente com "Desfazer".</summary>
    /// <param name="sticky">Fica até o próximo aviso (progresso da importação, erro grave).</param>
    private void Notify(string message, Func<Task>? undo = null, bool sticky = false)
    {
        _toastTimer?.Cancel();
        _toastTimer?.Dispose();
        _toastTimer = null;

        Status = message;
        _undo = undo;
        CanUndo = undo is not null;
        IsToastVisible = message.Length > 0;

        if (!sticky && IsToastVisible && ToastDuration is { } duration)
        {
            // Mensagem longa (resultado de vários arquivos) ganha o dobro do tempo.
            _toastTimer = new CancellationTokenSource();
            _ = HideToastAfterAsync(message.Length > 90 ? duration * 2 : duration, _toastTimer.Token);
        }
    }

    private async Task HideToastAfterAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
            DismissToast();
        }
        catch (OperationCanceledException)
        {
            // Outro aviso chegou antes e reiniciou a contagem.
        }
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task UndoAsync()
    {
        var undo = _undo;
        if (undo is null)
            return;

        // Limpa antes de executar: um segundo clique não pode desfazer duas vezes.
        _undo = null;
        CanUndo = false;
        Notify("Desfeito.");
        await undo();
    }

    [RelayCommand]
    private void DismissToast()
    {
        IsToastVisible = false;
        _undo = null;
        CanUndo = false;
    }
}
