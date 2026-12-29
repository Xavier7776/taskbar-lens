using System;
using StatsWindows;

static class SensorTests {
    static void Check(bool pass, string what) {
        if (!pass) throw new Exception(what);
    }

    static void Main() {
        const string a = "luid_0x00000000_0x000000AF_phys_0";
        const string b = "luid_0x00000000_0x000000BC_phys_0";
        var loads = new EngineLoads();
        Check(double.IsNaN(loads.Get(a)), "Missing counters must not be zero");
        loads.Add("pid_1_" + a + "_eng_0_engtype_3D", 10);
        loads.Add("pid_2_" + a.ToLowerInvariant() + "_eng_0_engtype_3D", 30);
        loads.Add("pid_1_" + a + "_eng_8_engtype_Video Codec 0", 35);
        loads.Add("pid_3_" + b + "_eng_0_engtype_3D", 0);
        loads.Add("pid_1_" + a + "_eng_0_engtype_3D", double.NaN);
        loads.Add("pid_2_" + a + "_eng_0_engtype_3D", -3);
        loads.Add("invalid", 75);
        Check(loads.Get(a) == 40 && loads.Get(b) == 0, "Engine/adapter separation");
        loads.Add("pid_3_" + b + "_eng_0_engtype_3D", 110);
        Check(loads.Get(b) == 100 && loads.Get(a) == 40, "Clamp and isolate overflows");

        var perf = new byte[64];
        Check(double.IsNaN(WindowsGpu.DecodeTemperature(null)), "Missing WDDM data");
        Check(double.IsNaN(WindowsGpu.DecodeTemperature(perf)), "Zero WDDM data");
        BitConverter.GetBytes(438).CopyTo(perf, 56);
        Check(WindowsGpu.DecodeTemperature(perf) == 43.8, "WDDM tenths Celsius");
        BitConverter.GetBytes(uint.MaxValue).CopyTo(perf, 56);
        Check(double.IsNaN(WindowsGpu.DecodeTemperature(perf)), "WDDM sentinel");

        var data = new int[513];
        data[57] = data[59] = 1;
        data[58] = data[60] = 55;
        data[66] = 41;
        Check(double.IsNaN(AmdCpu.Decode(data)), "Do not substitute GPU/SoC or unsupported CPU");
        data[65] = 1;
        Check(AmdCpu.Decode(data) == 41, "ADL CPU field");
        data[66] = 255;
        Check(double.IsNaN(AmdCpu.Decode(data)), "ADL sentinel");
        Check(ThermalReader.IsPackageSensor("/intelcpu/0", "CPU Package"), "Intel package");
        Check(ThermalReader.IsPackageSensor("/amdcpu/0", "Core (Tctl/Tdie)"), "AMD package");
        Check(!ThermalReader.IsPackageSensor("/gpu-amd/0", "CPU Package"), "Reject unrelated chip");
        Check(!ThermalReader.IsPackageSensor("/intelcpu/0", "Core #1"), "Reject individual core");
        Console.WriteLine("Sensor tests passed");
    }
}
