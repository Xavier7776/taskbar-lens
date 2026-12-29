using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace StatsWindows {
    public sealed class MainWindow : Window {
        readonly AppController controller;
        readonly Grid layout=new Grid();
        readonly Dictionary<string,Button> navigation=new Dictionary<string,Button>();
        ContentControl content;
        TextBlock title,status,intervalText,taskbarStatus;
        ModuleView moduleView;
        Button authorize;
        public string Selected="Overview";
        public MainWindow(AppController controller) {
            this.controller=controller;Title="Stats for Windows";Width=920;Height=790;MinWidth=740;MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;FontFamily=new FontFamily("Segoe UI");FontSize=12;
            UseLayoutRounding=true;SnapsToDevicePixels=true;
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { if(!controller.ShuttingDown) { e.Cancel=true;Hide(); } };
            SourceInitialized+=delegate { var source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle); source.AddHook(WindowMessage);SetCaptionTheme(); };
            KeyDown+=delegate(object sender,KeyEventArgs e) { if(e.Key==Key.Escape)Hide();if(e.Key==Key.OemComma&&(Keyboard.Modifiers&ModifierKeys.Control)!=0)Navigate("Settings"); };
            Build();
        }
        IntPtr WindowMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled) {
            if((uint)msg==AppController.ShowMessage) { controller.ShowMain("Overview");handled=true; }
            if((uint)msg==AppController.PopupMessage){controller.OpenPopup("Overview",true);handled=true;}
            if((uint)msg==AppController.CaptureMessage){controller.SaveDiagnostics();handled=true;}
            return IntPtr.Zero;
        }
        public void Rebuild() { Build(); }
        void Build() {
            SetCaptionTheme();
            Background=Palette.Brush(Palette.Surface);Foreground=Palette.Brush(Palette.Ink);
            layout.Children.Clear();layout.ColumnDefinitions.Clear();navigation.Clear();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(184) });layout.ColumnDefinitions.Add(new ColumnDefinition());
            var side=new DockPanel { Background=Palette.Brush(Palette.Ground) };
            var brand=new StackPanel { Orientation=Orientation.Horizontal,Margin=new Thickness(21,28,0,28) };
            brand.Children.Add(new Glyph("CPU",29));var names=new StackPanel { Margin=new Thickness(11,-2,0,0) };names.Children.Add(UI.Text("Stats",21,Palette.Ink,true));names.Children.Add(UI.Text("for Windows",10,Palette.Muted));brand.Children.Add(names);DockPanel.SetDock(brand,Dock.Top);side.Children.Add(brand);
            var bottom=new StackPanel { Margin=new Thickness(18,0,18,18) };bottom.Children.Add(UI.Rule());
            var settings=Nav("Settings");bottom.Children.Add(settings);bottom.Children.Add(Nav("About"));DockPanel.SetDock(bottom,Dock.Bottom);side.Children.Add(bottom);
            var links=new StackPanel { Margin=new Thickness(12,0,12,0) };
            foreach(var key in new[]{"Overview","CPU","GPU","RAM","Disk","Net"}) links.Children.Add(Nav(key));
            side.Children.Add(links);layout.Children.Add(side);
            var right=new DockPanel();Grid.SetColumn(right,1);layout.Children.Add(right);
            var top=new Grid { Margin=new Thickness(28,26,28,0) };top.ColumnDefinitions.Add(new ColumnDefinition());top.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            var heading=new StackPanel();title=UI.Text("",24,Palette.Ink,true);heading.Children.Add(title);status=UI.Text("正在启动采样器…",11,Palette.Muted);status.Margin=new Thickness(0,6,0,18);heading.Children.Add(status);top.Children.Add(heading);
            var popup=UI.Button("打开托盘弹窗",()=>controller.OpenPopup(Selected=="Overview"||Selected=="Settings"||Selected=="About"?"CPU":Selected,false));popup.VerticalAlignment=VerticalAlignment.Top;Grid.SetColumn(popup,1);top.Children.Add(popup);
            DockPanel.SetDock(top,Dock.Top);right.Children.Add(top);
            var footer=new DockPanel { Margin=new Thickness(28,8,28,12) };var hide=UI.Button("收起到托盘",()=>Hide());DockPanel.SetDock(hide,Dock.Right);footer.Children.Add(hide);intervalText=UI.Text("本地采样 · "+controller.Preferences.Interval+" 秒刷新",11,Palette.Muted);footer.Children.Add(intervalText);DockPanel.SetDock(footer,Dock.Bottom);right.Children.Add(footer);
            content=new ContentControl { HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch };right.Children.Add(content);
            Content=layout;Navigate(Selected);
        }
        Button Nav(string key) {
            var inside=new StackPanel { Orientation=Orientation.Horizontal };inside.Children.Add(new Glyph(key,18) { Color=Palette.Muted });var label=UI.Text(UI.Name(key),13,Palette.Ink);label.Margin=new Thickness(11,0,0,0);inside.Children.Add(label);
            var button=new Button { Content=inside,HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(12,11,12,11),BorderThickness=new Thickness(0),Background=Brushes.Transparent,Margin=new Thickness(0,2,0,2),Cursor=Cursors.Hand };
            UI.SkinButton(button);AutomationProperties.SetName(button,UI.Name(key));button.Click+=delegate { Navigate(key); };navigation[key]=button;return button;
        }
        void SetCaptionTheme() {IntPtr handle=new WindowInteropHelper(this).Handle;if(handle!=IntPtr.Zero){int dark=Palette.Dark?1:0;try{Native.DwmSetWindowAttribute(handle,20,ref dark,4);}catch{}}}
        public void Navigate(string key) {
            Selected=key;title.Text=UI.Name(key);moduleView=null;taskbarStatus=null;authorize=null;
            foreach(var pair in navigation) pair.Value.Background=Palette.Brush(pair.Key==key?(Palette.Dark?Color.FromRgb(58,66,80):Color.FromRgb(222,234,252)):Palette.Ground);
            if(key=="Settings")content.Content=Settings();else if(key=="About")content.Content=About();else {
                moduleView=new ModuleView(key,false,controller.Preferences,Navigate,controller.RequestTemperatureAccess);content.Content=moduleView;moduleView.Update(controller.Monitor.Latest);
            }
            Update(controller.Monitor.Latest);
        }
        public void Update(Snapshot s) {
            if(intervalText!=null)intervalText.Text="本地采样 · "+controller.Preferences.Interval+" 秒刷新";
            if(authorize!=null)authorize.Visibility=s.CanAuthorizeTemperature?Visibility.Visible:Visibility.Collapsed;
            if(taskbarStatus!=null&&controller.Taskbar!=null)taskbarStatus.Text=controller.Taskbar.Status;
            if(status!=null)status.Text=!String.IsNullOrEmpty(s.Error)?s.Error:(s.CpuReady?"实时监控 · "+s.At.ToString("HH:mm:ss")+" 更新":"正在采样，请稍候…");
            if(moduleView!=null)moduleView.Update(s);
        }
        void Option(StackPanel panel,string label,FrameworkElement control) {
            AutomationProperties.SetName(control,label);
            var row=new Grid { Margin=new Thickness(0,9,0,9),MinHeight=28 };row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });row.Children.Add(UI.Text(label,13,Palette.Ink));Grid.SetColumn(control,1);row.Children.Add(control);panel.Children.Add(row);
        }
        ComboBox Select(string[] labels,int index,Action<int> changed) {
            var box=new ComboBox { ItemsSource=labels,SelectedIndex=index,MinWidth=135,FontSize=12,Padding=new Thickness(7,4,7,4),VerticalContentAlignment=VerticalAlignment.Center,Foreground=Brushes.Black,Background=Brushes.White };
            box.SelectionChanged+=delegate { if(box.SelectedIndex>=0)changed(box.SelectedIndex); };return box;
        }
        CheckBox Toggle(bool selected,Action<bool> changed) {
            var check=new CheckBox { IsChecked=selected,VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(5),ToolTip="启用或停用" };
            check.Click+=delegate { changed(check.IsChecked==true); };return check;
        }
        FrameworkElement Settings() {
            var panel=new StackPanel { Margin=new Thickness(28,0,28,22) };var p=controller.Preferences;
            UI.Section(panel,"任务栏监控条");
            Option(panel,"任务栏内常显",Toggle(p.TaskbarEnabled,value=>{p.TaskbarEnabled=value;controller.PreferenceChanged(false,false);}));
            Option(panel,"监控条宽度",Select(new[]{"360 DIP","460 DIP","560 DIP","640 DIP"},p.TaskbarWidth==360?0:p.TaskbarWidth==460?1:p.TaskbarWidth==640?3:2,i=>{p.TaskbarWidth=new[]{360,460,560,640}[i];controller.PreferenceChanged(false,false);}));
            panel.Children.Add(UI.Note("CPU / GPU 图表、占用和温度常显；点击对应区域展开详情，右键打开菜单。自动选择任务栏空位，空间较小时隐藏网速或磁盘栏。"));
            taskbarStatus=UI.Note(controller.Taskbar==null?"正在连接任务栏…":controller.Taskbar.Status);panel.Children.Add(taskbarStatus);
            UI.Section(panel,"CPU / GPU 温度");panel.Children.Add(UI.Note("优先读取硬件提供的温度。AMD ADL、Windows WDDM 和 NVIDIA NVML 无需额外授权。部分联想机型需要单独授权读取 CPU 温度。"));
            authorize=UI.Button("授权读取 CPU 温度…",()=>controller.RequestTemperatureAccess());panel.Children.Add(authorize);
            UI.Section(panel,"采样与外观");
            Option(panel,"更新间隔",Select(new[]{"1 秒","2 秒","5 秒"},p.Interval==1?0:p.Interval==2?1:2,i=>{p.Interval=new[]{1,2,5}[i];controller.PreferenceChanged(false,true);}));
            Option(panel,"外观",Select(new[]{"跟随系统","浅色","深色"},p.Theme=="System"?0:p.Theme=="Light"?1:2,i=>{p.Theme=new[]{"System","Light","Dark"}[i];controller.PreferenceChanged(true,false);}));
            Option(panel,"显示进程数量",Select(new[]{"5 个","8 个","12 个"},p.ProcessCount==5?0:p.ProcessCount==8?1:2,i=>{p.ProcessCount=new[]{5,8,12}[i];controller.PreferenceChanged(false,false);}));
            UI.Section(panel,"系统托盘");
            foreach(var module in new[]{"CPU","RAM","Disk","Net"}) {
                string key=module;
                Option(panel,UI.Name(key)+" 图标",Toggle(p.TrayModules.Contains(key),value=>{if(value){if(!p.TrayModules.Contains(key))p.TrayModules.Add(key);}else p.TrayModules.Remove(key);controller.PreferenceChanged(false,false);}));
            }
            panel.Children.Add(UI.Note("点击托盘图标打开该模块；右键打开菜单。关闭全部模块图标后仍保留 Stats 主图标。Windows 可能把图标收纳到托盘的隐藏区域。"));
            UI.Section(panel,"网络接口");
            var adapters=controller.Monitor.Latest.Adapters;
            var ids=new List<string>{""};ids.AddRange(adapters.Select(a=>a.Id));
            var labels=new List<string>{"自动选择（有网关优先）"};labels.AddRange(adapters.Select(a=>a.Name));
            int selected=Math.Max(0,ids.IndexOf(p.NetworkId));
            var combo=Select(labels.ToArray(),selected,i=>{p.NetworkId=ids[i];controller.PreferenceChanged(false,false);});combo.MaxWidth=300;
            Option(panel,"监控的适配器",combo);
            UI.Section(panel,"启动与窗口");
            Option(panel,"登录 Windows 时启动",Toggle(controller.StartupEnabled,value=>controller.SetStartup(value)));
            Option(panel,"启动时只显示托盘",Toggle(p.StartHidden,value=>{p.StartHidden=value;controller.PreferenceChanged(false,false);}));
            panel.Children.Add(UI.Note("设置保存在当前用户的本地应用数据目录。所有监控在本机进行。"));
            return new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        }
        FrameworkElement About() {
            var panel=new StackPanel { Margin=new Thickness(28,22,28,24) };
            panel.Children.Add(new Glyph("CPU",58) { HorizontalAlignment=HorizontalAlignment.Left });
            var name=UI.Text("Stats for Windows",25,Palette.Ink,true);name.Margin=new Thickness(0,18,0,6);panel.Children.Add(name);
            panel.Children.Add(UI.Text("0.2.7 · 原生 Windows 任务栏监控",12,Palette.Muted));
            panel.Children.Add(UI.Rule(24,20));panel.Children.Add(UI.Note("基于 exelban/Stats 的开源结构和界面复现。保留独立采样器、托盘组件、历史图表与模块弹窗，使用 Windows API 重新实现数据采集。"));
            panel.Children.Add(UI.Note("支持任务栏常显、CPU、内存、磁盘、网络，以及受支持硬件的 CPU 和 GPU 温度。它不是 macOS 二进制的直接运行版本，也不是原作者发布的官方 Windows 版本。"));
            UI.Section(panel,"数据说明");
            panel.Children.Add(UI.Note("CPU：系统时间差分与逻辑处理器时间。\n内存：物理内存和 Windows 提交用量。\n磁盘：固定卷容量，以及所有物理磁盘合计读写速度。\n网络：所选适配器字节计数器差分。\n历史图只包含本次运行实际采样，不预填数据。"));
            UI.Section(panel,"开源许可");panel.Children.Add(UI.Note("原项目：Copyright © 2019 Serhiy Mytrovtsiy · MIT License。上游许可随应用分发。此 Windows 实现也使用 MIT 许可。"));
            panel.Children.Add(UI.Button("打开项目说明",()=> { string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"README.md");if(File.Exists(path))Process.Start(new ProcessStartInfo(path){UseShellExecute=true}); }));
            return new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        }
    }
    public sealed class PopupWindow : Window {
        readonly ModuleView view;
        readonly Border border;
        bool pinned;
        bool placing;
        readonly Rect? anchor;
        public bool IsClosing {get;private set;}
        public void CloseSafely(){if(!IsClosing)Close();}
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e){IsClosing=true;base.OnClosing(e);if(e.Cancel)IsClosing=false;}
        public PopupWindow(string module,AppController controller,bool atTray,Rect? anchor=null) {
            this.anchor=anchor;
            // Show() can expose the HWND before Loaded has measured and positioned
            // its content. Keep every initial frame transparent until placement ends.
            Opacity=0;
            Title="Stats · "+UI.Name(module);Width=320;MaxHeight=700;SizeToContent=SizeToContent.Height;
            ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=false;Topmost=true;
            FontFamily=new FontFamily("Segoe UI");UseLayoutRounding=true;SnapsToDevicePixels=true;
            var panel=new DockPanel();
            var header=new Grid { Height=47,Margin=new Thickness(14,0,10,0) };header.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(24) });header.ColumnDefinitions.Add(new ColumnDefinition());header.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });header.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            header.Children.Add(new Glyph(module,17) { Color=Palette.Muted,VerticalAlignment=VerticalAlignment.Center });
            var name=UI.Text(UI.Name(module),13,Palette.Ink,true);name.HorizontalAlignment=HorizontalAlignment.Center;Grid.SetColumn(name,1);header.Children.Add(name);
            var pin=UI.Button("固定",()=>{});pin.Padding=new Thickness(5,3,5,3);pin.MinHeight=24;pin.FontSize=10;pin.BorderThickness=new Thickness(0);pin.ToolTip="固定弹窗，点击外部时保持显示";pin.Click+=delegate { pinned=!pinned;pin.Content=pinned?"取消固定":"固定"; };Grid.SetColumn(pin,2);header.Children.Add(pin);
            var settings=new Button { Content=new Glyph("Settings",16) { Color=Palette.Muted },Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(6),ToolTip="打开设置" };UI.SkinButton(settings);AutomationProperties.SetName(settings,"打开设置");settings.Click+=delegate {controller.ShowMain("Settings");CloseSafely();};Grid.SetColumn(settings,3);header.Children.Add(settings);
            header.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e) { if(e.OriginalSource is Grid || e.OriginalSource is TextBlock)try {DragMove();}catch{} };
            DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);
            view=new ModuleView(module,true,controller.Preferences,key=>controller.OpenPopup(key,atTray,anchor),controller.RequestTemperatureAccess);panel.Children.Add(view);view.MaxHeight=640;
            border=new Border { Background=Palette.Brush(Palette.Surface),BorderBrush=Palette.Brush(Palette.Line),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Child=panel };Content=border;
            var area=SystemParameters.WorkArea;MaxHeight=Math.Min(700,area.Height-24);view.MaxHeight=Math.Max(100,MaxHeight-50);
            Loaded+=delegate {
                Update(controller.Monitor.Latest);UpdateLayout();
                if(anchor.HasValue)PlaceAtAnchor();
                else{double desiredLeft=atTray?area.Right-ActualWidth-14:controller.Main.Left+controller.Main.ActualWidth-ActualWidth-25;double desiredTop=atTray?area.Bottom-ActualHeight-12:controller.Main.Top+95;Left=Math.Max(area.Left+8,Math.Min(desiredLeft,area.Right-ActualWidth-8));Top=Math.Max(area.Top+8,Math.Min(desiredTop,area.Bottom-ActualHeight-8));}
                Dispatcher.BeginInvoke(new Action(delegate{
                    if(IsClosing)return;
                    // A monitor change may have queued DPI/layout work. Recheck the
                    // final physical position immediately before exposing any pixels.
                    PlaceAtAnchor();Opacity=1;
                }),System.Windows.Threading.DispatcherPriority.Render);
            };
            SizeChanged+=delegate{if(IsLoaded)PlaceAtAnchor();};
            DpiChanged+=delegate{if(IsLoaded&&!IsClosing)Dispatcher.BeginInvoke(new Action(PlaceAtAnchor));};
            Deactivated+=delegate { if(!pinned)CloseSafely(); };
            KeyDown+=delegate(object sender,KeyEventArgs e) { if(e.Key==Key.Escape)CloseSafely(); };
        }
        void PlaceAtAnchor(){
            if(!anchor.HasValue||IsClosing||placing)return;placing=true;
            try{
                var a=anchor.Value;var area=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(a.X+a.Width/2),(int)a.Y)).WorkingArea;
                IntPtr handle=new WindowInteropHelper(this).Handle;double scale=GetDpiForWindow(handle)/96.0;if(scale<=0)scale=1;
                double margin=8*scale;MaxHeight=Math.Min(700,(area.Height-2*margin)/scale);MaxWidth=Math.Min(320,(area.Width-2*margin)/scale);view.MaxHeight=Math.Max(100,MaxHeight-50);UpdateLayout();
                PopupRect bounds;if(!GetWindowRect(handle,out bounds))return;double width=bounds.R-bounds.L,height=bounds.B-bounds.T;
                double x=a.X+a.Width/2-width/2,y=a.Top-height-margin;
                if(y<area.Top+margin&&a.Bottom+margin+height<=area.Bottom-margin)y=a.Bottom+margin;
                x=Math.Max(area.Left+margin,Math.Min(x,area.Right-width-margin));y=Math.Max(area.Top+margin,Math.Min(y,area.Bottom-height-margin));
                // Anchor and monitor coordinates are physical pixels. Position the HWND
                // directly so taskbar clicks remain accurate at 125/150% or mixed DPI.
                SetWindowPos(handle,IntPtr.Zero,(int)Math.Round(x),(int)Math.Round(y),0,0,0x0015);
            }finally{placing=false;}
        }
        [StructLayout(LayoutKind.Sequential)]struct PopupRect{public int L,T,R,B;}
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr handle,out PopupRect rect);
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr handle);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int width,int height,uint flags);
        public void Update(Snapshot s) {view.Update(s);}
    }
}
