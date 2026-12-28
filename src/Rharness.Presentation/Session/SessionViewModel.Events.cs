using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// События <c>session/event</c> → транскрипт: текст, размышление, шаги инструментов, файлы и команды, usage, ошибки.
/// Правила склейки: <c>textDelta</c> подряд — один элемент; <c>toolStart</c> подряд — одна группа; любой другой элемент
/// закрывает открытый текст/размышление/группу; шаги ищутся по <c>toolCallId</c> независимо от группы.
/// Апрувы, конец хода, процесс, конец сессии и помощники — в SessionViewModel.Lifecycle; вход и порядок по seq —
/// <see cref="Handle"/> в SessionViewModel.History.
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>Применить событие к транскрипту и состоянию — живое (через <see cref="Handle"/>) или из истории (<see cref="ApplyHistory"/>).</summary>
    private void Apply(SessionEvent e)
    {
        LastEventAt = e.At;
        switch (e)
        {
            case UserMessageEvent user: Add(NewUserMessage(user.Text, user.At, user.Attachments)); break; // из истории (R0.3b; вложения — только имена, R0.4); живое не доходит сюда — см. Handle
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
            case CompactBoundaryEvent compact:
                Add(new CompactBoundaryItem(compact.Trigger, compact.PreTokens, compact.PostTokens, compact.DurationMs, compact.At)); // «Контекст сжат: 25k → 2k» (R0.6b)
                Status.OnCompacted(compact.PreTokens, compact.PostTokens); // и заметка в статус-баре на 10 с (R0.4)
                break;
            case ProcessStateEvent process: OnProcessState(process); break;
            case SessionEndEvent: OnSessionEnd(); break;
        }
    }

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
        Panels.Changes.Add(change);
    }

    private void OnCommand(CommandEvent command) => Step(command.ToolCallId, command.At).AttachCommand(command.Command);

    /// <summary>
    /// R0.5c: уведомление <c>session/renamed</c> — супервизор назвал сессию (модель после первого хода, <c>ai</c>) или её
    /// переименовали в другом клиенте (<c>manual</c>; своё <c>session/rename</c> тоже приходит эхом — то же имя, безвредно).
    /// Имя — в шапку и строкой сайдбара через <see cref="TitleChanged"/>; текст открытой правки не трогаем.
    /// </summary>
    public void OnRenamed(SessionRenamedNotification notification)
    {
        Title = notification.Title;
        _titleIsFallback = false;
        TitleChanged?.Invoke(this);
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
}
