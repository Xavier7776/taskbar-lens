using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using StatsWindows;

class PopupLifecycleTests {
    static readonly List<string> checks=new List<string>();
    static readonly List<Exception> errors=new List<Exception>();
    static void Pump(){
        var frame=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(60)};
        timer.Tick+=delegate{timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);
        if(errors.Count>0)throw new Exception("Unhandled WPF event error",errors[0]);
    }
    static PopupWindow Popup(){return Application.Current.Windows.OfType<PopupWindow>().SingleOrDefault(w=>w.IsVisible);}
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static IEnumerable<DependencyObject> Descendants(DependencyObject parent){
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var child=VisualTreeHelper.GetChild(parent,i);yield return child;foreach(var item in Descendants(child))yield return item;}
    }
    static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();}
    [STAThread] static int Main(){
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        application.DispatcherUnhandledException+=delegate(object sender,DispatcherUnhandledExceptionEventArgs e){errors.Add(e.Exception);e.Handled=true;};
        AppController controller=null;
        try{
            // Exercise production windows and handlers without another taskbar strip,
            // tray icons, preference writes, or temperature authorization.
            controller=new AppController(true,new Preferences(),false);
            var area=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            var initialAnchor=new Rect(area.Left+area.Width*0.4,area.Bottom,1,48);
            var opening=new PopupWindow("CPU",controller,true,initialAnchor);
            bool transparentAtShow=false,revealedAtAnchor=false;
            opening.IsVisibleChanged+=delegate(object sender,DependencyPropertyChangedEventArgs e){if((bool)e.NewValue)transparentAtShow=opening.Opacity==0;};
            var opacity=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(UIElement.OpacityProperty,typeof(PopupWindow));
            EventHandler onOpacity=delegate{
                if(opening.Opacity<=0)return;
                var point=opening.PointToScreen(new Point(opening.ActualWidth/2,opening.ActualHeight));
                revealedAtAnchor=Math.Abs(point.X-initialAnchor.X-0.5)<2&&point.Y<initialAnchor.Top&&point.Y>initialAnchor.Top-30;
                Require(revealedAtAnchor,"First nontransparent frame appeared before final anchor placement");
            };
            opacity.AddValueChanged(opening,onOpacity);opening.Show();Pump();
            Require(transparentAtShow&&revealedAtAnchor&&opening.Opacity==1,"Popup exposed an initial unpositioned frame");
            opacity.RemoveValueChanged(opening,onOpacity);opening.CloseSafely();Pump();
            checks.Add("initial show remains transparent until final anchor placement");
            var abandoned=new PopupWindow("GPU",controller,true,initialAnchor);abandoned.Show();abandoned.CloseSafely();Pump();
            Require(abandoned.IsClosing&&abandoned.Opacity==0,"Deferred reveal reopened a closed popup");
            checks.Add("closing before deferred reveal does not expose a ghost window");
            double previousCenter=Double.NaN;
            foreach(double fraction in new[]{0.25,0.55}){
                var anchor=new Rect(area.Left+area.Width*fraction,area.Bottom,1,48);
                controller.OpenPopup("CPU",true,anchor);Pump();
                var anchored=Popup();var center=anchored.PointToScreen(new Point(anchored.ActualWidth/2,anchored.ActualHeight));
                Require(Math.Abs(center.X-anchor.X-0.5)<2,"Popup did not center over clicked point");
                Require(center.Y<anchor.Top&&center.Y>anchor.Top-30,"Popup did not sit above taskbar");
                if(!Double.IsNaN(previousCenter))Require(center.X>previousCenter+area.Width*0.25,"Different click points reused a fixed right-side position");
                previousCenter=center.X;
            }
            checks.Add("physical click anchors at two taskbar positions");
            foreach(double x in new[]{(double)area.Left+1,area.Right-1.0}){
                controller.OpenPopup("GPU",true,new Rect(x,area.Bottom,1,48));Pump();var anchored=Popup();
                var topLeft=anchored.PointToScreen(new Point());var bottomRight=anchored.PointToScreen(new Point(anchored.ActualWidth,anchored.ActualHeight));
                Require(topLeft.X>=area.Left&&bottomRight.X<=area.Right&&topLeft.Y>=area.Top&&bottomRight.Y<=area.Bottom,"Anchored popup escaped monitor work area");
            }
            checks.Add("left and right edge clamping on actual monitor");
            var overviewAnchor=new Rect(area.Left+area.Width*0.4,area.Bottom,1,48);
            controller.OpenPopup("Overview",true,overviewAnchor);Pump();
            Click(Descendants(Popup()).OfType<Button>().First(b=>b.Content is string&&((string)b.Content).StartsWith("CPU ")));
            var navigated=Popup();Require(navigated.Title.Contains("CPU")&&Math.Abs(navigated.PointToScreen(new Point(navigated.ActualWidth/2,0)).X-overviewAnchor.X-0.5)<2,"Module navigation lost click anchor");
            checks.Add("overview navigation preserves original click anchor");
            for(int i=0;i<12;i++){
                string module=new[]{"CPU","GPU","RAM","Net"}[i%4];controller.OpenPopup(module,true);Pump();
                Require(Popup()!=null&&Popup().Title.Contains(UI.Name(module)),"Module switch failed");
            }
            checks.Add("12 repeated opens and module replacements");
            var closing=Popup();closing.CloseSafely();closing.CloseSafely();Pump();
            Require(Popup()==null,"Popup remained visible after close");checks.Add("active close and reentrant deactivation");
            controller.OpenPopup("CPU",true);Pump();
            var settings=Descendants(Popup()).OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="打开设置");
            Click(settings);Require(Popup()==null&&controller.Main.IsVisible&&controller.Main.Selected=="Settings","Settings transition failed");
            checks.Add("settings activation followed by duplicate close request");
            controller.Main.Hide();controller.OpenPopup("RAM",true);Pump();
            var unpinned=Popup();controller.ShowMain("Overview");Pump();
            Require(unpinned.IsClosing&&!unpinned.IsVisible,"Outside activation failed to dismiss");checks.Add("outside activation closes unpinned popup");
            controller.Main.Hide();controller.OpenPopup("GPU",true);Pump();var pinned=Popup();
            Click(Descendants(pinned).OfType<Button>().Single(b=>Object.Equals(b.Content,"固定")));
            controller.ShowMain("Overview");Pump();Require(pinned.IsVisible,"Pinned popup dismissed");
            checks.Add("pinned popup survives outside activation");
            var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(pinned),0,Key.Escape){RoutedEvent=Keyboard.KeyDownEvent};
            pinned.RaiseEvent(key);Pump();Require(Popup()==null,"Escape failed to dismiss");checks.Add("Escape dismissal and reopen");
            controller.OpenPopup("CPU",true);Pump();Require(Popup()!=null,"Reopen failed");
            controller.Dispose();controller=null;Pump();checks.Add("shutdown with active popup");
            Console.WriteLine("{\"passed\":true,\"unhandledErrors\":"+errors.Count+",\"checks\":["+String.Join(",",checks.Select(c=>"\""+c+"\""))+ "]}");
            application.Shutdown();return 0;
        }catch(Exception error){Console.Error.WriteLine(error);if(controller!=null)controller.Dispose();application.Shutdown();return 1;}
    }
}
