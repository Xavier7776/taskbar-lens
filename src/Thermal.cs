using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace StatsWindows {
    // All hardware APIs in this file are reads. No fan, power, clock, EC-write or driver-install APIs.
    public sealed class ThermalReader : IDisposable {
        readonly object stateLock=new object();
        readonly NvmlReader nvml=new NvmlReader();
        readonly AmdCpu amd = new AmdCpu();
        readonly WindowsGpu windows = new WindowsGpu();
        LenovoTemperatures lenovo;
        string usageSource = "";
        DateTime nextMonitorProbe = DateTime.MinValue;
        bool initialized,disposed,requestPending;
        double helperCpu=double.NaN,helperGpu=double.NaN;
        DateTime helperAt=DateTime.MinValue,lastRead=DateTime.MinValue;
        double cpu=double.NaN,gpu=double.NaN,gpuLoad=double.NaN;
        string gpuName="GPU",cpuStatus="正在检测温度接口",cpuSource="",gpuSource="";
        NamedPipeServerStream helperPipe;
        public string AuthorizationStatus { get { lock(stateLock)return requestPending?"等待 Windows 管理员确认…":cpuStatus; } }
        public void Read(Snapshot snapshot) {
            if((DateTime.UtcNow-lastRead).TotalMilliseconds>=1900) {
                lastRead=DateTime.UtcNow;cpu=gpu=gpuLoad=double.NaN;cpuSource=gpuSource="";
                if(!initialized) {
                    initialized=true;lenovo=new LenovoTemperatures();
                    cpuStatus=lenovo.AccessDenied?"需要管理员授权读取 CPU 温度":lenovo.Available?"":"此设备未提供可用的 CPU 温度传感器";
                }
                double lc,lg;lenovo.Read(out lc,out lg);
                if(Valid(lc)){cpu=lc;cpuSource="Lenovo ACPI / WMI";cpuStatus="";}
                lock(stateLock) {
                    if((DateTime.UtcNow-helperAt).TotalSeconds<7) {
                        if(Valid(helperCpu)){cpu=helperCpu;cpuSource="Lenovo WMI · 已授权";cpuStatus="";}
                        if(Valid(helperGpu))lg=helperGpu;
                    }
                }
                if (!Valid(cpu)) {
                    cpu = amd.Read();
                    if (Valid(cpu)) cpuSource = "AMD ADL · CPU";
                }
                if (!Valid(cpu) && DateTime.UtcNow >= nextMonitorProbe) {
                    cpu = ReadMonitorCpu();
                    if (Valid(cpu)) cpuSource = "LibreHardwareMonitor · WMI";
                    else nextMonitorProbe = DateTime.UtcNow.AddSeconds(60);
                }
                nvml.Read(out gpu, out gpuLoad, out gpuName);
                usageSource = gpuSource = "";
                if (Valid(gpu)) {
                    gpuSource = "NVIDIA NVML";
                    if (!Double.IsNaN(gpuLoad)) usageSource = gpuSource;
                } else {
                    windows.Read(out gpu, out gpuLoad, out gpuName);
                    if (Valid(gpu)) gpuSource = "Windows WDDM";
                    if (!Double.IsNaN(gpuLoad)) usageSource = "Windows GPU Engine";
                    // Never combine an unidentified OEM temperature with another GPU's counters.
                    if (!Valid(gpu) && Double.IsNaN(gpuLoad) && Valid(lg)) {
                        gpu = lg;
                        gpuSource = "Lenovo ACPI / WMI";
                    }
                }
                if (!Valid(cpu) && String.IsNullOrEmpty(cpuStatus)) cpuStatus = "CPU 温度暂不可用";
            }
            snapshot.CpuTemperature=cpu;snapshot.GpuTemperature=gpu;snapshot.GpuUsage=gpuLoad;snapshot.GpuName=gpuName;
            snapshot.CpuTemperatureSource=cpuSource;snapshot.GpuTemperatureSource=gpuSource;
            snapshot.GpuUsageSource = usageSource;
            snapshot.CanAuthorizeTemperature = !Valid(cpu) && lenovo != null && (lenovo.Available || lenovo.AccessDenied);
            snapshot.TemperatureStatus=Valid(cpu)?"":AuthorizationStatus;
        }
        // Optional read-only integration. Do not start another monitor or load a kernel driver.
        internal static bool IsPackageSensor(string parent, string name) {
            return (parent.StartsWith("/intelcpu/", StringComparison.OrdinalIgnoreCase) ||
                    parent.StartsWith("/amdcpu/", StringComparison.OrdinalIgnoreCase)) &&
                (name == "CPU Package" || name == "Core (Tctl/Tdie)" || name == "CPU (Tctl/Tdie)");
        }
        static double ReadMonitorCpu() {
            try {
                var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(1) };
                using (var search = new ManagementObjectSearcher(new ManagementScope(@"root\LibreHardwareMonitor"),
                    new ObjectQuery("SELECT Parent, Name, Value FROM Sensor WHERE SensorType='Temperature'"), options))
                using (var rows = search.Get()) {
                    foreach (ManagementObject row in rows) using (row) {
                        if (!IsPackageSensor(Convert.ToString(row["Parent"]), Convert.ToString(row["Name"]))) continue;
                        double value = Convert.ToDouble(row["Value"], CultureInfo.InvariantCulture);
                        if (Valid(value)) return value;
                    }
                }
            } catch (ManagementException) { }
            catch (UnauthorizedAccessException) { }
            catch (COMException) { }
            catch (FormatException) { }
            return double.NaN;
        }
        public static bool Valid(double temperature) { return !Double.IsNaN(temperature)&&!Double.IsInfinity(temperature)&&temperature>0&&temperature<=150; }
        public void RequestAuthorization(IntPtr owner) {
            lock(stateLock){if(disposed||requestPending||lenovo==null||(!lenovo.Available&&!lenovo.AccessDenied))return;if(helperPipe!=null&&helperPipe.IsConnected)return;requestPending=true;cpuStatus="等待 Windows 管理员确认…";}
            var authorizationThread=new Thread(delegate() {
                NamedPipeServerStream pipe=null;
                IntPtr helperProcess=IntPtr.Zero;
                int comResult=CoInitializeEx(IntPtr.Zero,2|4);
                try {
                    RecordAuthorization("request", "owner="+owner);
                    string pipeName="StatsWindows.Thermal."+Guid.NewGuid().ToString("N");
                    var security=new PipeSecurity();security.SetAccessRuleProtection(true,false);
                    security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
                    security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null),PipeAccessRights.ReadWrite,AccessControlType.Allow));
                    pipe=new NamedPipeServerStream(pipeName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,security);
                    lock(stateLock){if(disposed){pipe.Dispose();return;}helperPipe=pipe;}
                    var connection=pipe.BeginWaitForConnection(null,null);
                    var launch=new ShellExecuteInfo { Size=Marshal.SizeOf(typeof(ShellExecuteInfo)),Mask=0x00000040|0x00000100|0x00004000,Owner=owner,Verb="runas",File=Process.GetCurrentProcess().MainModule.FileName,Parameters="--thermal-helper "+pipeName+" "+Process.GetCurrentProcess().Id,Directory=AppDomain.CurrentDomain.BaseDirectory,Show=0 };
                    RecordAuthorization("shell-start","STA; runas; visible owner; helper hidden");
                    if(!ShellExecuteEx(ref launch))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    helperProcess=launch.Process;
                    RecordAuthorization("shell-success","process handle="+helperProcess);
                    FinishConnection(pipe,connection,helperProcess,()=>disposed);
                    RecordAuthorization("helper-connected","");
                    var reader=new StreamReader(pipe,Encoding.UTF8,false,1024,true);var writer=new StreamWriter(pipe,new UTF8Encoding(false),1024,true){AutoFlush=true};
                    lock(stateLock){requestPending=false;cpuStatus="正在读取 CPU 温度…";}
                    bool firstSample=true;while(!disposed&&pipe.IsConnected) {
                        writer.WriteLine("sample");string line=ReadBoundedLine(reader,2048);if(line==null)break;
                        string[] fields=line.Split('|');double c,g;
                        if((fields.Length!=2&&fields.Length!=3)||!Double.TryParse(fields[0],NumberStyles.Float,CultureInfo.InvariantCulture,out c)||!Double.TryParse(fields[1],NumberStyles.Float,CultureInfo.InvariantCulture,out g))throw new InvalidDataException("温度辅助进程返回无效数据");
                        lock(stateLock){helperCpu=Valid(c)?c:double.NaN;helperGpu=Valid(g)?g:double.NaN;helperAt=DateTime.UtcNow;cpuStatus=Valid(c)?"":"已授权，但尚未读取到有效 CPU 温度";}
                        if(firstSample){firstSample=false;RecordAuthorization("first-sample","CPU="+c.ToString(CultureInfo.InvariantCulture)+"; GPU="+g.ToString(CultureInfo.InvariantCulture));if(fields.Length==3)RecordAuthorization("sensor-details",fields[2]);}
                        for(int i=0;i<20&&!disposed;i++)Thread.Sleep(100);
                    }
                } catch(System.ComponentModel.Win32Exception e){RecordAuthorization("shell-error",e.NativeErrorCode+": "+e.Message);lock(stateLock)cpuStatus=e.NativeErrorCode==1223?"Windows 未完成授权（1223）· 点击重新读取":"管理员授权失败："+e.Message;}
                catch(Exception e){RecordAuthorization("error",e.ToString());lock(stateLock)if(!disposed)cpuStatus=e.Message;}
                finally{lock(stateLock){requestPending=false;if(Object.ReferenceEquals(helperPipe,pipe))helperPipe=null;}if(pipe!=null)pipe.Dispose();if(helperProcess!=IntPtr.Zero)CloseHandle(helperProcess);if(comResult>=0)CoUninitialize();}
            });
            authorizationThread.IsBackground=true;authorizationThread.SetApartmentState(ApartmentState.STA);authorizationThread.Start();
        }
        internal static void FinishConnection(NamedPipeServerStream pipe,IAsyncResult connection,IntPtr helperProcess,Func<bool> cancelled){
            using(var connected=connection.AsyncWaitHandle){
                var deadline=DateTime.UtcNow.AddSeconds(60);
                while(!connected.WaitOne(200)){
                    if(cancelled())throw new OperationCanceledException();
                    uint exitCode;if(helperProcess!=IntPtr.Zero&&GetExitCodeProcess(helperProcess,out exitCode)&&exitCode!=259)throw new InvalidOperationException("温度辅助进程提前退出，代码 "+exitCode);
                    if(DateTime.UtcNow>=deadline)throw new TimeoutException("授权连接超时，可点击重新授权");
                }
                // EndWaitForConnection still uses the async wait handle; dispose it only afterwards.
                pipe.EndWaitForConnection(connection);
            }
        }
        static void RecordAuthorization(string stage,string detail){try{Directory.CreateDirectory(Preferences.Folder);File.AppendAllText(Path.Combine(Preferences.Folder,"authorization.log"),DateTime.Now.ToString("s")+" "+stage+" "+detail+Environment.NewLine);}catch{}}
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct ShellExecuteInfo{public int Size;public uint Mask;public IntPtr Owner;[MarshalAs(UnmanagedType.LPWStr)]public string Verb;[MarshalAs(UnmanagedType.LPWStr)]public string File;[MarshalAs(UnmanagedType.LPWStr)]public string Parameters;[MarshalAs(UnmanagedType.LPWStr)]public string Directory;public int Show;public IntPtr Instance,IdList;[MarshalAs(UnmanagedType.LPWStr)]public string Class;public IntPtr ClassKey;public uint HotKey;public IntPtr Icon,Process;}
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool ShellExecuteEx(ref ShellExecuteInfo launch);
        [DllImport("kernel32.dll")]static extern bool GetExitCodeProcess(IntPtr process,out uint code);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
        [DllImport("ole32.dll")]static extern int CoInitializeEx(IntPtr reserved,uint flags);
        [DllImport("ole32.dll")]static extern void CoUninitialize();
        internal static string ReadBoundedLine(TextReader reader,int limit){var text=new StringBuilder();for(int i=0;i<=limit;i++){int ch=reader.Read();if(ch<0)return text.Length==0?null:text.ToString();if(ch=='\n')return text.ToString().TrimEnd('\r');if(i==limit)throw new InvalidDataException("温度消息过长");text.Append((char)ch);}return null;}
        public static int RunHelper(string pipeName,string parentText,Action<Exception> reportError=null) {
            int parentId;Guid suffix;
            bool served=false;
            if(!pipeName.StartsWith("StatsWindows.Thermal.",StringComparison.Ordinal)||!Guid.TryParseExact(pipeName.Substring(21),"N",out suffix)||!Int32.TryParse(parentText,out parentId))return 3;
            try {
                using(var pipe=new NamedPipeClientStream(".",pipeName,PipeDirection.InOut,PipeOptions.None,TokenImpersonationLevel.Anonymous)) {
                    pipe.Connect(10000);uint serverId;
                    if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(),out serverId)||serverId!=parentId)return 4;
                    using(var parent=Process.GetProcessById(parentId))if(!String.Equals(parent.MainModule.FileName,Process.GetCurrentProcess().MainModule.FileName,StringComparison.OrdinalIgnoreCase))return 4;
                    using(var source=new LenovoTemperatures())using(var reader=new StreamReader(pipe,Encoding.UTF8,false,1024,true))using(var writer=new StreamWriter(pipe,new UTF8Encoding(false),1024,true){AutoFlush=true}) {
                        string request;while((request=ReadBoundedLine(reader,16))=="sample"){double c,g;source.Read(out c,out g);writer.WriteLine(c.ToString(CultureInfo.InvariantCulture)+"|"+g.ToString(CultureInfo.InvariantCulture)+"|"+source.Diagnostic.Replace('|','/').Replace('\r',' ').Replace('\n',' '));served=true;}
                    }
                }
                return 0;
            }catch(IOException e){if(!served&&reportError!=null)reportError(e);return served?0:5;}
            catch(Exception e){if(reportError!=null)reportError(e);return 5;}
        }
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetNamedPipeServerProcessId(IntPtr pipe,out uint processId);
        public void Dispose(){disposed=true;lock(stateLock){if(helperPipe!=null)helperPipe.Dispose();}if(lenovo!=null)lenovo.Dispose();nvml.Dispose();windows.Dispose();amd.Dispose();}
    }
    internal sealed class LenovoTemperatures : IDisposable {
        ManagementObject device,fan;
        public bool AccessDenied,Available;
        public string Diagnostic="";
        string deviceError="",fanError="";
        public LenovoTemperatures() {
            fan=Open("LENOVO_FAN_METHOD",out fanError);device=Open("LENOVO_GAMEZONE_DATA",out deviceError);Available=fan!=null||device!=null;
        }
        ManagementObject Open(string name,out string error){
            error="";try {
                var options=new EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),ReturnImmediately=false};
                using(var search=new ManagementObjectSearcher(new ManagementScope(@"root\WMI"),new ObjectQuery("SELECT * FROM "+name),options))using(var rows=search.Get())foreach(ManagementObject item in rows)return item;
                error="no instance";
            }catch(UnauthorizedAccessException){AccessDenied=true;error="AccessDenied";}
            catch(ManagementException e){AccessDenied|=e.ErrorCode==ManagementStatus.AccessDenied;error=e.ErrorCode+": "+e.Message;}
            catch(Exception e){error=e.GetType().Name+": "+e.Message;}
            return null;
        }
        public void Read(out double cpu,out double gpu) {
            cpu=gpu=double.NaN;Diagnostic="";
            if(fan!=null){cpu=ReadFan(3);gpu=ReadFan(4);Diagnostic="Fan sensor 3="+cpu.ToString(CultureInfo.InvariantCulture)+"; sensor 4="+gpu.ToString(CultureInfo.InvariantCulture)+"; "+fanError;}else Diagnostic="Fan interface: "+fanError;
            if(!ThermalReader.Valid(cpu)||!ThermalReader.Valid(gpu)){
                if(device!=null){double c=ReadOne("GetCPUTemp"),g=ReadOne("GetGPUTemp");Diagnostic+="; GameZone CPU="+c.ToString(CultureInfo.InvariantCulture)+"; GPU="+g.ToString(CultureInfo.InvariantCulture)+"; "+deviceError;if(!ThermalReader.Valid(cpu))cpu=c;if(!ThermalReader.Valid(gpu))gpu=g;}else Diagnostic+="; GameZone interface: "+deviceError;
            }
            if(!ThermalReader.Valid(cpu))cpu=double.NaN;if(!ThermalReader.Valid(gpu))gpu=double.NaN;
            if(Diagnostic.Length>1500)Diagnostic=Diagnostic.Substring(0,1500);
        }
        double ReadFan(byte id){try{using(var input=fan.GetMethodParameters("Fan_GetCurrentSensorTemperature")){input["SensorID"]=id;using(var result=fan.InvokeMethod("Fan_GetCurrentSensorTemperature",input,new InvokeMethodOptions{Timeout=TimeSpan.FromSeconds(3)}))return Convert.ToDouble(result["CurrentSensorTemperature"],CultureInfo.InvariantCulture);}}catch(Exception e){fanError=e.GetType().Name+": "+e.Message;return double.NaN;}}
        double ReadOne(string name){try{using(var result=device.InvokeMethod(name,null,new InvokeMethodOptions{Timeout=TimeSpan.FromSeconds(3)}))return Convert.ToDouble(result["Data"],CultureInfo.InvariantCulture);}catch(Exception e){deviceError=e.GetType().Name+": "+e.Message;return double.NaN;}}
        public void Dispose(){if(device!=null)device.Dispose();if(fan!=null)fan.Dispose();}
    }
    internal sealed class NvmlReader : IDisposable {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Initialize();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Count(out uint count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Device(uint index,out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Temperature(IntPtr device,uint sensor,out uint temperature);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int DeviceName(IntPtr device,StringBuilder name,uint length);
        [StructLayout(LayoutKind.Sequential)]struct Utilization {public uint Gpu,Memory;}
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Usage(IntPtr device,out Utilization rates);
        IntPtr library;Initialize shutdown;Count getCount;Device getDevice;Temperature getTemperature;DeviceName getName;Usage getUsage;
        bool attempted,active;
        T Load<T>(string name)where T:class{IntPtr address=GetProcAddress(library,name);return address==IntPtr.Zero?null:Marshal.GetDelegateForFunctionPointer(address,typeof(T))as T;}
        void Open(){if(attempted)return;attempted=true;try{library=LoadLibraryEx(Path.Combine(Environment.SystemDirectory,"nvml.dll"),IntPtr.Zero,0x00000100|0x00000800);if(library==IntPtr.Zero)return;var init=Load<Initialize>("nvmlInit_v2");shutdown=Load<Initialize>("nvmlShutdown");getCount=Load<Count>("nvmlDeviceGetCount_v2");getDevice=Load<Device>("nvmlDeviceGetHandleByIndex_v2");getTemperature=Load<Temperature>("nvmlDeviceGetTemperature");getName=Load<DeviceName>("nvmlDeviceGetName");getUsage=Load<Usage>("nvmlDeviceGetUtilizationRates");active=init!=null&&getCount!=null&&getDevice!=null&&getTemperature!=null&&init()==0;}catch{active=false;}}
        public void Read(out double temperature,out double usage,out string name){temperature=usage=double.NaN;name="GPU";Open();if(!active)return;try{uint count;if(getCount(out count)!=0)return;for(uint i=0;i<Math.Min(32,count);i++){IntPtr device;if(getDevice(i,out device)!=0)continue;uint t;Utilization u;double load=getUsage!=null&&getUsage(device,out u)==0?u.Gpu:double.NaN;if(getTemperature(device,0,out t)!=0||!ThermalReader.Valid(t))continue;if(!ThermalReader.Valid(temperature)||(!Double.IsNaN(load)&&(Double.IsNaN(usage)||load>usage))){temperature=t;usage=load;var label=new StringBuilder(128);if(getName!=null&&getName(device,label,128)==0)name=label.ToString();}}}catch{temperature=usage=double.NaN;}}
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]static extern IntPtr GetProcAddress(IntPtr library,string name);
        [DllImport("kernel32.dll")]static extern bool FreeLibrary(IntPtr library);
        public void Dispose(){if(active&&shutdown!=null)shutdown();active=false;if(library!=IntPtr.Zero){FreeLibrary(library);library=IntPtr.Zero;}}
    }
}
