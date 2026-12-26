using System.Diagnostics;
using System.Text;
using Rharness.Adapters;
using Rharness.Supervisor.Env;
using Rharness.Supervisor.Git;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Tests.Files;

namespace Rharness.Supervisor.Tests.Git;

/// <summary>
/// Временный git-репозиторий в %TEMP% (настоящий git из PATH — на CI есть): init, коммиты с любым именем автора, merge,
/// произвольные команды. Методы блока — на настоящем <see cref="SystemProcessLauncher"/>, только путь к git подставляем.
/// </summary>
internal sealed class TempRepo : TempProject
{
    public TempRepo()
        : base("rharness-git")
    {
        GitExe = new PathToolLocator(new SystemEnvironmentProvider(), new SystemFileSystem()).Find("git")
            ?? throw new InvalidOperationException("git не найден в PATH — живые тесты блока Git невозможны");
    }

    public string GitExe { get; }

    /// <summary>Команда git в корне репозитория; неудача — исключение теста.</summary>
    public string Git(params string[] args)
    {
        var start = new ProcessStartInfo(GitExe)
        {
            WorkingDirectory = Root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', args)} → {process.ExitCode}: {stderr}");
        return stdout;
    }

    public void Init(string branch = "main")
    {
        Git("init", "-q", "-b", branch, ".");
        Git("config", "core.autocrlf", "false");
        Git("config", "user.name", "Тест");
        Git("config", "user.email", "test@example.com");
    }

    public string Commit(string message, string? body = null)
    {
        Git("add", "-A");
        if (body is null)
        {
            Git("commit", "-q", "-m", message);
        }
        else
        {
            Git("commit", "-q", "-m", message, "-m", body);
        }

        return Git("rev-parse", "HEAD").Trim();
    }

    /// <summary>Блок Git на настоящих процессах: путь к git подставлен, остальное — как в Program.cs.</summary>
    public GitMethods Methods() => new(new GitRunner(() => GitExe, new SystemProcessLauncher()));
}
