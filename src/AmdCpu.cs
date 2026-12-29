using System;
using System.Runtime.InteropServices;

namespace StatsWindows {
    // AMD Display Library exposes a distinct CPU sensor on some APUs.
    // Never substitute the SoC, graphics hotspot or an ACPI thermal zone.
    internal sealed class AmdCpu : IDisposable {
        const int CpuSensor = 32; // ADL_PMLOG_TEMPERATURE_CPU
        const int SensorCount = 256;
        readonly int[] data = new int[1 + 2 * SensorCount];
        IntPtr context;
        int count;
        bool attempted;
        delegate IntPtr Allocate(int bytes);
        static readonly Allocate allocator = Marshal.AllocHGlobal;

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("atiadlxx.dll", ExactSpelling=true)]
        static extern int ADL2_Main_Control_Create(Allocate alloc, int connected, out IntPtr ctx);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("atiadlxx.dll", ExactSpelling=true)]
        static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr ctx, out int adapters);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("atiadlxx.dll", ExactSpelling=true)]
        static extern int ADL2_New_QueryPMLogData_Get(IntPtr ctx, int index, [In, Out] int[] output);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("atiadlxx.dll", ExactSpelling=true)]
        static extern int ADL2_Main_Control_Destroy(IntPtr ctx);

        internal static double Decode(int[] values) {
            int supported = 1 + 2 * CpuSensor;
            if (values.Length <= supported + 1 || values[supported] != 1) return double.NaN;
            int value = values[supported + 1];
            return ThermalReader.Valid(value) ? value : double.NaN;
        }
        public double Read() {
            try {
                if (!attempted) {
                    attempted = true;
                    IntPtr handle;
                    if (ADL2_Main_Control_Create(allocator, 1, out handle) != 0 || handle == IntPtr.Zero)
                        return double.NaN;
                    context = handle;
                    int adapters;
                    if (ADL2_Adapter_NumberOfAdapters_Get(context, out adapters) == 0)
                        count = Math.Min(32, adapters);
                }
                for (int i = 0; i < count; i++) {
                    Array.Clear(data, 0, data.Length);
                    data[0] = data.Length * sizeof(int);
                    if (ADL2_New_QueryPMLogData_Get(context, i, data) != 0) continue;
                    double value = Decode(data);
                    if (ThermalReader.Valid(value)) return value;
                }
            } catch (Exception) {
                // The driver or the optional PMLog export may be absent.
                count = 0;
            }
            return double.NaN;
        }
        public void Dispose() {
            count = 0;
            if (context == IntPtr.Zero) return;
            try { ADL2_Main_Control_Destroy(context); }
            catch (EntryPointNotFoundException) { }
            context = IntPtr.Zero;
        }
    }
}
