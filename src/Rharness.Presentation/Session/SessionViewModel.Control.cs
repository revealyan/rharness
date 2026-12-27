using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Прерывание, правка на лету, перезапуск и закрытие — после await меняют состояние только через <see cref="IUiDispatcher"/>.</summary>
public sealed partial class SessionViewModel
{
    /// <summary>Прервать ход: эффект — <c>turnEnd</c> со <c>stopReason: interrupted</c>.</summary>
    public async Task InterruptAsync()
    {
        Composer.Error = null;
        try
        {
            await _client.Sessions.InterruptAsync(SessionId!).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Composer.Error = ErrorText.Describe(e));
        }
    }

    /// <summary>Правка на лету: прервать, дождаться конца хода (до 10 с), отправить новый текст.</summary>
    public async Task EditOnTheFlyAsync()
    {
        await InterruptAsync().ConfigureAwait(false);
        try
        {
            await _turnEnded.Task.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // ход не закончился — отправляем всё равно; SESSION_BUSY будет показан как ошибка отправки
        }

        await SendAsync().ConfigureAwait(false);
    }

    /// <summary>Перезапуск: закрыть старую (если жива), стартовать новую с той же спекой и чистым контекстом.</summary>
    public async Task RestartAsync()
    {
        var spec = Composer.BuildSpec(null);
        Composer.Error = null;
        try
        {
            if (SessionId is { } old && Panels.Process.IsRunning != false)
            {
                try
                {
                    await _client.Sessions.CloseAsync(old).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // уже мертва — стартуем новую
                }
            }

            var start = await _client.Sessions.StartAsync(spec).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Reset();
                ApplyStarted(start, spec);
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Composer.Error = ErrorText.Describe(e));
        }
    }

    /// <summary>Чистый контекст: транскрипт, шаги, апрувы, панели и usage — заново; нумерация событий новой сессии с начала.</summary>
    private void Reset()
    {
        Transcript.Clear();
        _steps.Clear();
        _approvals.Clear();
        _attachmentData.Clear();
        _pendingUser.Clear();
        Panels.Reset();
        Usage.Reset();
        ResetSeq();
        HasEnded = false;
        IsRunning = false;
        State = SessionState.Idle;
    }

    /// <summary>
    /// Закрыть: живую — <c>session/close</c> (процесс и sessionEnd придут событиями), черновик — локально; прошлую
    /// сессию, которой супервизор уже не знает (перезапуск), — тоже локально (SESSION_NOT_FOUND). Строка сайдбара
    /// закрытой сессии остаётся («закрыта»), убрать её из списка — архив (features 2.12, R0.3).
    /// </summary>
    public async Task CloseAsync()
    {
        if (SessionId is not { } id)
        {
            Discarded?.Invoke(this);
            return;
        }

        try
        {
            await _client.Sessions.CloseAsync(id).ConfigureAwait(false);
        }
        catch (RpcException e) when (e.Is(RpcErrorCode.SessionNotFound))
        {
            _dispatcher.Post(() => Discarded?.Invoke(this));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Composer.Error = ErrorText.Describe(e));
        }
    }
}
