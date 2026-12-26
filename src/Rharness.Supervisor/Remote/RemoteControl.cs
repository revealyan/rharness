using System.Net;
using System.Net.Sockets;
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

    public RemoteStatusResult ToStatus(int clients) =>
        new(true, RemoteTransport.Lan, Url, Token, clients, Port, BindAddress, ExpiresAt, Parameters.AllowStart, Addresses);
}

/// <summary>
/// Состояние Remote control (блок Remote, docs/protocol.md раздел 15): <c>remote/enable</c> — поднять сервер с новым токеном
/// (повторный вызов перенастраивает: старый глушится, подключения рвутся, порт без указания сохраняется), <c>remote/disable</c> —
/// погасить, <c>remote/status</c> — снимок (токен возвращается: он нужен оболочке для QR), <c>remote/revoke</c> — отключить
/// клиента по id или всех и сменить токен. TTL: по истечении — сам <c>disable</c> (один таймер на включение, без polling).
/// Без включения — ни слушателя, ни таймеров. Переходы сериализованы замком: TTL и оболочка не глушат одно и то же дважды.
/// </summary>
public sealed class RemoteControl(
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

    public RemoteStatusResult Status() =>
        Volatile.Read(ref _active) is { } active ? active.ToStatus(hub.Count) : new RemoteStatusResult(false);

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

        if (Volatile.Read(ref _active) is not { } active)
        {
            return new EmptyResult();
        }

        log?.WriteLine("rharness-supervisor: remote: отзыв всех подключений — новый токен");
        await EnableAsync(active.Parameters, ct).ConfigureAwait(false);
        return new EmptyResult();
    }

    private RemoteSession Start(RemoteEnableParams parms, int ttl)
    {
        var token = RemoteToken.New();
        var router = new RemoteRouter(inner(), () => parms.AllowStart);
        var server = new RemoteServer(new RemoteRuntime(token, router, outbound, hub, log), hub);
        var address = parms.BindToLan ? IPAddress.Any : IPAddress.Loopback;
        var port = parms.Port ?? 0;
        try
        {
            server.Start(address, port);
        }
        catch (SocketException e)
        {
            throw e.SocketErrorCode == SocketError.AddressAlreadyInUse
                ? RemoteErrors.PortInUse(port)
                : RemoteErrors.ListenFailed(address.ToString(), port, (int)e.SocketErrorCode);
        }

        var expiresAt = ttl == 0 ? (DateTime?)null : _time.GetUtcNow().UtcDateTime.AddMinutes(ttl);
        return new RemoteSession(server, parms with { Port = server.Port }, token, server.Port, address.ToString(), expiresAt, RemoteAddresses.For(server.Port, token));
    }

    private async Task StopLockedAsync()
    {
        if (Volatile.Read(ref _active) is not { } active)
        {
            return;
        }

        Volatile.Write(ref _active, null);
        _expiry?.Cancel();
        _expiry?.Dispose();
        _expiry = null;
        await active.Server.StopAsync().ConfigureAwait(false);
        log?.WriteLine("rharness-supervisor: remote: выключен, подключения закрыты");
    }

    private void ScheduleExpiry(RemoteSession session)
    {
        if (session.ExpiresAt is not { } at)
        {
            return;
        }

        _expiry?.Dispose();
        var cts = _expiry = new CancellationTokenSource();
        var delay = at - _time.GetUtcNow().UtcDateTime;
        _ = ExpireAsync(delay < TimeSpan.Zero ? TimeSpan.Zero : delay, cts.Token);
    }

    private async Task ExpireAsync(TimeSpan delay, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, _time, ct).ConfigureAwait(false);
            await DisableAsync(CancellationToken.None).ConfigureAwait(false);
            log?.WriteLine("rharness-supervisor: remote: TTL истёк — выключен");
        }
        catch (OperationCanceledException)
        {
            // выключили раньше или перенастроили
        }
        catch (Exception e)
        {
            log?.WriteLine($"rharness-supervisor: remote: ошибка автовыключения: {e.Message}");
        }
    }

    public async ValueTask DisposeAsync() => await DisableAsync(CancellationToken.None).ConfigureAwait(false);
}
