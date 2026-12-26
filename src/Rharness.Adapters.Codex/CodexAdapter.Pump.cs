using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Фоновая часть адаптера: цикл чтения stdout app-server, запись кадров в stdin (под замком — сообщение и ответ
/// на апрув могут прийти одновременно) и завершение потока: <c>processState</c> с кодом выхода и хвостом stderr,
/// закрытие ожидающих апрувов, <c>sessionEnd</c>, закрытие канала событий.
/// </summary>
public sealed partial class CodexAdapter
{
    private async Task<CodexSessionState> ReadyAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_state is null)
        {
            throw new InvalidOperationException("харнес не запущен");
        }

        await _state.Init.Task.WaitAsync(ct);
        return _state;
    }

    private static string RequireThread(CodexSessionState state) =>
        state.ThreadId ?? throw new InvalidOperationException("нить Codex не создана");

    private long NextId() => Interlocked.Increment(ref _requestId);

    private async Task WriteFrameAsync(string frame, CancellationToken ct)
    {
        var stdin = _process!.Stdin;
        await _stdinLock.WaitAsync(ct);
        try
        {
            await stdin.WriteLineAsync(frame.AsMemory(), ct);
            await stdin.FlushAsync(ct);
        }
        finally
        {
            _stdinLock.Release();
        }
    }

    private async Task PumpAsync(CodexMapping mapping, HarnessOutputReader reader, CancellationToken ct)
    {
        try
        {
            await foreach (var message in reader.ReadAsync())
            {
                using (message)
                {
                    await CodexMessageMapper.MapAsync(mapping, message);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _failed = true;
            _state!.Events.Next((seq, at) => new ErrorEvent(_state.Events.SessionId, seq, at, "adapter", "адаптер: " + ex.Message, false));
        }
        finally
        {
            if (ct.IsCancellationRequested && Volatile.Read(ref _disposed) == 0)
            {
                await _process!.DisposeAsync();
            }

            Finish(mapping.State, reader, await ExitCodeAsync(_process!, reader));
        }
    }

    private static async Task<int> ExitCodeAsync(IHarnessProcess process, HarnessOutputReader reader)
    {
        var exitCode = await process.WaitForExitAsync(CancellationToken.None);
        // процесс умер — stderr закрыт, но помпа ещё могла не дочитать хвост; ребёнок, унаследовавший поток, не даёт EOF — не ждём дольше секунды
        await Task.WhenAny(reader.StderrEof, Task.Delay(TimeSpan.FromSeconds(1)));
        return exitCode;
    }

    private void Finish(CodexSessionState state, HarnessOutputReader reader, int exitCode)
    {
        var closed = Volatile.Read(ref _disposed) != 0;
        var tail = reader.StderrTail;
        state.Init.TrySetException(new HarnessStartException("Codex app-server завершился до ответа thread/start, код выхода " + exitCode, exitCode, tail));
        state.Events.Next((seq, at) => new ProcessStateEvent(
            state.Events.SessionId, seq, at, ProcessState.Exited, null, exitCode, closed ? "closed" : "exited", tail));
        CodexApprovals.CloseApprovals(state, ApprovalReason.Policy);
        var reason = _failed ? SessionEndReason.Error : closed ? SessionEndReason.Closed : SessionEndReason.ProcessExited;
        state.Events.Next((seq, at) => new SessionEndEvent(state.Events.SessionId, seq, at, reason));
        _channel?.Writer.TryComplete();
    }
}
