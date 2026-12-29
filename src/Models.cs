using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace StatsWindows {
    [DataContract]
    public class Preferences {
        [DataMember] public int Interval = 1;
        [DataMember] public string Theme = "System";
        [DataMember] public List<string> TrayModules = new List<string>();
        [DataMember] public string NetworkId = "";
        [DataMember] public int ProcessCount = 8;
        [DataMember] public bool StartHidden=true;
        [DataMember] public bool TaskbarEnabled=true;
        [DataMember] public int TaskbarWidth=560;
        [DataMember] public int LayoutVersion=2;
        [OnDeserialized] void Migrate(StreamingContext context){if(LayoutVersion<2){TaskbarEnabled=true;TaskbarWidth=560;StartHidden=true;TrayModules=new List<string>();LayoutVersion=2;}}
        public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StatsWindows");
        public static readonly string FilePath = Path.Combine(Folder, "settings.json");
        public static Preferences Load() {
            try {
                using (var stream = File.OpenRead(FilePath)) {
                    var p = (Preferences)new DataContractJsonSerializer(typeof(Preferences)).ReadObject(stream);
                    if (p.Interval != 1 && p.Interval != 2 && p.Interval != 5) p.Interval = 1;
                    if (p.Theme != "Light" && p.Theme != "Dark" && p.Theme != "System") p.Theme = "System";
                    if (p.TrayModules == null) p.TrayModules = new List<string> { "CPU" };
                    if (p.ProcessCount < 3 || p.ProcessCount > 15) p.ProcessCount = 8;
                    if(p.TaskbarWidth<360||p.TaskbarWidth>900)p.TaskbarWidth=560;
                    return p;
                }
            } catch { return new Preferences(); }
        }
        public void Save() {
            Directory.CreateDirectory(Folder);
            string staging = FilePath + ".tmp";
            using (var stream = File.Create(staging)) new DataContractJsonSerializer(typeof(Preferences)).WriteObject(stream, this);
            if (File.Exists(FilePath)) File.Replace(staging, FilePath, null); else File.Move(staging, FilePath);
        }
    }
    public class Sample {
        public DateTime At;
        public double Cpu, User, Kernel, Memory, Download, Upload, DiskRead, DiskWrite;
        public double CpuTemperature=double.NaN,GpuTemperature=double.NaN,GpuUsage=double.NaN;
    }
    public class ProcessRow {
        public int Id;
        public string Name;
        public double Cpu;
        public long Memory;
    }
    public class VolumeRow {
        public string Name, Label, Format;
        public long Total, Free;
        public double UsedPercent { get { return Total == 0 ? 0 : 100.0 * (Total - Free) / Total; } }
    }
    public class AdapterRow {
        public string Id, Name, Description;
    }
    public class Snapshot {
        public DateTime At = DateTime.Now;
        public bool CpuReady, MemoryReady, NetworkReady, DiskReady;
        public double Cpu, User, Kernel, MemoryPercent, Download, Upload, DiskRead, DiskWrite;
        public double CpuTemperature=double.NaN,GpuTemperature=double.NaN,GpuUsage=double.NaN;
        public bool CanAuthorizeTemperature;
        public string GpuUsageSource="";
        public string GpuName="GPU",CpuTemperatureSource="",GpuTemperatureSource="",TemperatureStatus="正在检测温度接口…";
        public ulong MemoryTotal, MemoryAvailable, CommitTotal, CommitLimit, Cache, KernelPaged, KernelNonpaged;
        public double[] Cores = new double[0];
        public string CpuName = "正在读取处理器…", NetworkName = "未连接", NetworkDescription = "", IPv4 = "—", Mac = "—", NetworkId = "";
        public long LinkSpeed, Received, Sent;
        public int NominalMHz, PhysicalCores;
        public TimeSpan Uptime;
        public string DiskStatus = "等待第二次采样", Error = "";
        public List<ProcessRow> Processes = new List<ProcessRow>();
        public List<VolumeRow> Volumes = new List<VolumeRow>();
        public List<AdapterRow> Adapters = new List<AdapterRow>();
        public List<Sample> History = new List<Sample>();
    }
    public static class Units {
        public static string Bytes(double value) {
            string[] u = { "B", "KB", "MB", "GB", "TB", "PB" };
            value = Math.Max(0, value); int i = 0;
            while (value >= 1024 && i < u.Length - 1) { value /= 1024; i++; }
            return value.ToString(i >= 3 ? "0.00" : "0.#") + " " + u[i];
        }
        public static string Rate(double value) { return Bytes(value) + "/s"; }
        public static string Percent(double value) { return value.ToString("0") + "%"; }
        public static string Uptime(TimeSpan value) { return value.Days > 0 ? value.Days + " 天 " + value.Hours + " 小时" : value.Hours + " 小时 " + value.Minutes + " 分钟"; }
    }
}
