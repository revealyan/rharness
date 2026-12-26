using System.Net;
using System.Net.Sockets;
using Rharness.Protocol;

namespace Rharness.Supervisor.Remote;

/// <summary>Внутренняя часть RemoteControl: поднять сервер, погасить, таймер TTL (один на включение; время — через TimeProvider, в тестах — фейк).</summary>
public sealed partial class RemoteControl
{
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

    /// <summary>Под замком: текущее включение снять (таймер отменить, слушатель остановить, подключения закрыть).</summary>
    private async Task StopLockedAsync()
    {
        if (Active is not { } active)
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
