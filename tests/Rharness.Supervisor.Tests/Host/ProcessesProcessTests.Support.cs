using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Помощники живого сценария процессов: запуск супервизора с --root и --harness-exe, уборка, ожидание условия.</summary>
public sealed partial class ProcessesProcessTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // exe копируется в выходную папку тестов вместе со ссылкой на проект Supervisor
    private static string ExePath => Path.Combine(AppContext.BaseDirectory, "rharness-supervisor.exe");

    private static Process Start(string root, string harnessExe)
    {
        var info = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add("--root");
        info.ArgumentList.Add(root);
        info.ArgumentList.Add("--harness-exe");
        info.ArgumentList.Add(harnessExe);
        info.Environment["ANTHROPIC_API_KEY"] = "fake-key-for-process-test"; // аккаунт detect находит офлайн (статус unknown — пропуск допускается)
        var process = Process.Start(info)!;
        process.StandardInput.NewLine = "\n";
        _ = process.StandardError.ReadToEndAsync(); // stderr — лог: не копим в трубе
        return process;
    }

    private static string JsonEscape(string value) => JsonEncodedText.Encode(value).ToString();

    private static void TryKill(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (ArgumentException)
        {
            // уже нет
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
            // файл ещё занят — temp почистится сам
        }
    }

    private static async Task UntilAsync(Func<Task<bool>> condition, Func<string> what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!await condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.True(await condition(), what() + " за 10 с");
    }
}
