using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Хранилище выключено: записи уходят в никуда, чтение пусто. Нужен тестам блоков, которым база безразлична,
/// и как <see cref="None"/> для явного «без истории» (до решения, куда смотреть <c>session/list</c>).
/// </summary>
public sealed class NullSessionStore : ISessionStore
{
    public static readonly NullSessionStore None = new();

    public void Save(SessionRecord record)
    {
    }

    public void SetTitle(string sessionId, string title, bool manual = false)
    {
    }

    public void Append(string sessionId, SessionEvent evt, SessionState state, int? exitCode = null)
    {
    }

    public void MarkAllExited()
    {
    }

    public SessionRecord? Find(string sessionId) => null;

    public IReadOnlyList<SessionRecord> List(bool includeArchived = false) => [];

    public void SetArchived(string sessionId, DateTime? archivedAt)
    {
    }

    public IReadOnlyList<StoredEvent> Events(string sessionId, long afterSeq, int limit) => [];

    public void SaveTasks(string sessionId, IReadOnlyList<SessionTask> tasks, TaskSource source, DateTime? updatedAt)
    {
    }

    public SessionTasksState LoadTasks(string sessionId) => new([], null, null);
}
