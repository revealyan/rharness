using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Поверхность <c>remote/*</c> для Presentation (R0.10b): view-model Remote control работает через интерфейс, тесты подставляют
/// фейк. Реализация — <see cref="RemoteApi"/> (фасад <see cref="SupervisorClient.Remote"/>); handshake по WebSocket делает
/// страница телефона сама, через эту поверхность токен проходит только как ответ <c>remote/status|enable</c> (для QR).
/// </summary>
public interface IRemoteApi
{
    /// <summary>Снимок: выключен — <c>enabled: false</c>; включён — url и токен, число подключений и они же списком, когда выключится сам.</summary>
    Task<RemoteStatusResult> StatusAsync(CancellationToken ct = default);

    /// <summary>Включить: новый токен; <paramref name="bindToLan"/> — все интерфейсы (иначе 127.0.0.1); TTL в минутах (null — 240, 0 — пока не выключат); <paramref name="allowStart"/> — телефону можно <c>session/start</c>.</summary>
    Task<RemoteEnableResult> EnableAsync(int? port = null, bool bindToLan = false, int? ttlMinutes = null, bool allowStart = false, CancellationToken ct = default);

    /// <summary>Выключить: слушатель снят, все подключения телефона закрыты.</summary>
    Task<EmptyResult> DisableAsync(CancellationToken ct = default);

    /// <summary><paramref name="clientId"/> — закрыть одно подключение (токен жив); без — всех и сменить токен.</summary>
    Task<EmptyResult> RevokeAsync(string? clientId = null, CancellationToken ct = default);
}
