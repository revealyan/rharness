using Rharness.Adapters;
using Rharness.Protocol;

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
/// Доступ обработчиков (ход, прерывание, снимок, освобождение) — ManagedSession.Access.cs.
/// </summary>
public sealed partial class ManagedSession : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly SessionLifecycle _lifecycle = new();
    private readonly ProcessHealth _health = new();

    public ManagedSession(
        string sessionId,
        SessionStartParams parms,
        IHarnessAdapter adapter,
        HarnessRun run,
        DateTime createdAt)
    {
        SessionId = sessionId;
        Harness = parms.Harness;
        // база харнеса подставляется в SessionManager до запуска — здесь accountId уже обязан быть
        AccountId = parms.AccountId ?? throw new ArgumentException("Спека запуска без accountId: база не подставилась.", nameof(parms));
        ProjectPath = parms.ProjectPath;
        PromptSent = parms.Prompt is not null;
        Adapter = adapter;
        Run = run;
        CreatedAt = createdAt;
    }

    public string SessionId { get; }

    public string Harness { get; }

    public string AccountId { get; }

    public string ProjectPath { get; }

    public DateTime CreatedAt { get; }

    /// <summary>Адаптер харнеса; освобождение убивает дерево процесса.</summary>
    public IHarnessAdapter Adapter { get; }

    public HarnessRun Run { get; }

    /// <summary>Промпт в спеке ушёл с запуском — после init первый ход уже идёт.</summary>
    public bool PromptSent { get; }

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
            _lifecycle.Initialized(init, PromptSent);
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
