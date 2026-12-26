using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Rharness.Supervisor.Processes;

/// <summary>
/// Таблица процессов через ToolHelp (<c>CreateToolhelp32Snapshot</c> + <c>Process32FirstW/NextW</c>): один снимок — все
/// процессы с pid, родителем (<c>th32ParentProcessID</c>) и именем exe. Метрики — <see cref="Process"/> по pid: время старта
/// (сверка против переиспользования PID), процессорное время, рабочий набор; у системных процессов доступ закрыт — null.
/// Только Windows.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemProcessTable : IProcessTable
{
    private const uint SnapshotProcesses = 0x00000002;

    /// <summary>Снимок устал, пока его делали (список процессов менялся) — повторить.</summary>
    private const int ErrorBadLength = 24;

    private const int SnapshotAttempts = 5;

    private static readonly IntPtr InvalidHandle = new(-1);

    public IReadOnlyList<ProcessRow> Rows()
    {
        var snapshot = TakeSnapshot();
        List<ProcessRow> rows = [];
        try
        {
            var entry = new PROCESSENTRY32W { Size = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            if (!Process32FirstW(snapshot, ref entry))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Process32FirstW");
            }

            do
            {
                rows.Add(new ProcessRow((int)entry.ProcessId, (int)entry.ParentProcessId, entry.ExeFile));
                entry.Size = (uint)Marshal.SizeOf<PROCESSENTRY32W>();
            }
            while (Process32NextW(snapshot, ref entry));
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return rows;
    }

    /// <summary>ERROR_BAD_LENGTH под нагрузкой (процессы рождаются и умирают во время снимка) — норма, пробуем ещё раз.</summary>
    private static IntPtr TakeSnapshot()
    {
        for (var attempt = 1; ; attempt++)
        {
            var snapshot = CreateToolhelp32Snapshot(SnapshotProcesses, 0);
            if (snapshot != InvalidHandle)
            {
                return snapshot;
            }

            var error = Marshal.GetLastWin32Error();
            if (error != ErrorBadLength || attempt >= SnapshotAttempts)
            {
                throw new Win32Exception(error, "CreateToolhelp32Snapshot");
            }

            Thread.Sleep(10);
        }
    }

    /// <summary>Бросает <see cref="Win32Exception"/>, только если ОС отказала не из-за ухода процесса: такие — null.</summary>
    public ProcessMetrics? Metrics(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return new ProcessMetrics(process.StartTime.ToUniversalTime(), process.TotalProcessorTime, process.WorkingSet64);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // процесса уже нет или доступ закрыт (системный) — в дереве харнеса таких быть не должно
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint Size;

        public uint Usage;

        public uint ProcessId;

        public nuint DefaultHeapId;

        public uint ModuleId;

        public uint Threads;

        public uint ParentProcessId;

        public int BasePriority;

        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref PROCESSENTRY32W entry);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(IntPtr snapshot, ref PROCESSENTRY32W entry);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
