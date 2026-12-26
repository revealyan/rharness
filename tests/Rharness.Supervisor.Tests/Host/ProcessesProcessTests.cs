using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Живой сценарий процессов и портов (features 3.8): настоящий rharness-supervisor.exe с <c>--harness-exe</c> на фейковый харнес
/// (.cmd: печатает system/init и висит в <c>ping</c> — ребёнок харнеса). <c>process/list</c> показывает pid, имя и родителя обоих,
/// <c>ports/list</c> пуст (никто не слушает); <c>process/watch</c> шлёт снимки, <c>process/unwatch</c> останавливает.
/// Помощники — ProcessesProcessTests.Support.cs.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class ProcessesProcessTests
{
    [Fact]
    public async Task ProcessList_ДеревоХарнесаСРебёнком_PortsПуст_WatchСнимки()
    {
        Assert.True(File.Exists(ExePath), $"нет {ExePath} — собери rharness-supervisor");
        var root = Path.Combine(Path.GetTempPath(), "rharness-processes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var fake = Path.Combine(root, "fake-harness.cmd");
        await File.WriteAllTextAsync(
            fake,
            "@echo off\r\necho {\"type\":\"system\",\"subtype\":\"init\",\"model\":\"fake-model\",\"permissionMode\":\"default\",\"cwd\":\".\",\"session_id\":\"fake\"}\r\nping -n 120 127.0.0.1 >nul\r\n",
            new UTF8Encoding(false), TestContext.Current.CancellationToken);
        var pidsToCleanup = new List<int>();
        using var supervisor = Start(root, fake);
        try
        {
            var channel = new Channel(supervisor);
            await channel.CallAsync("initialize", """{"protocolVersion":"1"}""");
            var start = (await channel.CallAsync(Methods.SessionStart,
                "{\"harness\":\"claude\",\"projectPath\":\"" + JsonEscape(root) + "\",\"accountId\":\"claude:apiKey\"}")).Result!.Value;
            var sessionId = start.GetProperty("sessionId").GetString()!;
            var harnessPid = (await channel.UntilEventAsync(e => e.Kind == Kinds.ProcessState && e is ProcessStateEvent { State: ProcessState.Running })) is ProcessStateEvent running
                ? running.Pid!.Value
                : throw new InvalidOperationException("processState без pid");
            pidsToCleanup.Add(harnessPid);

            // ребёнок (ping) появляется через долю секунды — опрашиваем, пока дерево не покажет его
            JsonElement processes = default;
            var lastList = "";
            await UntilAsync(async () =>
            {
                lastList = (await channel.CallAsync(Methods.ProcessList, "{\"sessionId\":\"" + sessionId + "\"}")).Result!.Value.GetRawText();
                processes = JsonDocument.Parse(lastList).RootElement.GetProperty("processes");
                return processes.EnumerateArray().Any(IsPing);
            }, () => $"process/list не показал ping.exe (харнес {harnessPid}); последний ответ: {lastList}");
            var rootRow = Assert.Single(processes.EnumerateArray(), p => p.GetProperty("pid").GetInt32() == harnessPid);
            Assert.Equal(("cmd.exe", sessionId), (rootRow.GetProperty("name").GetString(), rootRow.GetProperty("sessionId").GetString()));
            Assert.NotEqual(default, rootRow.GetProperty("startTime").GetDateTime());
            Assert.True(rootRow.GetProperty("workingSetMb").GetDouble() > 0);
            var ping = Assert.Single(processes.EnumerateArray(), IsPing);
            Assert.Equal(harnessPid, ping.GetProperty("parentPid").GetInt32());
            pidsToCleanup.Add(ping.GetProperty("pid").GetInt32());

            var ports = (await channel.CallAsync(Methods.PortsList, "{}")).Result!.Value;
            Assert.Equal(0, ports.GetProperty("ports").GetArrayLength()); // ping не слушает

            await channel.CallAsync(Methods.ProcessWatch, "{\"sessionId\":\"" + sessionId + "\",\"intervalMs\":1000}");
            var first = await channel.UntilSnapshotAsync();
            var second = await channel.UntilSnapshotAsync();
            Assert.Equal(sessionId, second.SessionId);
            Assert.Contains(second.Processes, p => p.Pid == harnessPid);
            await channel.CallAsync(Methods.ProcessUnwatch, "{\"sessionId\":\"" + sessionId + "\"}");
            var unwatchAt = DateTime.UtcNow;
            await Task.Delay(1500, TestContext.Current.CancellationToken);
            Assert.DoesNotContain(channel.Snapshots, s => s.At > unwatchAt.AddMilliseconds(300)); // тишина после unwatch (интервал — секунда)
            Assert.True(channel.Snapshots.Count >= 2);
            Assert.Equal(first.SessionId, sessionId);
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

    /// <summary>Имя ребёнка — как его записал cmd.exe по имени файла на диске (<c>PING.EXE</c>), сравниваем без регистра.</summary>
    private static bool IsPing(JsonElement process) => string.Equals(process.GetProperty("name").GetString(), "ping.exe", StringComparison.OrdinalIgnoreCase);
}
