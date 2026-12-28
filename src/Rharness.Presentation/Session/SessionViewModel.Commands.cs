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
    /// <summary>Локальные реплики, отправленные и ждущие эха <c>userMessage</c> из канала (R0.3b, дедуп — SessionViewModel.History).</summary>
    private readonly Queue<UserMessageItem> _pendingUser = new();

    /// <summary>Отправить: черновику — <c>session/start</c> с промптом и вложениями (спека из чипов); в режиме возобновления —
    /// то же с <c>resumeSessionId</c>; живой — <c>sendMessage</c>. Ход уже идёт — реплика встаёт в очередь супервизора
    /// (<see cref="UserMessageItem.IsQueued"/>, features 1.19): уйдёт харнесу после <c>turnEnd</c>, Esc вернёт.</summary>
    public async Task SendAsync()
    {
        var text = Composer.Text.Trim();
        var attachments = Composer.TakeAttachments();
        if (text.Length == 0 && attachments is null)
        {
            return;
        }

        if (Title is null || _titleIsFallback)
        {
            Title = FirstLine(text.Length > 0 ? text : FirstLine(string.Join(", ", attachments!.Select(a => a.Name))));
            _titleIsFallback = false;
            TitleChanged?.Invoke(this);
        }

        RememberAttachments(attachments); // до реплики: эскизы резолвят байты по имени при создании UserMessageItem (находка теста R0.4b)
        var message = NewUserMessage(text, DateTime.UtcNow, AttachmentInfo.FromAll(attachments), IsRunning);
        _pendingUser.Enqueue(message);
        if (!IsRunning)
        {
            Panels.Changes.BeginTurn();
        }

        Add(message);
        _turnEnded = NewTurnSignal();
        IsRunning = true;
        State = SessionState.Running;
        Composer.Error = null;
        try
        {
            if (IsDraft || IsResuming)
            {
                await StartAsync(text, attachments).ConfigureAwait(false);
            }
            else
            {
                await _client.Sessions.SendMessageAsync(SessionId!, text, attachments).ConfigureAwait(false);
            }

            _dispatcher.Post(() =>
            {
                Composer.Text = string.Empty;
                Composer.ClearAttachments();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => FailSend(message, text, attachments, e));
        }
    }

    private void FailSend(UserMessageItem message, string text, IReadOnlyList<Attachment>? attachments, Exception error)
    {
        if (_pendingUser.TryPeek(out var head) && ReferenceEquals(head, message))
        {
            _pendingUser.Dequeue(); // эха не будет — канал не принял
        }
        else
        {
            var rest = _pendingUser.Where(item => !ReferenceEquals(item, message)).ToArray();
            _pendingUser.Clear();
            foreach (var item in rest)
            {
                _pendingUser.Enqueue(item);
            }
        }

        Transcript.Remove(message);
        Composer.Text = text; // ввод не теряется (поле до успеха не очищалось — там и был этот текст)
        if (attachments is { Count: > 0 })
        {
            Composer.Restore(attachments.Select(attachment => new AttachmentItemViewModel(attachment)));
        }

        Composer.Error = DescribeSendError(error);
        if (_pendingUser.Count == 0)
        {
            IsRunning = false;
            if (State != SessionState.Exited)
            {
                State = SessionState.Idle;
            }
        }
    }

    private async Task StartAsync(string? prompt, IReadOnlyList<Attachment>? attachments = null)
    {
        var spec = Composer.BuildSpec(prompt, attachments) with { ResumeSessionId = IsResuming ? _resumeId : null };
        var start = await _client.Sessions.StartAsync(spec).ConfigureAwait(false);
        _dispatcher.Post(() => ApplyStarted(start, spec));
    }

    /// <summary>Init-сообщение харнеса применено: id, модель, права, capabilities; чипы закреплены; продолжение закрыто.</summary>
    private void ApplyStarted(SessionStartResult start, SessionStartParams spec)
    {
        ParentId = spec.ResumeSessionId ?? ParentId; // продолжение — дочка продолженной сессии (дерево сайдбара, R0.3)
        _resumeId = null;
        IsResuming = false;
        ResetSeq();
        Harness = spec.Harness;
        AccountId = spec.AccountId ?? string.Empty; // без чипа «Аккаунт» супервизор взял базу — имя придёт с session/list
        ProjectPath = spec.ProjectPath;
        Model = start.Model;
        PermissionMode = start.PermissionMode;
        Capabilities = start.Capabilities;
        Composer.ApplyStart(start);
        Composer.Lock();
        SessionId = start.SessionId;
        Status.AttachAccount(AccountId, _client); // лимиты аккаунта — в статус-бар (R0.4)
        IdentityChanged?.Invoke(this);
    }

    /// <summary>
    /// Сессия из <c>session/list</c>: id, спека и имя известны; состояние — из списка (закрытая сразу <c>exited</c>);
    /// транскрипт подгружает <see cref="LoadHistoryAsync"/>. Имени нет — заглушка по времени создания, заменится
    /// первым сообщением или <c>session/rename</c>.
    /// </summary>
    internal void Attach(
        string sessionId,
        string harness,
        string accountId,
        string projectPath,
        string? model,
        DateTime createdAt,
        string? title = null,
        string? parentId = null,
        SessionEndReason? endReason = null,
        SessionState state = SessionState.Idle)
    {
        Harness = harness;
        AccountId = accountId;
        ProjectPath = projectPath;
        Model = model;
        Title = title ?? FallbackTitle(createdAt);
        _titleIsFallback = title is null;
        ParentId = parentId;
        EndReason = endReason;
        Composer.Harness.SetOptions([new ChipOption<string>(harness, HarnessNames.Title(harness))], harness);
        Composer.Account.SetOptions([new ChipOption<string>(accountId, accountId)], accountId);
        Composer.Project.Value = projectPath;
        Composer.Model.Value = model ?? string.Empty;
        Composer.Lock();
        SessionId = sessionId;
        State = state;
        HasEnded = state == SessionState.Exited;
        Status.AttachAccount(AccountId, _client); // лимиты аккаунта — в статус-бар (R0.4)
    }

    private static string FirstLine(string text)
    {
        var line = text.Split('\n')[0].Trim();
        return line.Length <= 60 ? line : line[..60] + "…";
    }
}
