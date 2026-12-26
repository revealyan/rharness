using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>project/*</c> (R0.3, раздел 3 протокола): проекты сайдбара — папки, добавленные в список вручную.
/// Ответ <c>{}</c> возвращается как Task.
/// </summary>
public sealed class ProjectsApi(RpcConnection connection)
{
    /// <summary>Проекты в списке (не убранные).</summary>
    public Task<ProjectListResult> ListAsync(CancellationToken ct = default) =>
        connection.CallAsync<ProjectListResult>(Methods.ProjectList, ct);

    /// <summary>Папка должна существовать (PROJECT_NOT_FOUND); имени нет — имя папки; тот же путь ещё раз — тот же проект.</summary>
    public Task<ProjectInfo> CreateAsync(string path, string? name = null, CancellationToken ct = default) =>
        connection.CallAsync<ProjectInfo>(Methods.ProjectCreate, new ProjectCreateParams(path, name).ToJson(), ct);

    /// <summary>Ручное имя проекта (обрезается, до 200 символов).</summary>
    public Task RenameAsync(string projectId, string name, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.ProjectRename, new ProjectRenameParams(projectId, name).ToJson(), ct);

    /// <summary>Убрать из списка: сессии не удаляются, проект у них отвязывается.</summary>
    public Task RemoveAsync(string projectId, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.ProjectRemove, new ProjectRemoveParams(projectId).ToJson(), ct);
}
