namespace Rharness.Adapters;

/// <summary>Что запустить: exe, аргументы списком (без экранирования путей с пробелами), cwd, оверлей env.</summary>
public sealed record ProcessStart(
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string?> Environment);

/// <summary>
/// Шов адаптера к живому процессу харнеса — длинный процесс с потоками и кодом выхода. Не IProcessRunner
/// супервизора (тот — для коротких команд «запустил и дождался»): здесь stdin держат открытым всю сессию,
/// stdout читают строками, stderr копят в хвост. Освобождение убивает всё дерево процесса (bash-команды
/// харнеса — его дети); на Windows процесс ещё и в Job Object с KILL_ON_JOB_CLOSE — смерть супервизора убивает дерево.
/// </summary>
public interface IHarnessProcess : IAsyncDisposable
{
    int Pid { get; }

    /// <summary>UTF-8, одна JSON-строка на сообщение; адаптер пишет через <see cref="TextWriter.WriteLineAsync(ReadOnlyMemory{char})"/>.</summary>
    TextWriter Stdin { get; }

    TextReader Stdout { get; }

    TextReader Stderr { get; }

    bool HasExited { get; }

    /// <summary>Код выхода; блокируется до завершения процесса. Можно вызывать повторно.</summary>
    Task<int> WaitForExitAsync(CancellationToken ct);
}

/// <summary>Завод процессов — подменяется в тестах фейковым процессом со сценариями stdout.</summary>
public interface IProcessLauncher
{
    /// <exception cref="Exception">Не нашёлся exe и т.п. — адаптер не ловит, супервизор превращает в HARNESS_START_FAILED.</exception>
    IHarnessProcess Launch(ProcessStart start);
}
