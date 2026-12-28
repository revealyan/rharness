using System.Net;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Remote;

/// <summary>Одно включение remote (раздел 15): сервер, токен, настройки, момент автовыключения. <see cref="Url"/> — для QR.</summary>
public sealed record RemoteSession(
    RemoteServer Server,
    RemoteEnableParams Parameters,
    string Token,
    int Port,
    string BindAddress,
    DateTime? ExpiresAt,
    RemoteAddress[] Addresses)
{
    public string Url => Parameters.BindToLan && Addresses is [{ } first, ..]
        ? first.Url
        : RemoteAddresses.Url(IPAddress.Loopback, Port, Token);

    public RemoteEnableResult ToResult() => new(Url, Token, ExpiresAt, Port, BindAddress, Parameters.AllowStart, Addresses);

    /// <summary>Снимок для <c>remote/status</c>: подключённые телефоны списком (id для revoke, имя из handshake) — R0.10b.</summary>
    public RemoteStatusResult ToStatus(IReadOnlyList<RemoteConnection> clients) =>
        new(true, RemoteTransport.Lan, Url, Token, clients.Count, Port, BindAddress, ExpiresAt, Parameters.AllowStart, Addresses,
            clients.Select(client => new RemoteClientInfo(client.ClientId, client.ClientName, client.ConnectedAt)).ToArray());
}

/// <summary>
/// Состояние Remote control (блок Remote, docs/protocol.md раздел 15): <c>remote/enable</c> — поднять сервер с новым токеном
/// (повторный вызов перенастраивает: старый глушится, подключения рвутся, порт без указания сохраняется), <c>remote/disable</c> —
/// погасить, <c>remote/status</c> — снимок (токен возвращается: он нужен оболочке для QR), <c>remote/revoke</c> — отключить
/// клиента по id или всех и сменить токен. TTL (Lifecycle.cs): по истечении — сам <c>disable</c>, один таймер на включение.
/// Без включения — ни слушателя, ни таймеров. Переходы сериализованы замком: TTL и оболочка не глушат одно и то же дважды.
/// </summary>
public sealed partial class RemoteControl(
    Func<MethodRouter> inner,
    RemoteHub hub,
    OutboundCalls outbound,
    TextWriter? log = null,
    TimeProvider? time = null) : IAsyncDisposable
{
    public const int DefaultTtlMinutes = 240;

    /// <summary>Потолок TTL — неделя: доступ «по договорённости», а не навсегда; 0 — пока не выключат.</summary>
    public const int MaxTtlMinutes = 7 * 24 * 60;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private RemoteSession? _active;
    private CancellationTokenSource? _expiry;

    /// <summary>Текущее включение (null — выключено) — для диагностики и тестов.</summary>
    public RemoteSession? Active => Volatile.Read(ref _active);

    public RemoteStatusResult Status() => Active is { } active ? active.ToStatus(hub.Clients) : new RemoteStatusResult(false);

    public async Task<RemoteEnableResult> EnableAsync(RemoteEnableParams parms, CancellationToken ct)
    {
        var ttl = parms.TtlMinutes ?? DefaultTtlMinutes;
        if (ttl < 0 || ttl > MaxTtlMinutes)
        {
            throw RemoteErrors.OutOfRange("ttlMinutes");
        }

        if (parms.Port is { } given && (given < 1 || given > 65535))
        {
            throw RemoteErrors.OutOfRange("port");
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // порт без указания сохраняется от текущего включения — QR и закладка телефона остаются верными
            if (parms.Port is null && Active is { } current)
            {
                parms = parms with { Port = current.Port };
            }

            await StopLockedAsync().ConfigureAwait(false);
            var active = Start(parms, ttl);
            Volatile.Write(ref _active, active);
            ScheduleExpiry(active);
            log?.WriteLine($"rharness-supervisor: remote: включён {active.BindAddress}:{active.Port}, ttl {ttl} мин, allowStart {parms.AllowStart}, токен {RemoteToken.Mask(active.Token)}");
            return active.ToResult();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<EmptyResult> DisableAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await StopLockedAsync().ConfigureAwait(false);
            return new EmptyResult();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>По id — закрыть одно подключение (токен жив); без id — всех и сменить токен, настройки и порт прежние. Выключен — {}.</summary>
    public async Task<EmptyResult> RevokeAsync(RemoteRevokeParams parms, CancellationToken ct)
    {
        if (parms.ClientId is { } clientId)
        {
            var client = hub.Find(clientId) ?? throw new RpcException(HostErrors.InvalidParams("clientId", "notFound"));
            await client.CloseAsync().ConfigureAwait(false);
            log?.WriteLine($"rharness-supervisor: remote: клиент {clientId} отозван");
            return new EmptyResult();
        }

        if (Active is not { } active)
        {
            return new EmptyResult();
        }

        log?.WriteLine("rharness-supervisor: remote: отзыв всех подключений — новый токен");
        await EnableAsync(active.Parameters, ct).ConfigureAwait(false);
        return new EmptyResult();
    }
}
