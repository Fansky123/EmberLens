using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using static Ember.UI;

namespace Ember;

// WPF hit testing covers only our own visual tree. Windows must skip the entire
// layered window, including the pixels occupied by text, for another app to receive the click.
internal sealed class OverlayInput : IDisposable
{
    const int ExStyle=-20,Transparent=0x20,Layered=0x80000,NoActivate=0x08000000;
    const int HotkeyMessage=0x0312,ToggleId=0x4E32;
    const uint NoRepeat=0x4000,CtrlAlt=0x3,CtrlShift=0x6;
    static readonly (uint Modifiers,uint Key,string Label)[] Shortcuts=[
        (CtrlAlt,0x45,"Ctrl + Alt + E"),
        (CtrlShift,0x78,"Ctrl + Shift + F9"),
        (CtrlAlt,0x79,"Ctrl + Alt + F10")
    ];
    readonly HwndSource source;
    readonly Action toggle;
    readonly nint handle;
    bool disposed;
    internal string? Shortcut {get;}
    internal bool Enabled {get;private set;}

    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
    static extern int GetStyle(nint hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")]
    static extern int SetStyle(nint hwnd,int index,int value);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(nint hwnd,nint after,int left,int top,int width,int height,uint flags);
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(nint hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(nint hwnd,int id);

    internal OverlayInput(Window window,Action toggle)
    {
        handle=new WindowInteropHelper(window).Handle;
        source=HwndSource.FromHwnd(handle)??throw new InvalidOperationException("悬浮窗尚未初始化");
        this.toggle=toggle;
        source.AddHook(HandleMessage);
        foreach(var candidate in Shortcuts)
        {
            if(!RegisterHotKey(handle,ToggleId,candidate.Modifiers|NoRepeat,candidate.Key))continue;
            Shortcut=candidate.Label;
            break;
        }
    }

    internal bool Apply(bool enable)
    {
        if(disposed)return false;
        int previous=GetStyle(handle,ExStyle);
        // AllowsTransparency supplies WS_EX_LAYERED. Leave all unrelated styles intact.
        int mask=Transparent|NoActivate;
        int next=enable?previous|mask:previous&~mask;
        if(previous!=next)
        {
            SetStyle(handle,ExStyle,next);
            const uint noMoveSizeZOrderOrFocus=0x0001|0x0002|0x0004|0x0010|0x0200;
            SetWindowPos(handle,0,0,0,0,0,noMoveSizeZOrderOrFocus|0x0020);
        }
        int actual=GetStyle(handle,ExStyle);
        Enabled=(actual&(Layered|Transparent))==(Layered|Transparent);
        return (actual&Layered)!=0&&(actual&mask)==(enable?mask:0);
    }

    nint HandleMessage(nint hwnd,int message,nint wParam,nint lParam,ref bool handled)
    {
        if(!disposed&&Shortcut!=null&&message==HotkeyMessage&&wParam==ToggleId)
        {
            handled=true;
            source.Dispatcher.InvokeAsync(()=>{if(!disposed)toggle();});
        }
        return 0;
    }

    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        if(Shortcut!=null)UnregisterHotKey(handle,ToggleId);
        if(!source.IsDisposed)source.RemoveHook(HandleMessage);
    }
}

public partial class MainWindow
{
    OverlayInput? overlayInput;
    bool overlayModeFailed;
    Action? refreshOverlayOptions;
    internal bool ClickThrough=>overlayInput?.Enabled??prefs.OverlayClickThrough;
    internal string? OverlayShortcut=>overlayInput?.Shortcut;
    string UnlockHint=>OverlayShortcut is {} key?key+" 解锁":capture&&overlayInput==null?"Ctrl + Alt + E 解锁":
        TrayAvailable?"右键托盘解锁":"从设置解锁";

