using Rharness.Adapters;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>Сценарная пауза: следующие строки stdout выходят только после того, как в stdin придёт очередная строка.</summary>
internal sealed record AwaitStdin;

/// <summary>Ответ на строку stdin: ждёт её и выводит строку stdout, собранную из полученной (как CLI отвечает на interrupt).</summary>
internal sealed record Reply(Func<string, string> MakeLine);

/// <summary>
/// Завод фейковых процессов: сценарий — строки stdout (<see cref="string"/>), паузы (<see cref="AwaitStdin"/>)
/// и ответы (<see cref="Reply"/>), затем EOF с кодом выхода. Запоминает, с чем адаптер запустил процесс.
/// </summary>
internal sealed class FakeProcessLauncher : IProcessLauncher
{
    private readonly object[] _script;
    private readonly int _exitCode;
    private readonly string _stderr;

    /// <summary>Все строки подряд, затем EOF с кодом выхода.</summary>
    public FakeProcessLauncher(IEnumerable<string> lines, int exitCode = 0, string stderr = "")
        : this(exitCode, stderr, lines.Cast<object>().ToArray())
    {
    }

    /// <param name="script">Строки (<see cref="string"/>), паузы (<see cref="AwaitStdin"/>) и ответы (<see cref="Reply"/>).</param>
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
            switch (item)
            {
                case string line:
                    await process.EmitAsync(line);
                    break;
                case AwaitStdin:
                    await process.StdinLines.ReadAsync();
                    break;
                case Reply reply:
                    await process.EmitAsync(reply.MakeLine(await process.StdinLines.ReadAsync()));
                    break;
            }
        }

        process.EndOfOutput(_exitCode);
    }
}
