using System.Diagnostics;
using System.Text;

namespace Rharness.Adapters;

/// <summary>
/// Живой процесс через <see cref="System.Diagnostics.Process"/>: без окна, все потоки UTF-8 (node и claude пишут
/// в UTF-8, кириллица промпта должна дойти без потерь), аргументы — списком. На Windows процесс сразу кладётся в
/// <see cref="JobObject"/> с KILL_ON_JOB_CLOSE: смерть супервизора (падение, taskkill /F) убивает харнес и всех его
/// потомков (bash-команды харнеса — его дети). Освобождение убивает всё дерево и дожидается выхода; закрытие job
/// добивает сирот, оставшихся после выхода самого харнеса.
/// </summary>
public sealed class SystemHarnessProcess : IHarnessProcess
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly Process _process;
    private readonly Task _exit;
    private readonly JobObject? _job;
    private int? _exitCode;

    private SystemHarnessProcess(Process process, JobObject? job)
    {
        _process = process;
        _job = job;
        _exit = process.WaitForExitAsync(CancellationToken.None);
    }

    public int Pid => _process.Id;

    /// <summary>Job процесса (Windows); null — на других платформах.</summary>
    public JobObject? Job => _job;

    public TextWriter Stdin => _process.StandardInput;

    public TextReader Stdout => _process.StandardOutput;

    public TextReader Stderr => _process.StandardError;

    public bool HasExited
    {
        get
        {
            try
            {
                return _process.HasExited;
            }
            catch (InvalidOperationException)
            {
                // объект Process уже освобождён — значит, процесс давно вышел
                return true;
            }
        }
    }

    public async Task<int> WaitForExitAsync(CancellationToken ct)
    {
        await _exit.WaitAsync(ct);
        return ExitCode;
    }

    /// <summary>Код выхода; после освобождения объекта Process читается из захваченного, а не бросает.</summary>
    private int ExitCode
    {
        get
        {
            _exitCode ??= ReadExitCode();
            return _exitCode.Value;
        }
    }

    private int ReadExitCode()
    {
        try
        {
            return _process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            return -1;
        }
    }

    public static SystemHarnessProcess Start(ProcessStart start)
    {
        var info = new ProcessStartInfo
        {
            FileName = start.FileName,
            WorkingDirectory = start.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };

        foreach (var (name, value) in start.Environment)
        {
            if (value is null)
            {
                info.Environment.Remove(name);
            }
            else
            {
                info.Environment[name] = value;
            }
        }

        foreach (var argument in start.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = info };
        process.Start();
        return new SystemHarnessProcess(process, AssignToJob(process));
    }

    /// <summary>
    /// Job с KILL_ON_JOB_CLOSE на только что запущенный процесс. Окно «процесс уже бежит, job ещё не назначен» —
    /// миллисекунды до первого потомка (node стартует сотни мс): конкуренция не опасна, а suspend-старт через
    /// ProcessStartInfo недоступен. Назначить не вышло — процесс убит, ошибка наружу (старт харнеса провален, сироты нет).
    /// </summary>
    private static JobObject? AssignToJob(Process process)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var job = JobObject.CreateKillOnClose();
        try
        {
            job.Assign(process);
        }
        catch
        {
            try
            {
                TryKill(process);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // убить не вышло — ошибка назначения job важнее
            }

            job.Dispose();
            throw;
        }

        return job;
    }

    public async ValueTask DisposeAsync()
    {
        Kill();
        await _exit;
        _ = ExitCode;
        _job?.Dispose(); // KILL_ON_JOB_CLOSE: добить то, что пережило харнес (потомки, уже осиротевшие)
        _process.Dispose();
    }

    private void Kill()
    {
        if (!HasExited)
        {
            TryKill(_process);
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Процесс уже ушёл — ничего убивать.
        }
    }
}
