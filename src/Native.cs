using System;
using System.Runtime.InteropServices;

namespace StatsWindows {
    internal static class Native {
        [StructLayout(LayoutKind.Sequential)] internal struct CpuTimes { public long Idle, Kernel, User, Dpc, Interrupt; public uint InterruptCount; }
        [StructLayout(LayoutKind.Sequential)] internal struct MemoryStatus {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct PerformanceInfo {
            public uint Size; public UIntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
            public uint HandleCount, ProcessCount, ThreadCount;
        }
        [StructLayout(LayoutKind.Explicit)] internal struct CounterValue { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Value; }
        [DllImport("kernel32.dll", SetLastError=true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] internal static extern ulong GetTickCount64();
        [DllImport("kernel32.dll", SetLastError=true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [DllImport("psapi.dll", SetLastError=true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetPerformanceInfo(ref PerformanceInfo info, uint size);
        [DllImport("ntdll.dll")] internal static extern int NtQuerySystemInformation(int kind, IntPtr info, int length, out int returned);
        [DllImport("pdh.dll", CharSet=CharSet.Unicode)] internal static extern uint PdhOpenQuery(string data, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet=CharSet.Unicode)] internal static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] internal static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] internal static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out CounterValue value);
        [DllImport("pdh.dll")] internal static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] internal static extern uint RegisterWindowMessage(string message);
        [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    }
    internal sealed class DiskCounters : IDisposable {
        IntPtr query, read, write;
        public string Status = "磁盘性能计数器不可用";
        public DiskCounters() {
            try {
                if (Native.PdhOpenQuery(null, IntPtr.Zero, out query) != 0) return;
                if (Native.PdhAddEnglishCounter(query, @"\PhysicalDisk(_Total)\Disk Read Bytes/sec", IntPtr.Zero, out read) != 0 ||
                    Native.PdhAddEnglishCounter(query, @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", IntPtr.Zero, out write) != 0) return;
                Native.PdhCollectQueryData(query); Status = "等待第二次采样";
            } catch (Exception e) { Status = e.Message; }
        }
        public bool Read(out double r, out double w) {
            r = w = 0;
            if (query == IntPtr.Zero || read == IntPtr.Zero || write == IntPtr.Zero) return false;
            uint type; Native.CounterValue rv, wv;
            if (Native.PdhCollectQueryData(query) != 0 || Native.PdhGetFormattedCounterValue(read, 0x200, out type, out rv) != 0 ||
                Native.PdhGetFormattedCounterValue(write, 0x200, out type, out wv) != 0 || rv.Status > 1 || wv.Status > 1) return false;
            r = Math.Max(0, rv.Value); w = Math.Max(0, wv.Value); Status = "所有物理磁盘合计"; return true;
        }
        public void Dispose() { if (query != IntPtr.Zero) { Native.PdhCloseQuery(query); query = IntPtr.Zero; } }
    }
}