    public void ToggleOverlay()
    {
        if(overlay!=null){overlay.Close();return;}
        var work=SystemParameters.WorkArea;
        var win=overlay=new Window {Width=307,SizeToContent=SizeToContent.Height,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            ShowInTaskbar=false,Topmost=true,ShowActivated=false,Title="焰镜 · 刷图悬浮窗",Background=Brushes.Transparent,AllowsTransparency=true,
            FontFamily=FontFamily,Resources=Resources,UseLayoutRounding=true,
            Left=Math.Clamp(prefs.X??work.Right-330,work.Left,Math.Max(work.Right-307,work.Left)),
            Top=Math.Clamp(prefs.Y??work.Top+110,work.Top,Math.Max(work.Top,work.Bottom-210))};
        win.SourceInitialized+=(_,_)=>{
            overlayInput=new OverlayInput(win,()=>SetClickThrough(!ClickThrough));
            overlayModeFailed=!overlayInput.Apply(prefs.OverlayClickThrough);
        };
        win.Closing+=(_,_)=>overlayInput?.Dispose();
        win.Closed+=(_,_)=>{
            prefs.X=win.Left;prefs.Y=win.Top;overlay=null;newestSwap=null;overlayInput=null;overlayModeFailed=false;
            if(!disposed)prefs.RememberOverlay=false;
            Save();UpdateWindowTools();refreshOverlayOptions?.Invoke();
        };
        win.MouseLeftButtonDown+=(_,e)=>{
            if(!ClickThrough&&e.LeftButton==MouseButtonState.Pressed)win.DragMove();
        };
        win.SizeChanged+=(_,_)=>{
            if(win.Top+win.ActualHeight>work.Bottom)win.Top=Math.Max(work.Top,work.Bottom-win.ActualHeight-4);
        };
        prefs.RememberOverlay=true;Save();
        UpdateWindowTools();UpdateOverlay();win.Show();
        // Check the final native styles after WPF's first Show as well.
        SetClickThrough(prefs.OverlayClickThrough);
    }

    internal void SetClickThrough(bool enabled)
    {
        overlayModeFailed=overlayInput!=null&&!overlayInput.Apply(enabled);
        prefs.OverlayClickThrough=overlayInput?.Enabled??enabled;
        Save();UpdateOverlay();refreshOverlayOptions?.Invoke();
    }

    void ToggleFolded()
    {
        prefs.Folded=!prefs.Folded;Save();UpdateOverlay();
    }
    void UpdateOverlay()
    {
        if(overlay==null)return;
        overlay.Content=OverlayView();
    }

    Border OverlayOptions()
    {
        var through=new CheckBox{Content="锁定悬浮窗，鼠标穿透到游戏",Foreground=ColorOf(White),FontSize=14,VerticalContentAlignment=VerticalAlignment.Center};
        var status=T("",13,Muted);
        var percent=T("",13,Orange,true);
        var slider=new Slider{Minimum=0,Maximum=100,TickFrequency=5,SmallChange=5,LargeChange=10,IsSnapToTickEnabled=true,
            IsMoveToPointEnabled=true,Value=prefs.OverlayBackground,VerticalAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(slider,"锁定时背景不透明度");
        void Refresh()
        {
            through.IsChecked=ClickThrough;
            percent.Text=prefs.OverlayBackground==0?"0% · 纯文字":prefs.OverlayBackground+"%";
            status.Text=overlayModeFailed?"切换未成功，请关闭悬浮窗后重新打开。":
                overlayInput==null?"开启后可按悬浮窗右上角的快捷键切换。解锁后可以拖动和操作。":
                OverlayShortcut is {} key?key+" 锁定或解锁。解锁后可拖动和操作悬浮窗。":
                "快捷键已被占用，可用此开关"+(TrayAvailable?"或托盘右键菜单":"")+"切换。";
            status.Foreground=ColorOf(overlayModeFailed||overlayInput!=null&&OverlayShortcut==null?Orange:Muted);
        }
        var hints=new CheckBox{Content="悬浮窗显示天赋和技能加点提示",IsChecked=prefs.ShowGrowth,Foreground=ColorOf(White),FontSize=14,VerticalContentAlignment=VerticalAlignment.Center};
        hints.Click+=(_,_)=>{prefs.ShowGrowth=hints.IsChecked==true;Save();UpdateOverlay();};
        through.Click+=(_,_)=>SetClickThrough(through.IsChecked==true);
        slider.ValueChanged+=(_,_)=>{
            prefs.OverlayBackground=(int)slider.Value;
            Save();UpdateOverlay();Refresh();
        };
        refreshOverlayOptions=Refresh;Refresh();
        return Panel(V(Header("悬浮窗",Badge("即时保存",true)),through.Gap(top:14),status.Gap(top:9),
            Cols([1,0],T("锁定时背景不透明度",13,Muted),percent).Gap(top:16),slider.Gap(top:8),hints.Gap(top:16)));
    }
}
