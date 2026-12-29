using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using Drawing=System.Drawing;
using Forms=System.Windows.Forms;

namespace StatsWindows {
    public sealed class AppController : IDisposable {
        public readonly Preferences Preferences;
        public readonly SystemMonitor Monitor;
        public readonly MainWindow Main;
        public readonly TaskbarStrip Taskbar;
        public bool ShuttingDown;
        public static readonly uint ShowMessage=Native.RegisterWindowMessage("StatsWindows.ShowMain.0.1");
        public static readonly uint PopupMessage=Native.RegisterWindowMessage("StatsWindows.ShowPopup.0.2");
        public static readonly uint CaptureMessage=Native.RegisterWindowMessage("StatsWindows.Capture.0.2");
        readonly Dictionary<string,Forms.NotifyIcon> icons=new Dictionary<string,Forms.NotifyIcon>();
        readonly Dictionary<string,string> iconLabels=new Dictionary<string,string>();
        PopupWindow popup;
        public AppController(bool background):this(background,null,true){}
        internal AppController(bool background,Preferences preferences,bool enableShell) {
            Preferences=preferences??Preferences.Load();Palette.Apply(Preferences.Theme);Monitor=new SystemMonitor(Preferences);
            Main=new MainWindow(this);Application.Current.MainWindow=Main;
            new WindowInteropHelper(Main).EnsureHandle();if(enableShell){UpdateTray();Taskbar=new TaskbarStrip(this);}
            Monitor.Updated+=OnSample;
            SystemEvents.UserPreferenceChanged+=OnSystemPreference;
            if(!background&&!Preferences.StartHidden)Main.Show();
            if(preferences==null)try{Preferences.Save();}catch(Exception e){SystemMonitor.Log(e);}
        }
        void OnSample(Snapshot s) {
            if(ShuttingDown)return;
            Application.Current.Dispatcher.BeginInvoke(new Action(()=> {
                if(ShuttingDown)return;
                if(Main.IsVisible)Main.Update(s);
                if(popup!=null&&popup.IsVisible)popup.Update(s);
                if(Taskbar!=null)Taskbar.Update(s);
                RenderIcons(s);
            }));
        }
        public void Dispatch(Action action){if(!ShuttingDown)Application.Current.Dispatcher.BeginInvoke(action);}
        public void RequestTemperatureAccess(){ShowMain("Overview");Monitor.Thermals.RequestAuthorization(new WindowInteropHelper(Main).Handle);}
        public void SaveDiagnostics(){string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"diagnostics");Taskbar.SaveDiagnostics(folder);var s=Monitor.Latest;File.WriteAllText(Path.Combine(folder,"temperatures.txt"),"CPU="+TaskbarStrip.Temperature(s.CpuTemperature)+"; GPU="+TaskbarStrip.Temperature(s.GpuTemperature)+"; "+s.TemperatureStatus+"\n"+s.CpuTemperatureSource+" | "+s.GpuName+" | "+s.GpuTemperatureSource+" | "+s.GpuUsageSource+" "+s.GpuUsage+"%");}
        void OnSystemPreference(object sender,UserPreferenceChangedEventArgs e) {
            if(ShuttingDown||Preferences.Theme!="System")return;
            Application.Current.Dispatcher.BeginInvoke(new Action(()=>{bool before=Palette.Dark;Palette.Apply("System");if(before!=Palette.Dark){if(popup!=null)popup.CloseSafely();Main.Rebuild();}}));
        }
        public void ShowMain(string module) { Main.Show();if(Main.WindowState==WindowState.Minimized)Main.WindowState=WindowState.Normal;Main.Navigate(module);Main.Activate(); }
        public void OpenPopup(string module,bool atTray,Rect? anchor=null) {
            var previous=popup;popup=null;if(previous!=null)previous.CloseSafely();
            var next=new PopupWindow(module,this,atTray,anchor);popup=next;
            next.Closed+=delegate {if(Object.ReferenceEquals(popup,next))popup=null;};
            next.Show();if(!next.IsClosing)next.Activate();
        }
        public void PreferenceChanged(bool appearance,bool interval) {
            try { Preferences.Save(); } catch(Exception e) {MessageBox.Show("无法保存设置："+e.Message,"Stats",MessageBoxButton.OK,MessageBoxImage.Warning);}
            if(interval)Monitor.SetInterval();
            if(Taskbar!=null)Taskbar.RefreshPosition();
            if(appearance) { Palette.Apply(Preferences.Theme);if(popup!=null)popup.CloseSafely();Main.Rebuild(); }
            UpdateTray();
        }
        void UpdateTray() {
            var desired=new HashSet<string>(Preferences.TrayModules.Where(k=>new[]{"CPU","RAM","Disk","Net"}.Contains(k)));
            if(desired.Count==0)desired.Add("Stats");
            foreach(string key in icons.Keys.ToArray())if(!desired.Contains(key)) { var icon=icons[key];icon.Visible=false;if(icon.Icon!=null)icon.Icon.Dispose();if(icon.ContextMenuStrip!=null)icon.ContextMenuStrip.Dispose();icon.Dispose();icons.Remove(key);iconLabels.Remove(key); }
            foreach(string key in desired)if(!icons.ContainsKey(key)) {
                string module=key;var icon=new Forms.NotifyIcon();icon.Text="Stats · "+(key=="Stats"?"系统监控":UI.Name(key));
                icon.Icon=MakeIcon(module,"—");
                icon.MouseClick+=delegate(object sender,Forms.MouseEventArgs e) { if(e.Button==Forms.MouseButtons.Left) { var point=Forms.Cursor.Position;OpenPopup(module=="Stats"?"Overview":module,true,new Rect(point.X,point.Y,1,1)); } };
                Rect? menuAnchor=null;var menu=new Forms.ContextMenuStrip();menu.Opening+=delegate{var point=Forms.Cursor.Position;menuAnchor=new Rect(point.X,point.Y,1,1);};menu.Items.Add("打开 Stats",null,delegate{ShowMain("Overview");});menu.Items.Add("设置…",null,delegate{ShowMain("Settings");});menu.Items.Add(new Forms.ToolStripSeparator());
                foreach(string choice in new[]{"CPU","GPU","RAM","Disk","Net"}) {string target=choice;menu.Items.Add(UI.Name(choice),null,delegate{OpenPopup(target,true,menuAnchor);});}
                var authorize=menu.Items.Add("授权读取 CPU 温度…",null,delegate{RequestTemperatureAccess();});
                menu.Opening+=delegate {authorize.Available=Monitor.Latest.CanAuthorizeTemperature;};
                menu.Items.Add(new Forms.ToolStripSeparator());menu.Items.Add("退出 Stats",null,delegate{Exit();});icon.ContextMenuStrip=menu;icons[key]=icon;icon.Visible=true;
            }
            RenderIcons(Monitor.Latest);
        }
        void RenderIcons(Snapshot s) {
            foreach(var pair in icons) {
                string key=pair.Key,text="—",tooltip="Stats";
                if(key=="CPU") {text=s.CpuReady?s.Cpu.ToString("0"):"—";tooltip="CPU "+text+"% · 用户 "+s.User.ToString("0.0")+"% · 系统 "+s.Kernel.ToString("0.0")+"%";}
                else if(key=="RAM") {text=s.MemoryReady?s.MemoryPercent.ToString("0"):"—";tooltip="内存 "+text+"% · "+Units.Bytes(s.MemoryTotal-s.MemoryAvailable)+" / "+Units.Bytes(s.MemoryTotal);}
                else if(key=="Disk") {text=s.Volumes.Count>0?s.Volumes[0].UsedPercent.ToString("0"):"—";tooltip="磁盘 "+(s.Volumes.Count>0?s.Volumes[0].Name+" 已用 "+text+"%":"不可用")+" · 读取 "+(s.DiskReady?Units.Rate(s.DiskRead):"不可用");}
                else if(key=="Net") {text=s.NetworkReady?CompactRate(s.Download):"—";tooltip="网络 ↓ "+(s.NetworkReady?Units.Rate(s.Download):"未连接")+" ↑ "+(s.NetworkReady?Units.Rate(s.Upload):"—");}
                else {text="S";tooltip="CPU "+TaskbarStrip.Temperature(s.CpuTemperature)+" · GPU "+TaskbarStrip.Temperature(s.GpuTemperature)+" · 点击展开";}
                string previous;
                if(!iconLabels.TryGetValue(key,out previous)||previous!=text){var old=pair.Value.Icon;pair.Value.Icon=MakeIcon(key,text);if(old!=null)old.Dispose();iconLabels[key]=text;}
                pair.Value.Text=tooltip.Length>63?tooltip.Substring(0,63):tooltip;
            }
        }
        static string CompactRate(double b) { if(b>=1048576)return (b/1048576).ToString(b>=10485760?"0":"0.0")+"M";if(b>=1024)return (b/1024).ToString("0")+"K";return "0K"; }
        static Drawing.Icon MakeIcon(string module,string value) {
            using(var bitmap=new Drawing.Bitmap(32,32)) using(var g=Drawing.Graphics.FromImage(bitmap)) {
                g.Clear(Drawing.Color.Transparent);g.TextRenderingHint=Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                var blue=Drawing.Color.FromArgb(0,133,255);var color=Palette.Dark?Drawing.Color.White:Drawing.Color.FromArgb(40,44,52);
                // Notification-area metrics use a neutral backplate so taskbar and app themes can differ.
                using(var back=new Drawing.SolidBrush(Drawing.Color.FromArgb(242,245,250)))g.FillRectangle(back,0,0,32,32);
                using(var brush=new Drawing.SolidBrush(blue))g.FillRectangle(brush,0,0,3,32);
                using(var labelFont=new Drawing.Font("Segoe UI",6.4f,Drawing.FontStyle.Bold,Drawing.GraphicsUnit.Pixel))
                using(var numberFont=new Drawing.Font("Segoe UI",value.Length>3?13:17,Drawing.FontStyle.Bold,Drawing.GraphicsUnit.Pixel))
                using(var brush=new Drawing.SolidBrush(Drawing.Color.FromArgb(28,34,44))) {
                    var format=new Drawing.StringFormat { Alignment=Drawing.StringAlignment.Center,LineAlignment=Drawing.StringAlignment.Center };
                    g.DrawString(module=="Stats"?"STATS":module=="Disk"?"SSD":module=="Net"?"NET":module,labelFont,brush,new Drawing.RectangleF(3,0,29,10),format);
                    g.DrawString(value,numberFont,brush,new Drawing.RectangleF(3,8,29,24),format);
                }
                IntPtr handle=bitmap.GetHicon();try { return (Drawing.Icon)Drawing.Icon.FromHandle(handle).Clone(); } finally { Native.DestroyIcon(handle); }
            }
        }
        public bool StartupEnabled { get { try {using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))return key!=null&&key.GetValue("StatsWindows")!=null;}catch{return false;} } }
        public void SetStartup(bool enabled) {
            try {using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) {
                if(enabled)key.SetValue("StatsWindows","\""+Process.GetCurrentProcess().MainModule.FileName+"\" --background");else key.DeleteValue("StatsWindows",false);
            }}catch(Exception e){MessageBox.Show("无法修改启动项："+e.Message,"Stats",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
        public void Exit() { if(ShuttingDown)return;ShuttingDown=true;Dispose();Application.Current.Shutdown(); }
        public void Dispose() {ShuttingDown=true;SystemEvents.UserPreferenceChanged-=OnSystemPreference;Monitor.Updated-=OnSample;Monitor.Dispose();if(Taskbar!=null)Taskbar.Dispose();if(popup!=null)popup.CloseSafely();foreach(var icon in icons.Values){icon.Visible=false;if(icon.Icon!=null)icon.Icon.Dispose();if(icon.ContextMenuStrip!=null)icon.ContextMenuStrip.Dispose();icon.Dispose();}icons.Clear();}
    }
    public static class Program {
        [STAThread]
        public static int Main(string[] args) {
            try{Native.SetProcessDpiAwarenessContext(new IntPtr(-4));}catch{Native.SetProcessDPIAware();}
            if(args.Length==3&&args[0]=="--thermal-helper")return ThermalReader.RunHelper(args[1],args[2]);
            if(args.Contains("--self-test"))return Diagnostics.Run();
            bool created;
            using(var mutex=new Mutex(true,@"Local\StatsWindows.0.1",out created)) {
                if(!created){Native.PostMessage(new IntPtr(0xffff),args.Contains("--capture-diagnostics")?AppController.CaptureMessage:args.Contains("--show")?AppController.ShowMessage:AppController.PopupMessage,IntPtr.Zero,IntPtr.Zero);return 0;}
                var application=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                AppController controller=null;
                application.DispatcherUnhandledException+=delegate(object sender,System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e) {
                    SystemMonitor.Log(e.Exception);MessageBox.Show("Stats 遇到错误："+e.Exception.Message,"Stats",MessageBoxButton.OK,MessageBoxImage.Error);e.Handled=true;
                };
                try {controller=new AppController(args.Contains("--background"));if(args.Contains("--show"))controller.ShowMain("Overview");if(args.Contains("--authorize-temperature"))controller.RequestTemperatureAccess();application.Run();return 0;}
                catch(Exception e){SystemMonitor.Log(e);MessageBox.Show(e.ToString(),"Stats 启动失败");return 1;}
                finally{if(controller!=null)controller.Dispose();mutex.ReleaseMutex();}
            }
        }
    }
    public static class Diagnostics {
        static string Reading(double value) {
            return Double.IsNaN(value) || Double.IsInfinity(value) ? "null" : value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }
        public static int Run() {
            string report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test.json");
            var preferences=new Preferences();var samples=new List<Snapshot>();
            using(var monitor=new SystemMonitor(preferences)) {
                monitor.Updated+=sample=>{lock(samples)samples.Add(sample);};
                Thread.Sleep(4200);
                var s=monitor.Latest;bool ok=s.CpuReady&&s.MemoryReady&&s.Cpu>=0&&s.Cpu<=100&&s.MemoryTotal>s.MemoryAvailable&&s.Cores.Length>0&&s.Volumes.Count>0&&s.History.Count>=2&&s.Processes.Count>0;
                string json="{\n  \"passed\": "+ok.ToString().ToLowerInvariant()+",\n  \"cpu\": "+s.Cpu.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+",\n  \"cpuTemperatureC\": "+Reading(s.CpuTemperature)+",\n  \"gpuTemperatureC\": "+Reading(s.GpuTemperature)+",\n  \"gpuUsagePercent\": "+Reading(s.GpuUsage)+",\n  \"logicalProcessors\": "+s.Cores.Length+",\n  \"memoryTotalBytes\": "+s.MemoryTotal+",\n  \"memoryAvailableBytes\": "+s.MemoryAvailable+",\n  \"volumes\": "+s.Volumes.Count+",\n  \"accessibleProcesses\": "+s.Processes.Count+",\n  \"historySamples\": "+s.History.Count+",\n  \"networkReady\": "+s.NetworkReady.ToString().ToLowerInvariant()+",\n  \"diskCountersReady\": "+s.DiskReady.ToString().ToLowerInvariant()+"\n}";
                File.WriteAllText(report,json);return ok?0:2;
            }
        }
    }
}
