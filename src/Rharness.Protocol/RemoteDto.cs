namespace Rharness.Protocol;

/// <summary>Транспорт Remote control (ответ 13): <see cref="Lan"/> — прямой режим по LAN / Tailscale-IP; relay через наш сервер — позже.</summary>
public enum RemoteTransport { Lan }

/// <summary>Какой это адрес машины: в локальной сети или Tailscale (100.64.0.0/10) — для подписи в оболочке.</summary>
public enum RemoteAddressKind { Lan, Tailscale }

/// <summary><c>params</c> запроса <c>remote/enable</c>: включить прямой доступ (R0.10a, docs/protocol.md раздел 15).</summary>
/// <param name="Port">Порт; null — свободный порт выбирает ОС.</param>
/// <param name="BindToLan">true — слушать все интерфейсы (LAN, Tailscale); иначе только 127.0.0.1.</param>
/// <param name="TtlMinutes">Сколько минут держать доступ (1–10080); null — 240; 0 — пока не выключат.</param>
/// <param name="AllowStart">Разрешить удалённому клиенту <c>session/start</c> (иначе — только чтение, чат, апрувы).</param>
public sealed record RemoteEnableParams(int? Port = null, bool BindToLan = false, int? TtlMinutes = null, bool AllowStart = false);

/// <summary>Один адрес машины, по которому доступен remote control.</summary>
/// <param name="Ip">IPv4.</param>
/// <param name="Kind"><see cref="RemoteAddressKind"/>.</param>
/// <param name="Url">Готовый адрес со страницей: <c>http://ip:port/#token</c> — для QR.</param>
public sealed record RemoteAddress(string Ip, RemoteAddressKind Kind, string Url);

/// <summary><c>result</c> запроса <c>remote/enable</c>.</summary>
/// <param name="Url">Основной адрес со страницей: <c>http://ip:port/#token</c>; без bindToLan — <c>127.0.0.1</c>.</param>
/// <param name="Token">Секрет доступа — тот же, что в <c>url</c> после <c>#</c>; для QR.</param>
/// <param name="ExpiresAt">Когда доступ выключится сам; null — без TTL.</param>
/// <param name="Port">Порт (фактический, если выбирала ОС).</param>
/// <param name="BindAddress">На чём слушает: <c>127.0.0.1</c> или <c>0.0.0.0</c>.</param>
/// <param name="AllowStart">Разрешён ли удалённый <c>session/start</c>.</param>
/// <param name="Addresses">Все адреса машины (LAN, Tailscale) с готовыми url — оболочка даёт выбрать.</param>
public sealed record RemoteEnableResult(
    string Url,
    string Token,
    DateTime? ExpiresAt,
    int Port,
    string BindAddress,
    bool AllowStart,
    RemoteAddress[] Addresses);

/// <summary>Одно подключение телефона в <c>remote/status</c> (R0.10b): id — для <c>remote/revoke</c>, имя из handshake («rharness-web»), когда подключился.</summary>
public sealed record RemoteClientInfo(string ClientId, string Name, DateTime ConnectedAt);

/// <summary><c>result</c> запроса <c>remote/status</c>: выключен — только <c>enabled: false</c> и ноль клиентов.</summary>
/// <param name="Clients">Подключённые телефоны списком — для «Отозвать» по id (R0.10b); null/пусто — никого, старый супервизор поля не шлёт.</param>
public sealed record RemoteStatusResult(
    bool Enabled,
    RemoteTransport? Transport = null,
    string? Url = null,
    string? Token = null,
    int ConnectedClients = 0,
    int? Port = null,
    string? BindAddress = null,
    DateTime? ExpiresAt = null,
    bool AllowStart = false,
    RemoteAddress[]? Addresses = null,
    IReadOnlyList<RemoteClientInfo>? Clients = null);

/// <summary><c>params</c> запроса <c>remote/revoke</c>: с <paramref name="ClientId"/> — отключить одного клиента (токен остаётся); без — всех и сменить токен.</summary>
public sealed record RemoteRevokeParams(string? ClientId = null);

/// <summary><c>params</c> первого сообщения WebSocket-соединения <c>remote/handshake</c>.</summary>
/// <param name="Token">Секрет из <c>remote/enable</c>.</param>
/// <param name="ClientInfo">Имя и версия клиента (для лога), как в <c>initialize</c>.</param>
public sealed record RemoteHandshakeParams(string Token, ClientInfo ClientInfo);

/// <summary><c>result</c> <c>remote/handshake</c>: соединение принято.</summary>
/// <param name="ClientId">Id этого подключения — для <c>remote/revoke</c>.</param>
/// <param name="ProtocolVersion">Та же рамка JSON-RPC, что и у оболочки.</param>
/// <param name="SupervisorVersion">Семвер супервизора.</param>
/// <param name="AllowStart">Разрешён ли этому подключению <c>session/start</c> — страница решает, показывать ли кнопку старта.</param>
public sealed record RemoteHandshakeResult(string ClientId, string ProtocolVersion, string SupervisorVersion, bool AllowStart);

/// <summary><c>result</c> метода <c>ping</c> удалённого роутера: страница проверяет связь и показывает задержку.</summary>
public sealed record RemotePingResult(DateTime ServerTime);
