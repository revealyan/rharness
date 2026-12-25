namespace Rharness.Supervisor.Harnesses;

/// <summary>Запуск внешнего процесса: асинхронно, с таймаутом и захватом stdout/stderr.</summary>
public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken);
}

/// <summary>Что запустить. Переменные из <see cref="EnvironmentVariables"/> накладываются поверх унаследованных
/// от супервизора (прокси и прочее наследуются автоматически); null — убрать переменную.</summary>
public sealed record ProcessRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string?> EnvironmentVariables,
    TimeSpan Timeout);

/// <summary>Результат процесса. <see cref="TimedOut"/> — процесс убит по таймауту, код выхода тогда не важен.</summary>
public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut = false)
{
    public bool Success => !TimedOut && ExitCode == 0;

    /// <summary>stdout и stderr вместе — то, что человек увидел бы в консоли.</summary>
    public string CombinedOutput => StdOut + StdErr;
}
