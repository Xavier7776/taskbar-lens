using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace StatsWindows {
    public static class Palette {
        public static bool Dark;
        public static readonly Color Blue=Color.FromRgb(0,133,255), Red=Color.FromRgb(255,55,95), Teal=Color.FromRgb(35,186,196);
        public static Color Ground { get { return Dark? Color.FromRgb(34,35,38):Color.FromRgb(245,245,247); } }
        public static Color Surface { get { return Dark? Color.FromRgb(44,45,49):Colors.White; } }
        public static Color Ink { get { return Dark?Color.FromRgb(243,243,245):Color.FromRgb(32,33,36); } }
        public static Color Muted { get { return Dark?Color.FromRgb(180,181,188):Color.FromRgb(104,107,115); } }
        public static Color Line { get { return Dark?Color.FromRgb(69,70,76):Color.FromRgb(230,231,235); } }
        public static SolidColorBrush Brush(Color color) { var b=new SolidColorBrush(color); b.Freeze(); return b; }
        public static void Apply(string theme) {
            Dark=theme=="Dark";
            if(theme=="System") try { using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) if(key!=null) Dark=Convert.ToInt32(key.GetValue("AppsUseLightTheme",1))==0; } catch { }
        }
    }
    public sealed class Ring : FrameworkElement {
        public double Value, Secondary;
        public string Label="—", Caption="";
        public Color Accent=Palette.Blue;
        public Ring() { Width=88; Height=102; }
        protected override void OnRender(DrawingContext dc) {
            base.OnRender(dc); var center=new Point(ActualWidth/2,42); double radius=31;
            dc.DrawEllipse(null,new Pen(Palette.Brush(Palette.Line),6),center,radius,radius);
            Arc(dc,center,radius,0,Math.Min(100,Value)/100*359.99,Accent);
            if(Secondary>0) Arc(dc,center,radius,Math.Min(100,Value)/100*359.99,Math.Min(100,Secondary)/100*359.99,Palette.Red);
            Text(dc,Label,center.X,29,18,Palette.Ink,true);
            Text(dc,Caption,center.X,84,10,Palette.Muted,false);
        }
        internal static void Text(DrawingContext dc,string value,double x,double y,double size,Color color,bool bold) {
            double dpi=Application.Current!=null&&Application.Current.MainWindow!=null?VisualTreeHelper.GetDpi(Application.Current.MainWindow).PixelsPerDip:1.0;
            var text=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),size,Palette.Brush(color),dpi);
            dc.DrawText(text,new Point(x-text.Width/2,y));
        }
        static void Arc(DrawingContext dc,Point center,double radius,double start,double sweep,Color color) {
            if(sweep<=0) return;
            double a=(start-90)*Math.PI/180,b=(start+sweep-90)*Math.PI/180;
            var geometry=new StreamGeometry();
            using(var g=geometry.Open()) { g.BeginFigure(new Point(center.X+radius*Math.Cos(a),center.Y+radius*Math.Sin(a)),false,false); g.ArcTo(new Point(center.X+radius*Math.Cos(b),center.Y+radius*Math.Sin(b)),new Size(radius,radius),0,sweep>180,SweepDirection.Clockwise,true,false); }
            var pen=new Pen(Palette.Brush(color),6); pen.StartLineCap=PenLineCap.Round;pen.EndLineCap=PenLineCap.Round;
            dc.DrawGeometry(null,pen,geometry);
        }
    }
    public sealed class Plot : FrameworkElement {
        public List<double> A=new List<double>(), B=new List<double>();
        public bool Percent=true, Mirrored;
        public int Capacity=180;
        public Color Accent=Palette.Blue;
        public Plot() { Height=112; ClipToBounds=true; }
        protected override void OnRender(DrawingContext dc) {
            base.OnRender(dc); double w=ActualWidth,h=ActualHeight;
            dc.DrawRoundedRectangle(Palette.Brush(Palette.Ground),null,new Rect(0,0,w,h),5,5);
            double mid=Mirrored?h/2:h-1;
            var pen=new Pen(Palette.Brush(Palette.Line),0.6);
            for(int i=1;i<4;i++) dc.DrawLine(pen,new Point(0,h*i/4),new Point(w,h*i/4));
            double max=Percent?100:Math.Max(1,A.Concat(B).Where(v=>!Double.IsNaN(v)&&!Double.IsInfinity(v)).DefaultIfEmpty(0).Max()*1.12);
            DrawSeries(dc,A,w,mid,Mirrored?h/2-4:h-4,max,Accent,false);
            if(B.Count>0) DrawSeries(dc,B,w,mid,Mirrored?h/2-4:h-4,max,Palette.Red,Mirrored);
            if(A.Count(v=>!Double.IsNaN(v))<2) Ring.Text(dc,"等待有效历史采样…",w/2,h/2-8,11,Palette.Muted,false);
        }
        void DrawSeries(DrawingContext dc,List<double> values,double w,double origin,double height,double max,Color color,bool down) {
            if(values.Count<2)return;
            double step=w/Math.Max(1,Capacity-1),start=w-(values.Count-1)*step;
            var fill=Color.FromArgb(Palette.Dark?(byte)140:(byte)100,color.R,color.G,color.B);
            int index=0;
            while(index<values.Count){
                while(index<values.Count&&(Double.IsNaN(values[index])||Double.IsInfinity(values[index])))index++;
                int first=index;while(index<values.Count&&!Double.IsNaN(values[index])&&!Double.IsInfinity(values[index]))index++;
                int last=index-1;if(last<=first)continue;
                var geometry=new StreamGeometry();using(var g=geometry.Open()){
                    g.BeginFigure(new Point(start+first*step,origin),true,true);
                    for(int i=first;i<=last;i++)g.LineTo(new Point(start+i*step,origin+(down?1:-1)*Math.Min(1,Math.Max(0,values[i])/max)*height),true,false);
                    g.LineTo(new Point(start+last*step,origin),true,false);
                }
                dc.DrawGeometry(Palette.Brush(fill),new Pen(Palette.Brush(color),1.2),geometry);
            }
        }
    }
    public sealed class CoreBars : FrameworkElement {
        public double[] Values=new double[0];
        public CoreBars() { Height=45; }
        protected override void OnRender(DrawingContext dc) {
            if(Values.Length==0) return;
            int n=Values.Length; double width=ActualWidth/n,gap=n>48?0.5:2;
            for(int i=0;i<n;i++) {
                double w=Math.Max(0.5,width-gap);
                dc.DrawRoundedRectangle(Palette.Brush(Palette.Line),null,new Rect(i*width,0,w,ActualHeight),2,2);
                double h=Math.Min(1,Values[i]/100)*ActualHeight;
                dc.DrawRoundedRectangle(Palette.Brush(Palette.Teal),null,new Rect(i*width,ActualHeight-h,w,h),2,2);
            }
        }
    }
    public sealed class Glyph : FrameworkElement {
        public string Kind;
        public Color Color=Palette.Blue;
        public Glyph(string kind,double size) { Kind=kind; Width=Height=size; }
        protected override void OnRender(DrawingContext dc) {
            double s=ActualWidth/24; dc.PushTransform(new ScaleTransform(s,s));
            var pen=new Pen(Palette.Brush(Color),1.5); pen.StartLineCap=pen.EndLineCap=PenLineCap.Round;
            if(Kind=="CPU"||Kind=="GPU") {
                dc.DrawRoundedRectangle(null,pen,new Rect(5,5,14,14),2,2); dc.DrawRectangle(null,pen,new Rect(9,9,6,6));
                for(int i=8;i<=16;i+=4) { dc.DrawLine(pen,new Point(i,2),new Point(i,5)); dc.DrawLine(pen,new Point(i,19),new Point(i,22)); dc.DrawLine(pen,new Point(2,i),new Point(5,i)); dc.DrawLine(pen,new Point(19,i),new Point(22,i)); }
            } else if(Kind=="RAM") {
                dc.DrawRoundedRectangle(null,pen,new Rect(2,6,20,11),2,2);
                for(int i=6;i<=18;i+=6) dc.DrawRectangle(null,pen,new Rect(i-2,9,3,5));
                for(int i=6;i<=18;i+=4) dc.DrawLine(pen,new Point(i,17),new Point(i,20));
            } else if(Kind=="Disk") {
                dc.DrawRoundedRectangle(null,pen,new Rect(3,4,18,16),2,2); dc.DrawLine(pen,new Point(3,14),new Point(21,14));
                dc.DrawEllipse(Palette.Brush(Color),null,new Point(17,17),1,1);
            } else if(Kind=="Net") {
                dc.DrawLine(pen,new Point(7,3),new Point(7,20));dc.DrawLine(pen,new Point(3,16),new Point(7,20));dc.DrawLine(pen,new Point(11,16),new Point(7,20));
                dc.DrawLine(pen,new Point(17,21),new Point(17,4));dc.DrawLine(pen,new Point(13,8),new Point(17,4));dc.DrawLine(pen,new Point(21,8),new Point(17,4));
            } else if(Kind=="Overview") {
                for(int i=0;i<4;i++) dc.DrawRoundedRectangle(null,pen,new Rect(3+(i%2)*10,3+(i/2)*10,7,7),1,1);
            } else if(Kind=="Settings") {
                dc.DrawEllipse(null,pen,new Point(12,12),7,7);dc.DrawEllipse(null,pen,new Point(12,12),2.5,2.5);
                for(int i=0;i<8;i++) { double a=i*Math.PI/4;dc.DrawLine(pen,new Point(12+8*Math.Cos(a),12+8*Math.Sin(a)),new Point(12+10*Math.Cos(a),12+10*Math.Sin(a))); }
            } else {
                dc.DrawEllipse(null,pen,new Point(12,12),9,9);dc.DrawLine(pen,new Point(12,10),new Point(12,17));dc.DrawEllipse(Palette.Brush(Color),null,new Point(12,6.5),1,1);
            }
            dc.Pop();
        }
    }
    public static class UI {
        public static TextBlock Text(string value,double size,Color color,bool bold=false) { return new TextBlock { Text=value,FontSize=size,Foreground=Palette.Brush(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis }; }
        public static Border Rule(double top=10,double bottom=10) { return new Border { Height=1,Background=Palette.Brush(Palette.Line),Margin=new Thickness(0,top,0,bottom) }; }
        public static Grid Row(string label,string value,Color? dot=null) {
            var g=new Grid { Margin=new Thickness(0,4,0,4) };g.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });g.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            var left=new StackPanel { Orientation=Orientation.Horizontal };
            if(dot.HasValue)left.Children.Add(new Border { Width=7,Height=7,CornerRadius=new CornerRadius(2),Background=Palette.Brush(dot.Value),Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center });
            left.Children.Add(Text(label,12,Palette.Muted));g.Children.Add(left);
            var right=Text(value,12,Palette.Ink);right.Margin=new Thickness(12,0,0,0);Grid.SetColumn(right,1);g.Children.Add(right);return g;
        }
        public static void Section(StackPanel panel,string name) {
            var g=new Grid { Margin=new Thickness(0,16,0,10) };g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });g.ColumnDefinitions.Add(new ColumnDefinition());
            var a=new Border { Height=1,Background=Palette.Brush(Palette.Line),VerticalAlignment=VerticalAlignment.Center };g.Children.Add(a);
            var text=Text(name,10,Palette.Muted);text.Margin=new Thickness(10,0,10,0);Grid.SetColumn(text,1);g.Children.Add(text);
            var b=new Border { Height=1,Background=Palette.Brush(Palette.Line),VerticalAlignment=VerticalAlignment.Center };Grid.SetColumn(b,2);g.Children.Add(b);panel.Children.Add(g);
        }
        public static Button Button(string label,Action click,bool primary=false) {
            var button=new Button { Content=label,FontSize=12,Padding=new Thickness(12,6,12,6),MinHeight=30,Cursor=System.Windows.Input.Cursors.Hand,Background=Palette.Brush(primary?Palette.Blue:Palette.Surface),Foreground=Palette.Brush(primary?Colors.White:Palette.Ink),BorderBrush=Palette.Brush(Palette.Line),BorderThickness=new Thickness(primary?0:1) };
            SkinButton(button);button.Click+=delegate { click(); };return button;
        }
        public static void SkinButton(Button button) {
            var chrome=new FrameworkElementFactory(typeof(Border));chrome.Name="Chrome";chrome.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
            chrome.SetBinding(Border.BackgroundProperty,new Binding("Background") { RelativeSource=RelativeSource.TemplatedParent });
            chrome.SetBinding(Border.BorderBrushProperty,new Binding("BorderBrush") { RelativeSource=RelativeSource.TemplatedParent });
            chrome.SetBinding(Border.BorderThicknessProperty,new Binding("BorderThickness") { RelativeSource=RelativeSource.TemplatedParent });
            chrome.SetBinding(Border.PaddingProperty,new Binding("Padding") { RelativeSource=RelativeSource.TemplatedParent });
            var content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetBinding(ContentPresenter.ContentProperty,new Binding("Content") { RelativeSource=RelativeSource.TemplatedParent });
            content.SetBinding(FrameworkElement.HorizontalAlignmentProperty,new Binding("HorizontalContentAlignment") { RelativeSource=RelativeSource.TemplatedParent });
            content.SetBinding(FrameworkElement.VerticalAlignmentProperty,new Binding("VerticalContentAlignment") { RelativeSource=RelativeSource.TemplatedParent });chrome.AppendChild(content);
            var template=new ControlTemplate(typeof(Button));template.VisualTree=chrome;
            var hover=new Trigger { Property=UIElement.IsMouseOverProperty,Value=true };hover.Setters.Add(new Setter(UIElement.OpacityProperty,0.8));template.Triggers.Add(hover);
            var pressed=new Trigger { Property=System.Windows.Controls.Button.IsPressedProperty,Value=true };pressed.Setters.Add(new Setter(UIElement.OpacityProperty,0.65));template.Triggers.Add(pressed);
            var focus=new Trigger { Property=UIElement.IsKeyboardFocusedProperty,Value=true };focus.Setters.Add(new Setter(Border.BorderBrushProperty,Palette.Brush(Palette.Blue),"Chrome"));focus.Setters.Add(new Setter(Border.BorderThicknessProperty,new Thickness(1),"Chrome"));template.Triggers.Add(focus);
            var disabled=new Trigger { Property=UIElement.IsEnabledProperty,Value=false };disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.4));template.Triggers.Add(disabled);
            button.Template=template;
        }
        public static string Name(string module) { return module=="GPU"?"GPU":module=="RAM"?"内存":module=="Disk"?"磁盘":module=="Net"?"网络":module=="Overview"?"总览":module=="Settings"?"通用设置":module=="About"?"关于":"CPU"; }
        public static TextBlock Note(string value) { var t=Text(value,11,Palette.Muted);t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;t.Margin=new Thickness(0,7,0,7);t.LineHeight=18;return t; }
    }
}
