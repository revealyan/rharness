using System.Threading.Channels;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// Нативный адаптер Claude Code (АДР-001, задача 4): запускает CLI в машинном режиме stream-json, читает stdout
/// в фоновом цикле (см. ClaudeAdapter.Pump.cs) и нормализует в события Protocol, ответы (сообщение, решение
/// по апруву, interrupt) пишет в stdin. Один экземпляр — одна сессия; освобождение убивает дерево процесса
/// и дописывает <c>processState</c>/<c>sessionEnd</c>.
/// </summary>
public sealed partial class ClaudeAdapter : IHarnessAdapter
{
    /// <summary>Что увидит модель, если человек отказал (docs/protocol.md, раздел 8: deny → behavior "deny").</summary>
    private const string DenyMessage = "Отказано пользователем";

    private readonly IProcessLauncher _launcher;
    private readonly bool _partialMessages;
    private readonly SemaphoreSlim _stdinLock = new(1, 1);
    private Channel<SessionEvent>? _channel;
    private ClaudeSessionState? _state;
    private IHarnessProcess? _process;
    private Task? _pump;
    private int _disposed;
    private bool _failed;

    /// <param name="launcher">Завод процессов (в тестах — фейковый со сценарием stdout).</param>
    /// <param name="streamPartialMessages">Добавить <c>--include-partial-messages</c>: текст и размышление дельтами.</param>
    public ClaudeAdapter(IProcessLauncher launcher, bool streamPartialMessages = true)
    {
        _launcher = launcher;
        _partialMessages = streamPartialMessages;
    }

    public Capabilities Capabilities => ClaudeCapabilities.All;

    public async Task<HarnessRun> StartAsync(RunSpec spec, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_state is not null)
        {
            throw new InvalidOperationException("адаптер уже запущен: один экземпляр — одна сессия");
        }

        if (spec.ResumeId is not null)
        {
            throw new NotSupportedException("resume в сборке 1 не поддерживается");
        }

        var channel = Channel.CreateUnbounded<SessionEvent>(new UnboundedChannelOptions { SingleReader = true });
        var state = new ClaudeSessionState(spec.SessionId, evt => channel.Writer.TryWrite(evt));
        var arguments = ClaudeCommandLine.Build(spec.Arguments, spec, _partialMessages);
        var process = _launcher.Launch(new ProcessStart(spec.ExePath, arguments, spec.WorkingDirectory, spec.Environment));
        _channel = channel;
        _state = state;
        _process = process;
        var reader = new HarnessOutputReader(process, ct);
        state.Events.Next((seq, at) => new ProcessStateEvent(spec.SessionId, seq, at, ProcessState.Running, process.Pid));
        var mapping = new ClaudeMapping(state, frame => WriteFrameAsync(frame, CancellationToken.None), spec.WorkingDirectory);
        _pump = PumpAsync(mapping, reader, ct);

        // Claude Code присылает system/init только когда начинается ход — то есть когда придёт первое сообщение
        // (проверено живьём: с открытым пустым stdin CLI молчит). Поэтому промпт уходит сразу, как в Agent SDK,
        // а HarnessRun.Init завершается уже после него.
        if (spec.Prompt is { } prompt)
        {
            await WriteFrameAsync(ClaudeFrames.UserMessage(prompt), ct);
        }

        return new HarnessRun(state.Init.Task, channel.Reader.ReadAllAsync(CancellationToken.None));
    }

    public async Task SendMessageAsync(string text, CancellationToken ct)
    {
        await ReadyAsync(ct);
        await WriteFrameAsync(ClaudeFrames.UserMessage(text), ct);
    }

    public async Task RespondApprovalAsync(string approvalId, ApprovalDecision decision, CancellationToken ct)
    {
        await ReadyAsync(ct);
        var approval = _state!.ApprovalResolved(approvalId)
            ?? throw new InvalidOperationException("апрув не найден или уже закрыт: " + approvalId);
        ClaudeControlMapper.EmitResolved(_state, approvalId, approval, decision);
        await WriteFrameAsync(ClaudeFrames.ControlResponse(approvalId, decision, approval.Input, DenyMessage), ct);
    }

    public async Task InterruptAsync(CancellationToken ct)
    {
        await ReadyAsync(ct);
        _state!.InterruptRequested = true;
        await WriteFrameAsync(ClaudeFrames.InterruptRequest(ClaudeProtocol.RequestIdPrefix + Guid.NewGuid().ToString("N")), ct);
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
