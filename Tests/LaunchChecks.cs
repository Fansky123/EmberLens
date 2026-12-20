using System.Diagnostics;
using Ember;

static class LaunchChecks
{
    sealed class Host:LaunchHost
    {
        public long Time;
        public override long Now=>Time;
        public bool Installed=true,Fail,CanFocus=true;
        public GameProcess Game,Platform;
        public nint Focused;
        public List<ProcessStartInfo> Starts=[];
        public override GameProcess Find(string name)
            =>name==GameInstall.Game?Game:name==GameInstall.Platform?Platform:throw new Exception(name);
        public override bool Focus(nint window){Focused=window;return CanFocus;}
        public override void Start(ProcessStartInfo info)
        {
            if(Fail)throw new System.ComponentModel.Win32Exception(2);
            Starts.Add(info);
        }
        public override bool Exists(string path)=>Installed;
        public string Registration="\"C:\\Program Files\\TapTap\\TapTap.exe\" \"--\" \"%1\" --unwanted";
        public override string? Read(string key,string name)
            =>key==@"HKEY_CLASSES_ROOT\taptap\shell\open\command"&&name==""?Registration:null;
    }
    public static void Run(Action<bool,string> check)
    {
        var h=new Host();
        var l=new GameLauncher(h);
        check(l.Refresh()==GameState.Ready&&h.Starts.Count==0,"checking the game never starts it");
        check(l.OpenGame()==null&&l.State==GameState.Starting&&l.OpenGame()==null&&h.Starts.Count==1,"suppress repeated launch during startup");
        var game=h.Starts.Single();
        check(l.OpenPlatform()==null&&l.OpenPlatform()==null&&h.Starts.Count==2,"launcher stays available while waiting for login");
        var platform=h.Starts.Last();
        check(game.FileName==@"C:\Program Files\TapTap\TapTap.exe"&&game.WorkingDirectory==@"C:\Program Files\TapTap"&&
            game.ArgumentList is ["--","taptap://taptap.com/app?app_id=172664&auto_launch=true&ch_src=desktop---&game_type=pc&platform=pc"]&&game.Arguments=="",
            "fixed TapTap PC app ID and arguments, ignoring registry arguments");
        check(platform.FileName==game.FileName&&platform.ArgumentList.Count==0&&platform.Arguments=="","TapTap alone opens without a game URI");
        var bad=new Host();
        foreach(var s in new[]{@"\\server\share\TapTap.exe","TapTap.exe","C:TapTap.exe",@"C:\Apps\Other.exe",@"C:\Apps\TapTap.exe.bat","\"C:\\Games\\TapTap.exe"})
        {
            bad.Registration=s;
            check(GameInstall.Command(bad,true)==null,"reject unsafe launcher: "+s);
        }
        h.Time=16000;
        check(l.Refresh()==GameState.Ready,"retry after platform timeout");
        h.Game=new(true,0);
        check(l.OpenGame()==null&&l.State==GameState.Starting&&h.Starts.Count==2,"process without a window is already starting");
        h.Game=new(true,32);
        check(l.OpenGame()==null&&l.State==GameState.Running&&h.Focused==32&&h.Starts.Count==2,"focus the game without relaunching");
        h.Platform=new(true,57);
        check(l.OpenPlatform()==null&&h.Focused==57&&h.Starts.Count==2,"focus the existing platform");
        h.CanFocus=false;
        check(l.OpenGame()!=null&&h.Starts.Count==2,"blocked focus never spawns a duplicate game");
        h.Game=h.Platform=default;
        h.Installed=false;
        check(l.OpenGame()!=null&&l.OpenPlatform()!=null&&h.Starts.Count==2,"missing platform offers guidance");
        h.Installed=true;h.Fail=true;
        check(l.OpenGame()!=null&&l.State==GameState.Ready,"failed launch allows immediate retry");
        h.Fail=false;
        check(l.OpenGame()==null&&h.Starts.Count==3,"retry succeeds after platform repair");
    }
}
