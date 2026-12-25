using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// События <c>session/event</c> → транскрипт, usage, карточки, состояние. Правила склейки: <c>textDelta</c> подряд — один
/// элемент; <c>toolStart</c> подряд — одна группа; любой другой элемент закрывает открытый текст/размышление/группу;
/// шаги и апрувы ищутся по <c>toolCallId</c>/<c>approvalId</c> независимо от того, в какой группе лежат.
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>Одно событие сессии. Вызывается в потоке UI (оболочка перебросила).</summary>
    public void Handle(SessionEvent e)
    {
        LastEventAt = e.At;
        switch (e)
        {
            case TextDeltaEvent text: OnText(text); break;
            case ThinkingDeltaEvent thinking: OnThinkingDelta(thinking); break;
            case ThinkingEndEvent end: OnThinkingEnd(end); break;
            case ToolStartEvent start: OnToolStart(start); break;
            case ToolEndEvent end: OnToolEnd(end); break;
            case FileEditEvent edit: OnFileEdit(edit); break;
            case CommandEvent command: OnCommand(command); break;
            case ApprovalEvent approval: OnApproval(approval); break;
            case UsageEvent usage: Usage.Apply(usage); break;
            case ErrorEvent error: Add(new ErrorItem(error.Code, error.Message, error.Recoverable, error.Detail, error.At)); break;
            case TurnEndEvent turnEnd: OnTurnEnd(turnEnd); break;
            case ProcessStateEvent process: OnProcessState(process); break;
            case SessionEndEvent: OnSessionEnd(); break;
        }
    }

    /// <summary>
    /// Запрос <c>approval/request</c> (идёт параллельно с событием <c>approval pending</c>, порядок не гарантирован):
    /// карточка создаётся тем, кто пришёл первым; из запроса берём таймаут.
    /// </summary>
    public ApprovalItem EnsureApproval(ApprovalRequestParams request)
    {
        if (!_approvals.TryGetValue(request.ApprovalId, out var item))
        {
            item = new ApprovalItem(request.ApprovalId, request.Tool, request.Input ?? default, request.Description, DateTime.UtcNow, decision => RespondAsync(request.ApprovalId, decision));
            _approvals[request.ApprovalId] = item;
            Add(item);
            MarkWaiting();
        }

        item.TimeoutMs = request.TimeoutMs;
        return item;
    }

    private Task RespondAsync(string approvalId, ApprovalDecision decision) => _client.Approval.RespondAsync(approvalId, decision);

    private void OnText(TextDeltaEvent text)
    {
        if (Transcript.LastOrDefault() is not AssistantTextItem { IsStreaming: true } current)
        {
            current = new AssistantTextItem(text.At);
            Add(current);
        }

        current.Append(text.Text);
        MarkRunning();
    }

    private void OnThinkingDelta(ThinkingDeltaEvent delta)
    {
        if (Transcript.LastOrDefault() is not ThinkingItem { IsDone: false } current)
        {
            current = new ThinkingItem(delta.At);
            Add(current);
        }

        current.Append(delta.Text);
        MarkRunning();
    }

    private void OnThinkingEnd(ThinkingEndEvent end)
    {
        if (Transcript.LastOrDefault() is ThinkingItem { IsDone: false } current)
        {
            current.Finish(end.DurationMs);
        }
    }

    private void OnToolStart(ToolStartEvent start)
    {
        var step = new ToolStepItem(start.ToolCallId, start.Name, start.Input, start.At);
        _steps[start.ToolCallId] = step;
        EnsureGroup(start.At).Add(step);
        MarkRunning();
    }

    private void OnToolEnd(ToolEndEvent end) =>
        Step(end.ToolCallId, end.At).Complete(end.Output, end.IsError, end.DurationMs, end.ExitCode, end.Truncated);

    private void OnFileEdit(FileEditEvent edit)
    {
        var change = new FileChangeViewModel(edit.ToolCallId, edit.Path, edit.AddLines, edit.DelLines, edit.Diff, edit.At);
        Step(edit.ToolCallId, edit.At).AttachFileEdit(change);
        Cards.Changes.Add(change);
    }

    private void OnCommand(CommandEvent command) => Step(command.ToolCallId, command.At).AttachCommand(command.Command);

    private void OnApproval(ApprovalEvent approval)
    {
        if (approval.Status == ApprovalStatus.Pending)
        {
            if (!_approvals.TryGetValue(approval.ApprovalId, out var item))
            {
                item = new ApprovalItem(approval.ApprovalId, approval.Tool, approval.Input, approval.Description, approval.At, decision => RespondAsync(approval.ApprovalId, decision));
                _approvals[approval.ApprovalId] = item;
                Add(item);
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
            Cards.Changes.FileCount, Cards.Changes.TotalAdded, Cards.Changes.TotalDeleted, turnEnd.At));
        IsRunning = false;
        State = SessionState.Idle;
        SignalTurnEnded();
    }

    private void OnProcessState(ProcessStateEvent process)
    {
        Cards.Process.Apply(process);
        if (process.State != ProcessState.Exited)
        {
            return;
        }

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

    /// <summary>Шаг по toolCallId; если факт (toolEnd/fileEdit/command) пришёл без toolStart — шаг создаётся здесь.</summary>
    private ToolStepItem Step(string toolCallId, DateTime at)
    {
        if (!_steps.TryGetValue(toolCallId, out var step))
        {
            step = new ToolStepItem(toolCallId, "?", default, at);
            _steps[toolCallId] = step;
            EnsureGroup(at).Add(step);
        }

        return step;
    }

    private ToolGroupItem EnsureGroup(DateTime at)
    {
        if (Transcript.LastOrDefault() is ToolGroupItem { IsOpen: true } open)
        {
            return open;
        }

        var group = new ToolGroupItem(at);
        Add(group);
        return group;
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
