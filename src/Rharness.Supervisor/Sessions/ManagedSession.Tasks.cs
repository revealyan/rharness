using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Sessions;

/// <summary>Задачи стикера (features 3.4, R0.6): трекер живёт в сессии, насос применяет к нему события, хранилище — под замком трекера.</summary>
public sealed partial class ManagedSession
{
    /// <summary>Задачи сессии; до init пусто, при resume наследуются от продолжаемой сессии.</summary>
    public SessionTaskTracker Tasks { get; } = new();

    /// <summary>
    /// Список задач в хранилище (таблица <c>session_tasks</c>), чтобы закрытая сессия открылась со стикером.
    /// Вызывается насосом после изменения и стартом — для унаследованных при resume. Ошибка записи не рвёт насос.
    /// </summary>
    public void PersistTasks(ISessionStore store)
    {
        var state = Tasks.State;
        if (state.Source is null)
        {
            return;
        }

        try
        {
            store.SaveTasks(SessionId, state.Tasks, state.Source.Value, state.UpdatedAt);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // база заперта или диск полон: стикер живёт в памяти, после перезапуска его не будет
        }
    }
}
