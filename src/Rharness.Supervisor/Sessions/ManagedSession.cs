using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Sessions;

/// <summary>Что сказал <see cref="ManagedSession.EnterTurn"/>: можно писать / ход уже идёт / процесс умер.</summary>
public enum SessionAccess
{
    Ok,
    Busy,
    Died,
}

/// <summary>
/// Одна сессия в памяти: адаптер и его поток событий, жизненный цикл (<see cref="SessionLifecycle"/>) и здоровье
/// процесса (<see cref="ProcessHealth"/>), токен жизни (снимает ожидающие апрувы при закрытии) и шлюз публикации.
/// Состояние меняется только под <see cref="_gate"/>: его пишут насос событий и обработчики методов, читает список.
/// Доступ обработчиков (ход, прерывание, снимок, освобождение) — ManagedSession.Access.cs; строка хранилища — <see cref="Record"/>.
/// </summary>
public sealed partial class ManagedSession : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly SessionLifecycle _lifecycle = new();
    private readonly ProcessHealth _health = new();
    private string? _title;

    /// <param name="title">Имя при старте: первая строка промпта или унаследованное от продолжаемой сессии; null — имени нет.</param>
    public ManagedSession(
        string sessionId,
        SessionStartParams parms,
        IHarnessAdapter adapter,
        HarnessRun run,
        DateTime createdAt,
        string? title = null)
    {
        SessionId = sessionId;
        Harness = parms.Harness;
        AccountId = parms.AccountId;
        ProjectPath = parms.ProjectPath;
        PromptSent = parms.Prompt is not null;
        ParentId = parms.ResumeSessionId;
        _title = title;
        Adapter = adapter;
        Run = run;
        CreatedAt = createdAt;
    }

    public string SessionId { get; }

    public string Harness { get; }

    public string AccountId { get; }

    public string ProjectPath { get; }

    public DateTime CreatedAt { get; }

    /// <summary>Чья это продолжение (<c>resumeSessionId</c> из спеки); null — новая сессия.</summary>
    public string? ParentId { get; }

    /// <summary>Адаптер харнеса; освобождение убивает дерево процесса.</summary>
    public IHarnessAdapter Adapter { get; }

    public HarnessRun Run { get; }

    /// <summary>Промпт в спеке ушёл с запуском — после init первый ход уже идёт.</summary>
    public bool PromptSent { get; }

    /// <summary>Id сессии самого харнеса (из init) — ключ продолжения; до init пуст.</summary>
    public string? HarnessSessionId { get; private set; }

    /// <summary>Имя: пишут старт (промпт), первое сообщение сессии без промпта и <c>session/rename</c>; читает снимок.</summary>
    public string? Title
    {
        get
        {
            lock (_gate)
            {
                return _title;
            }
        }

        set
        {
            lock (_gate)
            {
                _title = value;
            }
        }
    }

    /// <summary>Отменяется при закрытии и конце сессии — снимает ожидающие запросы апрувов.</summary>
    public CancellationTokenSource Lifetime { get; } = new();

    /// <summary>Сессия опубликована: <c>session/start</c> вернул ответ, события идут в канал. Провал — TrySetCanceled.</summary>
    public TaskCompletionSource Published { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Задача насоса событий (SessionPump); завершается после <c>sessionEnd</c>.</summary>
    public Task? Pump { get; set; }

    public bool IsPublished => Published.Task.IsCompletedSuccessfully;

    public bool IsExited
    {
        get
        {
            lock (_gate)
            {
                return _lifecycle.IsExited;
            }
        }
    }

    /// <summary>Состояние на проводе — его насос пишет в хранилище вместе с каждым событием.</summary>
    public SessionState State
    {
        get
        {
            lock (_gate)
            {
                return SessionSnapshot.WireState(_lifecycle.Phase);
            }
        }
    }

    /// <summary>Насос применяет событие: переход фазы, здоровье процесса, момент последнего события.</summary>
    public void Apply(SessionEvent evt)
    {
        lock (_gate)
        {
            _lifecycle.Apply(evt);
            if (evt is ProcessStateEvent process)
            {
                _health.Apply(process);
            }

            _health.Touched(evt.At);
        }
    }

    public void Initialized(HarnessInit init)
    {
        lock (_gate)
        {
            HarnessSessionId = string.IsNullOrEmpty(init.HarnessSessionId) ? null : init.HarnessSessionId;
            _lifecycle.Initialized(init, PromptSent);
        }
    }

    /// <summary>Строка хранилища целиком — для <c>Save</c> после init; дальше её обновляют <c>Append</c> и <c>SetTitle</c>.</summary>
    public SessionRecord Record()
    {
        lock (_gate)
        {
            return new SessionRecord(
                SessionId, Harness, AccountId, ProjectPath, State, CreatedAt, _title, _lifecycle.Model, _lifecycle.PermissionMode,
                _health.LastEventAt, HarnessSessionId, ParentId, _health.ExitCode, _lifecycle.EndReason);
        }
    }

    public bool IsToolAllowed(string tool)
    {
        lock (_gate)
        {
            return _lifecycle.IsToolAllowed(tool);
        }
    }

    public void AllowTool(string tool)
    {
        lock (_gate)
        {
            _lifecycle.AllowTool(tool);
        }
    }
}
