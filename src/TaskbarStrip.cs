using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using Forms=System.Windows.Forms;
using Microsoft.Win32;

namespace StatsWindows {
    // A window owned by this process, parented into Explorer's taskbar. No DLL injection,
    // Explorer patching, host-window resizing or persistent taskbar registry modifications.
    public sealed class TaskbarStrip : Forms.NativeWindow,IDisposable {
        readonly AppController controller;
        readonly Forms.Timer timer=new Forms.Timer();
        IntPtr taskbar;
        bool scanning,disposed,layoutReady;
        DateTime lastScan=DateTime.MinValue;
        Snapshot snapshot=new Snapshot();
        List<BarRect> protectedAreas=new List<BarRect>();
        float dpi=1;
        int desiredWidth;
        int width,height;
        System.Windows.Rect? menuAnchor;
        readonly Forms.ContextMenuStrip contextMenu;
        bool IsHandleCreated{get{return Handle!=IntPtr.Zero&&IsWindow(Handle);}}
        bool Visible{set{if(IsHandleCreated)ShowWindow(Handle,value?4:0);}}
        public string Status { get;private set; }
        public TaskbarStrip(AppController controller) {
            this.controller=controller;
            var menu=new Forms.ContextMenuStrip();menu.Items.Add("展开监控面板",null,delegate{controller.OpenPopup("Overview",true,menuAnchor);});menu.Items.Add("设置…",null,delegate{controller.ShowMain("Settings");});
            var authorize=menu.Items.Add("授权读取 CPU 温度…",null,delegate{controller.RequestTemperatureAccess();});
            menu.Opening+=delegate{authorize.Available=snapshot.CanAuthorizeTemperature;};menu.Items.Add(new Forms.ToolStripSeparator());menu.Items.Add("退出 Stats",null,delegate{controller.Exit();});contextMenu=menu;
            timer.Interval=2000;timer.Tick+=delegate{RefreshPosition();};timer.Start();RefreshPosition();
        }
        // Explorer's Windows 11 XAML taskbar can occlude a normal GDI child even
        // while it remains visible to hit testing. Give our child its own surface.
        Forms.CreateParams CreateParams {get{return new Forms.CreateParams{Caption="Stats 任务栏监控",Parent=taskbar,Style=unchecked((int)0x54000000),ExStyle=0x08080080};}}
        void Invalidate(){if(IsHandleCreated&&width>0&&height>0)RenderLayered();}
        void RenderLayered(){
            using(var image=new Bitmap(width,height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
                using(var g=Graphics.FromImage(image))PaintStrip(g,width,height,dpi,snapshot);
                IntPtr dc=CreateCompatibleDC(IntPtr.Zero),bitmap=IntPtr.Zero,previous=IntPtr.Zero;
                try{
                    bitmap=image.GetHbitmap(Color.FromArgb(0));previous=SelectObject(dc,bitmap);
                    var size=new NativeSize{Width=width,Height=height};var origin=new NativePoint();var blend=new BlendFunction{Alpha=255,Format=1};
                    if(!UpdateLayeredWindow(Handle,IntPtr.Zero,IntPtr.Zero,ref size,dc,ref origin,0,ref blend,2))Status="任务栏绘制失败（"+Marshal.GetLastWin32Error()+"）";
                }finally{if(previous!=IntPtr.Zero)SelectObject(dc,previous);if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);if(dc!=IntPtr.Zero)DeleteDC(dc);}
            }
        }
        public void Update(Snapshot value){snapshot=value;if(IsHandleCreated)Invalidate();}
        public void RefreshPosition() {
            if(disposed)return;
            if(!controller.Preferences.TaskbarEnabled){if(IsHandleCreated)Visible=false;Status="已关闭任务栏监控条";return;}
            IntPtr host=FindWindow("Shell_TrayWnd",null);if(host==IntPtr.Zero){Status="等待 Windows 任务栏";return;}
            if(host!=taskbar){if(IsHandleCreated)DestroyHandle();else if(Handle!=IntPtr.Zero)ReleaseHandle();taskbar=host;layoutReady=false;lastScan=DateTime.MinValue;}
            BarRect frame;if(!GetWindowRect(host,out frame))return;
            uint resolution=96;try{resolution=GetDpiForWindow(host);}catch{}dpi=Math.Max(1,resolution/96f);
            desiredWidth=(int)(controller.Preferences.TaskbarWidth*dpi);
            if(!scanning&&(DateTime.UtcNow-lastScan).TotalMilliseconds>=(layoutReady?7900:1500)){scanning=true;lastScan=DateTime.UtcNow;IntPtr scanHost=host;ThreadPool.QueueUserWorkItem(delegate{
                var blocks=new List<BarRect>();bool succeeded=false;
                try {
                    var root=AutomationElement.FromHandle(scanHost);var buttons=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
                    foreach(AutomationElement button in buttons){try{var c=button.Current;if(c.ProcessId==Process.GetCurrentProcess().Id||c.IsOffscreen)continue;var r=c.BoundingRectangle;if(r.Width>0&&r.Height>0)blocks.Add(new BarRect{L=(int)r.Left,T=(int)r.Top,R=(int)r.Right,B=(int)r.Bottom});}catch{}}
                    succeeded=blocks.Count>0;
                    uint shellId;GetWindowThreadProcessId(scanHost,out shellId);int ownId=Process.GetCurrentProcess().Id;
                    EnumChildWindows(scanHost,delegate(IntPtr window,IntPtr data){uint processId;GetWindowThreadProcessId(window,out processId);BarRect bounds;if(processId!=shellId&&processId!=ownId&&IsWindowVisible(window)&&GetWindowRect(window,out bounds))blocks.Add(bounds);return true;},IntPtr.Zero);
                }catch{ }
                controller.Dispatch(delegate{if(disposed)return;scanning=false;
                    if(taskbar!=scanHost)return;
                    if(succeeded){protectedAreas=blocks;layoutReady=true;Place();}
                    else if(!layoutReady)Status="等待任务栏布局信息，正在重试";});
            });}
            if(layoutReady)Place();
        }
        void Place(){
            if(disposed||!controller.Preferences.TaskbarEnabled||!layoutReady)return;
            BarRect frame;if(!GetWindowRect(taskbar,out frame))return;
            int padding=(int)(7*dpi),right=frame.R-padding;
            IntPtr notify=FindWindowEx(taskbar,IntPtr.Zero,"TrayNotifyWnd",null);BarRect tray;if(notify!=IntPtr.Zero&&GetWindowRect(notify,out tray))right=tray.L-padding;
            var blocks=protectedAreas.Where(r=>r.R>frame.L&&r.L<right&&r.B>frame.T&&r.T<frame.B).OrderBy(r=>r.L).ToList();
            var gaps=new List<BarRect>();int edge=frame.L+padding;
            foreach(var block in blocks){int left=Math.Max(frame.L,block.L-padding);if(left>edge)gaps.Add(new BarRect{L=edge,R=Math.Min(left,right)});edge=Math.Max(edge,block.R+padding);}
            if(edge<right)gaps.Add(new BarRect{L=edge,R=right});
            var choices=gaps.Where(g=>g.R-g.L>=220*dpi).ToList();
            if(choices.Count==0){if(IsHandleCreated)Visible=false;Status="任务栏空位不足，监控仍可从托盘打开";return;}
            var full=choices.Where(g=>g.R-g.L>=desiredWidth).ToList();var selected=full.Count>0?full.OrderByDescending(g=>g.R).First():choices.OrderByDescending(g=>g.R-g.L).First();
            int width=Math.Min(desiredWidth,selected.R-selected.L),height=frame.B-frame.T;
            if(frame.B-frame.T>frame.R-frame.L||height>width){if(IsHandleCreated)Visible=false;Status="竖向任务栏暂不支持横向监控条";return;}
            try {
                if(!IsHandleCreated){
                    if(Handle!=IntPtr.Zero)ReleaseHandle();CreateHandle(CreateParams);
                }
                if(GetParent(Handle)!=taskbar){Status="任务栏父窗口不匹配";Visible=false;return;}
            }catch(System.ComponentModel.Win32Exception e){Status="无法嵌入任务栏（"+e.NativeErrorCode+"）："+e.Message;return;}
            int x=selected.R-width-frame.L;
            this.width=width;this.height=height;
            if(!SetWindowPos(Handle,IntPtr.Zero,x,0,width,height,0x0010|0x0040)){
                Status="任务栏定位失败，正在重试";return;
            }
            Visible=true;
            Status="任务栏内 · "+Math.Round(width/dpi)+" DIP · 点击展开";
            Invalidate();
        }
        protected override void WndProc(ref Forms.Message message){
            if(message.Msg==0x000F){PaintStruct ps;BeginPaint(Handle,out ps);EndPaint(Handle,ref ps);message.Result=IntPtr.Zero;return;}
            if(message.Msg==0x0014){message.Result=new IntPtr(1);return;}
            if(message.Msg==0x0021){message.Result=new IntPtr(3);return;}
            if(message.Msg==0x0202){int pixelX=(short)(message.LParam.ToInt64()&0xffff);float x=pixelX/dpi;string key=width/dpi<360?(x<75?"CPU":x<150?"GPU":"RAM"):x<91?"CPU":x<169?"GPU":x<219?"RAM":x<285?"CPU":x<351?"GPU":"Overview";BarRect bounds;if(GetWindowRect(Handle,out bounds))controller.OpenPopup(key,true,new System.Windows.Rect(bounds.L+pixelX,bounds.T,1,bounds.B-bounds.T));message.Result=IntPtr.Zero;return;}
            if(message.Msg==0x0205){var point=Forms.Cursor.Position;BarRect bounds;if(GetWindowRect(Handle,out bounds))menuAnchor=new System.Windows.Rect(point.X,bounds.T,1,bounds.B-bounds.T);contextMenu.Show(point);message.Result=IntPtr.Zero;return;}
            base.WndProc(ref message);
        }
        public static void PaintStrip(Graphics g,int pixelWidth,int pixelHeight,float scale,Snapshot s){
            bool dark=false;try{using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))if(key!=null)dark=Convert.ToInt32(key.GetValue("SystemUsesLightTheme",1))==0;}catch{}
            // Alpha 1 preserves hit testing across the whole strip while leaving the
            // taskbar's own wallpaper/blur/color visible. Draw text with grayscale AA
            // so its edges blend correctly on an unknown translucent background.
            g.Clear(Color.FromArgb(1,0,0,0));g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float width=pixelWidth/scale,height=pixelHeight/scale,top=Math.Max(1,(height-34)/2);
            Color ink=dark?Color.FromArgb(245,245,245):Color.FromArgb(30,30,30),muted=dark?Color.FromArgb(180,180,185):Color.FromArgb(82,82,88),blue=Color.FromArgb(0,133,255),red=Color.FromArgb(255,55,95);
            using(var small=new Font("Segoe UI",8,FontStyle.Regular,GraphicsUnit.Pixel))using(var normal=new Font("Segoe UI",11,FontStyle.Regular,GraphicsUnit.Pixel))using(var big=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel))using(var text=new SolidBrush(ink))using(var secondary=new SolidBrush(muted))using(var fill=new SolidBrush(blue)){
                if (width < 360) {
                    float y = Math.Max(0, (height - 30) / 2);
                    g.DrawString("CPU " + Temperature(s.CpuTemperature), normal, secondary, 1, y);
                    g.DrawString("GPU " + Temperature(s.GpuTemperature), normal, secondary, 76, y);
                    g.DrawString("RAM", normal, secondary, 151, y);
                    g.DrawString(s.CpuReady ? Units.Percent(s.Cpu) : "—", big, text, 1, y+13);
                    g.DrawString(Double.IsNaN(s.GpuUsage) ? "—" : Units.Percent(s.GpuUsage), big, text, 76, y+13);
                    g.DrawString(s.MemoryReady ? Units.Percent(s.MemoryPercent) : "—", big, text, 151, y+13);
                    return;
                }
                g.DrawString("C\nP\nU",small,secondary,1,top-1);
                var chart=new RectangleF(14,top+1,70,31);using(var border=new Pen(dark?Color.FromArgb(85,85,85):Color.FromArgb(185,185,185)))g.DrawRectangle(border,chart.X,chart.Y,chart.Width,chart.Height);
                int count=s.Cores.Length;for(int i=0;i<count;i++){float bw=68f/count;float bh=(float)(Math.Max(0,Math.Min(100,s.Cores[i]))/100*28);g.FillRectangle(fill,15+i*bw,top+30-bh,Math.Max(1,bw-1),bh);}
                g.DrawString(s.CpuReady?Units.Percent(s.Cpu):"—",small,text,16,top+1);
                g.DrawString("G\nP\nU",small,secondary,91,top-1);DrawHistory(g,new RectangleF(104,top+1,60,31),s.History.Select(h=>h.GpuUsage).ToArray(),blue,dark);
                g.DrawString(Double.IsNaN(s.GpuUsage)?"—":Units.Percent(s.GpuUsage),small,text,107,top+1);
                g.DrawString("RAM",small,secondary,174,top+1);g.DrawString(s.MemoryReady?Units.Percent(s.MemoryPercent):"—",big,text,171,top+13);
                g.DrawString("CPU °C",small,secondary,224,top+1);g.DrawString(Temperature(s.CpuTemperature),big,text,223,top+13);
                g.DrawString("GPU °C",small,secondary,290,top+1);g.DrawString(Temperature(s.GpuTemperature),big,text,289,top+13);
                if(width>=452){using(var b=new SolidBrush(blue))using(var r=new SolidBrush(red)){g.FillEllipse(b,358,top+6,4,4);g.FillEllipse(r,358,top+22,4,4);}g.DrawString(s.NetworkReady?Units.Rate(s.Download):"—",normal,text,367,top);g.DrawString(s.NetworkReady?Units.Rate(s.Upload):"—",normal,text,367,top+16);}
                if(width>=555){g.DrawString("R",small,secondary,465,top+3);g.DrawString("W",small,secondary,465,top+19);g.DrawString(s.DiskReady?Units.Rate(s.DiskRead):"—",normal,text,478,top);g.DrawString(s.DiskReady?Units.Rate(s.DiskWrite):"—",normal,text,478,top+16);}
            }
        }
        static void DrawHistory(Graphics g,RectangleF rect,double[] history,Color color,bool dark){using(var pen=new Pen(dark?Color.FromArgb(85,85,85):Color.FromArgb(185,185,185)))g.DrawRectangle(pen,rect.X,rect.Y,rect.Width,rect.Height);var values=history.Skip(Math.Max(0,history.Length-60)).ToArray();using(var pen=new Pen(color,1.2f)){for(int i=1;i<values.Length;i++){if(Double.IsNaN(values[i-1])||Double.IsNaN(values[i]))continue;g.DrawLine(pen,rect.Right-(values.Length-i)*rect.Width/59,rect.Bottom-1-(float)Math.Min(100,values[i-1])/100*(rect.Height-2),rect.Right-(values.Length-1-i)*rect.Width/59,rect.Bottom-1-(float)Math.Min(100,values[i])/100*(rect.Height-2));}}}
        public static string Temperature(double value){return ThermalReader.Valid(value)?value.ToString("0")+"°":"—";}
        public void SaveDiagnostics(string folder){Directory.CreateDirectory(folder);if(IsHandleCreated){using(var image=new Bitmap(width,height)){using(var g=Graphics.FromImage(image))PaintStrip(g,width,height,dpi,snapshot);image.Save(Path.Combine(folder,"taskbar-strip.png"),System.Drawing.Imaging.ImageFormat.Png);}BarRect r;GetWindowRect(Handle,out r);File.WriteAllText(Path.Combine(folder,"taskbar-placement.txt"),"Parent="+GetParent(Handle)+"; Shell_TrayWnd="+taskbar+"; Rectangle="+r.L+","+r.T+","+r.R+","+r.B+"; "+Status);}else File.WriteAllText(Path.Combine(folder,"taskbar-placement.txt"),Status??"not attached");}
        public void Dispose(){if(disposed)return;disposed=true;timer.Stop();timer.Dispose();contextMenu.Dispose();if(IsHandleCreated)DestroyHandle();else if(Handle!=IntPtr.Zero)ReleaseHandle();}
        [StructLayout(LayoutKind.Sequential)]struct BarRect{public int L,T,R,B;}
        [StructLayout(LayoutKind.Sequential)]struct NativePoint{public int X,Y;}
        [StructLayout(LayoutKind.Sequential)]struct NativeSize{public int Width,Height;}
        [StructLayout(LayoutKind.Sequential,Pack=1)]struct BlendFunction{public byte Operation,Flags,Alpha,Format;}
        [StructLayout(LayoutKind.Sequential)]struct PaintStruct{public IntPtr Dc;public int Erase;public BarRect Rect;public int Restore,IncUpdate;[MarshalAs(UnmanagedType.ByValArray,SizeConst=32)]public byte[] Reserved;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string name);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string name);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr handle,out BarRect rect);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr handle);
        [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr handle);
        [DllImport("user32.dll")]static extern bool IsWindow(IntPtr handle);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr handle);
        delegate bool EnumWindowCallback(IntPtr window,IntPtr data);
        [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr parent,EnumWindowCallback callback,IntPtr data);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
        [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr handle,int show);
        [DllImport("user32.dll")]static extern bool InvalidateRect(IntPtr handle,IntPtr rect,bool erase);
        [DllImport("user32.dll")]static extern IntPtr BeginPaint(IntPtr handle,out PaintStruct paint);
        [DllImport("user32.dll")]static extern bool EndPaint(IntPtr handle,ref PaintStruct paint);
        [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(IntPtr handle,IntPtr destination,IntPtr position,ref NativeSize size,IntPtr source,ref NativePoint origin,uint colorKey,ref BlendFunction blend,uint flags);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr value);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr value);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetParent(IntPtr child,IntPtr parent);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW",SetLastError=true)]static extern IntPtr SetWindowLongPtr(IntPtr handle,int index,IntPtr value);
        [DllImport("kernel32.dll")]static extern void SetLastError(uint error);
    }
}
