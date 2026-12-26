using System.Text;
using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Git;

/// <summary>Вывод одной команды git: код выхода, stdout, stderr (хвост), усечён ли stdout по лимиту.</summary>
public sealed record GitOutput(int ExitCode, string StdOut, string StdErr, bool Truncated = false);

/// <summary>
/// Как блок Git запускает git (R0.7): через <see cref="IProcessLauncher"/> адаптера — настоящий процесс в Job Object
/// (KILL_ON_JOB_CLOSE, kill-tree при освобождении), в тестах подменяется фейковым лаунчером. На каждую команду таймаут 10 с,
/// stdout режется на 4 МБ (поток читается кусками, после лимита git убивается — результат всё равно усечён).
/// Окружение: сообщения по-английски (парсим «not a git repository»), без пейджера, без вопросов, <c>GIT_OPTIONAL_LOCKS=0</c> —
/// <c>status</c> не переписывает index. Путь к git ищется в PATH на каждый вызов (<see cref="PathToolLocator"/>): поставили git
/// при работающем супервизоре — методы заработали без перезапуска; нет — -32020.
/// </summary>
public sealed class GitRunner(Func<string?> locateGit, IProcessLauncher launcher, TimeSpan? timeout = null, int? maxOutputChars = null)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Потолок stdout одной команды в символах: патч огромного файла не должен съесть память супервизора.</summary>
    public const int DefaultMaxOutputChars = 4 * 1024 * 1024;

    public static readonly IReadOnlyDictionary<string, string?> Environment = new Dictionary<string, string?>
    {
        ["LC_ALL"] = "C",
        ["LANG"] = "C",
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GIT_OPTIONAL_LOCKS"] = "0",
        ["GIT_PAGER"] = "cat",
        ["PAGER"] = "cat",
    };

    /// <summary>Перед подкомандой: без пейджера; пути не экранируются (не-ASCII в заголовках diff читаются как есть); префиксы <c>a/ b/</c> всегда стандартные.</summary>
    public static readonly string[] GlobalArguments =
    [
        "--no-pager",
        "-c", "core.quotepath=false",
        "-c", "diff.noprefix=false",
        "-c", "diff.mnemonicPrefix=false",
    ];

    private readonly TimeSpan _timeout = timeout ?? DefaultTimeout;
    private readonly int _maxOutputChars = maxOutputChars ?? DefaultMaxOutputChars;

    public TimeSpan Timeout => _timeout;

    /// <summary>Запускает git в <paramref name="workingDirectory"/> и ждёт конца. -32020 без git; -32024 по таймауту (процесс убит).</summary>
    public async Task<GitOutput> RunAsync(string workingDirectory, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var git = locateGit() ?? throw GitErrors.NotFound();
        var start = new ProcessStart(git, [.. GlobalArguments, .. arguments], workingDirectory, Environment);
        var process = launcher.Launch(start);
        try
        {
            process.Stdin.Close(); // stdin git не нужен — EOF сразу, команда с вопросом не повиснет
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(_timeout);
            var stdout = ReadCappedAsync(process.Stdout, _maxOutputChars, timeout.Token);
            var stderr = process.Stderr.ReadToEndAsync(timeout.Token);
            try
            {
                var (text, truncated) = await stdout;
                if (truncated)
                {
                    await process.DisposeAsync(); // kill-tree: дальше вывод не нужен, git не должен повиснуть на полном канале
                    return new GitOutput(-1, text, string.Empty, true);
                }

                var code = await process.WaitForExitAsync(timeout.Token);
                return new GitOutput(code, text, await stderr, false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                await process.DisposeAsync(); // таймаут — убить всё дерево
                await DrainAsync(stdout, stderr);
                throw GitErrors.Failed(string.Join(' ', arguments), null, null, timedOut: true);
            }
        }
        finally
        {
            await process.DisposeAsync();
        }
    }

    /// <summary>Читает до <paramref name="maxChars"/>; при превышении останавливается, не вычитывая остаток (процесс убьёт вызывающий).</summary>
    private static async Task<(string Text, bool Truncated)> ReadCappedAsync(TextReader reader, int maxChars, CancellationToken ct)
    {
        var builder = new StringBuilder();
        var buffer = new char[8192];
        while (true)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (read == 0)
            {
                return (builder.ToString(), false);
            }

            if (builder.Length + read > maxChars)
            {
                builder.Append(buffer, 0, maxChars - builder.Length);
                return (builder.ToString(), true);
            }

            builder.Append(buffer, 0, read);
        }
    }

    /// <summary>После kill дочитывает то, что успело прийти, чтобы не оставить висящих задач чтения; ошибки закрытых потоков глотаем.</summary>
    private static async Task DrainAsync(Task<(string Text, bool Truncated)> stdout, Task<string> stderr)
    {
        try
        {
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            // потоки закрыты вместе с процессом
        }
    }
}
