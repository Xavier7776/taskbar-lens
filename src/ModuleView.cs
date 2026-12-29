using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace StatsWindows {
    public sealed class ModuleView : ScrollViewer {
        readonly string module;
        readonly bool compact;
        readonly Preferences preferences;
        readonly StackPanel body=new StackPanel();
        readonly List<Action<Snapshot>> updates=new List<Action<Snapshot>>();
        readonly Action<string> navigate;
        readonly Action authorize;
        TextBlock processesText;
        public ModuleView(string module,bool compact,Preferences preferences,Action<string> navigate,Action authorize=null) {
            this.module=module;this.compact=compact;this.preferences=preferences;this.navigate=navigate;
            this.authorize=authorize;
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto;HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;Content=body;
            body.Margin=new Thickness(compact?16:28,compact?3:8,compact?16:28,20);
            if(module=="Overview")BuildOverview(); else if(module=="CPU")BuildCpu();else if(module=="GPU")BuildGpu();else if(module=="RAM")BuildMemory();else if(module=="Disk")BuildDisk();else if(module=="Net")BuildNetwork();
        }
        public void Update(Snapshot s) { foreach(var update in updates) update(s); }
        void LiveRow(string label,Func<Snapshot,string> value,Color? dot=null) {
            var row=UI.Row(label,"—",dot);body.Children.Add(row);var text=(TextBlock)row.Children[1];updates.Add(s=>text.Text=value(s));
        }
        void History(string kind,bool mirrored=false) {
            UI.Section(body,mirrored?"传输历史":"使用历史");
            var plot=new Plot { Height=compact?90:130,Percent=kind=="CPU"||kind=="RAM"||kind=="GPU",Mirrored=mirrored };body.Children.Add(plot);
            var legend=UI.Row("过去 "+(180*preferences.Interval/60.0).ToString("0.#")+" 分钟","现在");body.Children.Add(legend);
            updates.Add(s=> {
                plot.A=s.History.Select(h=>kind=="CPU"?h.Cpu:kind=="GPU"?h.GpuUsage:kind=="RAM"?h.Memory:kind=="Net"?h.Download:h.DiskRead).ToList();
                plot.B=mirrored?s.History.Select(h=>kind=="Net"?h.Upload:h.DiskWrite).ToList():new List<double>();plot.InvalidateVisual();
            });
        }
        Ring AddRing(Panel holder,string caption,Func<Snapshot,double> value,Func<Snapshot,string> label,Func<Snapshot,double> second=null) {
            var ring=new Ring { Caption=caption,HorizontalAlignment=HorizontalAlignment.Center };holder.Children.Add(ring);
            updates.Add(s=> { ring.Value=value(s);ring.Label=label(s);ring.Secondary=second==null?0:second(s);ring.InvalidateVisual(); });return ring;
        }
        StackPanel Rings() { var row=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,9,0,0) };body.Children.Add(row);return row; }
        void BuildCpu() {
            var rings=Rings();
            AddRing(rings,"总使用率",s=>s.User,s=>s.CpuReady?Units.Percent(s.Cpu):"—",s=>s.Kernel);
            AddRing(rings,"用户",s=>s.User,s=>s.CpuReady?Units.Percent(s.User):"—");
            AddRing(rings,"CPU 温度",s=>ThermalReader.Valid(s.CpuTemperature)?s.CpuTemperature/110*100:0,s=>TaskbarStrip.Temperature(s.CpuTemperature)).Accent=Palette.Red;
            Authorization();
            History("CPU");
            var cores=new CoreBars();body.Children.Add(cores);updates.Add(s=> { cores.Values=s.Cores;cores.InvalidateVisual(); });
            body.Children.Add(UI.Note("每根柱表示一个逻辑处理器"));
            UI.Section(body,"详情");
            var model=UI.Note("正在读取处理器…");body.Children.Add(model);updates.Add(s=>model.Text=s.CpuName);
            LiveRow("用户",s=>s.CpuReady?Units.Percent(s.User):"采样中",Palette.Blue);
            LiveRow("系统",s=>s.CpuReady?Units.Percent(s.Kernel):"采样中",Palette.Red);
            LiveRow("空闲",s=>s.CpuReady?Units.Percent(100-s.Cpu):"—",Palette.Line);
            LiveRow("处理器",s=>(s.PhysicalCores>0?s.PhysicalCores+" 核 / ":"")+Environment.ProcessorCount+" 线程");
            LiveRow("标称频率",s=>s.NominalMHz>0?(s.NominalMHz/1000.0).ToString("0.00")+" GHz":"不可用");
            LiveRow("运行时间",s=>Units.Uptime(s.Uptime));
            LiveRow("CPU 温度",s=>TaskbarStrip.Temperature(s.CpuTemperature));
            var source=UI.Note("");body.Children.Add(source);updates.Add(s=>source.Text=s.CpuTemperatureSource);
            ProcessList(false);
        }
        void Authorization(){var status=UI.Note("");body.Children.Add(status);Button button=authorize==null?null:UI.Button("授权读取 CPU 温度…",()=>authorize());if(button!=null)body.Children.Add(button);updates.Add(s=>{bool missing=!ThermalReader.Valid(s.CpuTemperature);status.Visibility=missing?Visibility.Visible:Visibility.Collapsed;status.Text=s.TemperatureStatus;if(button!=null)button.Visibility=s.CanAuthorizeTemperature?Visibility.Visible:Visibility.Collapsed;});}
        void BuildGpu(){
            var name=UI.Note("正在读取显卡…");body.Children.Add(name);updates.Add(s=>name.Text=s.GpuName);
            var rings=Rings();AddRing(rings,"GPU 占用",s=>Double.IsNaN(s.GpuUsage)?0:s.GpuUsage,s=>Double.IsNaN(s.GpuUsage)?"—":Units.Percent(s.GpuUsage));
            AddRing(rings,"GPU 温度",s=>ThermalReader.Valid(s.GpuTemperature)?s.GpuTemperature/110*100:0,s=>TaskbarStrip.Temperature(s.GpuTemperature)).Accent=Palette.Red;
            History("GPU");UI.Section(body,"详情");LiveRow("GPU 温度",s=>TaskbarStrip.Temperature(s.GpuTemperature));LiveRow("GPU 占用",s=>Double.IsNaN(s.GpuUsage)?"不可用":Units.Percent(s.GpuUsage));LiveRow("温度数据源",s=>String.IsNullOrEmpty(s.GpuTemperatureSource)?"不可用":s.GpuTemperatureSource);
            LiveRow("占用数据源",s=>String.IsNullOrEmpty(s.GpuUsageSource)?"不可用":s.GpuUsageSource);
            body.Children.Add(UI.Note("优先使用 NVIDIA NVML。Windows GPU Engine 按同一显卡上最忙的引擎统计占用率。驱动未报告的指标显示为 —。"));
        }
        void BuildMemory() {
            var rings=Rings();
            AddRing(rings,"物理内存",s=>s.MemoryPercent,s=>s.MemoryReady?Units.Percent(s.MemoryPercent):"—");
            AddRing(rings,"提交用量",s=>s.CommitLimit>0?100.0*s.CommitTotal/s.CommitLimit:0,s=>s.CommitLimit>0?Units.Percent(100.0*s.CommitTotal/s.CommitLimit):"—");
            History("RAM");
            UI.Section(body,"详情");
            LiveRow("已使用",s=>s.MemoryReady?Units.Bytes(s.MemoryTotal-s.MemoryAvailable):"—",Palette.Blue);
            LiveRow("可用",s=>s.MemoryReady?Units.Bytes(s.MemoryAvailable):"—",Palette.Line);
            LiveRow("物理内存总量",s=>s.MemoryReady?Units.Bytes(s.MemoryTotal):"—");
            LiveRow("系统缓存",s=>s.Cache>0?Units.Bytes(s.Cache):"—");
            LiveRow("分页池",s=>s.CommitLimit>0?Units.Bytes(s.KernelPaged):"—");
            LiveRow("非分页池",s=>s.CommitLimit>0?Units.Bytes(s.KernelNonpaged):"—");
            LiveRow("已提交 / 上限",s=>s.CommitLimit>0?Units.Bytes(s.CommitTotal)+" / "+Units.Bytes(s.CommitLimit):"—");
            ProcessList(true);
        }
        void ProcessList(bool memory) {
            UI.Section(body,"占用最高的进程");
            body.Children.Add(UI.Row("进程",memory?"工作集":"CPU"));
            var rows=new StackPanel();body.Children.Add(rows);
            var names=new List<TextBlock>();var values=new List<TextBlock>();var rowViews=new List<Grid>();
            for(int i=0;i<preferences.ProcessCount;i++){var row=UI.Row("—","—");names.Add((TextBlock)((StackPanel)row.Children[0]).Children[0]);values.Add((TextBlock)row.Children[1]);rowViews.Add(row);rows.Children.Add(row);}
            processesText=UI.Note(memory?"工作集包含共享页面，不与物理已用内存直接求和。":"CPU 占比按全部逻辑处理器总容量归一化。");body.Children.Add(processesText);
            updates.Add(s=> {
                var list=(memory?s.Processes.OrderByDescending(p=>p.Memory):s.Processes.OrderByDescending(p=>p.Cpu)).Take(rowViews.Count).ToList();
                for(int i=0;i<rowViews.Count;i++) {
                    rowViews[i].Visibility=i<list.Count?Visibility.Visible:Visibility.Collapsed;
                    if(i>=list.Count)continue;var p=list[i];
                    names[i].Text=p.Name;values[i].Text=memory?Units.Bytes(p.Memory):s.CpuReady&&!Double.IsNaN(p.Cpu)?p.Cpu.ToString("0.0")+"%":"—";
                    rowViews[i].ToolTip="PID "+p.Id;
                }
            });
        }
        void BuildDisk() {
            var speed=new Grid { Margin=new Thickness(0,18,0,4) };speed.ColumnDefinitions.Add(new ColumnDefinition());speed.ColumnDefinitions.Add(new ColumnDefinition());body.Children.Add(speed);
            var r=new StackPanel();var w=new StackPanel();Grid.SetColumn(w,1);speed.Children.Add(r);speed.Children.Add(w);
            r.Children.Add(UI.Text("读取",11,Palette.Blue));w.Children.Add(UI.Text("写入",11,Palette.Red));
            var read=UI.Text("—",compact?20:26,Palette.Ink,true);var write=UI.Text("—",compact?20:26,Palette.Ink,true);r.Children.Add(read);w.Children.Add(write);
            updates.Add(s=> { read.Text=s.DiskReady?Units.Rate(s.DiskRead):"—";write.Text=s.DiskReady?Units.Rate(s.DiskWrite):"—"; });
            History("Disk",true);
            var note=UI.Note("所有物理磁盘合计");body.Children.Add(note);updates.Add(s=>note.Text=s.DiskReady?"读写速率为所有物理磁盘合计，容量按卷显示。":s.DiskStatus);
            UI.Section(body,"固定磁盘卷");var volumes=new StackPanel();body.Children.Add(volumes);
            List<VolumeRow> previousVolumes=null;
            updates.Add(s=> {
                if(Object.ReferenceEquals(previousVolumes,s.Volumes))return;previousVolumes=s.Volumes;
                volumes.Children.Clear();
                foreach(var v in s.Volumes) {
                    var header=UI.Row(v.Name+" "+v.Label,Units.Percent(v.UsedPercent));volumes.Children.Add(header);
                    var bar=new Grid { Height=7,Background=Palette.Brush(Palette.Line),Margin=new Thickness(0,5,0,6) };
                    var fill=new Border { Background=Palette.Brush(Palette.Blue),HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(3) };
                    bar.Children.Add(fill);bar.SizeChanged+=delegate { fill.Width=bar.ActualWidth*v.UsedPercent/100; };volumes.Children.Add(bar);
                    volumes.Children.Add(UI.Row("可用 "+Units.Bytes(v.Free),"共 "+Units.Bytes(v.Total)));
                    volumes.Children.Add(UI.Note(v.Format));volumes.Children.Add(UI.Rule(4,10));
                }
                if(s.Volumes.Count==0)volumes.Children.Add(UI.Note("没有可读取的固定磁盘卷。"));
            });
        }
        void BuildNetwork() {
            var speed=new Grid { Margin=new Thickness(0,18,0,4) };speed.ColumnDefinitions.Add(new ColumnDefinition());speed.ColumnDefinitions.Add(new ColumnDefinition());body.Children.Add(speed);
            var down=new StackPanel();var up=new StackPanel();Grid.SetColumn(up,1);speed.Children.Add(down);speed.Children.Add(up);
            down.Children.Add(UI.Text("下载",11,Palette.Blue));up.Children.Add(UI.Text("上传",11,Palette.Red));
            var d=UI.Text("—",compact?20:26,Palette.Ink,true);var u=UI.Text("—",compact?20:26,Palette.Ink,true);down.Children.Add(d);up.Children.Add(u);
            updates.Add(s=> { d.Text=s.NetworkReady?Units.Rate(s.Download):"—";u.Text=s.NetworkReady?Units.Rate(s.Upload):"—"; });
            History("Net",true);
            UI.Section(body,"网络接口");
            LiveRow("名称",s=>s.NetworkName);
            var desc=UI.Note("");body.Children.Add(desc);updates.Add(s=>desc.Text=s.NetworkDescription);
            LiveRow("采样状态",s=>s.NetworkReady?"已连接":"未连接或等待采样");
            LiveRow("链路速度",s=>s.LinkSpeed>0?(s.LinkSpeed/1000000.0).ToString("0.#")+" Mbps":"—");
            LiveRow("IPv4 地址",s=>s.IPv4);LiveRow("物理地址",s=>s.Mac);
            UI.Section(body,"接口累计流量");
            LiveRow("下载",s=>s.NetworkId!=""?Units.Bytes(s.Received):"—",Palette.Blue);
            LiveRow("上传",s=>s.NetworkId!=""?Units.Bytes(s.Sent):"—",Palette.Red);
            body.Children.Add(UI.Note("累计值来自当前接口的 Windows 计数器，接口重置后重新累计。自动模式选择有网关的已连接接口；可在设置中指定。"));
        }
        void BuildOverview() {
            var intro=UI.Note("系统状态，一眼即知。点击模块查看详细数据。");intro.Margin=new Thickness(0,4,0,12);body.Children.Add(intro);
            var thermal=new Grid { Margin=new Thickness(0,2,0,8) };thermal.ColumnDefinitions.Add(new ColumnDefinition());thermal.ColumnDefinitions.Add(new ColumnDefinition());
            var cpuButton=UI.Button("CPU —",()=>navigate("CPU"));cpuButton.FontSize=17;cpuButton.Margin=new Thickness(0,0,5,0);thermal.Children.Add(cpuButton);
            var gpuButton=UI.Button("GPU —",()=>navigate("GPU"));gpuButton.FontSize=17;gpuButton.Margin=new Thickness(5,0,0,0);Grid.SetColumn(gpuButton,1);thermal.Children.Add(gpuButton);body.Children.Add(thermal);
            updates.Add(s=>{cpuButton.Content="CPU "+TaskbarStrip.Temperature(s.CpuTemperature);gpuButton.Content="GPU "+TaskbarStrip.Temperature(s.GpuTemperature)+(compact||Double.IsNaN(s.GpuUsage)?"":"  ·  "+Units.Percent(s.GpuUsage));gpuButton.ToolTip=s.GpuName;});Authorization();
            foreach(string key in new[]{"CPU","RAM","Disk","Net"}) {
                string k=key;
                var grid=new Grid { Margin=new Thickness(0,10,0,14),MinHeight=103 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(96) });grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(128) });
                var identity=new StackPanel();var label=UI.Text(UI.Name(k),12,Palette.Ink,true);label.HorizontalAlignment=HorizontalAlignment.Center;identity.Children.Add(label);
                var ring=new Ring { Width=88,Height=84 };if(k=="Net")identity.Children.Add(new Glyph("Net",45) { HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,17,0,15) });else identity.Children.Add(ring);grid.Children.Add(identity);
                var plot=new Plot { Height=72,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,18,0),Percent=k=="CPU"||k=="RAM"||k=="Disk",Mirrored=k=="Net" };Grid.SetColumn(plot,1);grid.Children.Add(plot);
                var details=new StackPanel { VerticalAlignment=VerticalAlignment.Center };var value=UI.Text("—",18,Palette.Ink,true);var detail=UI.Note("");details.Children.Add(value);details.Children.Add(detail);
                var button=UI.Button("查看详情",()=>navigate(k));button.HorizontalAlignment=HorizontalAlignment.Left;details.Children.Add(button);Grid.SetColumn(details,2);grid.Children.Add(details);
                body.Children.Add(grid);body.Children.Add(UI.Rule(0,0));
                updates.Add(s=> {
                    double percent=k=="CPU"?s.Cpu:k=="RAM"?s.MemoryPercent:k=="Disk"?(s.Volumes.Count>0?s.Volumes[0].UsedPercent:0):0;
                    ring.Value=k=="CPU"?s.User:percent;ring.Secondary=k=="CPU"?s.Kernel:0;
                    ring.Label=k=="Net"?"I/O":(k=="CPU"&&!s.CpuReady)||(k=="RAM"&&!s.MemoryReady)||(k=="Disk"&&s.Volumes.Count==0)?"—":Units.Percent(percent);ring.Caption="";ring.InvalidateVisual();
                    plot.A=s.History.Select(h=>k=="CPU"?h.Cpu:k=="RAM"?h.Memory:k=="Net"?h.Download:h.DiskRead).ToList();
                    if(k=="Disk")plot.Percent=false;
                    plot.B=k=="Net"?s.History.Select(h=>h.Upload).ToList():new List<double>();plot.InvalidateVisual();
                    value.Text=k=="Net"?(s.NetworkReady?Units.Rate(s.Download):"—"):k=="RAM"?(s.MemoryReady?Units.Bytes(s.MemoryTotal-s.MemoryAvailable):"—"):ring.Label;
                    detail.Text=k=="CPU"?Environment.ProcessorCount+" 个逻辑处理器":k=="RAM"?"共 "+(s.MemoryReady?Units.Bytes(s.MemoryTotal):"—"):k=="Disk"?(s.Volumes.Count>0?s.Volumes[0].Name+" 可用 "+Units.Bytes(s.Volumes[0].Free):"没有固定卷"):"上传 "+(s.NetworkReady?Units.Rate(s.Upload):"—");
                });
            }
            body.Children.Add(UI.Note("关闭窗口后继续在系统托盘运行。右键托盘图标可打开设置或完全退出。"));
        }
    }
}
