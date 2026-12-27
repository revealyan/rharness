using System.Threading.Channels;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Нативный адаптер Codex CLI (АДР-001, АДР-007): запускает <c>codex app-server</c> по stdio, делает рукопожатие
/// <c>initialize → initialized → thread/start</c> (или <c>thread/resume</c>); на каждое сообщение — <c>turn/start</c>
/// (первый промпт — как только придёт id нити). Читает stdout в фоновом цикле (CodexAdapter.Pump.cs) и нормализует
/// уведомления в события Protocol. Запросы прав от харнеса (входящие JSON-RPC-запросы) уходят в канал событием
/// <c>approval</c>, решение человека — ответом с тем же id. Один экземпляр — одна сессия; освобождение убивает дерево
/// процесса и дописывает <c>processState</c>/<c>sessionEnd</c>.
/// </summary>
public sealed partial class CodexAdapter : IHarnessAdapter
{
    private readonly IProcessLauncher _launcher;
    private readonly string _clientVersion;
    private readonly SemaphoreSlim _stdinLock = new(1, 1);
    private Channel<SessionEvent>? _channel;
    private CodexSessionState? _state;
    private IHarnessProcess? _process;
    private Task? _pump;
    private int _disposed;
    private bool _failed;
    private long _requestId;

    /// <param name="launcher">Завод процессов (в тестах — фейковый со сценарием stdout).</param>
    /// <param name="clientVersion">Версия оболочки для <c>initialize.clientInfo</c> (только для журналов OpenAI); null — «0.0.0».</param>
    public CodexAdapter(IProcessLauncher launcher, string? clientVersion = null)
    {
        _launcher = launcher;
        _clientVersion = string.IsNullOrWhiteSpace(clientVersion) ? "0.0.0" : clientVersion;
    }

    public Capabilities Capabilities => CodexCapabilities.All;

    public async Task<HarnessRun> StartAsync(RunSpec spec, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_state is not null)
        {
            throw new InvalidOperationException("адаптер уже запущен: один экземпляр — одна сессия");
        }

        var channel = Channel.CreateUnbounded<SessionEvent>(new UnboundedChannelOptions { SingleReader = true });
        var state = new CodexSessionState(spec.SessionId, evt => channel.Writer.TryWrite(evt));
        var process = _launcher.Launch(new ProcessStart(spec.ExePath, CodexCommandLine.Build(spec.Arguments), spec.WorkingDirectory, spec.Environment));
        _channel = channel;
        _state = state;
        _process = process;
        var reader = new HarnessOutputReader(process, ct);
        state.Events.Next((seq, at) => new ProcessStateEvent(spec.SessionId, seq, at, ProcessState.Running, process.Pid));
        var mapping = new CodexMapping(state, frame => WriteFrameAsync(frame, CancellationToken.None), NextId, spec.WorkingDirectory);
        _pump = PumpAsync(mapping, reader, ct);

        // Рукопожатие — три кадра подряд, как в примере документации: сервер обрабатывает их по порядку. Init завершится
        // ответом thread/start (маппер знает id запроса): модель, права и id нити известны сразу, без хода — app-server
        // отвечает на thread/start немедленно, не как Claude Code. Промпт уходит следом — маппером, когда id нити на руках.
        if (spec.Prompt is not null || spec.PromptAttachments is { Count: > 0 })
        {
            CodexAttachments.Check(spec.PromptAttachments);
            mapping.FirstInput = new UserInput(spec.Prompt ?? string.Empty, spec.PromptAttachments);
        }

        var policy = CodexPermissionMode.ToCodex(spec.PermissionMode);
        await WriteFrameAsync(CodexFrames.Initialize(NextId(), _clientVersion), ct);
        await WriteFrameAsync(CodexFrames.Notification(CodexProtocol.Initialized), ct);
        state.ThreadRequestId = NextId();
        await WriteFrameAsync(
            spec.ResumeId is { } resumeId
                ? CodexFrames.ThreadResume(state.ThreadRequestId.Value, resumeId, spec, policy)
                : CodexFrames.ThreadStart(state.ThreadRequestId.Value, spec, policy),
            ct);
        return new HarnessRun(state.Init.Task, channel.Reader.ReadAllAsync(CancellationToken.None));
    }

    /// <inheritdoc />
    public void CheckAttachments(IReadOnlyList<Attachment>? attachments) => CodexAttachments.Check(attachments);

    public async Task SendMessageAsync(UserInput input, CancellationToken ct)
    {
        var state = await ReadyAsync(ct);
        CodexAttachments.Check(input.Attachments);
        await WriteFrameAsync(CodexFrames.TurnStart(NextId(), RequireThread(state), input), ct);
    }

    public async Task RespondApprovalAsync(string approvalId, ApprovalDecision decision, CancellationToken ct)
    {
        await ReadyAsync(ct);
        var approval = _state!.ApprovalResolved(approvalId)
            ?? throw new InvalidOperationException("апрув не найден или уже закрыт: " + approvalId);
        CodexApprovals.EmitResolved(_state, approval, decision);
        await WriteFrameAsync(CodexFrames.ApprovalResponse(approval.Id, decision), ct);
    }

    public async Task InterruptAsync(CancellationToken ct)
    {
        var state = await ReadyAsync(ct);
        state.InterruptRequested = true;
        await WriteFrameAsync(CodexFrames.TurnInterrupt(NextId(), RequireThread(state), state.TurnId ?? string.Empty), ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0 || _process is null)
        {
            return;
        }

        await _process.DisposeAsync();
        try
        {
            await _pump!;
        }
        catch (Exception)
        {
            // фоновые ошибки уже ушли событиями; освобождение не должно падать
        }
    }
}
