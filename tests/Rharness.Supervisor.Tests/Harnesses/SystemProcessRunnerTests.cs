using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Настоящий запуск процесса на cmd.exe: вывод, код выхода, окружение, таймаут. Без сети.</summary>
public class SystemProcessRunnerTests
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly SystemProcessRunner runner = new();

    private static ProcessRequest Cmd(TimeSpan timeout, string command, IReadOnlyDictionary<string, string?>? environment = null) =>
        new("cmd.exe", ["/d", "/c", command], Path.GetTempPath(), environment ?? new Dictionary<string, string?>(), timeout);

    [Fact]
    public async Task RunAsync_ЗахватываетВыводИКодВыхода()
    {
        var result = await runner.RunAsync(Cmd(Minute, "echo out-line&&echo err-line 1>&2&&exit 3"), CancellationToken.None);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("out-line", result.StdOut.Trim());
        Assert.Equal("err-line", result.StdErr.Trim());
        Assert.False(result.TimedOut);
        Assert.False(result.Success);
    }

    [Fact]
    public async Task RunAsync_Успех_КогдаКодНоль()
    {
        var result = await runner.RunAsync(Cmd(Minute, "echo ok"), CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("ok", result.StdOut.Trim());
    }

    [Fact]
    public async Task RunAsync_ОкружениеНакладывается()
    {
        var environment = new Dictionary<string, string?> { ["RHARNESS_TEST_VALUE"] = "42" };

        var result = await runner.RunAsync(Cmd(Minute, "echo %RHARNESS_TEST_VALUE%", environment), CancellationToken.None);

        Assert.Equal("42", result.StdOut.Trim());
    }

    [Fact]
    public async Task RunAsync_Таймаут_ОстанавливаетПроцесс()
    {
        // 6 пингов ≈ 5 с — заведомо дольше полусекунды
        var result = await runner.RunAsync(Cmd(TimeSpan.FromMilliseconds(500), "ping -n 6 127.0.0.1 >nul"), CancellationToken.None);

        Assert.True(result.TimedOut);
        Assert.False(result.Success);
    }
}
