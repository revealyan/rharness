using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Чат: Esc во время хода — «Прервать» (features 1.18, ответ владельца 6: как в Claude Code CLI). Всплывающая фаза —
/// Esc, уже обработанный полем (правка имени в шапке, поиск), сюда не доходит; Esc в поле ввода — тоже прерывает
/// (CLI так же), реплика из очереди супервизора возвращается в инпут уведомлением.
/// </summary>
public partial class ChatView : UserControl
{
    public ChatView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !e.Handled && DataContext is Rharness.Presentation.AppViewModel { Shell.ActiveSession: { InterruptCommand: { CanExecute: true } interrupt } })
        {
            e.Handled = true;
            _ = interrupt.ExecuteAsync();
        }
    }
}
