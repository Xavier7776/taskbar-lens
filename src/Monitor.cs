using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace StatsWindows {
    public sealed class SystemMonitor : IDisposable {
        sealed class ProcessPrevious { public long Cpu, Start; }
        sealed class NetworkPrevious { public long Received, Sent; public double At; }
        readonly Preferences preferences;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly object gate = new object();
        readonly List<Sample> history = new List<Sample>();
        Dictionary<int, ProcessPrevious> previousProcesses = new Dictionary<int, ProcessPrevious>();
        readonly Dictionary<string, NetworkPrevious> previousNetwork = new Dictionary<string, NetworkPrevious>();
        readonly DiskCounters disk = new DiskCounters();
        public readonly ThermalReader Thermals=new ThermalReader();
        Timer timer;
        long previousIdle, previousKernel, previousUser;
        Native.CpuTimes[] previousCores;
        double previousAt = -1, lastSlow = -100;
        string cpuName = "处理器";
        string lastNetworkId="";
        int nominalMHz, physicalCores;
        List<VolumeRow> volumes = new List<VolumeRow>();
        bool disposed;
        public Snapshot Latest { get; private set; }
        public event Action<Snapshot> Updated;
        public SystemMonitor(Preferences preferences) {
            this.preferences = preferences; Latest = new Snapshot();
            try {
                using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) {
                    if (key != null) { cpuName = Convert.ToString(key.GetValue("ProcessorNameString", "处理器")).Trim(); nominalMHz = Convert.ToInt32(key.GetValue("~MHz", 0)); }
                }
            } catch { }
            timer = new Timer(Tick, null, 0, preferences.Interval * 1000);
        }
        public void SetInterval() { lock(gate) { previousAt=-1;history.Clear();previousProcesses.Clear();previousNetwork.Clear();previousCores=null;timer.Change(0, preferences.Interval * 1000); } }
        void Tick(object unused) {
            if (!Monitor.TryEnter(gate)) return;
            try {
                if (disposed) return;
                var s = new Snapshot(); s.At = DateTime.Now;
                double now = clock.Elapsed.TotalSeconds, elapsed = previousAt < 0 ? 0 : now - previousAt;
                bool baseline = previousAt >= 0 && elapsed > 0 && elapsed <= preferences.Interval * 3.0;
                if (!baseline) history.Clear();
                ReadCpu(s, baseline);
                ReadMemory(s);
                Thermals.Read(s);
                ReadNetwork(s, now, baseline);
                if(lastNetworkId!=s.NetworkId){history.Clear();lastNetworkId=s.NetworkId;}
                s.DiskReady = disk.Read(out s.DiskRead, out s.DiskWrite) && baseline; s.DiskStatus = disk.Status;
                ReadProcesses(s, baseline ? elapsed : 0);
                if (now - lastSlow >= 20) {
                    volumes = ReadVolumes(); lastSlow = now;
                    if (physicalCores == 0) {
                        try { using (var search = new ManagementObjectSearcher("SELECT NumberOfCores FROM Win32_Processor")) using (var rows = search.Get()) foreach (ManagementObject row in rows) { using(row) physicalCores += Convert.ToInt32(row["NumberOfCores"]); } } catch { }
                    }
                }
                s.Volumes = volumes; s.CpuName = cpuName; s.NominalMHz = nominalMHz; s.PhysicalCores = physicalCores;
                s.Uptime = TimeSpan.FromMilliseconds(Native.GetTickCount64());
                if (s.CpuReady && s.MemoryReady) {
                    history.Add(new Sample { At=s.At, Cpu=s.Cpu, User=s.User, Kernel=s.Kernel, Memory=s.MemoryPercent, CpuTemperature=s.CpuTemperature,GpuTemperature=s.GpuTemperature,GpuUsage=s.GpuUsage, Download=s.NetworkReady?s.Download:double.NaN, Upload=s.NetworkReady?s.Upload:double.NaN, DiskRead=s.DiskReady?s.DiskRead:double.NaN, DiskWrite=s.DiskReady?s.DiskWrite:double.NaN });
                    if (history.Count > 180) history.RemoveAt(0);
                }
                s.History = new List<Sample>(history); previousAt = now; Latest = s;
                var handler = Updated; if (handler != null) handler(s);
            } catch (Exception e) {
                Log(e);
            } finally { Monitor.Exit(gate); }
        }
        void ReadCpu(Snapshot s, bool baseline) {
            long idle, kernel, user;
            if (Native.GetSystemTimes(out idle, out kernel, out user)) {
                long di=idle-previousIdle, dk=kernel-previousKernel, du=user-previousUser, total=dk+du;
                if (baseline && total > 0 && di >= 0 && dk >= di && du >= 0) {
                    s.User=100.0*du/total; s.Kernel=100.0*(dk-di)/total;
                    s.Cpu=Math.Min(100, s.User+s.Kernel); s.CpuReady=true;
                }
                previousIdle=idle; previousKernel=kernel; previousUser=user;
            } else s.Error = "无法读取 CPU 时间";
            int size=Marshal.SizeOf(typeof(Native.CpuTimes));
            int capacity=Math.Max(256,Environment.ProcessorCount); IntPtr buffer=Marshal.AllocHGlobal(size*capacity);
            try {
                int length;
                if (Native.NtQuerySystemInformation(8,buffer,size*capacity,out length) != 0) return;
                int n=length/size; var current=new Native.CpuTimes[n]; s.Cores=new double[baseline && previousCores != null ? n : 0];
                for(int i=0;i<n;i++) {
                    current[i]=(Native.CpuTimes)Marshal.PtrToStructure(IntPtr.Add(buffer,i*size),typeof(Native.CpuTimes));
                    if (baseline && previousCores != null && i < previousCores.Length) {
                        long total=current[i].Kernel+current[i].User-previousCores[i].Kernel-previousCores[i].User;
                        long di=current[i].Idle-previousCores[i].Idle;
                        s.Cores[i]=total>0 ? Math.Max(0,Math.Min(100,100.0*(total-di)/total)) : 0;
                    }
                }
                previousCores=current;
            } finally { Marshal.FreeHGlobal(buffer); }
        }
        void ReadMemory(Snapshot s) {
            var mem=new Native.MemoryStatus(); mem.Length=(uint)Marshal.SizeOf(mem);
            if (!Native.GlobalMemoryStatusEx(ref mem)) { s.Error="无法读取物理内存"; return; }
            s.MemoryReady=true; s.MemoryTotal=mem.TotalPhys; s.MemoryAvailable=mem.AvailPhys;
            s.MemoryPercent=100.0*(mem.TotalPhys-mem.AvailPhys)/mem.TotalPhys;
            var info=new Native.PerformanceInfo(); info.Size=(uint)Marshal.SizeOf(info);
            if (Native.GetPerformanceInfo(ref info,info.Size)) {
                ulong page=info.PageSize.ToUInt64();
                s.CommitTotal=info.CommitTotal.ToUInt64()*page; s.CommitLimit=info.CommitLimit.ToUInt64()*page;
                s.Cache=info.SystemCache.ToUInt64()*page; s.KernelPaged=info.KernelPaged.ToUInt64()*page; s.KernelNonpaged=info.KernelNonpaged.ToUInt64()*page;
            }
        }
        void ReadNetwork(Snapshot s, double now, bool baseline) {
            try {
                var all=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.NetworkInterfaceType!=NetworkInterfaceType.Loopback && n.NetworkInterfaceType!=NetworkInterfaceType.Tunnel).ToList();
                s.Adapters=all.Select(n=>new AdapterRow { Id=n.Id, Name=n.Name, Description=n.Description }).ToList();
                var candidates=all.Where(n=>n.OperationalStatus==OperationalStatus.Up).ToList();
                var selected=all.FirstOrDefault(n=>n.Id==preferences.NetworkId);
                if (selected==null && String.IsNullOrEmpty(preferences.NetworkId)) selected=candidates.OrderByDescending(n=>n.GetIPProperties().GatewayAddresses.Count>0).ThenByDescending(n=>n.Speed).FirstOrDefault();
                foreach(var n in all) {
                    var stats=n.GetIPStatistics(); NetworkPrevious previous; previousNetwork.TryGetValue(n.Id,out previous);
                    if(selected != null && n.Id==selected.Id) {
                        s.NetworkName=n.Name; s.NetworkDescription=n.Description; s.NetworkId=n.Id;
                        s.LinkSpeed=n.Speed; s.Mac=n.GetPhysicalAddress().ToString();
                        if(s.Mac.Length==12) s.Mac=String.Join(":",Enumerable.Range(0,6).Select(i=>s.Mac.Substring(i*2,2)));
                        var ip=n.GetIPProperties().UnicastAddresses.FirstOrDefault(a=>a.Address.AddressFamily==AddressFamily.InterNetwork);
                        if(ip!=null) s.IPv4=ip.Address.ToString();
                        s.Received=stats.BytesReceived; s.Sent=stats.BytesSent;
                        if (n.OperationalStatus==OperationalStatus.Up && baseline && previous!=null && now>previous.At && stats.BytesReceived>=previous.Received && stats.BytesSent>=previous.Sent) {
                            s.Download=(stats.BytesReceived-previous.Received)/(now-previous.At); s.Upload=(stats.BytesSent-previous.Sent)/(now-previous.At); s.NetworkReady=true;
                        }
                    }
                    previousNetwork[n.Id]=new NetworkPrevious { Received=stats.BytesReceived,Sent=stats.BytesSent,At=now };
                }
            } catch(Exception e) { s.NetworkDescription=e.Message; }
        }
        void ReadProcesses(Snapshot s, double elapsed) {
            var next=new Dictionary<int,ProcessPrevious>();
            foreach(var process in Process.GetProcesses()) {
                using(process) {
                    try {
                        int id=process.Id; if(id==0) continue;
                        long cpu=process.TotalProcessorTime.Ticks, start=process.StartTime.ToUniversalTime().Ticks;
                        ProcessPrevious old; double percent=double.NaN;
                        if(elapsed>0 && previousProcesses.TryGetValue(id,out old) && old.Start==start && cpu>=old.Cpu) percent=Math.Min(100,100.0*(cpu-old.Cpu)/TimeSpan.TicksPerSecond/elapsed/Environment.ProcessorCount);
                        s.Processes.Add(new ProcessRow { Id=id,Name=process.ProcessName,Memory=process.WorkingSet64,Cpu=percent });
                        next[id]=new ProcessPrevious { Cpu=cpu,Start=start };
                    } catch { /* Protected/exited processes are omitted, not treated as zero. */ }
                }
            }
            previousProcesses=next;
        }
        static List<VolumeRow> ReadVolumes() {
            var result=new List<VolumeRow>();
            foreach(var d in DriveInfo.GetDrives()) try { if(d.DriveType==DriveType.Fixed && d.IsReady) result.Add(new VolumeRow { Name=d.Name,Label=d.VolumeLabel,Total=d.TotalSize,Free=d.TotalFreeSpace,Format=d.DriveFormat }); } catch { }
            return result;
        }
        public static void Log(Exception e) { try { Directory.CreateDirectory(Preferences.Folder); File.AppendAllText(Path.Combine(Preferences.Folder,"error.log"),DateTime.Now.ToString("s")+" "+e+Environment.NewLine); } catch { } }
        public void Dispose() { lock(gate) { disposed=true; if(timer!=null)timer.Dispose(); disk.Dispose();Thermals.Dispose(); } }
    }
}
