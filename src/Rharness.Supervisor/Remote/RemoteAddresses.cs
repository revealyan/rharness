using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Rharness.Protocol;

namespace Rharness.Supervisor.Remote;

/// <summary>
/// Адреса машины для URL Remote control (раздел 15): все рабочие IPv4, кроме loopback и 169.254.*; Tailscale —
/// 100.64.0.0/10. Порядок: интерфейсы с шлюзом (обычная LAN) → без шлюза (виртуальные коммутаторы) → Tailscale;
/// основной <c>url</c> — первый. Внутри группы — по адресу, чтобы список не прыгал между вызовами.
/// </summary>
public static class RemoteAddresses
{
    /// <summary>Tailscale раздаёт адреса из CGNAT-диапазона 100.64.0.0/10 (100.64–100.127).</summary>
    public static bool IsTailscale(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var b = address.GetAddressBytes();
        return b[0] == 100 && (b[1] & 0xC0) == 0x40;
    }

    public static bool IsLinkLocal(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var b = address.GetAddressBytes();
        return b[0] == 169 && b[1] == 254;
    }

    /// <summary>IPv4 машины, годные для URL: интерфейс поднят, не loopback, не link-local, не нули.</summary>
    public static IReadOnlyList<IPAddress> Ipv4()
    {
        var found = new List<(IPAddress Ip, int Rank)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
            {
                continue;
            }

            var properties = nic.GetIPProperties();
            var hasGateway = properties.GatewayAddresses.Count > 0;
            foreach (var unicast in properties.UnicastAddresses)
            {
                var ip = unicast.Address;
                if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip) || IsLinkLocal(ip) || ip.ToString() == "0.0.0.0")
                {
                    continue;
                }

                var rank = IsTailscale(ip) ? 2 : hasGateway ? 0 : 1;
                found.Add((ip, rank));
            }
        }

        return [.. found.DistinctBy(f => f.Ip).OrderBy(f => f.Rank).ThenBy(f => f.Ip.ToString(), StringComparer.Ordinal).Select(f => f.Ip)];
    }

    /// <summary>Все адреса с готовыми url для QR.</summary>
    public static RemoteAddress[] For(int port, string token) =>
        [.. Ipv4().Select(ip => new RemoteAddress(ip.ToString(), IsTailscale(ip) ? RemoteAddressKind.Tailscale : RemoteAddressKind.Lan, Url(ip, port, token)))];

    /// <summary><c>http://ip:port/#token</c> — токен в URL-фрагменте: браузер не шлёт его в запросе и в Referer.</summary>
    public static string Url(IPAddress ip, int port, string token) => $"http://{ip}:{port}/#{token}";
}
