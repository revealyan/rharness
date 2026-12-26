using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Апрувы (карточка по approvalId; запрос <c>approval/request</c> и событие <c>approval</c> идут параллельно — карточку
/// создаёт тот, кто пришёл первым), конец хода (итог в транскрипте), состояние процесса (карточка «умер» с перезапуском),
/// конец сессии, помощники склейки транскрипта.
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>Запрос <c>approval/request</c>: карточка уже показана (или создаётся здесь); из запроса берём таймаут.</summary>
    public ApprovalItem EnsureApproval(ApprovalRequestParams request)
    {
        if (!_approvals.TryGetValue(request.ApprovalId, out var item))
        {
            item = NewApproval(request.ApprovalId, request.Tool, request.Input ?? default, request.Description, DateTime.UtcNow);
            Add(item);
            MarkWaiting();
        }

        item.TimeoutMs = request.TimeoutMs;
        return item;
    }

    private Task RespondAsync(string approvalId, ApprovalDecision decision) => _client.Approval.RespondAsync(approvalId, decision);

    private ApprovalItem NewApproval(string approvalId, string tool, JsonElement input, string description, DateTime at)
    {
        var item = new ApprovalItem(approvalId, tool, input, description, at, decision => RespondAsync(approvalId, decision), _dispatcher);
        _approvals[approvalId] = item;
        return item;
    }

    private void OnApproval(ApprovalEvent approval)
    {
        if (approval.Status == ApprovalStatus.Pending)
        {
            if (!_approvals.ContainsKey(approval.ApprovalId))
            {
                Add(NewApproval(approval.ApprovalId, approval.Tool, approval.Input, approval.Description, approval.At));
            }

            MarkWaiting();
            return;
        }

        if (_approvals.TryGetValue(approval.ApprovalId, out var existing))
        {
            existing.Resolve(approval.Decision, approval.Reason);
        }

        if (State == SessionState.Waiting)
        {
            State = SessionState.Running; // ход продолжается; после interrupted придёт turnEnd
        }
    }

    private void OnTurnEnd(TurnEndEvent turnEnd)
    {
        Add(new TurnSummaryItem(turnEnd.DurationMs, turnEnd.StopReason, Usage.InputTokens, Usage.OutputTokens,
            Panels.Changes.FileCount, Panels.Changes.TotalAdded, Panels.Changes.TotalDeleted, turnEnd.At));
        IsRunning = false;
        if (State != SessionState.Exited)
        {
            State = SessionState.Idle; // закрытая (импортированная — R0.3b) и после истории остаётся закрытой: писать нельзя, продолжить можно
        }

        SignalTurnEnded();
    }

    private void OnProcessState(ProcessStateEvent process)
    {
        Panels.Process.Apply(process);
        if (process.State != ProcessState.Exited)
        {
            return;
        }

        Panels.OnHarnessExited();
        Add(new ProcessExitedItem(process.ExitCode, process.Reason, process.StderrTail, RestartCommand, process.At));
        IsRunning = false;
        State = SessionState.Exited;
        SignalTurnEnded();
    }

    private void OnSessionEnd()
    {
        CompleteOpenItems();
        HasEnded = true;
        IsRunning = false;
        State = SessionState.Exited;
        SignalTurnEnded();
        Ended?.Invoke(this);
    }

    private void MarkRunning()
    {
        IsRunning = true;
        if (State == SessionState.Idle)
        {
            State = SessionState.Running;
        }
    }

    private void MarkWaiting()
    {
        if (State != SessionState.Exited)
        {
            State = SessionState.Waiting;
        }
    }

    /// <summary>Новый элемент верхнего уровня — закрывает открытый текст, размышление или группу.</summary>
    private void Add(TranscriptItem item)
    {
        CompleteOpenItems();
        Transcript.Add(item);
    }

    private void CompleteOpenItems()
    {
        switch (Transcript.LastOrDefault())
        {
            case AssistantTextItem { IsStreaming: true } text:
                text.Complete();
                break;
            case ThinkingItem { IsDone: false } thinking:
                thinking.Finish(null);
                break;
            case ToolGroupItem { IsOpen: true } group:
                group.IsOpen = false;
                break;
        }
    }

    private void SignalTurnEnded() => _turnEnded.TrySetResult();
}
