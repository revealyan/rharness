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
/// Доступ обработчиков (ход, прерывание, снимок, освобождение) — ManagedSession.Access.cs; init и строка хранилища —
/// ManagedSession.Record.cs; происхождение имени и переписка — ManagedSession.Title.cs.
/// </summary>
public sealed partial class ManagedSession : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly SessionLifecycle _lifecycle = new();
    private readonly ProcessHealth _health = new();
    private string? _title;

    /// <param name="title">Имя при старте: первая строка промпта или унаследованное от продолжаемой сессии; null — имени нет.</param>
    /// <param name="projectId">Проект сайдбара, найденный по <c>projectPath</c> (R0.3); null — «прочая папка».</param>
    /// <param name="titleManual">Имя унаследовано от родителя, которого назвал человек (R0.5c) — автоматическое его не трогает.</param>
    public ManagedSession(
        string sessionId,
        SessionStartParams parms,
        IHarnessAdapter adapter,
        HarnessRun run,
        DateTime createdAt,
        string? title = null,
        string? projectId = null,
        bool titleManual = false)
    {
        SessionId = sessionId;
        Harness = parms.Harness;
        // база харнеса подставляется в SessionManager до запуска — здесь accountId уже обязан быть
        AccountId = parms.AccountId ?? throw new ArgumentException("Спека запуска без accountId: база не подставилась.", nameof(parms));
        ProjectPath = parms.ProjectPath;
        PromptSent = parms.Prompt is not null;
        // промпт запуска — первая реплика человека в транскрипте (R0.3b); с вложениями и без текста (R0.4) — реплика без текста
        if (parms.Prompt is { } prompt && (prompt.Trim().Length > 0 || parms.Attachments is { Length: > 0 }))
        {
            EnqueueUserMessage(prompt, createdAt, AttachmentInfo.FromAll(parms.Attachments));
        }

        ParentId = parms.ResumeSessionId;
        _title = title;
        _titleManual = titleManual;
        ProjectId = projectId;
        Adapter = adapter;
        Run = run;
        CreatedAt = createdAt;
    }

    public string SessionId { get; }

    public string Harness { get; }

    public string AccountId { get; }

    public string ProjectPath { get; }

    public DateTime CreatedAt { get; }

    /// <summary>Чья это продолжение (<c>resumeSessionId</c> из спеки) или дочка переноса (<c>session/handoff</c>, R0.5c); null — новая сессия.</summary>
    public string? ParentId { get; private set; }

    /// <summary>Проект сайдбара, к которому привязана при старте (R0.3); null — «прочая папка». Убранный проект отвязывает строку только в базе.</summary>
    public string? ProjectId { get; }

    /// <summary>Адаптер харнеса; освобождение убивает дерево процесса.</summary>
    public IHarnessAdapter Adapter { get; }

    public HarnessRun Run { get; }

    /// <summary>Промпт в спеке ушёл с запуском — после init первый ход уже идёт.</summary>
    public bool PromptSent { get; }

    /// <summary>Id сессии самого харнеса (из init) — ключ продолжения; до init пуст.</summary>
    public string? HarnessSessionId { get; private set; }

    /// <summary>Pid процесса харнеса из <c>processState running</c> — корень дерева процессов и портов (R0.6); null — до события или после смерти.</summary>
    public int? Pid
    {
        get
        {
            lock (_gate)
            {
                return _health.Pid;
            }
        }
    }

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
}
