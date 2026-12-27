using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// История сессии (R0.5, features 7.2 / 7.5): при открытии <c>session/history</c> по страницам → транскрипт тем же кодом,
/// что живые события (<see cref="Apply"/>). Порядок по <c>seq</c>: пока история грузится, живые события копятся и
/// применяются после; события с <c>seq</c> не больше последнего применённого — уже в транскрипте, пропускаются
/// (повтор transports или дублирование истории живым потоком).
/// </summary>
public sealed partial class SessionViewModel
{
    private long _lastSeq;
    private bool _loadingHistory;
    private bool _historyLoaded;
    private readonly List<SessionEvent> _queued = [];

    /// <summary>История подгружена хотя бы раз — для диагностики и тестов.</summary>
    public bool HistoryLoaded => _historyLoaded;

    /// <summary>Одно живое событие. Вызывается в потоке UI (оболочка перебросила).</summary>
    public void Handle(SessionEvent e)
    {
        if (_loadingHistory)
        {
            _queued.Add(e);
            return;
        }

        if (e.Seq <= _lastSeq)
        {
            return;
        }

        _lastSeq = e.Seq;
        if (e is UserMessageEvent user)
        {
            OnLiveUserMessage(user);
            return;
        }

        Apply(e);
    }

    /// <summary>
    /// Живое <c>userMessage</c> (R0.3b): пока есть локальная реплика, ждущая эха (<see cref="_pendingUser"/>), — это
    /// её эхо: оно уже стоит в транскрипте с момента отправки (<see cref="SendAsync"/>), не дублируем, но <c>seq</c> занят.
    /// Очередь пуста — реплика пришла извне (другой клиент, remote control) — рисуется. Из истории — <see cref="ApplyHistory"/>.
    /// </summary>
    private void OnLiveUserMessage(UserMessageEvent user)
    {
        if (_pendingUser.TryDequeue(out var sent))
        {
            sent.MarkSent(); // реплика ушла харнесу — пометка «в очереди» снята (R0.4)
            return;
        }

        Apply(user);
    }

    /// <summary>
    /// Грузит всю историю сессии страницами и строит транскрипт. Вызывается в потоке UI при открытии; после await —
    /// только через <see cref="IUiDispatcher"/>. Повторно (сессия уже открыта) — ничего.
    /// </summary>
    public async Task LoadHistoryAsync()
    {
        if (SessionId is not { } id || _historyLoaded || _loadingHistory)
        {
            return;
        }

        _loadingHistory = true;
        try
        {
            var events = await _client.Sessions.HistoryAllAsync(id).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                ApplyHistory(events);
                _historyLoaded = true;
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Composer.Error = ErrorText.Describe(e));
        }
        finally
        {
            _dispatcher.Post(() =>
            {
                _loadingHistory = false;
                FlushQueued();
            });
        }
    }

    private void ApplyHistory(IEnumerable<SessionEvent> events)
    {
        foreach (var e in events.OrderBy(e => e.Seq))
        {
            _lastSeq = Math.Max(_lastSeq, e.Seq);
            Apply(e);
        }
    }

    /// <summary>События, пришедшие во время загрузки: только те, что новее истории.</summary>
    private void FlushQueued()
    {
        var queued = _queued.ToArray();
        _queued.Clear();
        foreach (var e in queued)
        {
            Handle(e);
        }
    }

    /// <summary>Новая сессия с новым id — нумерация её событий с начала (перезапуск, продолжение).</summary>
    private void ResetSeq()
    {
        _lastSeq = 0;
        _historyLoaded = false;
    }
}
