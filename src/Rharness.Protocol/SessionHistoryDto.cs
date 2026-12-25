namespace Rharness.Protocol;

/// <summary>
/// <c>params</c> запроса <c>session/history</c> (R0.5): события сессии из нашего хранилища — источник правды о
/// транскрипте (развилка 4 закрыта). Страницами по 500, начиная с <see cref="AfterSeq"/> + 1.
/// </summary>
/// <param name="SessionId">Сессия — живая или закрытая (переживает перезапуск супервизора).</param>
/// <param name="AfterSeq">Вернуть события с <c>seq</c> больше этого; null — с начала.</param>
public sealed record SessionHistoryParams(string SessionId, long? AfterSeq = null);

/// <summary>
/// <c>result</c> запроса <c>session/history</c>: одна страница событий в порядке <c>seq</c> — те же конверты, что идут
/// уведомлением <c>session/event</c>, оболочка строит транскрипт тем же кодом.
/// </summary>
/// <param name="Events">События страницы по возрастанию <c>seq</c>; пусто — дальше истории нет.</param>
/// <param name="NextAfterSeq">Есть ещё: передать в <c>afterSeq</c> следующего запроса; null — это последняя страница.</param>
public sealed record SessionHistoryResult(SessionEvent[] Events, long? NextAfterSeq);

/// <summary><c>params</c> запроса <c>session/rename</c> (features 2.7): ручное имя сессии хранится у нас.</summary>
/// <param name="Title">Новое имя; непустое, обрезается до 200 символов (как <c>/rename</c> Claude Code).</param>
public sealed record SessionRenameParams(string SessionId, string Title);
