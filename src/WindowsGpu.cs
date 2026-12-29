using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace StatsWindows {
    // PDH has one counter per process and engine. Sum processes sharing the
    // same engine, then use the busiest engine on each physical adapter.
    internal sealed class EngineLoads {
        readonly Dictionary<string,double> engines = new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,double> loads = new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        public void Add(string instance, double value) {
            if (String.IsNullOrEmpty(instance) || !(value >= 0) || Double.IsInfinity(value)) return;
            int start = instance.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            int end = instance.IndexOf("_eng_", StringComparison.OrdinalIgnoreCase);
            if (start < 0 || end <= start) return;
            int type = instance.IndexOf("_engtype_", end, StringComparison.OrdinalIgnoreCase);
            if (type <= end + 5) return;
            string adapter = instance.Substring(start, end - start);
            string engine = instance.Substring(start, type - start);
            double sum, peak;
            engines.TryGetValue(engine, out sum);
            loads.TryGetValue(adapter, out peak);
            engines[engine] = sum = Math.Min(100, sum + value);
            loads[adapter] = Math.Max(peak, sum);
        }
        public double Get(string adapter) {
            double load;
            return loads.TryGetValue(adapter, out load) ? load : double.NaN;
        }
    }

    internal sealed class WindowsGpu : IDisposable {
        const uint MoreData = 0x800007D2, FormatDouble = 0x200;
        const uint RegistryInfo = 8, PhysicalDeviceIds = 31, AdapterPerfData = 62;
        IntPtr query, counter;
        [StructLayout(LayoutKind.Sequential)] struct Item {
            public IntPtr Name;
            public Native.CounterValue Value;
        }
        [DllImport("pdh.dll", CharSet=CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bytes, out uint count, IntPtr items);

        [StructLayout(LayoutKind.Sequential)] struct Adapter {
            public uint Handle, Low, High, Sources, PresentMove;
            public string Key {
                get { return String.Format("luid_0x{0:X8}_0x{1:X8}_phys_0", High, Low); }
            }
        }
        [StructLayout(LayoutKind.Sequential)] struct AdapterList {
            public uint Count;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst=16)] public Adapter[] Items;
        }
        [StructLayout(LayoutKind.Sequential)] struct Query {
            public uint Handle, Type;
            public IntPtr Data;
            public uint Size;
        }
        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters(out AdapterList list);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query query);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint handle);

        public WindowsGpu() {
            try {
                if (Native.PdhOpenQuery(null, IntPtr.Zero, out query) != 0) return;
                if (Native.PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out counter) != 0) {
                    counter = IntPtr.Zero;
                    return;
                }
                Native.PdhCollectQueryData(query);
            } catch (EntryPointNotFoundException) { counter = IntPtr.Zero; }
        }
        EngineLoads Collect() {
            var loads = new EngineLoads();
            if (counter == IntPtr.Zero || Native.PdhCollectQueryData(query) != 0) return loads;
            uint bytes = 0, count;
            if (PdhGetFormattedCounterArray(counter, FormatDouble, ref bytes, out count, IntPtr.Zero) != MoreData ||
                bytes == 0 || bytes > 16 * 1024 * 1024) return loads;
            int size = Marshal.SizeOf(typeof(Item));
            int capacity = (int)bytes;
            IntPtr buffer = Marshal.AllocHGlobal(capacity);
            try {
                if (PdhGetFormattedCounterArray(counter, FormatDouble, ref bytes, out count, buffer) != 0 ||
                    count > capacity / size) return loads;
                for (int i = 0; i < count; i++) {
                    var item = (Item)Marshal.PtrToStructure(IntPtr.Add(buffer, i * size), typeof(Item));
                    if (item.Value.Status <= 1)
                        loads.Add(Marshal.PtrToStringUni(item.Name), item.Value.Value);
                }
            } finally { Marshal.FreeHGlobal(buffer); }
            return loads;
        }
        static byte[] ReadInfo(uint handle, uint kind, int size) {
            IntPtr p = Marshal.AllocHGlobal(size);
            try {
                var buffer = new byte[size]; // includes PhysicalAdapterIndex = 0
                Marshal.Copy(buffer, 0, p, size);
                var q = new Query { Handle = handle, Type = kind, Data = p, Size = (uint)size };
                if (D3DKMTQueryAdapterInfo(ref q) != 0) return null;
                Marshal.Copy(p, buffer, 0, size);
                return buffer;
            } finally { Marshal.FreeHGlobal(p); }
        }
        internal static double DecodeTemperature(byte[] data) {
            // D3DKMT_ADAPTER_PERFDATA.Temperature is in tenths of a degree.
            if (data == null || data.Length < 64) return double.NaN;
            double value = BitConverter.ToUInt32(data, 56) / 10.0;
            return ThermalReader.Valid(value) ? value : double.NaN;
        }
        static string Name(uint handle, uint vendor) {
            byte[] info = ReadInfo(handle, RegistryInfo, 4 * 260 * 2);
            if (info != null) {
                string label = System.Text.Encoding.Unicode.GetString(info, 0, 520).Split('\0')[0].Trim();
                if (label.Length > 0) return label;
            }
            return vendor == 0x1002 ? "AMD GPU" : vendor == 0x8086 ? "Intel GPU" :
                vendor == 0x10de ? "NVIDIA GPU" : "GPU";
        }
        public void Read(out double temperature, out double usage, out string name) {
            temperature = usage = double.NaN;
            name = "GPU";
            try {
                var loads = Collect();
                AdapterList list;
                if (D3DKMTEnumAdapters(out list) != 0) return;
                int count = Math.Min((int)list.Count, list.Items.Length);
                try {
                    double best = -2;
                    for (int i = 0; i < count; i++) {
                        Adapter a = list.Items[i];
                        var ids = ReadInfo(a.Handle, PhysicalDeviceIds, 28);
                        uint vendor = ids == null ? 0 : BitConverter.ToUInt32(ids, 4);
                        if (vendor == 0x1414) continue; // Microsoft software / remote adapter
                        double load = loads.Get(a.Key);
                        double temp = DecodeTemperature(ReadInfo(a.Handle, AdapterPerfData, 64));
                        if (Double.IsNaN(load) && Double.IsNaN(temp)) continue;
                        double score = Double.IsNaN(load) ? -1 : load;
                        if (score < best || (score == best && ThermalReader.Valid(temperature))) continue;
                        best = score;
                        usage = load;
                        temperature = temp;
                        name = Name(a.Handle, vendor);
                    }
                } finally {
                    for (int i = 0; i < count; i++)
                        D3DKMTCloseAdapter(ref list.Items[i].Handle);
                }
            } catch (EntryPointNotFoundException) { } // older Windows builds
        }
        public void Dispose() {
            if (query != IntPtr.Zero) Native.PdhCloseQuery(query);
            query = counter = IntPtr.Zero;
        }
    }
}
