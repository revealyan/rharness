using System.Text.Json;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Карточка запроса прав в транскрипте: <c>approval pending</c> создаёт, <c>approval resolved</c> закрывает; решение
/// уходит отдельным <c>approval/respond</c> (раздел 5) через делегат сессии. Пока pending — команды доступны;
/// ошибка ответа (APPROVAL_EXPIRED → «просрочено → отказано», APPROVAL_NOT_FOUND) закрывает карточку текстом.
/// </summary>
public sealed class ApprovalItem : TranscriptItem
{
    private readonly Func<ApprovalDecision, Task> _respond;
    private ApprovalStatus _status = ApprovalStatus.Pending;
    private ApprovalDecision? _decision;
    private ApprovalReason? _reason;
    private int? _timeoutMs;
    private string? _error;

    public ApprovalItem(string approvalId, string tool, JsonElement input, string description, DateTime at, Func<ApprovalDecision, Task> respond)
        : base(at)
    {
        ApprovalId = approvalId;
        Tool = tool;
        InputText = input.ValueKind == JsonValueKind.Undefined ? "{}" : input.GetRawText();
        Description = description;
        _respond = respond;

        RharnessCommand Create(ApprovalDecision decision) => new(() => RespondAsync(decision), () => IsPending);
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

    public RharnessCommand AllowCommand { get; }

    public RharnessCommand DenyCommand { get; }

    public RharnessCommand AllowForSessionCommand { get; }

    public RharnessCommand AllowAlwaysCommand { get; }

    /// <summary>«Ждёт решения» · «Разрешено» · «Разрешено до конца сессии» · «Отклонено» · «Просрочено → отказано» · «Прервено».</summary>
    public string OutcomeText
    {
        get
        {
            if (Status == ApprovalStatus.Pending)
            {
                return "Ждёт решения";
            }

            if (Error is { } error)
            {
                return error;
            }

            if (Decision is { } decision)
            {
                return decision switch
                {
                    ApprovalDecision.Allow => "Разрешено",
                    ApprovalDecision.Deny => "Отклонено",
                    ApprovalDecision.AllowForSession => "Разрешено до конца сессии",
                    ApprovalDecision.AllowAlways => "Разрешено всегда",
                    _ => "Закрыто",
                };
            }

            return Reason switch
            {
                ApprovalReason.Timeout => "Просрочено → отказано",
                ApprovalReason.Policy => "Отказано политикой",
                ApprovalReason.Interrupted => "Прервено",
                _ => "Закрыто",
            };
        }
    }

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
        }
        catch (RpcException e) when (e.Is(RpcErrorCode.ApprovalExpired) || e.Is(RpcErrorCode.ApprovalNotFound))
        {
            // поздний ответ: харнесу уже передан deny — показываем это текстом, не ждём события
            Error = ErrorText.Describe(e);
            Resolve(null, e.Is(RpcErrorCode.ApprovalExpired) ? ApprovalReason.Timeout : null);
        }
    }

    private IEnumerable<RharnessCommand> Commands() => [AllowCommand, DenyCommand, AllowForSessionCommand, AllowAlwaysCommand];
}
