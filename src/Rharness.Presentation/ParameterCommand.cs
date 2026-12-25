using System.Windows.Input;

namespace Rharness.Presentation;

/// <summary>
/// Синхронная команда с параметром для биндинга (<c>Button.Command</c> + <c>CommandParameter</c>): «открыть строку
/// сайдбара» (параметр — строка), «открыть дифф файла» (параметр — файл). Ничего не ждёт, поэтому потоков не касается;
/// условие — <paramref name="canExecute"/>; параметр не того типа или null — команда недоступна.
/// </summary>
public sealed class ParameterCommand<T>(Action<T> execute, Func<T, bool>? canExecute = null) : ICommand
    where T : class
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(T parameter) => canExecute?.Invoke(parameter) ?? true;

    public void Execute(T parameter)
    {
        if (CanExecute(parameter))
        {
            execute(parameter);
        }
    }

    bool ICommand.CanExecute(object? parameter) => parameter is T typed && CanExecute(typed);

    void ICommand.Execute(object? parameter)
    {
        if (parameter is T typed)
        {
            Execute(typed);
        }
    }

    /// <summary>Условие доступности изменилось — дергать вручную (условие внутри view-model).</summary>
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
