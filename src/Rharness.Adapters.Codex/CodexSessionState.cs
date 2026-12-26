using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>Вызов инструмента, который ждёт своего результата: длительность — по нашему таймингу, exitCode — из элемента.</summary>
internal sealed record CodexToolCall(string Name, DateTime StartedAt);

/// <summary>Апрув, ждущий решения человека: <see cref="Id"/> — id входящего JSON-RPC-запроса как есть (число или строка), им же ответим.</summary>
internal sealed record PendingApproval(JsonElement Id, string Tool, JsonElement Input, string Description);

/// <summary>
/// Состояние одной сессии app-server: нумерация событий, init (после ответа thread/start), id нити и активного хода,
/// реестр начатых элементов (для длительности), ожидающие апрувы. Доступ из двух потоков (чтение stdout, ответ
/// человека на апрув) — через замок <see cref="EventSequence"/> и замок апрувов; остальное — только из потока чтения.
/// </summary>
internal sealed class CodexSessionState
{
    private readonly Dictionary<string, DateTime> _started = [];
    private readonly Dictionary<string, string> _toolNames = [];
    private readonly Dictionary<string, JsonElement> _items = [];
    private readonly Dictionary<string, PendingApproval> _approvals = [];
    private readonly object _approvalLock = new();

    public CodexSessionState(string sessionId, Action<SessionEvent> sink) => Events = new EventSequence(sessionId, sink);

    public EventSequence Events { get; }

    /// <summary>Данные init (ответ thread/start); падает с <see cref="HarnessStartException"/>, если процесс умер, не ответив.</summary>
    public TaskCompletionSource<HarnessInit> Init { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Id нашего запроса thread/start (resume): по нему маппер узнаёт ответ, завершающий init.</summary>
    public long? ThreadRequestId { get; set; }

    /// <summary>Id нити Codex — наш <c>harness_session_id</c> для resume.</summary>
    public string? ThreadId { get; set; }

    /// <summary>Id текущего (незавершённого) хода — нужен для turn/interrupt.</summary>
    public string? TurnId { get; set; }

    /// <summary>Interrupt запрошен — ближайший turn/completed со статусом interrupted закроет ход как interrupted, а не как ошибка.</summary>
    public bool InterruptRequested { get; set; }

    /// <summary>Элемент, чьи дельты идут сейчас, и были ли они: полный текст в item/completed тогда не дублируется.</summary>
    public string? StreamingItemId { get; private set; }

    public bool SawTextDelta { get; private set; }

    public bool SawThinkingDelta { get; private set; }

    public void BeginStreaming(string itemId)
    {
        StreamingItemId = itemId;
        SawTextDelta = false;
        SawThinkingDelta = false;
    }

    public void MarkTextDelta() => SawTextDelta = true;

    public void MarkThinkingDelta() => SawThinkingDelta = true;

    public void ItemStarted(string itemId) => _started[itemId] = DateTime.UtcNow;

    /// <summary>Длительность элемента от item/started до item/completed (мс); начала не было — 0.</summary>
    public int ItemDuration(string itemId) =>
        _started.Remove(itemId, out var at) ? (int)Math.Clamp((DateTime.UtcNow - at).TotalMilliseconds, 0, int.MaxValue) : 0;

    public void ToolStarted(string itemId, string name) => _toolNames[itemId] = name;

    public string? ToolName(string itemId) => _toolNames.GetValueOrDefault(itemId);

    public void ToolEnded(string itemId) => _toolNames.Remove(itemId);

    /// <summary>Элемент целиком (клон) — пока не завершится: запрос прав ссылается на него по itemId.</summary>
    public void RememberItem(string itemId, JsonElement item) => _items[itemId] = item.Clone();

    public void ForgetItem(string itemId) => _items.Remove(itemId);

    /// <summary>Сохранённый элемент или Undefined.</summary>
    public JsonElement ItemPayload(string itemId) => _items.GetValueOrDefault(itemId);

    /// <param name="key">Ключ реестра — строка id запроса как на проводе (для approvalId события и ответа).</param>
    public void ApprovalPending(string key, PendingApproval approval)
    {
        lock (_approvalLock)
        {
            _approvals[key] = approval;
        }
    }

    public PendingApproval? ApprovalResolved(string requestId)
    {
        lock (_approvalLock)
        {
            return _approvals.Remove(requestId, out var approval) ? approval : null;
        }
    }

    /// <summary>Закрывает все ожидающие апрувы (interrupt, смерть процесса) — с их id, чтобы поставить событие resolved.</summary>
    public List<PendingApproval> ClosePendingApprovals()
    {
        lock (_approvalLock)
        {
            var all = _approvals.Values.ToList();
            _approvals.Clear();
            return all;
        }
    }
}
