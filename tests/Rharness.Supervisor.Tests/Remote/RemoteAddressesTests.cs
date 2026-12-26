using System.Net;
using Rharness.Protocol;
using Rharness.Supervisor.Remote;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>R0.10a: адреса машины — Tailscale узнаётся по 100.64.0.0/10, link-local отсекается, URL с токеном во фрагменте, список без loopback и с Tailscale в конце.</summary>
public class RemoteAddressesTests
{
    [Theory]
    [InlineData("100.63.255.255", false)]
    [InlineData("100.64.0.1", true)]
    [InlineData("100.100.100.100", true)]
    [InlineData("100.127.255.255", true)]
    [InlineData("100.128.0.1", false)]
    [InlineData("192.168.1.10", false)]
    [InlineData("127.0.0.1", false)]
    public void Tailscale_ТолькоДиапазон100_64_0_0_10(string ip, bool expected) =>
        Assert.Equal(expected, RemoteAddresses.IsTailscale(IPAddress.Parse(ip)));

    [Fact]
    public void Tailscale_LinkLocal_ТолькоIPv4()
    {
        Assert.False(RemoteAddresses.IsTailscale(IPAddress.IPv6Loopback));
        Assert.False(RemoteAddresses.IsLinkLocal(IPAddress.IPv6Loopback));
        Assert.True(RemoteAddresses.IsLinkLocal(IPAddress.Parse("169.254.10.20")));
        Assert.False(RemoteAddresses.IsLinkLocal(IPAddress.Parse("10.0.0.1")));
    }

    [Fact]
    public void Url_ТокенВоФрагменте()
    {
        Assert.Equal("http://192.168.1.10:8787/#tok_123", RemoteAddresses.Url(IPAddress.Parse("192.168.1.10"), 8787, "tok_123"));
        var all = RemoteAddresses.For(8787, "tok_123");
        Assert.All(all, a => Assert.StartsWith("http://", a.Url));
        Assert.All(all, a => Assert.EndsWith(":8787/#tok_123", a.Url));
    }

    [Fact]
    public void Ipv4_БезLoopbackИLinkLocal_TailscaleПоследним_ВидАдресаСовпадает()
    {
        var ips = RemoteAddresses.Ipv4();
        Assert.DoesNotContain(ips, ip => IPAddress.IsLoopback(ip) || RemoteAddresses.IsLinkLocal(ip));
        Assert.Equal(ips.Count, ips.Distinct().Count());
        var ranks = ips.Select(ip => RemoteAddresses.IsTailscale(ip) ? 2 : 0).ToArray();
        Assert.Equal(ranks.OrderBy(r => r), ranks);

        foreach (var address in RemoteAddresses.For(9000, "t"))
        {
            Assert.Equal(RemoteAddresses.IsTailscale(IPAddress.Parse(address.Ip)) ? RemoteAddressKind.Tailscale : RemoteAddressKind.Lan, address.Kind);
        }
    }
}
