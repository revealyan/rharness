namespace Rharness.Supervisor.Storage;

/// <summary>
/// Проекты сайдбара (R0.3, features 2.2/2.4) — тот же файл базы, что и <see cref="ISessionStore"/> (реализация —
/// <c>SqliteSessionStore.Projects.cs</c>; имена с суффиксом <c>Project</c> — чтобы не путать с сессиями того же класса).
/// Операции синхронные, потокобезопасность — внутри реализации.
/// </summary>
public interface IProjectStore
{
    /// <summary>Проекты в списке (не убранные), по порядку добавления.</summary>
    IReadOnlyList<ProjectRecord> ListProjects();

    ProjectRecord? FindProject(string projectId);

    /// <summary>По пути без учёта регистра и крайних разделителей; убранный проект тоже находится (чтобы вернуть его в список).</summary>
    ProjectRecord? FindProjectByPath(string path);

    /// <summary>Вставка или полная замена по <see cref="ProjectRecord.Id"/>.</summary>
    void SaveProject(ProjectRecord record);

    void SetProjectName(string projectId, string name);

    /// <summary>Убрать из списка: <c>archived_at</c> у проекта, <c>project_id</c> → null у его сессий (сессии остаются).</summary>
    void RemoveProject(string projectId);
}

/// <summary>Хранилище выключено (тесты блоков без базы): проектов нет, записи уходят в никуда.</summary>
public sealed class NullProjectStore : IProjectStore
{
    public static readonly NullProjectStore None = new();

    public IReadOnlyList<ProjectRecord> ListProjects() => [];

    public ProjectRecord? FindProject(string projectId) => null;

    public ProjectRecord? FindProjectByPath(string path) => null;

    public void SaveProject(ProjectRecord record)
    {
    }

    public void SetProjectName(string projectId, string name)
    {
    }

    public void RemoveProject(string projectId)
    {
    }
}
