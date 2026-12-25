using System.Diagnostics;
using System.Text;

namespace Rharness.Adapters;

/// <summary>
/// Живой процесс через <see cref="System.Diagnostics.Process"/>: без окна, все потоки UTF-8 (node и claude пишут
/// в UTF-8, кириллица промпта должна дойти без потерь), аргументы — списком. Освобождение убивает всё дерево
/// (bash-команды харнеса — его дети) и дожидается выхода.
/// </summary>
public sealed class SystemHarnessProcess : IHarnessProcess
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly Process _process;
    private readonly Task _exit;
    private int? _exitCode;

    private SystemHarnessProcess(Process process)
    {
        _process = process;
        _exit = process.WaitForExitAsync(CancellationToken.None);
    }

    public int Pid => _process.Id;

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
        return new SystemHarnessProcess(process);
    }

    public async ValueTask DisposeAsync()
    {
        Kill();
        await _exit;
        _ = ExitCode;
        _process.Dispose();
    }

    private void Kill()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Процесс уже ушёл — ничего убивать.
        }
    }
}
