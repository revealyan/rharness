using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>remote/*</c> (R0.10a, раздел 15 протокола): Remote control — прямой доступ с телефона по LAN / Tailscale.
/// Оболочка только включает, смотрит и выключает: страница телефона ходит в супервизор по WebSocket сама (handshake с токеном),
/// через этот фасад токен не проходит. Супервизор без блока Remote (capability <c>remote.control</c> нет в <c>initialize</c>)
/// отвечает NOT_SUPPORTED — клиент пробрасывает <see cref="RpcException"/>.
/// </summary>
public sealed class RemoteApi(RpcConnection connection) : IRemoteApi
{
    /// <summary>Снимок: выключен — только <c>enabled: false</c>; включён — url и токен для QR, число подключений, когда выключится сам.</summary>
    public Task<RemoteStatusResult> StatusAsync(CancellationToken ct = default) =>
        connection.CallAsync<RemoteStatusResult>(Methods.RemoteStatus, ct);

    /// <summary>
    /// Включить: новый токен, сервер на <paramref name="port"/> (null — свободный выберет ОС; при повторном включении без порта
    /// прежний сохраняется — закладка телефона остаётся верной). <paramref name="bindToLan"/> — слушать все интерфейсы (иначе
    /// только 127.0.0.1 — для пробы на этой машине); <paramref name="ttlMinutes"/> 1–10080 (null — 240, 0 — пока не выключат);
    /// <paramref name="allowStart"/> — разрешить телефону <c>session/start</c>. Порт занят → -32602 <c>port: inUse</c>.
    /// </summary>
    public Task<RemoteEnableResult> EnableAsync(
        int? port = null,
        bool bindToLan = false,
        int? ttlMinutes = null,
        bool allowStart = false,
        CancellationToken ct = default) =>
        connection.CallAsync<RemoteEnableResult>(Methods.RemoteEnable, new RemoteEnableParams(port, bindToLan, ttlMinutes, allowStart).ToJson(), ct);

    /// <summary>Выключить: слушатель снят, все подключения телефона закрыты.</summary>
    public Task<EmptyResult> DisableAsync(CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.RemoteDisable, ct);

    /// <summary>
    /// <paramref name="clientId"/> — закрыть одно подключение (из <c>connectedClients</c>; токен жив); без — всех и сменить токен
    /// (настройки и порт прежние, старый QR гаснет). Незнакомый id → -32602 <c>clientId: notFound</c>; выключен — <c>{}</c>.
    /// </summary>
    public Task<EmptyResult> RevokeAsync(string? clientId = null, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.RemoteRevoke, new RemoteRevokeParams(clientId).ToJson(), ct);
}
