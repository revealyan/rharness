using System.Windows.Input;

namespace Rharness.Presentation;

/// <summary>
/// Команда view-model без внешних пакетов: <see cref="CanExecute"/> + асинхронный <see cref="ExecuteAsync"/>.
/// Реализует <see cref="ICommand"/> из базовой библиотеки (System.Windows.Input, не Avalonia) — Desktop биндит
/// <c>Button.Command</c> напрямую. Синхронный <see cref="ICommand.Execute"/> запускает <see cref="ExecuteAsync"/>
/// без ожидания; пока команда выполняется, <see cref="CanExecute"/> false (защита от двойного клика).
/// Исключение не рвёт приложение: попадает в <see cref="LastError"/> и <see cref="Failed"/>,
/// <see cref="ExecuteAsync"/> его не пробрасывает — ожидаемые ошибки view-model показывает текстом сам.
/// Потоки: старт команды — в потоке вызывающего (UI, кнопка гаснет сразу); работа чаще всего ждёт канал и
/// заканчивается в пуле, поэтому завершение (сброс <see cref="IsRunning"/> и <see cref="CanExecuteChanged"/>)
/// уходит через <see cref="IUiDispatcher.Post"/> — UI принимает изменения только в своём потоке.
/// </summary>
public sealed class RharnessCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _canExecute;
    private readonly IUiDispatcher _dispatcher;
    private bool _isRunning;

    /// <param name="execute">Асинхронная работа команды.</param>
    /// <param name="canExecute">Условие доступности; null — всегда true (кроме времени выполнения).</param>
    /// <param name="dispatcher">Куда постить завершение; null — синхронно, в потоке завершения (тесты без окна).</param>
    public RharnessCommand(Func<Task> execute, Func<bool>? canExecute = null, IUiDispatcher? dispatcher = null)
    {
        _execute = execute;
        _canExecute = canExecute;
        _dispatcher = dispatcher ?? SynchronousDispatcher.Instance;
    }

    public event EventHandler? CanExecuteChanged;

    /// <summary>Команда упала с исключением — в лог оболочки.</summary>
    public event Action<Exception>? Failed;

    /// <summary>Последнее исключение (null — прошлый запуск прошёл чисто).</summary>
    public Exception? LastError { get; private set; }

    /// <summary>Команда выполняется сейчас (до тех пор, пока UI-поток не обработает завершение).</summary>
    public bool IsRunning => _isRunning;

    /// <summary>Можно ли выполнить: не занято и условие (если есть) истинно.</summary>
    public bool CanExecute => !_isRunning && (_canExecute?.Invoke() ?? true);

    bool ICommand.CanExecute(object? parameter) => CanExecute;

    /// <summary>Выполняет команду; ошибки — в <see cref="LastError"/>/<see cref="Failed"/>, не в caller. Отмена — не ошибка.</summary>
    public async Task ExecuteAsync()
    {
        if (!CanExecute)
        {
            return;
        }

        _isRunning = true;
        RaiseCanExecuteChanged();
        try
        {
            await _execute().ConfigureAwait(false);
            LastError = null;
        }
        catch (OperationCanceledException)
        {
            // отмена — ожидаемый исход, не ошибка
        }
        catch (Exception e)
        {
            LastError = e;
            Failed?.Invoke(e);
        }
        finally
        {
            _dispatcher.Post(() =>
            {
                _isRunning = false;
                RaiseCanExecuteChanged();
            });
        }
    }

    void ICommand.Execute(object? parameter) => _ = ExecuteAsync();

    /// <summary>Дергает view-model, когда изменилось условие <see cref="CanExecute"/>.</summary>
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
