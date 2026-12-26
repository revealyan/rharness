using Rharness.Protocol;
using Rharness.Supervisor.Git;

namespace Rharness.Supervisor.Host;

/// <summary>Регистрация <c>git/*</c> в реестре методов (R0.7, раздел 11 протокола): блок <see cref="GitMethods"/> или заглушки NOT_SUPPORTED.</summary>
public static partial class SupervisorMethods
{
    public static readonly string[] GitMethodNames =
    [
        Methods.GitStatus, Methods.GitDiff, Methods.GitLog, Methods.GitShow, Methods.GitBranches,
    ];

    public static void RegisterGit(this MethodRouter router, GitMethods git)
    {
        router.Register<GitStatusParams, GitStatusResult>(Methods.GitStatus, git.StatusAsync);
        router.Register<GitDiffParams, GitDiffResult>(Methods.GitDiff, git.DiffAsync);
        router.Register<GitLogParams, GitLogResult>(Methods.GitLog, git.LogAsync);
        router.Register<GitShowParams, GitShowResult>(Methods.GitShow, git.ShowAsync);
        router.Register<GitBranchesParams, GitBranchesResult>(Methods.GitBranches, git.BranchesAsync);
    }

    public static void RegisterGitStubs(this MethodRouter router)
    {
        foreach (var method in GitMethodNames)
        {
            router.RegisterNotSupported(method);
        }
    }
}
