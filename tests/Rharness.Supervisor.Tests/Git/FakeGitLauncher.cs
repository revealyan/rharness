using System.Text;
using Rharness.Adapters;

namespace Rharness.Supervisor.Tests.Git;

/// <summary>
/// Завод фейковых процессов git: запоминает <see cref="ProcessStart"/>, отвечает заготовкой (код выхода, stdout, stderr)
/// из <see cref="OnLaunch"/>. <see cref="Last"/> — процесс последнего запуска; <c>ExitImmediately = false</c> — «завис»
/// до kill (для таймаута).
/// </summary>
internal sealed class FakeGitLauncher : IProcessLauncher
{
    public List<ProcessStart> Starts { get; } = [];

    /// <summary>Что ответить; по умолчанию — успех без вывода.</summary>
    public Func<ProcessStart, (int ExitCode, string StdOut, string StdErr)>? OnLaunch { get; set; }

    public FakeGitProcess? Last { get; private set; }

    /// <summary>Процессы «зависают»: выходят только по Dispose (kill) — для проверки таймаута.</summary>
    public bool Hang { get; set; }

    public IHarnessProcess Launch(ProcessStart start)
    {
        Starts.Add(start);
        var (code, stdout, stderr) = OnLaunch?.Invoke(start) ?? (0, string.Empty, string.Empty);
        Last = new FakeGitProcess(code, stdout, stderr) { ExitImmediately = !Hang };
        return Last;
    }

    /// <summary>Аргументы первого запуска с этой подкомандой — одной строкой.</summary>
    public string? ArgumentsOf(string subcommand) =>
        Starts.Select(s => string.Join(' ', s.Arguments)).FirstOrDefault(a => a.Contains(" " + subcommand + " ", StringComparison.Ordinal));

    /// <summary>Все запуски с этой подкомандой.</summary>
    public int CountOf(string subcommand) => Starts.Count(s => s.Arguments.Contains(subcommand));
}

/// <summary>Процесс git с готовым выводом: stdout/stderr — строки, stdin — в никуда, выход — сразу или по Dispose (как kill).</summary>
internal sealed class FakeGitProcess : IHarnessProcess
{
    private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly int _exitCode;

    public FakeGitProcess(int exitCode, string stdout, string stderr)
    {
        _exitCode = exitCode;
        Stdout = new StringReader(stdout);
        Stderr = new StringReader(stderr);
    }

    public bool ExitImmediately { get; set; } = true;

    public bool Disposed { get; private set; }

    public int Pid => 4242;

    public bool HasExited => _exit.Task.IsCompleted;

    public TextWriter Stdin { get; } = new StringWriter();

    public TextReader Stdout { get; }

    public TextReader Stderr { get; }

    public Task<int> WaitForExitAsync(CancellationToken ct)
    {
        if (ExitImmediately)
        {
            _exit.TrySetResult(_exitCode);
        }

        return _exit.Task.WaitAsync(ct);
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        _exit.TrySetResult(_exitCode);
        return ValueTask.CompletedTask;
    }
}
