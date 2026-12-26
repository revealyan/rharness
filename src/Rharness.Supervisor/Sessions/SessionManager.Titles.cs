using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Фоновые микрозапросы модели для сессии (features 2.7, R0.5c): имя по первым репликам и саммари для переноса (7.3).
/// Реализация (<c>SessionTitler</c> в Host) знает, у какого аккаунта какой ключ и адрес; блок Sessions только просит.
/// Неудача — <c>null</c>: имя остаётся из промпта, перенос идёт с фрагментом переписки.
/// </summary>
public interface ISessionTitler
{
    /// <param name="accountId">Аккаунт сессии — у него берутся ключ, адрес провайдера и список моделей.</param>
    /// <param name="sessionModel">Модель сессии из init — запасная, если маленькую выбрать не из чего.</param>
    /// <param name="transcript">Выжимка переписки («Человек: … / Ассистент: …»).</param>
    Task<string?> SuggestTitleAsync(string accountId, string? sessionModel, string transcript, CancellationToken ct);

    /// <summary>Саммари сессии для новой: цель, что сделано, что дальше, ключевые файлы.</summary>
    Task<string?> SummarizeAsync(string accountId, string? sessionModel, string transcript, CancellationToken ct);
}

/// <summary>Имя от модели (features 2.7, ответ владельца 4): насос просит после первого хода и, если имя всё ещё из промпта, после третьей реплики.</summary>
public sealed partial class SessionManager
{
    /// <summary>Сколько обменов переписки видит модель, придумывая имя.</summary>
    public const int TitleTurns = 3;

    /// <summary>Пора спросить модель — насос зовёт после <c>turnEnd</c> и после реплики человека; двойной вызов безвреден.</summary>
    public Task TitleDueAsync(ManagedSession session) => RequestTitleAsync(session);

    /// <summary>
    /// Микрозапрос имени: пока человек не переименовал и модель ещё не отвечала (≤ <see cref="ManagedSession.MaxTitleAttempts"/>
    /// попыток — параллельных не бывает). Ответ — имя в память и в базу (флаг ручного не трогаем) и уведомление
    /// <c>session/renamed</c> с <c>source: ai</c>. Ошибка, сеть, пустой ответ, ручное имя тем временем — молча.
    /// </summary>
    private async Task RequestTitleAsync(ManagedSession session)
    {
        if (titler is null || !session.TryBeginTitleAttempt() || session.Transcript.Render(TitleTurns) is not { } transcript)
        {
            return;
        }

        try
        {
            var title = await titler.SuggestTitleAsync(session.AccountId, session.Model, transcript, CancellationToken.None).ConfigureAwait(false);
            title = title is null ? null : SessionTitles.FromAi(title);
            if (title is null || !session.AcceptAiTitle(title))
            {
                return;
            }

            store.SetTitle(session.SessionId, title);
            await outbound.NotifySessionRenamedAsync(new SessionRenamedNotification(session.SessionId, title, SessionTitleSource.Ai), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // имя от модели — украшение: таймаут, сеть, канал сломан — промолчали, осталось из промпта
        }
    }
}
