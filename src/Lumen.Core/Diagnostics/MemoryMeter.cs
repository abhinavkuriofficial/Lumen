using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lumen.Core.Diagnostics;

/// <summary>
/// Measures how much RAM Lumen uses, the same way Task Manager does
/// ("Memory" column = private working set). No timers: call it when needed.
/// </summary>
public static class MemoryMeter
{
    /// <summary>Private working set in MB (what Task Manager shows).</summary>
    public static double GetPrivateWorkingSetMb()
    {
        var counters = new ProcessMemoryCountersEx2 { cb = (uint)Marshal.SizeOf<ProcessMemoryCountersEx2>() };
        if (GetProcessMemoryInfo(GetCurrentProcess(), ref counters, counters.cb) && counters.PrivateWorkingSetSize > 0)
            return counters.PrivateWorkingSetSize / 1024d / 1024d;

        // Older Windows 10 builds do not fill PrivateWorkingSetSize: use the plain working set instead.
        using var self = Process.GetCurrentProcess();
        return self.WorkingSet64 / 1024d / 1024d;
    }

    /// <summary>
    /// Hands pages we are not using back to Windows. We call this once when
    /// Lumen becomes idle, so it does not sit on startup memory it no longer needs.
    /// </summary>
    public static void TrimWorkingSet()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        SetProcessWorkingSetSize(GetCurrentProcess(), -1, -1);
    }

    // ---- Win32 (kernel32) ----

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCountersEx2
    {
        public uint cb;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivateUsage;
        public ulong PrivateWorkingSetSize;
        public ulong SharedCommitUsage;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, ref ProcessMemoryCountersEx2 counters, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint min, nint max);
}
