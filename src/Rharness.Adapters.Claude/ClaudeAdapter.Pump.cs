using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// Фоновая часть адаптера: цикл чтения stdout харнеса, запись кадров в stdin (под замком — сообщение и ответ
/// на апрув могут прийти одновременно) и завершение потока: <c>processState</c> с кодом выхода и хвостом stderr,
/// закрытие ожидающих апрувов, <c>sessionEnd</c>, закрытие канала событий.
/// </summary>
public sealed partial class ClaudeAdapter
{
    private async Task<ClaudeSessionState> ReadyAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_state is null)
        {
            throw new InvalidOperationException("харнес не запущен");
        }

        await _state.Init.Task.WaitAsync(ct);
        return _state;
    }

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

    private async Task PumpAsync(ClaudeMapping mapping, HarnessOutputReader reader, CancellationToken ct)
    {
        try
        {
            await foreach (var message in reader.ReadAsync())
            {
                using (message)
                {
                    await ClaudeMessageMapper.MapAsync(mapping, message);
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

            Finish(mapping, reader, await ExitCodeAsync(_process!, reader));
        }
    }

    private static async Task<int> ExitCodeAsync(IHarnessProcess process, HarnessOutputReader reader)
    {
        var exitCode = await process.WaitForExitAsync(CancellationToken.None);
        // процесс умер — stderr закрыт, но помпа ещё могла не дочитать хвост; ребёнок, унаследовавший поток, не даёт EOF — не ждём дольше секунды
        await Task.WhenAny(reader.StderrEof, Task.Delay(TimeSpan.FromSeconds(1)));
        return exitCode;
    }

    private void Finish(ClaudeMapping mapping, HarnessOutputReader reader, int exitCode)
    {
        var closed = Volatile.Read(ref _disposed) != 0;
        var state = mapping.State;
        var tail = reader.StderrTail;
        state.Init.TrySetException(new HarnessStartException("Claude Code завершился до init, код выхода " + exitCode, exitCode, tail));
        state.Events.Next((seq, at) => new ProcessStateEvent(
            state.Events.SessionId, seq, at, ProcessState.Exited, null, exitCode, closed ? "closed" : "exited", tail));
        ClaudeControlMapper.CloseApprovals(state, ApprovalReason.Policy);
        var reason = _failed ? SessionEndReason.Error : closed ? SessionEndReason.Closed : SessionEndReason.ProcessExited;
        state.Events.Next((seq, at) => new SessionEndEvent(state.Events.SessionId, seq, at, reason));
        _channel?.Writer.TryComplete();
    }
}
