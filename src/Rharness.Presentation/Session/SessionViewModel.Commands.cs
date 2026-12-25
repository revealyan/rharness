using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Отправка. До первого await работаем в потоке вызывающего (UI), после — только через <see cref="IUiDispatcher"/>.
/// Сообщение человека попадает в транскрипт сразу; если канал не принял — снимается, текст возвращается в композер,
/// ошибка — строкой под полем. Ожидаемые ошибки супервизора текстом, неожидаемые — тоже текстом (команда не рвёт приложение).
/// Прерывание, правка на лету, перезапуск, закрытие — в SessionViewModel.Control.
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

        if (Title is null || _titleIsFallback)
        {
            Title = FirstLine(text);
            _titleIsFallback = false;
            TitleChanged?.Invoke(this);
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
        AccountId = spec.AccountId ?? string.Empty; // без чипа «Аккаунт» супервизор взял базу — имя придёт с session/list
        ProjectPath = spec.ProjectPath;
        Model = start.Model;
        PermissionMode = start.PermissionMode;
        Capabilities = start.Capabilities;
        Composer.ApplyStart(start);
        Composer.Lock();
        SessionId = start.SessionId;
        IdentityChanged?.Invoke(this);
    }

    /// <summary>
    /// Сессия из <c>session/list</c>, открытая без истории: id и спека известны, транскрипт пишется с этого момента.
    /// Имени у супервизора нет (в протоколе поля нет) — заглушка по времени создания, заменится первым сообщением.
    /// </summary>
    internal void Attach(string sessionId, string harness, string accountId, string projectPath, string? model, DateTime createdAt)
    {
        Harness = harness;
        AccountId = accountId;
        ProjectPath = projectPath;
        Model = model;
        Title = FallbackTitle(createdAt);
        _titleIsFallback = true;
        Composer.Harness.SetOptions([new ChipOption<string>(harness, harness)], harness);
        Composer.Account.SetOptions([new ChipOption<string>(accountId, accountId)], accountId);
        Composer.Project.Value = projectPath;
        Composer.Model.Value = model ?? string.Empty;
        Composer.Lock();
        SessionId = sessionId;
    }

    private static string FirstLine(string text)
    {
        var line = text.Split('\n')[0].Trim();
        return line.Length <= 60 ? line : line[..60] + "…";
    }
}
