using System.Diagnostics;
using System.Runtime.Versioning;
using Rharness.Adapters;

namespace Rharness.Adapters.Tests;

/// <summary>
/// Job Object (Windows): флаги KILL_ON_JOB_CLOSE без breakaway; запущенный лаунчером процесс и его потомки — в job;
/// закрытие дескриптора (что делает ОС при смерти держателя — супервизора) убивает всё дерево, в том числе осиротевшего
/// внука, который stdin не читает и сам бы не вышел.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class JobObjectTests
{
    private static readonly string Temp = Path.GetTempPath();

    private static readonly Dictionary<string, string?> NoEnv = new();

    [Fact]
    public void CreateKillOnClose_FlagsKillOnClose_NoBreakaway()
    {
        using var job = JobObject.CreateKillOnClose();
        var flags = job.LimitFlags;
        Assert.Equal(JobObject.LimitKillOnJobClose, flags & JobObject.LimitKillOnJobClose);
        Assert.Equal(0u, flags & JobObject.LimitBreakawayOk);
        Assert.Equal(0u, flags & JobObject.LimitSilentBreakawayOk);
    }

    [Fact]
    public async Task Launcher_PutsProcessInJob_AndDisposeKillsIt()
    {
        var start = new ProcessStart("cmd.exe", ["/d", "/c", "ping -n 60 127.0.0.1 >nul"], Temp, NoEnv);
        var process = Assert.IsType<SystemHarnessProcess>(new SystemProcessLauncher().Launch(start));
        var job = process.Job ?? throw new InvalidOperationException("процесс без job");

        using var child = Process.GetProcessById(process.Pid);
        Assert.True(job.Contains(child));
        Assert.False(job.Contains(Process.GetCurrentProcess())); // тест — не член: job не «какой-нибудь», а наш

        await process.DisposeAsync();
        Assert.True(child.HasExited);
    }

    [Fact]
    public async Task ClosingJobHandle_KillsOrphanedGrandchild_IgnoringStdin()
    {
        var pingsBefore = PingIds();
        var start = new ProcessStart("cmd.exe", ["/d", "/c", "ping -n 120 127.0.0.1 >nul"], Temp, NoEnv);
        var process = Assert.IsType<SystemHarnessProcess>(new SystemProcessLauncher().Launch(start));
        var job = process.Job ?? throw new InvalidOperationException("процесс без job");
        using var cmd = Process.GetProcessById(process.Pid);
        await UntilAsync(() => PingIds().Except(pingsBefore).Any(), "внук ping не появился");
        var pingId = PingIds().Except(pingsBefore).Single();
        using var ping = Process.GetProcessById(pingId);
        Assert.NotEqual(cmd.Id, ping.Id);
        Assert.True(job.Contains(ping)); // потомок харнеса попал в job сам — breakaway не нужен, чтобы его поймать
        Assert.True(job.Contains(cmd));

        job.Dispose(); // дескриптор закрыт — как при смерти супервизора: ОС закрывает все его дескрипторы

        await UntilAsync(() => Gone(cmd.Id) && Gone(ping.Id), "дерево не умерло после закрытия job");
        await process.DisposeAsync();
    }

    private static HashSet<int> PingIds() =>
        Process.GetProcessesByName("ping").Select(p => p.Id).ToHashSet();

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
