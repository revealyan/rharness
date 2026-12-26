using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Rharness.Protocol;

namespace Rharness.Supervisor.Processes;

/// <summary>
/// Слушающие порты через IpHelper: <c>GetExtendedTcpTable</c> / <c>GetExtendedUdpTable</c> с классом «все владельцы по pid»
/// (<c>TCP_TABLE_OWNER_PID_ALL</c>, <c>UDP_TABLE_OWNER_PID</c>) для IPv4 и IPv6 — по одному вызову на семейство. У TCP берём
/// только состояние LISTEN; у UDP состояния нет — каждая привязка и есть «порт». Адреса и порты — как у ОС: порт в сетевом
/// порядке в младших двух байтах, адрес IPv6 — 16 байт. Только Windows.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemPortTable : IPortTable
{
    private const int AfInet = 2;

    private const int AfInet6 = 23;

    private const int TcpTableOwnerPidAll = 5;

    private const int UdpTableOwnerPid = 1;

    private const uint ErrorInsufficientBuffer = 122;

    private const int TcpListen = 2;

    /// <summary>Раскладка строки таблицы: где в ней адрес (0 — 16 байт IPv6, иначе DWORD), порт, pid и состояние (-1 — нет).</summary>
    private sealed record Layout(int Size, int Address, int Port, int Pid, int State);

    // MIB_TCPROW_OWNER_PID { dwState, dwLocalAddr, dwLocalPort, dwRemoteAddr, dwRemotePort, dwOwningPid } — раскладка сверена по сырым данным 11-й Windows
    private static readonly Layout TcpV4 = new(24, 4, 8, 20, 0);

    // MIB_TCP6ROW_OWNER_PID { ucLocalAddr[16], dwLocalScopeId, dwLocalPort, ucRemoteAddr[16], dwRemoteScopeId, dwRemotePort, dwState, dwOwningPid }
    private static readonly Layout TcpV6 = new(56, 0, 20, 52, 48);

    private static readonly Layout UdpV4 = new(12, 0, 4, 8, -1);

    private static readonly Layout UdpV6 = new(28, 0, 20, 24, -1);

    public IReadOnlyList<PortRow> Listening()
    {
        List<PortRow> ports = [];
        Read(ports, PortProtocol.Tcp, AfInet, TcpV4);
        Read(ports, PortProtocol.Tcp, AfInet6, TcpV6);
        Read(ports, PortProtocol.Udp, AfInet, UdpV4);
        Read(ports, PortProtocol.Udp, AfInet6, UdpV6);
        return ports;
    }

    private static void Read(List<PortRow> ports, PortProtocol protocol, int family, Layout layout)
    {
        var size = 0;
        var status = Query(protocol, IntPtr.Zero, ref size, family);
        if (status != ErrorInsufficientBuffer)
        {
            throw new Win32Exception((int)status, $"GetExtended{protocol}Table(size, af {family})");
        }

        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            status = Query(protocol, buffer, ref size, family);
            if (status != 0)
            {
                throw new Win32Exception((int)status, $"GetExtended{protocol}Table(af {family})");
            }

            var count = Marshal.ReadInt32(buffer);
            for (var i = 0; i < count; i++)
            {
                var row = buffer + 4 + i * layout.Size;
                if (layout.State >= 0 && Marshal.ReadInt32(row, layout.State) != TcpListen)
                {
                    continue; // установленные соединения не показываем — только слушающие
                }

                ports.Add(new PortRow(protocol, Address(row, layout, family), Port(Marshal.ReadInt32(row, layout.Port)), Marshal.ReadInt32(row, layout.Pid)));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static uint Query(PortProtocol protocol, IntPtr table, ref int size, int family) =>
        protocol == PortProtocol.Tcp
            ? GetExtendedTcpTable(table, ref size, false, family, TcpTableOwnerPidAll, 0)
            : GetExtendedUdpTable(table, ref size, false, family, UdpTableOwnerPid, 0);

    /// <summary>Адрес как его пишет ОС: <c>0.0.0.0</c> / <c>127.0.0.1</c> / <c>::</c> / <c>::1</c>.</summary>
    private static string Address(IntPtr row, Layout layout, int family)
    {
        if (family == AfInet)
        {
            return new IPAddress((uint)Marshal.ReadInt32(row, layout.Address)).ToString();
        }

        var bytes = new byte[16];
        Marshal.Copy(row + layout.Address, bytes, 0, 16);
        return new IPAddress(bytes).ToString();
    }

    /// <summary><c>dwLocalPort</c> — сетевой порядок в младших двух байтах → номер порта хоста.</summary>
    private static int Port(int raw) => ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);

    [DllImport("iphlpapi.dll", SetLastError = true, ExactSpelling = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);

    [DllImport("iphlpapi.dll", SetLastError = true, ExactSpelling = true)]
    private static extern uint GetExtendedUdpTable(IntPtr table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);
}
