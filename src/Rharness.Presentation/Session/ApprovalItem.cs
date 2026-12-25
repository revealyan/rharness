using System.Text.Json;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Карточка запроса прав в транскрипте: <c>approval pending</c> создаёт, <c>approval resolved</c> закрывает; решение
/// уходит отдельным <c>approval/respond</c> (раздел 5) через делегат сессии. Пока pending — команды доступны;
/// ошибка ответа (APPROVAL_EXPIRED → «просрочено → отказано», APPROVAL_NOT_FOUND) закрывает карточку текстом.
/// Текст исхода — в ApprovalItem.Outcome.
/// </summary>
public sealed partial class ApprovalItem : TranscriptItem
{
    private readonly Func<ApprovalDecision, Task> _respond;
    private readonly IUiDispatcher _dispatcher;
    private ApprovalStatus _status = ApprovalStatus.Pending;
    private ApprovalDecision? _decision;
    private ApprovalReason? _reason;
    private int? _timeoutMs;
    private string? _error;
    private bool _isAnswered;

    /// <param name="dispatcher">Ответ уходит в канал и ждёт — продолжение в пуле; изменение карточки — через диспетчер.</param>
    public ApprovalItem(string approvalId, string tool, JsonElement input, string description, DateTime at,
        Func<ApprovalDecision, Task> respond, IUiDispatcher dispatcher)
        : base(at)
    {
        ApprovalId = approvalId;
        Tool = tool;
        InputText = input.ValueKind == JsonValueKind.Undefined ? "{}" : input.GetRawText();
        Description = description;
        _respond = respond;
        _dispatcher = dispatcher;

        RharnessCommand Create(ApprovalDecision decision) => new(() => RespondAsync(decision), () => IsPending && !IsAnswered, dispatcher);
        AllowCommand = Create(ApprovalDecision.Allow);
        DenyCommand = Create(ApprovalDecision.Deny);
        AllowForSessionCommand = Create(ApprovalDecision.AllowForSession);
        AllowAlwaysCommand = Create(ApprovalDecision.AllowAlways);
    }

    public string ApprovalId { get; }

    public string Tool { get; }

    public string InputText { get; }

    /// <summary>Человекочитаемая строка от адаптера («Запустить команду: …»).</summary>
    public string Description { get; }

    public ApprovalStatus Status
    {
        get => _status;
        private set
        {
            if (Set(ref _status, value))
            {
                RaiseChanged(nameof(IsPending), nameof(OutcomeText));
                foreach (var command in Commands())
                {
                    command.RaiseCanExecuteChanged();
                }
            }
        }
    }

    public ApprovalDecision? Decision
    {
        get => _decision;
        private set => Set(ref _decision, value);
    }

    public ApprovalReason? Reason
    {
        get => _reason;
        private set => Set(ref _reason, value);
    }

    /// <summary>Сколько ждал супервизор (из approval/request).</summary>
    public int? TimeoutMs
    {
        get => _timeoutMs;
        internal set => Set(ref _timeoutMs, value);
    }

    public string? Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
            {
                OnPropertyChanged(nameof(OutcomeText));
            }
        }
    }

    public bool IsPending => Status == ApprovalStatus.Pending;

    /// <summary>Решение отправлено, ждём событие <c>approval resolved</c> от супервизора — кнопки недоступны, чтобы не ответить дважды.</summary>
    public bool IsAnswered
    {
        get => _isAnswered;
        private set
        {
            if (Set(ref _isAnswered, value))
            {
                OnPropertyChanged(nameof(OutcomeText));
                foreach (var command in Commands())
                {
                    command.RaiseCanExecuteChanged();
                }
            }
        }
    }

    public RharnessCommand AllowCommand { get; }

    public RharnessCommand DenyCommand { get; }

    public RharnessCommand AllowForSessionCommand { get; }

    public RharnessCommand AllowAlwaysCommand { get; }

    /// <summary>Событие approval: pending (повторно — только таймаут) или resolved с решением/причиной.</summary>
    internal void Resolve(ApprovalDecision? decision, ApprovalReason? reason)
    {
        Decision = decision;
        Reason = reason;
        Status = ApprovalStatus.Resolved;
    }

    private async Task RespondAsync(ApprovalDecision decision)
    {
        try
        {
            await _respond(decision).ConfigureAwait(false); // закрытие карточки — событием approval resolved от супервизора
            _dispatcher.Post(() => IsAnswered = true);
        }
        catch (RpcException e) when (e.Is(RpcErrorCode.ApprovalExpired) || e.Is(RpcErrorCode.ApprovalNotFound))
        {
            // поздний ответ: харнесу уже передан deny — показываем это текстом, не ждём события
            _dispatcher.Post(() =>
            {
                Error = ErrorText.Describe(e);
                Resolve(null, e.Is(RpcErrorCode.ApprovalExpired) ? ApprovalReason.Timeout : null);
            });
        }
    }

    private IEnumerable<RharnessCommand> Commands() => [AllowCommand, DenyCommand, AllowForSessionCommand, AllowAlwaysCommand];
}
