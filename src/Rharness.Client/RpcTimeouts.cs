namespace Rharness.Client;

/// <summary>
/// Сколько клиент ждёт ответа на запрос (раздел 1 протокола: порядок ответов не гарантирован, каждый запрос ждёт свой).
/// Молчание дольше положенного означает зависание, а не «ещё работает»: долгие операции (установка) отвечают
/// прогрессом уведомлениями, а для остального у супервизора свои лимиты (handshake харнеса — 20 с).
/// </summary>
public static class RpcTimeouts
{
    /// <summary>Все обычные методы: списки, detect, validate, session/start (супервизор сам отвечает HANDSHAKE_TIMEOUT за 20 с).</summary>
    public static readonly TimeSpan Default = TimeSpan.FromSeconds(30);

    /// <summary>Долгие методы: <c>harnesses/install</c> — загрузка сотен мегабайт на медленной сети; прогресс идёт уведомлениями.</summary>
    public static readonly TimeSpan Long = TimeSpan.FromMinutes(30);
}
