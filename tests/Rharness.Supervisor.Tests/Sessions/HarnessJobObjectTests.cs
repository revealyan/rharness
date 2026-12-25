using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Живой сценарий Job Object: настоящий rharness-supervisor.exe с --harness-exe на фейковый харнес (.cmd, внутри ping —
/// stdin не читает, сам не выходит), аккаунт — ключ из окружения. Сессия стартует → приходит processState с PID харнеса
/// → супервизора убивают резко (Kill, не дерево) → харнес и его внук ping мертвы: KILL_ON_JOB_CLOSE, дескриптор job
/// закрыт ОС вместе с процессом супервизора. Без job фейковый харнес пережил бы супервизора (cmd /c stdin не читает).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class HarnessJobObjectTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private static string ExePath => Path.Combine(AppContext.BaseDirectory, "rharness-supervisor.exe");

    [Fact]
    public async Task УбитыйСупервизор_УбиваетХарнесИЕгоПотомков()
    {
        Assert.True(OperatingSystem.IsWindows(), "Job Object — только Windows");
        Assert.True(File.Exists(ExePath), $"нет {ExePath} — собери rharness-supervisor");
        var root = Path.Combine(Path.GetTempPath(), "rharness-job-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var fake = Path.Combine(root, "fake-harness.cmd");
        // фейковый харнес: печатает system/init (сессия публикуется), затем висит в ping — stdin не читает, сам не выходит
        await File.WriteAllTextAsync(
            fake,
            "@echo off\r\necho {\"type\":\"system\",\"subtype\":\"init\",\"model\":\"fake-model\",\"permissionMode\":\"default\",\"cwd\":\".\",\"session_id\":\"fake\"}\r\nping -n 120 127.0.0.1 >nul\r\n",
            new UTF8Encoding(false), TestContext.Current.CancellationToken);
        var pidsToCleanup = new List<int>();
        using var supervisor = Start(root, fake);
        try
        {
            await SendAsync(supervisor, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"1"}}""");
            await ReadAsync(supervisor); // ответ initialize

            var start = "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"session/start\",\"params\":{\"harness\":\"claude\",\"projectPath\":\"" + JsonEscape(root)
                        + "\",\"accountId\":\"claude:apiKey\"}}";
            await SendAsync(supervisor, start);

            var harnessPid = await ReadHarnessPidAsync(supervisor);
            pidsToCleanup.Add(harnessPid);
            await UntilAsync(() => ProcessTree.FindChildNamed("ping", harnessPid) is not null, "внук ping не появился");
            var pingId = ProcessTree.FindChildNamed("ping", harnessPid)!.Id;
            pidsToCleanup.Add(pingId);
            Assert.False(Gone(harnessPid));

            supervisor.Kill(entireProcessTree: false); // как taskkill /F по супервизору
            await supervisor.WaitForExitAsync(TestContext.Current.CancellationToken);

            await UntilAsync(() => Gone(harnessPid) && Gone(pingId), "харнес пережил супервизора: job не убил дерево");
        }
        finally
        {
            if (!supervisor.HasExited)
            {
                supervisor.Kill(entireProcessTree: true);
            }

            foreach (var pid in pidsToCleanup)
            {
                TryKill(pid);
            }

            TryDeleteDirectory(root);
        }
    }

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
        info.Environment["ANTHROPIC_API_KEY"] = "fake-key-for-job-test"; // аккаунт detect находит офлайн (статус unknown — пропуск допускается)
        var process = Process.Start(info)!;
        process.StandardInput.NewLine = "\n";
        _ = process.StandardError.ReadToEndAsync(); // stderr — лог: не копим в трубе
        return process;
    }

    /// <summary>Читает уведомления, пока не придёт processState с PID (событие Running сразу после запуска процесса).</summary>
    private static async Task<int> ReadHarnessPidAsync(Process process)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (DateTime.UtcNow < deadline)
        {
            var line = await ReadAsync(process);
            using var document = JsonDocument.Parse(line);
            if (document.RootElement.TryGetProperty("error", out var error))
            {
                throw new InvalidOperationException("session/start не удался: " + error.GetRawText());
            }

            if (!document.RootElement.TryGetProperty("params", out var parameters))
            {
                continue; // ответ session/start — без params
            }

            if (parameters.TryGetProperty("kind", out var kind) && kind.GetString() == "processState"
                && parameters.TryGetProperty("pid", out var pid) && pid.ValueKind == JsonValueKind.Number)
            {
                return pid.GetInt32();
            }
        }

        throw new TimeoutException("processState с PID не пришёл за 30 с");
    }

    private static Task SendAsync(Process process, string json) => process.StandardInput.WriteLineAsync(json);

    private static async Task<string> ReadAsync(Process process) =>
        await process.StandardOutput.ReadLineAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken) ?? throw new IOException("supervisor закрыл stdout");

    private static string JsonEscape(string value) => JsonEncodedText.Encode(value).ToString();

    private static bool Gone(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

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
            // файл ещё занят —temp почистится сам
        }
    }

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.True(condition(), what + " за 10 с");
    }
}
