using Rharness.Protocol;
using Rharness.Supervisor.Files;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Git;

/// <summary>
/// Ошибки блока Git по docs/protocol.md (раздел 6): обработчик бросает <see cref="RpcException"/>, роутер превращает её
/// в ответ <c>error</c> с тем же кодом и <c>data</c>. Для первых двух кодов <c>data</c> начинается с <c>reason</c> — оболочка
/// различает случаи по нему, не разбирая текст.
/// </summary>
public static class GitErrors
{
    /// <summary>-32020 <c>{reason:"gitNotFound"}</c>: git.exe нет в PATH — виджет git объясняет, как поставить.</summary>
    public static RpcException NotFound() =>
        FileErrors.Fail(RpcErrorCode.GitNotFound, "git not found", ("reason", "gitNotFound"));

    /// <summary>-32021 <c>{reason:"notARepository", projectPath}</c>: папка проекта не внутри git-репозитория.</summary>
    public static RpcException NotARepository(string projectPath) =>
        FileErrors.Fail(RpcErrorCode.NotARepository, "not a repository", ("reason", "notARepository"), ("projectPath", projectPath));

    /// <summary>-32024: git вышел с ошибкой (неизвестный хеш, битый индекс…) или не успел за таймаут (<c>timedOut</c>); <c>stderr</c> — хвост его ругани.</summary>
    public static RpcException Failed(string arguments, int? exitCode, string? stderr, bool timedOut = false) =>
        FileErrors.Fail(RpcErrorCode.GitFailed, "git failed", ("args", arguments), ("exitCode", exitCode), ("stderr", stderr), ("timedOut", timedOut ? true : null));

    /// <summary>Ошибка «git нет в PATH» — по коду (блок Files ловит её, чтобы показать дерево без git).</summary>
    public static bool IsNotFound(RpcException e) => e.Error.Code == (int)RpcErrorCode.GitNotFound;

    /// <summary>git 128 + «not a git repository» (сообщение по-английски — LC_ALL=C в <see cref="GitRunner.Environment"/>).</summary>
    public static bool IsNotARepository(GitOutput output) =>
        output.ExitCode == 128 && output.StdErr.Contains("not a git repository", StringComparison.Ordinal);
}
