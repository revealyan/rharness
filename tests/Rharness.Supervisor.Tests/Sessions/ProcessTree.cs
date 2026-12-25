using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Родитель процесса по NtQueryInformationProcess — найти внука по родителю, а не «все ping в системе» (их плодят и другие тесты).</summary>
[SupportedOSPlatform("windows")]
internal static class ProcessTree
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_BASIC_INFORMATION
    {
        public IntPtr Reserved1;

        public IntPtr PebBaseAddress;

        public IntPtr Reserved2a;

        public IntPtr Reserved2b;

        public IntPtr UniqueProcessId;

        public IntPtr InheritedFromUniqueProcessId;
    }

    public static int? ParentPidOf(Process process)
    {
        var info = new PROCESS_BASIC_INFORMATION();
        var status = NtQueryInformationProcess(process.Handle, 0, ref info, Marshal.SizeOf<PROCESS_BASIC_INFORMATION>(), out _);
        return status == 0 ? (int)info.InheritedFromUniqueProcessId.ToInt64() : null;
    }

    public static Process? FindChildNamed(string processName, int parentPid) =>
        Process.GetProcessesByName(processName).FirstOrDefault(p => ParentPidOf(p) == parentPid);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int informationClass, ref PROCESS_BASIC_INFORMATION info, int length, out int returnLength);
}
