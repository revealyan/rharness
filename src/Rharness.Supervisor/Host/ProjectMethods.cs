using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Методы <c>project/*</c> (R0.3, docs/protocol.md раздел 3): проекты сайдбара — папки, добавленные в список
/// вручную. Проверки: <c>project/create</c> — папка существует (<c>PROJECT_NOT_FOUND</c>), тот же путь ещё раз —
/// возвращается проект из списка (идемпотентно), убранный — возвращается в список; <c>rename</c>/<c>remove</c> —
/// id известен (<c>PROJECT_UNKNOWN</c>). Работа синхронная, ошибка уходит в задачу — как у остальных методов.
/// </summary>
public sealed class ProjectMethods(IProjectStore projects, IFileSystem fileSystem)
{
    public Task<ProjectListResult> ListAsync(EmptyResult parms, CancellationToken ct) => Guard(() =>
        Task.FromResult(new ProjectListResult(projects.ListProjects().Select(r => r.ToInfo()).ToArray())));

    /// <summary>Имя — данное или имя папки (обрезается, до 200 символов — как имя сессии).</summary>
    public Task<ProjectInfo> CreateAsync(ProjectCreateParams parms, CancellationToken ct) => Guard(() =>
    {
        var path = SessionErrors.Require(parms.Path, "path");
        if (!fileSystem.DirectoryExists(path))
        {
            throw SessionErrors.ProjectNotFound(path);
        }

        var name = string.IsNullOrWhiteSpace(parms.Name) ? ProjectRecord.NameOf(path) : SessionTitles.Manual(parms.Name);
        var existing = projects.FindProjectByPath(path);
        if (existing is not null)
        {
            // уже в списке — отдаём как есть; убранный — возвращаем (с новым именем, если дали)
            var restored = existing.ArchivedAt is null ? existing : existing with { ArchivedAt = null, Name = parms.Name is null ? existing.Name : name };
            if (!ReferenceEquals(restored, existing))
            {
                projects.SaveProject(restored);
            }

            return Task.FromResult(restored.ToInfo());
        }

        var record = new ProjectRecord(NewProjectId(), name, ProjectRecord.NormalizePath(path), DateTime.UtcNow);
        projects.SaveProject(record);
        return Task.FromResult(record.ToInfo());
    });

    public Task<EmptyResult> RenameAsync(ProjectRenameParams parms, CancellationToken ct) => Guard(() =>
    {
        var id = SessionErrors.Require(parms.ProjectId, "projectId");
        var name = SessionTitles.Manual(string.IsNullOrWhiteSpace(parms.Name) ? throw SessionErrors.Missing("name") : parms.Name);
        var record = projects.FindProject(id) ?? throw SessionErrors.ProjectUnknown(id);
        projects.SetProjectName(id, name);
        return Task.FromResult(new EmptyResult());
    });

    public Task<EmptyResult> RemoveAsync(ProjectRemoveParams parms, CancellationToken ct) => Guard(() =>
    {
        var id = SessionErrors.Require(parms.ProjectId, "projectId");
        _ = projects.FindProject(id) ?? throw SessionErrors.ProjectUnknown(id);
        projects.RemoveProject(id);
        return Task.FromResult(new EmptyResult());
    });

    /// <summary>Непрозрачный id вида <c>p_7f3a</c> — как у сессий.</summary>
    private static string NewProjectId() => "p_" + Guid.NewGuid().ToString("N")[..12];

    private static Task<T> Guard<T>(Func<Task<T>> work)
    {
        try
        {
            return work();
        }
        catch (RpcException e)
        {
            return Task.FromException<T>(e);
        }
    }
}
