using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>git/*</c> (docs/protocol.md, раздел 11): статус рабочей копии, дифф до коммита, история страницами, коммит с диффом,
/// ветки — всё только чтение. Ошибки — <see cref="RpcException"/>: GIT_NOT_FOUND (-32020), NOT_A_REPOSITORY (-32021),
/// GIT_FAILED (-32024; в <c>data.stderr</c> — хвост ругани git). Дифф — тот же <see cref="FileDiff"/>, что получается из строки
/// <c>diff</c> события <c>fileEdit</c> через <see cref="UnifiedDiff.Parse"/>: виджет строит модель одним кодом.
/// </summary>
public sealed class GitApi(RpcConnection connection)
{
    /// <summary>Ветка, upstream, ahead/behind (по состоянию на последний fetch) и изменения: staged и не staged отдельными записями,
    /// как в списках Changes / Staged Changes VS Code.</summary>
    public Task<GitStatusResult> StatusAsync(string projectPath, CancellationToken ct = default) =>
        connection.CallAsync<GitStatusResult>(Methods.GitStatus, new GitStatusParams(projectPath).ToJson(), ct);

    /// <summary><paramref name="path"/> — один файл/каталог или null (все изменения); <paramref name="staged"/> — индекс против HEAD,
    /// иначе рабочая копия против индекса; <paramref name="contextLines"/> — строк контекста (по умолчанию 3).</summary>
    public Task<GitDiffResult> DiffAsync(string projectPath, string? path = null, bool staged = false, int? contextLines = null, CancellationToken ct = default) =>
        connection.CallAsync<GitDiffResult>(Methods.GitDiff, new GitDiffParams(projectPath, path, staged, contextLines).ToJson(), ct);

    /// <summary>Страница истории от <paramref name="cursor"/> (nextCursor прошлой страницы; null — с HEAD), новые сверху;
    /// <paramref name="path"/> — история только этого файла/каталога.</summary>
    public Task<GitLogResult> LogAsync(string projectPath, int? limit = null, string? path = null, string? cursor = null, CancellationToken ct = default) =>
        connection.CallAsync<GitLogResult>(Methods.GitLog, new GitLogParams(projectPath, limit, path, cursor).ToJson(), ct);

    /// <summary>Коммит (метаданные + статистика по первому родителю) и его дифф к родителю; <paramref name="path"/> — ограничить дифф файлом/каталогом.</summary>
    public Task<GitShowResult> ShowAsync(string projectPath, string hash, string? path = null, CancellationToken ct = default) =>
        connection.CallAsync<GitShowResult>(Methods.GitShow, new GitShowParams(projectPath, hash, path).ToJson(), ct);

    /// <summary>Локальные ветки по имени с upstream и расхождением; при отделённом HEAD <c>current</c> = <c>HEAD</c>.</summary>
    public Task<GitBranchesResult> BranchesAsync(string projectPath, CancellationToken ct = default) =>
        connection.CallAsync<GitBranchesResult>(Methods.GitBranches, new GitBranchesParams(projectPath).ToJson(), ct);
}
