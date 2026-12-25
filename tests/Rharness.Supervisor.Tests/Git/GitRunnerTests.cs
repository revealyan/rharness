using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Git;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Git;

/// <summary>Запуск git через IProcessLauncher: аргументы и окружение, -32020 без git, таймаут убивает процесс (-32024 timedOut), усечение вывода.</summary>
public class GitRunnerTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Запуск_ГлобальныеАргументыОкружениеКаталог_ВыводВозвращён()
    {
        var launcher = new FakeGitLauncher { OnLaunch = _ => (0, "## main\0", string.Empty) };
        var runner = new GitRunner(() => @"C:\Program Files\Git\cmd\git.exe", launcher);

        var output = await runner.RunAsync(@"C:\work\app", ["status", "--porcelain=v1", "-z", "-b"], Ct);

        Assert.Equal((0, "## main\0", ""), (output.ExitCode, output.StdOut, output.StdErr));
        var start = Assert.Single(launcher.Starts);
        Assert.Equal(@"C:\Program Files\Git\cmd\git.exe", start.FileName);
        Assert.Equal(@"C:\work\app", start.WorkingDirectory);
        Assert.Equal([.. GitRunner.GlobalArguments, "status", "--porcelain=v1", "-z", "-b"], start.Arguments);
        Assert.Equal("C", start.Environment["LC_ALL"]);
        Assert.Equal("0", start.Environment["GIT_OPTIONAL_LOCKS"]);
        Assert.True(launcher.Last!.HasExited);
    }

    [Fact]
    public async Task GitНетВPath_GitNotFound()
    {
        var launcher = new FakeGitLauncher();
        var runner = new GitRunner(() => null, launcher);

        var error = await Assert.ThrowsAsync<RpcException>(() => runner.RunAsync(@"C:\work\app", ["status"], Ct));

        Assert.Equal((int)RpcErrorCode.GitNotFound, error.Error.Code);
        Assert.Equal("""{"reason":"gitNotFound"}""", error.Error.Data!.Value.GetRawText());
        Assert.Empty(launcher.Starts);
    }

    [Fact]
    public async Task Таймаут_ПроцессУбит_GitFailedTimedOut()
    {
        var launcher = new FakeGitLauncher { Hang = true };
        var runner = new GitRunner(() => "git.exe", launcher, TimeSpan.FromMilliseconds(200));

        var error = await Assert.ThrowsAsync<RpcException>(() => runner.RunAsync(@"C:\work\app", ["log"], Ct));

        Assert.Equal((int)RpcErrorCode.GitFailed, error.Error.Code);
        var data = JsonNode.Parse(error.Error.Data!.Value.GetRawText())!;
        Assert.Equal("true", data["timedOut"]!.ToString());
        Assert.Equal("log", data["args"]!.ToString());
        Assert.Null(data["exitCode"]);
        Assert.True(launcher.Last!.Disposed); // kill-tree
    }

    [Fact]
    public async Task ВыводБольшеЛимита_Усечен_ПроцессУбит()
    {
        var launcher = new FakeGitLauncher { OnLaunch = _ => (0, new string('x', 10_000), "ignored") };
        var runner = new GitRunner(() => "git.exe", launcher, maxOutputChars: 1000);

        var output = await runner.RunAsync(@"C:\work\app", ["diff"], Ct);

        Assert.Equal((-1, 1000, true), (output.ExitCode, output.StdOut.Length, output.Truncated));
        Assert.True(launcher.Last!.Disposed);
    }

    [Fact]
    public async Task НеРепозиторий_УзнаётсяПоКодуИСообщению()
    {
        var launcher = new FakeGitLauncher { OnLaunch = _ => (128, "", "fatal: not a git repository (or any of the parent directories): .git\n") };
        var runner = new GitRunner(() => "git.exe", launcher);

        var output = await runner.RunAsync(@"C:\work\plain", ["status"], Ct);

        Assert.True(GitErrors.IsNotARepository(output));
        Assert.False(GitErrors.IsNotARepository(new GitOutput(128, "", "fatal: bad revision")));
        Assert.False(GitErrors.IsNotARepository(new GitOutput(1, "", "fatal: not a git repository"))); // другой код — не тот случай
    }
}
