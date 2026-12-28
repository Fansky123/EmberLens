using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using static Ember.UI;
using static Ember.Report;
namespace Ember;
public partial class MainWindow:Window
{
    internal readonly Settings prefs;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(900)};
    readonly string[] sections=["首页","刷图收益","交易行情","装备对比","AI 教练","设置","我的角色","游戏百科","个人中心","加点助手","成长规划"];
    readonly Archive archive=new(Settings.Home);
    readonly Tape tape=new(Settings.Home);
    readonly bool capture;
    internal LogReader data=new();
    Report report;
    StreamLog? file;
    Book book=>data.Prices;
    int tab,selection=-1,requestId,scan;
    bool sample,loading,disposed;
    string warning="";
    string Label=>sample?"示例数据":loading?"正在读取":file==null?"未连接日志":data.Offline?"上次游戏":
        data.Logging==false?"日志已关":data.InTown?"城镇中":data.Current!=null?"地图中":"跟踪日志";
    string MapStatus=>loading?"正在读取日志":file==null?"尚未连接游戏日志":data.Offline?"上次游戏已结束":
        data.Logging==false?"游戏详细日志已关闭":data.InTown?"已回城，下一张图自动计时":"尚未识别当前地图";
    string MapHint=>loading?"读取完成后自动更新。":file==null?"先选择角色进入游戏，再开启本地日志。焰镜会自动查找 UE_game.log。":
        data.Offline?"再次进入角色后自动更新。":data.Logging==false?"选择角色进入游戏后，在设置里开启本地日志。":
        data.InTown?"进入战斗地图后，自动记录用时和拾取。":"打开再关闭背包可刷新场景，切换地图时自动开始计时。";
    Button pin=null!;
    Window? overlay;
    Action? refreshStats;
    string LogHint=>data.Offline?"":data.Logging==false?"请先选择角色进入游戏，再在设置中开启本地日志。":
        data.Records==0?"已连接，按 B 打开背包 → 信息 → 伤害、生存、其他。":"";

    public MainWindow(bool captureMode=false)
    {
        capture=captureMode;
        InitializeComponent();
        prefs=capture?new():Settings.Load();
        prefs.Alerts??=[];
        member=new Membership(prefs,!capture);
        report=new(data.Runs,book);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height-15);
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-15);
        BuildWindowTools();
        timer.Tick+=(_,_)=>Tick();
        Activated+=(_,_)=>{if(!capture&&tab==0)RefreshGame(true);};
        Closed+=(_,_)=>{disposed=true;updateWork?.Cancel();ClearTray();PersistRuns();StopAuto();stopFeed.Cancel();member.Dispose();PersistPrices();timer.Stop();cancel?.Cancel();overlay?.Close();};
        Loaded+=(_,_)=>{
            if(capture||started)return;
            started=true;SetupTray();
            Page(0);
            if(prefs.RememberOverlay)ToggleOverlay();
            timer.Start();
            if(member.SignedIn)AccountAction(member.Refresh);
            if(File.Exists(prefs.FilePath))LoadLog(prefs.FilePath);
            else Search(false);
        };
        if(capture)Demo();
    }
    void Maximize()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
    void DragHeader(object sender,MouseButtonEventArgs e)
    {
        if(e.ChangedButton!=MouseButton.Left)return;
        if(e.ClickCount==2)Maximize();else if(e.LeftButton==MouseButtonState.Pressed)DragMove();
    }
    void Tell(string s)=>MessageBox.Show(this,s,"焰镜",MessageBoxButton.OK,MessageBoxImage.Information);
    bool Save()
    {
        if(capture)return true;
        try{prefs.Save();return true;}catch(IOException){Tell("无法保存本机设置，请检查用户目录的写入权限。");}
        catch(UnauthorizedAccessException){Tell("无法写入本机设置。");}
        return false;
    }
    void RefreshStatus()
    {
        UpdateWindowTools();refreshConnection?.Invoke();
        var source=sample?"正在查看示例，不计入你的游戏记录。":file==null?"等待游戏日志。进入角色后，在游戏设置里开启本地日志。":
            $"{Label}　·　{data.Stats.Count} 项属性　·　{data.Records:N0} 条记录　·　{(data.Clock==default?"未识别游戏时间":$"本机时间 {data.Clock.ToLocalTime():HH:mm:ss}")}"+
            (data.Incomplete>0?$"　·　{data.Incomplete} 条缺少上下文":"")+(file.Resets>0?"　·　已切换至新日志":"");
        Status.Text=warning!=""?warning:alertNote!=""?"行情提醒    "+alertNote:source;
        Status.ToolTip=file?.PathName??Status.Text;
        Status.Foreground=ColorOf(warning==""&&alertNote==""?Muted:Orange);
    }
    void ClearContext()
    {
        HideInfo();
        history.Clear();rememberPage=false;back.Visibility=Visibility.Collapsed;
        reportDay=null;alertExpires=default;
        cancel?.Cancel();reply="";image=null;question="";before="";after="";comparison="";selection=-1;
        filter="";pricePage=0;priceScope=0;focusId=0;marketTab=0;equipmentView=0;coachUsage="";
        statFilter="";pastStats=false;materials.Clear();range=0;statsView=0;wikiQuery="";wikiId=0;
        ResetDecision();ResetSteps();questionArticle=0;lastUsage="";alertNote="";
        focusSkill=0;growthGoal=GrowthGoal.Balanced;growthCache=null;growthKey=null;upgradeGate=new();newestSwap=null;swapPages=0;
    }
    void Demo()
    {
        PersistRuns();PersistPrices();requestId++;loading=false;sample=true;file=null;warning="";
        ClearContext();
        data=Preview.Build();
        before="火焰伤害 23%\n最大生命 128\n冰冷抗性 15%";
        after="火焰伤害 42%\n最大生命 98\n冰冷抗性 8%";
        comparison=Coach.Compare(before,after);
        Page(0);
    }
    internal void BindPreview(StreamLog input)
    {
        if(!capture)throw new InvalidOperationException();
        ClearContext();sample=false;file=input;data=input.Data;warning=LogHint;
        Page(0);
    }
    void EndDemo()
    {
        sample=false;ClearContext();data=new();
        Page(0);
        if(capture)return;
        if(File.Exists(prefs.FilePath))LoadLog(prefs.FilePath);else Search(false);
    }
    internal void Tick()
    {
        if(tab==0&&IsVisible&&WindowState!=WindowState.Minimized)RefreshGame();
        CycleSwaps();
        if(alertExpires!=default&&DateTime.UtcNow>alertExpires){alertExpires=default;UpdateOverlay();}
        if(loading||sample)return;
        SyncPrices();
        if(file==null){if(++scan%15==0&&(tab==0||tab==5&&settingsPanel==0))Search(false);return;}
        try
        {
            var old=data.Revision;
            var role=data.Status;
            int login=data.LoginGeneration;
            var priorUpgrade=data.Role.LastUpgrade;
            bool hadBacklog=file.Pending;
            int previousRuns=data.Runs.Count;
            bool running=data.Current!=null;
            var time=data.Clock;
            if(file.Poll())
            {
                bool replaced=file.Data!=data;
                if(replaced){PersistRuns();PersistPrices();data=file.Data;book.Online=prefs.OnlinePrices;ClearContext();}
                else if(login!=data.LoginGeneration)ClearContext();
                if(replaced||login!=data.LoginGeneration||previousRuns!=data.Runs.Count||running&&data.Current==null)PersistRuns();
                warning=LogHint;
                if(!replaced&&login==data.LoginGeneration&&!hadBacklog&&!file.Pending&&data.Role.LastUpgrade is {} upgrade&&upgrade!=priorUpgrade&&LiveTrial(upgrade))
                    NotifyGear(upgrade);
                if(replaced||hadBacklog!=file.Pending||data.Revision!=old||data.Current!=null&&time!=data.Clock)
                {
                    if(tab==0||tab==1||tab==10&&data.Revision!=old||replaced||login!=data.LoginGeneration||role!=data.Status&&(tab is 6 or 9||tab==3&&equipmentView==0)||tab==9&&report.Deaths!=data.Runs.Sum(x=>x.Deaths))Draw();
                    else {RefreshReport();if((tab==2||tab==3&&equipmentView==2)&&data.Revision!=old)refreshPrices?.Invoke();if(tab==6&&data.Revision!=old)refreshStats?.Invoke();if(tab==4)refreshGuide?.Invoke();}
                }
                RefreshStatus();
            }
            ProcessDecisions();
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {warning="日志暂不可读，正在等待游戏恢复写入";RefreshStatus();}
    }
    bool searching;
    async void Search(bool explicitAction)
    {
        if(searching||loading)return;
        searching=true;refreshConnection?.Invoke();
        int id=requestId;
        try{
            string? path=await Task.Run(()=>StreamLog.Find());
            if(id!=requestId||disposed)return;
            if(path!=null)LoadLog(path);
            else if(explicitAction)Tell("还没找到 UE_game.log。请在游戏设置中开启日志记录，再选择安装目录或日志文件。");
        }catch(IOException){if(explicitAction)Tell("部分游戏目录不可用，请手动选择日志。");}
        finally{searching=false;refreshConnection?.Invoke();}
    }
    void SelectLog()
    {
        var open=new OpenFileDialog{Title="选择火炬之光无限的本机日志",Filter="游戏日志 (*.log)|*.log|文本文件 (*.txt)|*.txt"};
        if(open.ShowDialog(this)==true)LoadLog(open.FileName);
    }
    async void Folder()
    {
        var folder=new OpenFolderDialog{Title="选择游戏安装文件夹"};
        if(folder.ShowDialog(this)!=true)return;
        try{
            var path=await Task.Run(()=>StreamLog.Find(folder.FolderName));
            if(path!=null)LoadLog(path);else Tell("目录内没有找到 UE_game.log。请先进入游戏开启日志记录。");
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){Tell("无法搜索这个目录，请直接选择日志文件。");}
    }
    async void LoadLog(string path)
    {
        int id=++requestId;
        loading=true;
        warning="正在读取本地日志…";RefreshStatus();
        var source=new StreamLog(path);
        try
        {
            await Task.Run(()=>{
                do{if(id!=requestId||disposed)return;source.Poll(4<<20);}while(source.Pending);
            });
            if(id!=requestId||disposed)return;
            loading=false;sample=false;ClearContext();file=source;
            PersistRuns();PersistPrices();data=source.Data;book.Online=prefs.OnlinePrices;PersistRuns();
            prefs.FilePath=path;Save();
            warning=LogHint;
            Page(0);SyncPrices();
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            if(id!=requestId)return;
            loading=false;warning="读取失败，请检查文件是否可读，并重新选择游戏日志。";RefreshStatus();
        }
    }
    void Export()
    {
        var exported=new Report(ExportSelection(),book);
        if(exported.Maps.Length==0){Tell("还没有地图记录可以导出。");return;}
        var date=tab==1&&statsView==4?(reportDay??DateTime.Today).ToString("yyyyMMdd"):DateTime.Now.ToString("yyyyMMdd-HHmm");
        var save=new SaveFileDialog{Title=$"导出 {exported.Maps.Length} 张地图的刷图记录",Filter="CSV 文件|*.csv",FileName=$"焰镜-{(sample?"示例-":"")}{date}.csv"};
        if(save.ShowDialog(this)==true)
        try{File.WriteAllText(save.FileName,exported.Export(book),new System.Text.UTF8Encoding(true));}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){Tell("文件无法写入，请关闭已打开的同名表格，或换一个保存位置。");}
    }
    public void Page(int index)
    {
        HideInfo();
        Visit(index);
        updateShortcut.Visibility=tab==5?Visibility.Collapsed:Visibility.Visible;
        updateView=null;
        Draw();Scroll.ScrollToTop();
    }
    void PersistRuns(){if(!sample&&!capture)archive.Save(data);}
    void RefreshReport()
    {
        book.FeeRate=Math.Clamp(prefs.FeePercent,0,100)/100;
        report=new(data.Runs,book);RefreshStatus();UpdateOverlay();
    }
    void Draw()
    {
        bool typing=tab==4&&chatDraft?.IsKeyboardFocusWithin==true;
        int cursor=chatDraft?.SelectionStart??0,length=chatDraft?.SelectionLength??0;
        chatDraft=null;
        RefreshReport();Body.Children.Clear();refreshStats=null;refreshPrices=null;refreshGuide=null;refreshOverlayOptions=null;refreshConnection=null;priceSync=null;
        SectionHeading();
        switch(tab)
        {
            case 0:Dashboard();break;
            case 1:Farming();break;
            case 2:Market();break;
            case 3:Equipment();break;
            case 4:Chat();break;
            case 5:Options();break;
            case 6:MyHero();break;
            case 7:Wiki();break;
            case 8:Account();break;
            case 9:GrowthPage();break;
            case 10:RoadmapPage();break;
        }
        if(typing&&chatDraft!=null)
        {
            chatDraft.Focus();
            chatDraft.Select(Math.Min(cursor,chatDraft.Text.Length),length);
        }
    }
}
