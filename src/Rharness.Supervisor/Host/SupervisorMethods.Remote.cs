using Rharness.Protocol;
using Rharness.Supervisor.Remote;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.10a — <c>remote/*</c> (Remote control, прямой режим LAN / Tailscale; docs/protocol.md раздел 15): <c>status</c> —
/// включён ли, токен и адреса для QR, сколько подключений; <c>enable</c> — поднять сервер (bindToLan, ttlMinutes, allowStart);
/// <c>disable</c>; <c>revoke</c> — отключить клиента или всех со сменой токена. Блок — <see cref="RemoteControl"/> из composition
/// root; без него — заглушки NOT_SUPPORTED (реестр в тестах). Регистрация — в CreateRouter.
/// </summary>
public static partial class SupervisorMethods
{
    public static readonly string[] RemoteMethodNames =
    [
        Methods.RemoteStatus, Methods.RemoteEnable, Methods.RemoteDisable, Methods.RemoteRevoke,
    ];

    private static void RegisterRemote(MethodRouter router, RemoteControl? remote)
    {
        if (remote is null)
        {
            foreach (var method in RemoteMethodNames)
            {
                router.RegisterNotSupported(method);
            }

            return;
        }

        router.Register<EmptyResult, RemoteStatusResult>(Methods.RemoteStatus, (_, _) => Task.FromResult(remote.Status()));
        router.Register<RemoteEnableParams, RemoteEnableResult>(Methods.RemoteEnable, remote.EnableAsync);
        router.Register<EmptyResult, EmptyResult>(Methods.RemoteDisable, (_, ct) => remote.DisableAsync(ct));
        router.Register<RemoteRevokeParams, EmptyResult>(Methods.RemoteRevoke, remote.RevokeAsync);
    }
}
