namespace Rharness.Protocol;

/// <summary>
/// <c>params</c> запроса <c>session/handoff</c> (features 7.3, R0.5c): «перенос» сессии — новая сессия в том же
/// проекте с саммари предыдущей вместо контекста (развилка 4 закрыта: наша база — источник правды, перевод из харнеса
/// в харнес — через саммари + общий рабочий каталог, не байт-в-байт).
/// </summary>
/// <param name="SessionId">Что переносим: живая (саммари делает сам харнес одним ходом) или закрытая (саммари — микрозапросом
/// по истории из нашей базы).</param>
/// <param name="TargetHarness">Харнес новой сессии; null — тот же, что у старой. Иной харнес → -32014 <c>{feature: "handoff:&lt;harness&gt;"}</c>
/// до R0.11 (Codex).</param>
public sealed record SessionHandoffParams(string SessionId, string? TargetHarness = null);

/// <summary>Откуда взялось текущее имя сессии в уведомлении <c>session/renamed</c>.</summary>
public enum SessionTitleSource
{
    /// <summary>Супервизор придумал имя фоновым микрозапросом к провайдеру аккаунта (features 2.7, R0.5c).</summary>
    Ai,

    /// <summary>Человек переименовал (<c>session/rename</c>) — уведомление приходит и тому, кто звал метод.</summary>
    Manual,
}

/// <summary>
/// Уведомление <c>session/renamed</c> (R0.5c, features 2.7): имя сессии поменял супервизор — фоновый микрозапрос после
/// первого хода (<see cref="SessionTitleSource.Ai"/>) или <c>session/rename</c> (<see cref="SessionTitleSource.Manual"/>;
/// второй клиент, remote control). Не событие <c>session/event</c>: вне транскрипта, без <c>seq</c>. Ручное имя
/// автоматическое не перезаписывает — <c>ai</c> приходит только пока имени не касались.
/// </summary>
public sealed record SessionRenamedNotification(string SessionId, string Title, SessionTitleSource Source);
