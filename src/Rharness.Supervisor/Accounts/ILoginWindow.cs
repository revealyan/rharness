namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Новое окно терминала для родного входа: человек видит приглашение харнеса и сам закрывает окно, когда закончил.
/// Настоящее — <see cref="TerminalLoginWindow"/>; в тестах — запись аргументов и заданный код выхода.
/// Не дублирует <c>IProcessRunner</c>: тому нужно окно без вывода, здесь — наоборот.
/// </summary>
public interface ILoginWindow
{
    /// <summary>Запускает команду в новом окне, ждёт его закрытия и возвращает код выхода.</summary>
    Task<int> RunAsync(
        string fileName,
        string arguments,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken);
}
