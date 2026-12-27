using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Хранилище транскриптов (блок Sessions → Storage, features 7.1 / 7.6). Операции синхронные и простые: пишут
/// насос событий (фоновая задача) и обработчики методов (thread pool), читает <c>session/list</c> / <c>history</c>;
/// потокобезопасность — внутри реализации. Ошибка записи не должна рвать насос — вызывающий решает сам.
/// </summary>
public interface ISessionStore
{
    /// <summary>Вставка или полная замена строки по <c>Id</c> (после init известны всё: модель, права, id харнеса).</summary>
    void Save(SessionRecord record);

    /// <summary>Ручное имя (<c>session/rename</c>, <paramref name="manual"/> = true — автоматическое больше не трогает), имя по первому
    /// сообщению сессии, стартовавшей без промпта, или имя от модели (R0.5c).</summary>
    void SetTitle(string sessionId, string title, bool manual = false);

    /// <summary>
    /// Событие насоса: строка <c>events</c> (первичный ключ session_id + seq — повтор не возможен) и в той же транзакции
    /// <c>last_event_at</c> / <c>state</c> строки сессии; <paramref name="exitCode"/> — вместе с <c>exited</c>.
    /// </summary>
    void Append(string sessionId, SessionEvent evt, SessionState state, int? exitCode = null);

    /// <summary>Старт супервизора: всё, что прошлое состояние процесса оставило «живым», умерло вместе с ним (7.4: сессии умирают, resume — из базы).</summary>
    void MarkAllExited();

    SessionRecord? Find(string sessionId);

    /// <summary>Сессии, последние сверху (по последнему событию или созданию); архивные (<c>archived_at</c>) — только с <paramref name="includeArchived"/> (R0.3).</summary>
    IReadOnlyList<SessionRecord> List(bool includeArchived = false);

    /// <summary>R0.3: в архив (<paramref name="archivedAt"/> задано — скрыта из списка, история читается) или из архива (null).</summary>
    void SetArchived(string sessionId, DateTime? archivedAt);

    /// <summary>События с <c>seq &gt; afterSeq</c> по возрастанию, не больше <paramref name="limit"/>.</summary>
    IReadOnlyList<StoredEvent> Events(string sessionId, long afterSeq, int limit);

    /// <summary>
    /// Задачи стикера (features 3.4): весь список сессии заменяется (пустой — строки удаляются); порядок — как у харнеса.
    /// Строка сессии к этому моменту уже есть (после init).
    /// </summary>
    void SaveTasks(string sessionId, IReadOnlyList<SessionTask> tasks, TaskSource source, DateTime? updatedAt);

    /// <summary>Задачи закрытой сессии; пусто и без источника — стикера не было.</summary>
    SessionTasksState LoadTasks(string sessionId);
}
