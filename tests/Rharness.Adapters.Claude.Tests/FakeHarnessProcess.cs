using System.Text;
using System.Threading.Channels;
using Rharness.Adapters;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>Сценарная пауза: следующие строки stdout выходят только после того, как в stdin придёт очередная строка.</summary>
internal sealed record AwaitStdin;

/// <summary>
/// Фейковый процесс харнеса: stdout — по сценарию (строки и паузы в ожидании stdin), stdin пишется в память
/// и по строкам попадает в канал (для пауз и проверок), код выхода и stderr задаются тестом.
/// </summary>
internal sealed class FakeHarnessProcess : IHarnessProcess
{
    private readonly Channel<string> _stdout = Channel.CreateUnbounded<string>();
    private readonly Channel<string> _stdin = Channel.CreateUnbounded<string>();
    private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StringBuilder _stdinText = new();

    public int Pid => 4242;

    public bool HasExited => _exit.Task.IsCompleted;

    public bool Disposed { get; private set; }

    public TextWriter Stdin { get; }

    public TextReader Stdout { get; }

    public TextReader Stderr { get; }

    /// <summary>Всё, что адаптер написал в stdin, построчно.</summary>
    public string StdinText => _stdinText.ToString();

    /// <summary>Строки stdin как они приходят — по ним сценарий ждёт ответа адаптера.</summary>
    public ChannelReader<string> StdinLines => _stdin.Reader;

    public FakeHarnessProcess(string stderr = "")
    {
        Stdin = new RecordingWriter(this);
        Stdout = new LineReader(_stdout.Reader);
        Stderr = new StringReader(stderr);
    }

    public Task<int> WaitForExitAsync(CancellationToken ct) => _exit.Task.WaitAsync(ct);

    /// <summary>Как kill-tree настоящего процесса: stdout закрывается, процесс считается вышедшим.</summary>
    public ValueTask DisposeAsync()
    {
        Disposed = true;
        EndOfOutput(0);
        return ValueTask.CompletedTask;
    }

    internal void RecordLine(string line)
    {
        _stdinText.AppendLine(line);
        _stdin.Writer.TryWrite(line);
    }

    internal Task EmitAsync(string line) => _stdout.Writer.WriteAsync(line).AsTask();

    /// <summary>EOF на stdout и выход с кодом — «процесс умер».</summary>
    internal void EndOfOutput(int exitCode)
    {
        _stdout.Writer.TryComplete();
        _exit.TrySetResult(exitCode);
    }

    private sealed class RecordingWriter(FakeHarnessProcess owner) : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
        {
            owner.RecordLine(buffer.ToString());
            return Task.CompletedTask;
        }
    }

    private sealed class LineReader(ChannelReader<string> lines) : TextReader
    {
        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            try
            {
                return await lines.ReadAsync(cancellationToken);
            }
            catch (ChannelClosedException)
            {
                return null;
            }
        }

        public override int Read(char[] buffer, int index, int count) => 0;
    }
}
