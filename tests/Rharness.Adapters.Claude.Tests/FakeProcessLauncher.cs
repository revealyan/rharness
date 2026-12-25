using Rharness.Adapters;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>
/// Завод фейковых процессов: сценарий — строки stdout (<see cref="string"/>) и паузы (<see cref="AwaitStdin"/>),
/// затем EOF с кодом выхода. Запоминает, с чем адаптер запустил процесс (аргументы машинного режима).
/// </summary>
internal sealed class FakeProcessLauncher
{
    private readonly object[] _script;
    private readonly int _exitCode;
    private readonly string _stderr;

    /// <summary>Все строки подряд, затем EOF с кодом выхода.</summary>
    public FakeProcessLauncher(IEnumerable<string> lines, int exitCode = 0, string stderr = "")
        : this(exitCode, stderr, lines.Cast<object>().ToArray())
    {
    }

    /// <param name="script">Строки (<see cref="string"/>) и паузы (<see cref="AwaitStdin"/>).</param>
    public FakeProcessLauncher(int exitCode, string stderr, params object[] script)
    {
        _script = script;
        _exitCode = exitCode;
        _stderr = stderr;
    }

    public FakeHarnessProcess? Process { get; private set; }

    public ProcessStart? Start { get; private set; }

    public IReadOnlyList<string> Arguments => Start?.Arguments ?? [];

    public IHarnessProcess Launch(ProcessStart start)
    {
        Start = start;
        Process = new FakeHarnessProcess(_stderr);
        _ = RunScriptAsync(Process);
        return Process;
    }

    private async Task RunScriptAsync(FakeHarnessProcess process)
    {
        foreach (var item in _script)
        {
            if (item is string line)
            {
                await process.EmitAsync(line);
            }
            else if (item is AwaitStdin)
            {
                await process.StdinLines.ReadAsync();
            }
        }

        process.EndOfOutput(_exitCode);
    }
}
