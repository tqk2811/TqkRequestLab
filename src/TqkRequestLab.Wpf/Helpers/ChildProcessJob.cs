using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TqkRequestLab.Wpf.Helpers;

/// <summary>
/// Đưa tiến trình app vào một Windows Job Object có <c>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</c>: mọi tiến trình con (server MCP stdio
/// và cây con của nó) tự bị kết thúc khi app thoát, kể cả khi đóng kết nối không kịp hay app bị kill.
/// Handle job giữ suốt đời tiến trình, không đóng (đóng là giết luôn các tiến trình con).
/// Job bật <c>JOB_OBJECT_LIMIT_BREAKAWAY_OK</c>: tiến trình không thuộc về app (trình duyệt mở cho OAuth2...) phải khởi động
/// bằng <see cref="StartOutsideJob"/> để không bị giết theo khi app đóng.
/// </summary>
internal static class ChildProcessJob
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
    private const uint JOB_OBJECT_LIMIT_BREAKAWAY_OK = 0x0800;
    private const uint CREATE_BREAKAWAY_FROM_JOB = 0x01000000;
    private const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    private const int ERROR_ACCESS_DENIED = 5;

    private static IntPtr _job;

    /// <summary>Gọi một lần lúc khởi động; lỗi (vd tiến trình đã ở trong job không cho lồng) chỉ bỏ qua.</summary>
    public static void Attach()
    {
        if (_job != IntPtr.Zero) return;
        IntPtr job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return;
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION info = new();
        info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE | JOB_OBJECT_LIMIT_BREAKAWAY_OK;
        int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, ptr, (uint)size)
                || !AssignProcessToJobObject(job, GetCurrentProcess()))
            {
                System.Diagnostics.Debug.WriteLine("ChildProcessJob: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
                CloseHandle(job);
                return;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
        _job = job;
    }

    /// <summary>
    /// Khởi động một tiến trình KHÔNG nằm trong job (sống tiếp khi app đóng). Chưa có job (vd không gắn được) thì khởi động bình thường.
    /// </summary>
    /// <param name="commandLine">Dòng lệnh đầy đủ, tự quote tham số.</param>
    /// <exception cref="Win32Exception">Không khởi động được.</exception>
    public static void StartOutsideJob(string commandLine)
    {
        bool breakaway = _job != IntPtr.Zero;
        int error = TryCreate(commandLine, breakaway);
        // App nằm trong job ngoài (trình chạy test, dịch vụ, IDE...) không cho breakaway thì CreateProcess báo
        // ERROR_ACCESS_DENIED: chạy lại không cờ breakaway (tiến trình con nằm trong job, chấp nhận bị đóng theo app).
        if (error == ERROR_ACCESS_DENIED && breakaway) error = TryCreate(commandLine, false);
        if (error != 0) throw new Win32Exception(error);
    }

    /// <returns>0 nếu thành công, không thì mã lỗi Win32.</returns>
    private static int TryCreate(string commandLine, bool breakaway)
    {
        STARTUPINFO si = new() { cb = Marshal.SizeOf<STARTUPINFO>() };
        uint flags = CREATE_UNICODE_ENVIRONMENT | (breakaway ? CREATE_BREAKAWAY_FROM_JOB : 0);
        if (!CreateProcess(null, new System.Text.StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, null, ref si, out PROCESS_INFORMATION pi))
            return Marshal.GetLastWin32Error();
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return 0;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public int dwProcessId;
        public int dwThreadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string? lpApplicationName, System.Text.StringBuilder lpCommandLine, IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags, IntPtr lpEnvironment, string? lpCurrentDirectory,
        ref STARTUPINFO lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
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
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr hJob, int infoType, IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
