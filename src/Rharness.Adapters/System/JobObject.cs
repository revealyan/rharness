using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Rharness.Adapters;

/// <summary>
/// Windows Job Object с <c>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</c>: пока открыт дескриптор job (его держит
/// <see cref="SystemHarnessProcess"/>), все члены job — сам харнес и его дети (bash-команды, git и т.п.); последний
/// дескриптор закрыт — Windows убивает всех членов. Breakaway запрещён (флаги *_BREAKAWAY_OK не ставим): ребёнок не может
/// выйти из job, даже если попросит CREATE_BREAKAWAY_FROM_JOB. Итог: супервизор упал или убит (<c>taskkill /F</c>) —
/// дерево харнеса умирает вместе с ним без всякого kill-tree. Вложенность разрешена с Windows 8: если супервизор сам
/// запущен внутри job (терминал, CI), Assign работает — наш job вкладывается в чужой.
/// Не Windows — не создаётся: вызывающие проверяют OperatingSystem.IsWindows().
/// </summary>
public sealed class JobObject : IDisposable
{
    /// <summary>Закрытие последнего дескриптора job убивает всех его членов.</summary>
    public const uint LimitKillOnJobClose = 0x00002000;

    /// <summary>Разрешён CREATE_BREAKAWAY_FROM_JOB — у нас запрещён.</summary>
    public const uint LimitBreakawayOk = 0x00000800;

    /// <summary>Дети выходят из job молча — у нас запрещён.</summary>
    public const uint LimitSilentBreakawayOk = 0x00001000;

    private const int JobObjectExtendedLimitInformation = 9;

    private readonly SafeJobHandle _handle;

    private JobObject(SafeJobHandle handle) => _handle = handle;

    /// <summary>Флаги лимитов job (чтение обратно из ядра — для проверок и диагностики).</summary>
    [SupportedOSPlatform("windows")]
    public uint LimitFlags => QueryLimitFlags();

    /// <summary>Новый пустой job с KILL_ON_JOB_CLOSE; не вышло — исключение с кодом Win32.</summary>
    [SupportedOSPlatform("windows")]
    public static JobObject CreateKillOnClose()
    {
        var handle = CreateJobObjectW(IntPtr.Zero, null);
        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateJobObjectW");
        }

        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION { LimitFlags = LimitKillOnJobClose },
        };

        if (!SetInformationJobObject(handle, JobObjectExtendedLimitInformation, ref info, (uint)Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>()))
        {
            var error = new Win32Exception(Marshal.GetLastWin32Error(), "SetInformationJobObject(KILL_ON_JOB_CLOSE)");
            handle.Dispose();
            throw error;
        }

        return new JobObject(handle);
    }

    /// <summary>Поместить процесс в job; его будущие дети попадают туда сами.</summary>
    [SupportedOSPlatform("windows")]
    public void Assign(Process process)
    {
        if (!AssignProcessToJobObject(_handle, process.Handle))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"AssignProcessToJobObject(pid {process.Id})");
        }
    }

    /// <summary>Процесс — член этого job (IsProcessInJob по нашему дескриптору, а не «в каком-нибудь»).</summary>
    [SupportedOSPlatform("windows")]
    public bool Contains(Process process)
    {
        if (!IsProcessInJob(process.Handle, _handle, out var inJob))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"IsProcessInJob(pid {process.Id})");
        }

        return inJob;
    }

    private uint QueryLimitFlags()
    {
        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        var size = (uint)Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        if (!QueryInformationJobObject(_handle, JobObjectExtendedLimitInformation, out info, size, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "QueryInformationJobObject");
        }

        return info.BasicLimitInformation.LimitFlags;
    }

    /// <summary>Закрыть дескриптор: члены job убиты (KILL_ON_JOB_CLOSE). Безопасно вызывать повторно.</summary>
    public void Dispose() => _handle.Dispose();

    private sealed class SafeJobHandle() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    // Раскладка JOBOBJECT structs — как в winnt.h; на x64 выравнивание полей ULONG_PTR даёт sequential-макет сам.

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;

        public long PerJobUserTimeLimit;

        public uint LimitFlags;

        public nuint MinimumWorkingSetSize;

        public nuint MaximumWorkingSetSize;

        public nuint ActiveProcessLimit;

        public nuint Affinity;

        public uint PriorityClass;

        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;

        public ulong WriteOperationCount;

        public ulong OtherOperationCount;

        public ulong ReadTransferCount;

        public ulong WriteTransferCount;

        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;

        public IO_COUNTERS IoInfo;

        public nuint ProcessMemoryLimit;

        public nuint JobMemoryLimit;

        public nuint PeakProcessMemoryUsed;

        public nuint PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeJobHandle CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(SafeJobHandle job, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint length);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(SafeJobHandle job, int infoClass, out JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint length, IntPtr returnLength);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeJobHandle job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsProcessInJob(IntPtr process, SafeJobHandle job, [MarshalAs(UnmanagedType.Bool)] out bool result);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
