using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Ember;

// Check Windows' actual cross-process hit testing without sending mouse
// input, changing focus, or needing a game to be open.
static class OverlayChecks
{
    [StructLayout(LayoutKind.Sequential)]
    struct PointPx { public int X,Y; }
    [DllImport("user32.dll")]static extern nint WindowFromPoint(PointPx point);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int Style(nint window,int index);
    [DllImport("user32.dll",EntryPoint="SendMessageW")]static extern nint SendToTestWindow(nint window,int msg,nint wParam,nint lParam);

    public static void RunTarget()
    {
        var thread=new Thread(()=>{
            var app=new Application();
            var work=SystemParameters.WorkArea;
            var target=new Window{
                Title="EmberLens overlay test target",ShowActivated=false,ShowInTaskbar=false,Topmost=true,
                ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,AllowsTransparency=true,
                Opacity=.025,Background=Brushes.Black,Content=new Border{Background=Brushes.Black},Width=330,Height=115,
                Left=work.Left+20,Top=work.Top+20
            };
            target.Loaded+=(_,_)=>{
                Console.WriteLine(new WindowInteropHelper(target).Handle.ToInt64());
                Console.Out.Flush();
            };
            _=Task.Run(async()=>{
                await Task.WhenAny(Task.Run(()=>Console.ReadLine()),Task.Delay(15000));
                await target.Dispatcher.InvokeAsync(target.Close);
            });
            app.Run(target);
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
    }

    static IEnumerable<T> Elements<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is T item)yield return item;
        foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach(var node in Elements<T>(child))yield return node;
    }

    public static async Task Verify(MainWindow view,Action<bool,string> check)
    {
        var migrated=JsonSerializer.Deserialize<Settings>("""{"RememberOverlay":true,"X":55,"Y":37}""")!;
        check(migrated is {OverlayClickThrough:true,OverlayBackground:0,RememberOverlay:true,X:55,Y:37},"legacy settings default to a transparent click-through overlay");
        var glass=view.OverlayView();
        check(glass.Background is SolidColorBrush {Color.A:0}&&!glass.IsHitTestVisible&&!Elements<Button>(glass).Any(),"passive overlay has clear background and no misleading buttons");
        view.Page(5);
        Elements<Button>(view).Single(x=>x.Content as string=="悬浮窗与通知").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var slider=Elements<Slider>(view).Single();
        slider.Value=65;
        check(view.OverlayView().Background is SolidColorBrush {Color.A:>=165 and <=167}&&view.OverlayView().Opacity==1,"background control does not dim text");
        var setting=Elements<CheckBox>(view).Single(c=>c.Content?.ToString()?.Contains("鼠标穿透")==true);
        view.SetClickThrough(false);
        check(setting.IsChecked==false&&Elements<Button>(view.OverlayView()).Any(b=>b.Content?.ToString()=="锁定"),"unlocked overlay has controls and updates settings");
        var saved=JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(view.prefs))!;
        check(!saved.OverlayClickThrough&&saved.OverlayBackground==65,"mode and tint survive a restart");
        view.SetClickThrough(true);
        var info=new ProcessStartInfo(Environment.ProcessPath!,"--overlay-target"){
            RedirectStandardInput=true,RedirectStandardOutput=true,CreateNoWindow=true,UseShellExecute=false
        };
        using var child=Process.Start(info)!;
        try
        {
            string? ready=await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(6));
            var below=(nint)long.Parse(ready!);
            var work=SystemParameters.WorkArea;
            view.prefs.X=work.Left+26;view.prefs.Y=work.Top+26;
            view.prefs.Folded=true;
            view.ToggleOverlay();
            var actual=Application.Current.Windows.OfType<Window>().Single(w=>w.Title=="焰镜 · 刷图悬浮窗");
            actual.Opacity=.08; // Keep the brief test surface unobtrusive.
            nint hwnd=new WindowInteropHelper(actual).Handle;
            async Task<bool> Hit(nint expected)
            {
                for(int i=0;i<18;i++)
                {
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    bool correct=true;
                    foreach(var p in new[]{new Point(22,23),new Point(82,22),new Point(225,22),new Point(145,46)})
                    {
                        var screen=actual.PointToScreen(p);
                        correct&=WindowFromPoint(new(){X=(int)screen.X,Y=(int)screen.Y})==expected;
                    }
                    if(correct)return true;
                    await Task.Delay(30);
                }
                return false;
            }
            check((Style(hwnd,-20)&0x08080020)==0x08080020&&await Hit(below),"layered no-activate overlay passes icon, label, hint and body hits to another process");
            var hotkey=view.OverlayShortcut;
            if(hotkey!=null)
            {
                check(Elements<TextBlock>((DependencyObject)actual.Content).Any(t=>t.Text.Contains(hotkey+" 解锁")),"overlay shortcut displayed: "+hotkey);
                // Exercise only the test window's message handler. Never send real key events.
                SendToTestWindow(hwnd,0x0312,0x4E32,0x00450003);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                check(!view.ClickThrough&&await Hit(hwnd),"overlay shortcut unlocks without focus");
                SendToTestWindow(hwnd,0x0312,0x4E32,0x00450003);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                check(view.ClickThrough&&await Hit(below),"overlay shortcut re-locks without focus");
            }
            else check(Elements<TextBlock>((DependencyObject)actual.Content).Any(t=>t.Text.Contains("设置解锁")),"busy shortcut offers the settings fallback");
            view.SetClickThrough(false);
            check((Style(hwnd,-20)&0x08000020)==0&&await Hit(hwnd),"unlock restores native interaction and dragging surface");
            var button=Elements<Button>((DependencyObject)actual.Content).Single(b=>Equals(b.Content,"锁定"));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(view.ClickThrough&&await Hit(below),"overlay control immediately restores cross-process pass-through");
            slider.Value=0;view.prefs.Folded=false;view.Page(0);
            check((Style(hwnd,-20)&0x20)!=0&&await Hit(below),"zero tint, layout changes and refresh preserve mouse routing");
            view.ToggleOverlay();
            check(!actual.IsVisible&&view.prefs.OverlayClickThrough,"closing overlay preserves the chosen mode");
            view.prefs.Folded=true;
            view.ToggleOverlay();
            actual=Application.Current.Windows.OfType<Window>().Single(w=>w.Title=="焰镜 · 刷图悬浮窗");
            actual.Opacity=.08;
            check(hotkey==view.OverlayShortcut&&view.ClickThrough&&await Hit(below),"reopening applies saved mode and releases the previous hotkey");
            view.ToggleOverlay();
        }
        finally
        {
            if(!child.HasExited)child.StandardInput.Close();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
        }
    }
}
