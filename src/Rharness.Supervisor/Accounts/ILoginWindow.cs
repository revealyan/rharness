namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Новое окно терминала для родного входа: человек видит приглашение харнеса и сам закрывает окно, когда закончил.
/// Настоящее — <see cref="TerminalLoginWindow"/>; в тестах — запись аргументов и заданный код выхода.
/// Не дублирует <c>IProcessRunner</c>: тому нужно окно без вывода, здесь — наоборот.
/// </summary>
public interface ILoginWindow
{
    /// <summary>Запускает команду в новом окне, ждёт его закрытия и возвращает итог.</summary>
    Task<LoginWindowResult> RunAsync(
        string fileName,
        string arguments,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken);
}

/// <summary>Итог окна входа: код выхода запускающей команды и хвост её вывода (причина, если окно не открылось).</summary>
public sealed record LoginWindowResult(int ExitCode, string? OutputTail);
