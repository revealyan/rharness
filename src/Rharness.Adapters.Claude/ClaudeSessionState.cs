using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>Вызов инструмента, который ждёт своего результата (для длительности, exitCode и диффа).</summary>
internal sealed record ToolCall(string Name, JsonElement Input, DateTime StartedAt);

/// <summary>Апрув, ждущий решения человека.</summary>
internal sealed record PendingApproval(string Tool, JsonElement Input, string Description);

/// <summary>
/// Состояние одной сессии: нумерация событий, реестр вызовов инструментов, ожидающие апрувы (чтобы закрыть
/// их событием <c>resolved</c>), флаги стриминга. Доступ из нескольких потоков (чтение stdout, ответ на апрув)
/// идёт через замок <see cref="EventSequence"/> и локальные словари только из потока чтения.
/// </summary>
internal sealed class ClaudeSessionState
{
    private readonly Dictionary<string, ToolCall> _tools = [];
    private readonly Dictionary<int, DateTime> _thinkingBlocks = [];

    // апрувы трогают два потока: чтение stdout (pending, закрытие по result) и ответ человека (resolved)
    private readonly Dictionary<string, PendingApproval> _approvals = [];
    private readonly object _approvalLock = new();

    public ClaudeSessionState(string sessionId, Action<SessionEvent> sink) => Events = new EventSequence(sessionId, sink);

    public EventSequence Events { get; }

    /// <summary>Данные init; падает с <see cref="HarnessStartException"/>, если процесс умер, не представившись.</summary>
    public TaskCompletionSource<HarnessInit> Init { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool Initialized { get; set; }

    /// <summary>Interrupt запрошен — ближайший <c>result</c> закроет ход как interrupted, а не как ошибка.</summary>
    public bool InterruptRequested { get; set; }

    /// <summary>Приходили ли дельты текста/размышления с начала текущего сообщения: тогда полные блоки
    /// assistant-сообщения — их дубли и не уходят в канал второй раз.</summary>
    public bool SawTextDelta { get; private set; }

    public bool SawThinkingDelta { get; private set; }

    public void ResetStreaming()
    {
        SawTextDelta = false;
        SawThinkingDelta = false;
    }

    public void MarkTextDelta() => SawTextDelta = true;

    public void MarkThinkingDelta() => SawThinkingDelta = true;

    public void ThinkingStarted(int index, DateTime at) => _thinkingBlocks[index] = at;

    public bool ThinkingEnded(int index, out DateTime startedAt) => _thinkingBlocks.Remove(index, out startedAt);

    public void ToolStarted(string id, string name, JsonElement input) => _tools[id] = new ToolCall(name, input.Clone(), DateTime.UtcNow);

    public ToolCall? ToolEnded(string id) => _tools.Remove(id, out var call) ? call : null;

    public void ApprovalPending(string id, PendingApproval approval)
    {
        lock (_approvalLock)
        {
            _approvals[id] = approval;
        }
    }

    public PendingApproval? ApprovalResolved(string id)
    {
        lock (_approvalLock)
        {
            return _approvals.Remove(id, out var approval) ? approval : null;
        }
    }

    /// <summary>Закрывает все ожидающие апрувы (interrupt, конец хода) — с их id, чтобы поставить событие resolved.</summary>
    public List<KeyValuePair<string, PendingApproval>> ClosePendingApprovals()
    {
        lock (_approvalLock)
        {
            var all = _approvals.ToList();
            _approvals.Clear();
            return all;
        }
    }
}
