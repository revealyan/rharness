using System.Threading.Channels;
using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Фейковый адаптер харнеса: init завершается тестом, события пишутся в канал по порядку seq; сообщения,
/// решения по апрувам и interrupt записываются. Освобождение, если поток ещё не закрыт, — как у настоящего:
/// <c>processState(exited, closed)</c> + <c>sessionEnd(closed)</c> и конец потока.
/// </summary>
internal sealed class FakeHarnessAdapter : IHarnessAdapter
{
    private readonly Channel<SessionEvent> _events = Channel.CreateUnbounded<SessionEvent>();
    private readonly TaskCompletionSource<HarnessInit> _init = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _seq;

    public Capabilities Capabilities { get; set; } = new(Thinking: true, Usage: true, FileEdit: true, Command: true, Approval: true, Interrupt: true, Resume: true);

    /// <summary>Pid в событии <c>processState running</c>; по умолчанию выдуманный — дереву процессов сессии нечего показать.
    /// Тестам процессов ставят pid настоящего процесса (тест-хоста).</summary>
    public int Pid { get; set; } = 4242;

    public RunSpec? Spec { get; private set; }

    /// <summary>Бросить при StartAsync (как IProcessLauncher без exe).</summary>
    public Exception? ThrowOnStart { get; set; }

    /// <summary>RespondApprovalAsync ставит в поток событие resolved — как настоящий адаптер.</summary>
    public bool EchoResolved { get; set; } = true;

    public List<string> Messages { get; } = [];

    public List<(string ApprovalId, ApprovalDecision Decision)> Responses { get; } = [];

    public int Interruptions { get; private set; }

    public bool Disposed { get; private set; }

    public bool Ended { get; private set; }

    public Task<HarnessRun> StartAsync(RunSpec spec, CancellationToken ct)
    {
        if (ThrowOnStart is { } error)
        {
            throw error;
        }

        Spec = spec;
        Emit(new ProcessStateEvent(spec.SessionId, 0, default, ProcessState.Running, Pid));
        return Task.FromResult(new HarnessRun(_init.Task, _events.Reader.ReadAllAsync(ct)));
    }

    /// <summary>Init пришёл: сессия опубликована.</summary>
    public void Initialize(string model = "glm-test", PermissionMode mode = PermissionMode.Default, string? cwd = null) =>
        // Spec может ещё не быть: адаптер попадает в Created раньше, чем менеджер вызовет StartAsync(spec) — гонка в тестах
        _init.TrySetResult(new HarnessInit(model, mode, cwd ?? Spec?.WorkingDirectory ?? string.Empty, "h_1", "1.0", []));

    /// <summary>Процесс умер сам: exited + sessionEnd(processExited), конец потока; до init — init падает HarnessStartException.</summary>
    public void Die(int exitCode = 1, string? stderr = "Error: boom")
    {
        var sessionId = Spec!.SessionId;
        Emit(new ProcessStateEvent(sessionId, 0, default, ProcessState.Exited, null, exitCode, "exited", stderr));
        Emit(new SessionEndEvent(sessionId, 0, default, SessionEndReason.ProcessExited));
        Ended = true;
        _events.Writer.TryComplete();
        _init.TrySetException(new HarnessStartException("умер до init", exitCode, stderr));
    }

    public void Emit(SessionEvent evt) => _events.Writer.TryWrite(evt with { Seq = ++_seq, At = DateTime.UtcNow });

    /// <summary>Бросить при SendMessageAsync (канал харнеса сломан) — ход отменяется, реплика человека снимается.</summary>
    public Exception? ThrowOnSend { get; set; }

    /// <summary>Вложения считать неподдерживаемыми (как бинарный не-картинка у Claude) — CheckAttachments бросает.</summary>
    public bool RejectAttachments { get; set; }

    /// <summary>Все сообщения целиком (текст и вложения), по порядку отправки.</summary>
    public List<UserInput> Inputs { get; } = [];

    public void CheckAttachments(IReadOnlyList<Attachment>? attachments)
    {
        if (RejectAttachments && attachments is { Count: > 0 })
        {
            throw new HarnessAttachmentException(HarnessAttachmentException.Unsupported, attachments[0].Name);
        }
    }

    public Task SendMessageAsync(UserInput input, CancellationToken ct)
    {
        if (ThrowOnSend is { } error)
        {
            throw error;
        }

        Messages.Add(input.Text);
        Inputs.Add(input);
        return Task.CompletedTask;
    }

    public Task RespondApprovalAsync(string approvalId, ApprovalDecision decision, CancellationToken ct)
    {
        Responses.Add((approvalId, decision));
        if (EchoResolved)
        {
            Emit(new ApprovalEvent(Spec!.SessionId, 0, default, approvalId, "Bash", HostTest.Element("""{"command":"x"}"""), "Запустить", ApprovalStatus.Resolved, decision));
        }

        return Task.CompletedTask;
    }

    public Task InterruptAsync(CancellationToken ct)
    {
        Interruptions++;
        return Task.CompletedTask;
    }

    /// <summary>«Процесс не убивается»: освобождение никогда не завершается, поток не закрывается — для проверки graceMs в supervisor/shutdown.</summary>
    public bool HangOnDispose { get; set; }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        if (HangOnDispose)
        {
            return new ValueTask(new TaskCompletionSource().Task);
        }

        if (Spec is not null && !Ended)
        {
            var sessionId = Spec!.SessionId;
            Emit(new ProcessStateEvent(sessionId, 0, default, ProcessState.Exited, null, 0, "closed", null));
            Emit(new SessionEndEvent(sessionId, 0, default, SessionEndReason.Closed));
            Ended = true;
            _events.Writer.TryComplete();
        }

        return ValueTask.CompletedTask;
    }
}
