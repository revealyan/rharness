using System.Diagnostics;
using System.Text.Json;
using Rharness.Adapters;

namespace Rharness.Adapters.Tests;

/// <summary>Настоящий процесс (cmd.exe): stdout/stderr, код выхода, оверлей env, kill-tree при освобождении.</summary>
public class SystemProcessLauncherTests
{
    private static readonly string Temp = Path.GetTempPath();
    private static readonly Dictionary<string, string?> NoEnv = new();

    [Fact]
    public async Task Запуск_ЧитаетStdoutStderrИКодВыхода()
    {
        var start = new ProcessStart("cmd.exe", ["/d", "/c", "echo {}& echo boom 1>&2 & exit 3"], Temp, NoEnv);
        var process = new SystemProcessLauncher().Launch(start);
        await using (process.ConfigureAwait(false))
        {
            var reader = new HarnessOutputReader(process, TestContext.Current.CancellationToken);
            var messages = await reader.ReadAsync().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Single(messages);
            using (messages[0])
            {
                Assert.True(messages[0].IsJson);
                Assert.Equal(JsonValueKind.Object, messages[0].Json.ValueKind);
            }

            Assert.Equal(3, await process.WaitForExitAsync(TestContext.Current.CancellationToken));
            await UntilAsync(() => reader.StderrTail.Contains("boom", StringComparison.Ordinal));
            Assert.Contains("boom", reader.StderrTail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ОверлейEnv_ДобавляетИУбираетПеременные()
    {
        Environment.SetEnvironmentVariable("RHARNET_TEST_REMOVE", "old");
        try
        {
            var env = new Dictionary<string, string?> { ["RHARNET_TEST_ADD"] = "hello", ["RHARNET_TEST_REMOVE"] = null };
            var start = new ProcessStart("cmd.exe", ["/d", "/c", "echo [%RHARNET_TEST_ADD%][%RHARNET_TEST_REMOVE%]"], Temp, env);
            var process = new SystemProcessLauncher().Launch(start);
            await using (process.ConfigureAwait(false))
            {
                var stdout = await process.Stdout.ReadToEndAsync(TestContext.Current.CancellationToken);
                // удалённой переменной в env cmd нет — он печатает её имя как есть
                Assert.Equal("[hello][%RHARNET_TEST_REMOVE%]", stdout.Trim());
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("RHARNET_TEST_REMOVE", null);
        }
    }

    [Fact]
    public async Task Освобождение_УбиваетДлинныйПроцесс()
    {
        var start = new ProcessStart("cmd.exe", ["/d", "/c", "ping -n 60 127.0.0.1 >nul"], Temp, NoEnv);
        var process = new SystemProcessLauncher().Launch(start);
        var pid = process.Pid;
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.False(process.HasExited);

        var dispose = process.DisposeAsync().AsTask();
        Assert.Same(dispose, await Task.WhenAny(dispose, Task.Delay(10_000, TestContext.Current.CancellationToken)));
        await UntilAsync(() => Gone(pid));
    }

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

    private static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.True(condition(), "условие не наступило за 10 с");
    }
}
