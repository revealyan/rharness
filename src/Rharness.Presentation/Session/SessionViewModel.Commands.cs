using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Команды сессии. До первого await работаем в потоке вызывающего (UI), после — только через <see cref="IUiDispatcher"/>.
/// Сообщение человека попадает в транскрипт сразу; если канал не принял — снимается, текст возвращается в композер,
/// ошибка — строкой под полем. Ожидаемые ошибки супервизора текстом, неожиданные — тоже текстом (команда не рвёт приложение).
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>Отправить: черновику — <c>session/start</c> с промптом (спека из чипов), живой — <c>sendMessage</c>.</summary>
    public async Task SendAsync()
    {
        var text = Composer.Text.Trim();
        if (text.Length == 0)
        {
            return;
        }

        if (Title is null)
        {
            Title = FirstLine(text);
        }

        var message = new UserMessageItem(text, DateTime.UtcNow);
        Cards.Changes.BeginTurn();
        Add(message);
        _turnEnded = NewTurnSignal();
        IsRunning = true;
        State = SessionState.Running;
        Composer.Error = null;
        try
        {
            if (IsDraft)
            {
                await StartAsync(text).ConfigureAwait(false);
            }
            else
            {
                await _client.Sessions.SendMessageAsync(SessionId!, text).ConfigureAwait(false);
            }

            _dispatcher.Post(() => Composer.Text = string.Empty);
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => FailSend(message, text, e));
        }
    }

    private void FailSend(UserMessageItem message, string text, Exception error)
    {
        Transcript.Remove(message);
        Composer.Text = text; // ввод не теряется
        Composer.Error = ErrorText.Describe(error);
        IsRunning = false;
        if (State != SessionState.Exited)
        {
            State = SessionState.Idle;
        }
    }

    private async Task StartAsync(string? prompt)
    {
        var spec = Composer.BuildSpec(prompt);
        var start = await _client.Sessions.StartAsync(spec).ConfigureAwait(false);
        _dispatcher.Post(() => ApplyStarted(start, spec));
    }

    /// <summary>Init-сообщение харнеса применено: id, модель, права, capabilities; чипы закреплены.</summary>
    private void ApplyStarted(SessionStartResult start, SessionStartParams spec)
    {
        Harness = spec.Harness;
        AccountId = spec.AccountId;
        ProjectPath = spec.ProjectPath;
        Model = start.Model;
        PermissionMode = start.PermissionMode;
        Capabilities = start.Capabilities;
        Composer.ApplyStart(start);
        Composer.Lock();
        SessionId = start.SessionId;
        IdentityChanged?.Invoke(this);
    }

    /// <summary>Сессия из <c>session/list</c>, открытая без истории: id и спека известны, транскрипт пишется с этого момента.</summary>
    internal void Attach(string sessionId, string harness, string accountId, string projectPath, string? model)
    {
        Harness = harness;
        AccountId = accountId;
        ProjectPath = projectPath;
        Model = model;
        Composer.Harness.SetOptions([new ChipOption<string>(harness, harness)], harness);
        Composer.Account.SetOptions([new ChipOption<string>(accountId, accountId)], accountId);
        Composer.Project.Value = projectPath;
        Composer.Model.Value = model ?? string.Empty;
        Composer.Lock();
        SessionId = sessionId;
    }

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
            if (SessionId is { } old && Cards.Process.IsRunning != false)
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

    private void Reset()
    {
        Transcript.Clear();
        _steps.Clear();
        _approvals.Clear();
        Cards.Changes.BeginTurn();
        Cards.Process.Reset();
        Usage.Reset();
        HasEnded = false;
        IsRunning = false;
        State = SessionState.Idle;
    }

    /// <summary>Закрыть: живую — <c>session/close</c> (процесс и sessionEnd придут событиями), черновик — локально.</summary>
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
        catch (Exception e)
        {
            _dispatcher.Post(() => Composer.Error = ErrorText.Describe(e));
        }
    }

    private static string FirstLine(string text)
    {
        var line = text.Split('\n')[0].Trim();
        return line.Length <= 60 ? line : line[..60] + "…";
    }
}
