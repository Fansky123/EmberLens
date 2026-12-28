using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;
using static Ember.UI;

namespace Ember;

public partial class MainWindow
{
    Forms.NotifyIcon? notification;
    Forms.ContextMenuStrip? commands;
    Drawing.Icon? notificationIcon;
    Button minimizeButton=null!,closeButton=null!;
    bool quitting,started;
    WindowState lastWindow=WindowState.Normal;
    internal bool TrayAvailable=>notification?.Visible==true;
    internal void SetupTray()
    {
        if(TrayAvailable||disposed)return;
        try
        {
            using var icon=Application.GetResourceStream(new Uri("pack://application:,,,/EmberLens;component/ember.ico")).Stream;
            using var original=new Drawing.Icon(icon,32,32);
            notificationIcon=(Drawing.Icon)original.Clone();
            commands=new Forms.ContextMenuStrip{ShowImageMargin=false};
            Forms.ToolStripItem Command(string caption,Action click)
                =>commands.Items.Add(caption,null,(_,_)=>Dispatcher.InvokeAsync(()=>{if(!disposed)click();}));
            Command("打开焰镜",RestoreMain);
            var play=Command("启动火炬之光：无限",OpenGame);
            Command("打开 TapTap",OpenPlatform);
            commands.Items.Add(new Forms.ToolStripSeparator());
            var floatItem=Command("打开悬浮窗",ToggleOverlay);
            var through=Command("启用鼠标穿透",()=>SetClickThrough(!ClickThrough));
            var fold=Command("收起悬浮窗",ToggleFolded);
            commands.Items.Add(new Forms.ToolStripSeparator());
            Command("装备对比",()=>OpenAt(3));
            Command("加点助手",()=>OpenAt(9));
            Command("成长规划",()=>OpenAt(10));
            Command("每日收益",()=>{RestoreMain();ShowDay();});
            Command("刷图收益",()=>OpenAt(1));
            Command("交易行情",()=>OpenAt(2));
            Command("个人中心",()=>OpenAt(8));
            Command("设置",()=>OpenAt(5));
            Command("检查更新",OpenUpdates);
            var stop=Command("关闭实时指导",()=>SetLiveCoach(!prefs.LiveCoach));
            commands.Items.Add(new Forms.ToolStripSeparator());
            Command("退出焰镜",Quit);
            commands.Opening+=(_,_)=>{
                RefreshGame(true);
                play.Text=launcher.State switch{GameState.Running=>"切回火炬之光：无限",GameState.Starting=>"游戏启动中…",_=>"启动火炬之光：无限"};
                play.Enabled=launcher.State!=GameState.Starting;
                floatItem.Text=overlay==null?"打开悬浮窗":"关闭悬浮窗";
                through.Text=ClickThrough?"解锁悬浮窗以拖动":"锁定悬浮窗，点击穿透";
                if(through is Forms.ToolStripMenuItem item)item.ShortcutKeyDisplayString=OverlayShortcut?.Replace(" ","")??"";
                through.Visible=fold.Visible=overlay!=null;
                fold.Text=prefs.Folded?"展开悬浮窗":"收起悬浮窗";
                stop.Text=prefs.LiveCoach?OnlineReady?"关闭实时指导并暂停 AI 带练":"关闭实时指导":"开启免费本地指导";
            };
            notification=new Forms.NotifyIcon{Icon=notificationIcon,ContextMenuStrip=commands,Text="焰镜 · 点击打开，右键显示菜单",Visible=true};
            notification.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Dispatcher.InvokeAsync(RestoreMain);};
            notification.MouseDoubleClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Dispatcher.InvokeAsync(RestoreMain);};
            notification.BalloonTipClicked+=(_,_)=>Dispatcher.InvokeAsync(()=>{if(!disposed){if(gearBalloon)OpenAt(3);else{marketTab=3;OpenAt(2);}}});
            StateChanged+=TrayState;
            Closing+=CheckClose;
        }
        catch(Exception){ClearTray();}
        TrayLabels();
    }
    void TrayLabels()
    {
        static void Set(Button b,string name){b.ToolTip=name;AutomationProperties.SetName(b,name);}
        Set(minimizeButton,TrayAvailable&&prefs.MinimizeToTray?"最小化到托盘":"最小化");
        Set(closeButton,TrayAvailable&&prefs.CloseToTray?"收进系统托盘":"退出焰镜");
    }
    void TrayState(object? sender,EventArgs e)
    {
        if(WindowState!=WindowState.Minimized){lastWindow=WindowState;return;}
        if(TrayAvailable&&prefs.MinimizeToTray&&!quitting&&!disposed)Hide();
    }
    void CheckClose(object? sender,System.ComponentModel.CancelEventArgs e)
    {
        if(quitting||disposed||!prefs.CloseToTray||!TrayAvailable||Dispatcher.HasShutdownStarted)return;
        e.Cancel=true;
        Hide();
    }
    internal void RestoreMain()
    {
        if(disposed||quitting)return;
        if(WindowState==WindowState.Minimized)WindowState=lastWindow;
        if(!IsVisible)Show();
        Activate();
    }
    internal void OpenAt(int index)
    {
        if(disposed||quitting)return;
        RestoreMain();
        if(index==9&&prefs.LiveCoach)ShowCoachTopic(CoachTopic.Now);
        else if(index==3)OpenEquipment(0);
        else if(index==5)OpenSettings(0);
        else Page(index);
    }
    internal void Quit(){if(disposed||quitting)return;quitting=true;Close();}
    void ClearTray()
    {
        StateChanged-=TrayState;Closing-=CheckClose;
        if(notification!=null){notification.Visible=false;notification.Dispose();notification=null;}
        commands?.Dispose();commands=null;
        notificationIcon?.Dispose();notificationIcon=null;
    }
    void NotifyPrice(string message)
    {
        if(!prefs.PriceBubble||notification==null||sample||capture||string.IsNullOrEmpty(message))return;
        gearBalloon=false;
        try{notification.ShowBalloonTip(6500,"焰镜 · 到价提醒",message.Length>200?message[..200]+"…":message,Forms.ToolTipIcon.Info);}
        catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
    }
    Border TrayOptions()
    {
        CheckBox Option(string label,bool value,Action<bool> update)
        {
            var c=new CheckBox{Content=label,IsChecked=value,VerticalContentAlignment=VerticalAlignment.Center,
                Foreground=ColorOf(White),IsEnabled=capture||TrayAvailable};
            c.Click+=(_,_)=>{update(c.IsChecked==true);TrayLabels();Save();};
            return c.Gap(top:11);
        }
        var info=!capture&&!TrayAvailable?"当前系统托盘不可用，已保留普通最小化和关闭。":"点击托盘图标恢复窗口，右键可切换悬浮窗或完全退出。收起后日志和已授权的自动分析仍会继续。";
        return Panel(V(Header("系统托盘",Badge("即时保存",true)),
            Option("最小化时收进托盘",prefs.MinimizeToTray,v=>prefs.MinimizeToTray=v),
            Option("关闭主窗口时收进托盘",prefs.CloseToTray,v=>prefs.CloseToTray=v),
            Option("到价时显示 Windows 通知",prefs.PriceBubble,v=>prefs.PriceBubble=v),
            Option("未开悬浮窗时，装备升级发 Windows 通知",prefs.GearBubble,v=>prefs.GearBubble=v),
            WrapText(info).Gap(top:10)));
    }
}

// One instance per Windows logon session. Opening the executable again
// restores the hidden client without creating duplicate log or billing loops.
sealed class DesktopInstance : IDisposable
{
    readonly EventWaitHandle signal;
    RegisteredWaitHandle? watcher;
    public bool First {get;}
    public DesktopInstance()
    {
        signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\EmberLens.ShowMain.1",out bool first);
        First=first;
        if(!first)signal.Set();
    }
    public void Listen(MainWindow view)
    {
        watcher=ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>{
            if(!view.Dispatcher.HasShutdownStarted)view.Dispatcher.InvokeAsync(view.RestoreMain,DispatcherPriority.Normal);
        },null,Timeout.Infinite,false);
    }
    public void Dispose(){watcher?.Unregister(null);signal.Dispose();}
}
