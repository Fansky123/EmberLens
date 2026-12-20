using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Ember;

enum GameState { Ready, Starting, Running }
readonly record struct GameProcess(bool Exists,nint Window);

// A running process may not have created its window yet. Do not launch another copy.
sealed class GameLauncher(LaunchHost host)
{
    long nextProbe,gameUntil,platformUntil;
    public GameState State { get; private set; }

    public GameState Refresh(bool now=false)
    {
        if(now||host.Now>=nextProbe)Observe();
        return State;
    }
    GameProcess Observe()
    {
        var game=host.Find(GameInstall.Game);
        if(game.Window!=0)gameUntil=0;
        State=game.Window!=0?GameState.Running:
            game.Exists||gameUntil>host.Now?GameState.Starting:GameState.Ready;
        nextProbe=host.Now+(State==GameState.Starting?650:4000);
        return game;
    }
    public string? OpenGame()
    {
        var game=Observe();
        if(game.Window!=0)return host.Focus(game.Window)?null:"游戏已在运行。请按 Alt + Tab 切回游戏。";
        if(State==GameState.Starting)return null;
        var error=Start(true);
        if(error==null)
        {
            gameUntil=host.Now+15000;
            State=GameState.Starting;
            nextProbe=host.Now+650;
        }
        return error;
    }
    public string? OpenPlatform()
    {
        var platform=host.Find(GameInstall.Platform);
        if(platform.Window!=0&&host.Focus(platform.Window))return null;
        if(host.Now<platformUntil)return null;
        var error=Start(false);
        if(error==null)platformUntil=host.Now+3000;
        return error;
    }
    string? Start(bool game)
    {
        try
        {
            var info=GameInstall.Command(host,game);
            if(info==null)return GameInstall.Missing(game);
            host.Start(info);
            return null;
        }
        catch(Win32Exception e) when(e.NativeErrorCode==1223){return "启动已取消。";}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException or ArgumentException or System.Security.SecurityException)
        {
            return GameInstall.Failed(game);
        }
    }
}

class LaunchHost
{
    public virtual long Now=>Environment.TickCount64;
    public virtual string? Read(string key,string name)
        =>OperatingSystem.IsWindows()?Registry.GetValue(key,name,null) as string:null;
    public virtual bool Exists(string path)=>File.Exists(path);
    public virtual void Start(ProcessStartInfo info){using var process=Process.Start(info);}
    public virtual GameProcess Find(string name)
    {
        bool found=false;
        try
        {
            using var self=Process.GetCurrentProcess();
            int session=self.SessionId;
            var matches=Process.GetProcessesByName(name);
            try
            {
                foreach(var p in matches)
                {
                    try
                    {
                        if(p.SessionId!=session)continue;
                        found=true;
                        var h=p.MainWindowHandle;
                        if(h!=0)return new(true,h);
                    }
                    catch(Exception e) when(e is InvalidOperationException or Win32Exception){}
                }
            }
            finally{foreach(var p in matches)p.Dispose();}
        }
        catch(Exception e) when(e is InvalidOperationException or Win32Exception){}
        return new(found,0);
    }
    public virtual bool Focus(nint window)
    {
        if(IsIconic(window))ShowWindowAsync(window,9); // SW_RESTORE
        return SetForegroundWindow(window)||GetForegroundWindow()==window;
    }
    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint hwnd,int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
}

// Match the PC shortcut created by TapTap for the Chinese edition. Only the
// executable path is read from Windows. Arguments and the game ID are fixed.
static class GameInstall
{
    public const string Game="torchlight_infinite",Platform="TapTap";
    const string GameUri="taptap://taptap.com/app?app_id=172664&auto_launch=true&ch_src=desktop---&game_type=pc&platform=pc";
    public static string Missing(bool game)=> "未找到 TapTap PC 启动器。请先安装或打开一次 TapTap PC，再重试。";
    public static string Failed(bool game)=>game?"无法启动游戏，请在 TapTap PC 中检查登录状态和游戏安装。":"无法打开 TapTap PC，请检查平台安装。";

    public static ProcessStartInfo? Command(LaunchHost host,bool game)
    {
        foreach(var key in new[]{
            @"HKEY_CLASSES_ROOT\taptap\shell\open\command",
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\App Paths\TapTap.exe",
            @"HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\App Paths\TapTap.exe"})
        {
            string cmd=host.Read(key,"")?.Trim()??"";
            if(cmd.Length==0)continue;
            int end=cmd.StartsWith('"')?cmd.IndexOf('"',1):cmd.IndexOf(' ');
            string path=cmd.StartsWith('"')?(end>1?cmd[1..end]:""):end<0?cmd:cmd[..end];
            if(path.Length<4||!char.IsAsciiLetter(path[0])||path[1]!=':'||!Path.IsPathFullyQualified(path)||
                !Path.GetFileName(path).Equals("TapTap.exe",StringComparison.OrdinalIgnoreCase)||!host.Exists(path))continue;
            var info=new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path)!,UseShellExecute=true};
            if(game){info.ArgumentList.Add("--");info.ArgumentList.Add(GameUri);}
            return info;
        }
        return null;
    }
}
