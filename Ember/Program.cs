using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text.Json;
namespace Ember;
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if(args is ["--report",var log,var path])
            {
                var reader=new StreamLog(log=="auto"?StreamLog.Find()??throw new FileNotFoundException():log);
                do{reader.Poll();}while(reader.Pending);
                var d=reader.Data;
                var r=new Report(d.Runs,d.Prices);
                var plan=new GrowthPlan(d,r.Deaths);
                using var f=File.Open(path,FileMode.CreateNew);
                JsonSerializer.Serialize(f,new {d.Records,d.Incomplete,d.Logging,Maps=d.Runs.Count,r.Net,r.Seconds,r.Missing,Equipment=d.Gear.Count,d.Offline,d.Pickups,d.Rewards,d.Season,
                    Hero=d.Role.Title,d.Role.Level,TalentPoints=d.Role.Talents.Values.Sum(),Talents=d.Role.Talents.Count,BoardNodes=d.Role.BoardNodes.Count,SkillLevels=d.Role.SkillLevels.Count,Build=d.Role.Digest(d.Prices),d.Role.Inspections,Last=d.Role.Last?.Decision,
                    Growth=new{plan.MainName,plan.Source,plan.Reference,Level=plan.Main==null?0:d.Role.SkillLevels.GetValueOrDefault(plan.Main.Id),
                        d.Role.Points.Known,d.Role.Points.Talent,d.Role.Points.Bonus,d.Role.Points.Skills,Earlier=d.Role.EarlierSlots.Count,Upgraded=d.Role.Leveled.Count},
                    Swaps=d.Role.Swaps.Items.Select(x=>new{x.Cell,x.Wear,x.Trial.Id,x.Recheck}),
                    Runs=d.Runs.Select(x=>new{x.Map,x.Pickups,x.Closed,x.Partial,x.Start,x.Seconds,Amount=x.Gains.Sum(p=>p.Value)}),
                    Stock=d.Stock.Count(),PriorAttributes=d.PreviousStats?.Count,Quotes=d.Prices.Market.Count,Stats=d.Stats.Count,
                    Sample=new[]{10103,11800,21000,21212,40900,40910,30100,30200,30300,30400}.Where(i=>d.Stats.Get(i)!=null).ToDictionary(i=>i,i=>d.Stats.Display(i))});
                return 0;
            }
            var app=new Application();
            if(args.Length==2&&args[0] is "--preview-local" or "--preview-market")
            {
                var target=args[1];
                Directory.CreateDirectory(target);
                var input=new StreamLog(StreamLog.Find()??throw new FileNotFoundException());
                do{input.Poll();}while(input.Pending);
                if(args[0]=="--preview-market")
                {
                    var d=input.Data;
                    var snapshot=PriceFeed.Download(d.Season,default).GetAwaiter().GetResult();
                    d.Prices.Advance(DateTime.UtcNow);
                    d.Prices.Merge(snapshot);
                    var held=d.Runs.SelectMany(x=>x.Gains.Keys.Concat(x.Costs.Keys)).Distinct().ToList();
                    File.WriteAllText(Path.Combine(target,"market.json"),JsonSerializer.Serialize(new {d.Season,Count=snapshot.Public.Count,
                        Valid=snapshot.Public.Keys.Count(k=>d.Prices.Price(k)!=null),Local=d.Prices.Market.Count,
                        PricedDrops=held.Count(i=>d.Prices.Price(i)!=null),Unpriced=held.Count(i=>d.Prices.Price(i)==null)}));
                }
                new MainWindow(true).RenderPreview(target,input);
                return 0;
            }
            if(args is ["--preview",var folder])
            {
                Directory.CreateDirectory(folder);
                new MainWindow(true).RenderPreview(folder);
                return 0;
            }
            MainWindow main;
            int exitCode;
            using(var desktop=new DesktopInstance())
            {
                if(!desktop.First)return 0;
                main=new MainWindow();
                if(args is ["--tray"])
                {
                    main.ShowActivated=false;
                    main.Loaded+=(_,_)=>{if(main.TrayAvailable)main.Hide();};
                }
                desktop.Listen(main);
                app.SessionEnding+=(_,_)=>main.Quit();
                exitCode=app.Run(main);
            }
            // Release the single-instance handle before starting a portable replacement.
            main.LaunchConfirmedUpdate();
            return exitCode;
        }
        catch(Exception e)
        {
            if(args.Length==0)MessageBox.Show("启动失败，请检查运行环境。"+e.Message,"焰镜");
            else if(args.Length==2&&args[0].StartsWith("--preview")&&Directory.Exists(args[1]))File.WriteAllText(Path.Combine(args[1],"error.txt"),e.ToString());
            return 1;
        }
    }
}

public partial class MainWindow
{
    internal void RenderPreview(string folder,StreamLog? input=null)
    {
        void SaveFrame(string name,int w,int h,FrameworkElement? custom=null)
        {
            var view=custom??(FrameworkElement)Content;
            view.Measure(new Size(w,h));view.Arrange(new Rect(0,0,w,h));view.UpdateLayout();
            var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            bitmap.Render(view);
            var enc=new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bitmap));
            using var output=File.Create(Path.Combine(folder,name+".png"));
            enc.Save(output);
        }
        void SaveOverlay()
        {
            var overlay=OverlayView();
            overlay.Resources=Resources;
            overlay.Measure(new Size(307,double.PositiveInfinity));
            SaveFrame("overlay",307,(int)Math.Ceiling(overlay.DesiredSize.Height),overlay);
            prefs.Folded=true;var folded=OverlayView();folded.Resources=Resources;
            folded.Measure(new Size(307,double.PositiveInfinity));SaveFrame("folded",307,(int)Math.Ceiling(folded.DesiredSize.Height),folded);
            prefs.Folded=false;
            prefs.OverlayClickThrough=false;
            var editable=OverlayView();editable.Resources=Resources;
            editable.Measure(new Size(307,double.PositiveInfinity));
            SaveFrame("editable",307,(int)Math.Ceiling(editable.DesiredSize.Height),editable);
            prefs.OverlayClickThrough=true;
        }
        if(input!=null)
        {
            BindPreview(input);SaveFrame("live",1160,820);SaveOverlay();
            Page(9);SaveFrame("guide",1160,820);SaveFrame("guide-small",940,620);
            feedInfo=book.Synced==default?"未联网":"已同步易火行情";
            Page(2);SaveFrame("prices",1160,820);SaveFrame("prices-small",940,620);
            priceScope=1;Page(2);SaveFrame("held",1160,820);
            Page(3);SaveFrame("panel",1160,820);
            manualPlan=true;
            OpenGrowth(false);SaveFrame("talents",1160,820);OpenGrowth(true);SaveFrame("growth",1160,820);
            Page(6);SaveFrame("hero",1160,820);
            pastStats=true;Draw();SaveFrame("prior",1160,1420);pastStats=false;
            Page(1);SaveFrame("farm",1160,820);
            statsView=1;Draw();SaveFrame("history",1160,820);
            statsView=2;Draw();SaveFrame("ranking",1160,820);
            statsView=3;Draw();SaveFrame("stock",1160,820);
            Page(4);SaveFrame("coach",1160,900);
            Page(7);SaveFrame("wiki",1160,820);
            GoToArticle(7065);SaveFrame("skill",1160,820);
            if(data.Season>0)
            {
                tape.Capture(book,false);
                focusId=book.PublicQuotes.Keys.FirstOrDefault(id=>book.Price(id)!=null);
                marketTab=1;Page(2);SaveFrame("trends",1160,820);
                marketTab=2;Draw();SaveFrame("changes",1160,820);
            }
            return;
        }
        for(int i=0;i<10;i++)
        {
            Page(i);
            SaveFrame("page-"+i,1160,820);
            SaveFrame("small-"+i,940,620);
        }
        OpenSettings(1);SaveFrame("settings-overlay",1160,820);
        OpenSettings(2);SaveFrame("settings-build",1160,820);
        OpenSettings(3);SaveFrame("settings-api",1160,820);
        OpenEquipment(1);SaveFrame("manual-gear",1160,820);
        OpenEquipment(2);SaveFrame("craft",1160,820);
        ShowDay();SaveFrame("daily",1160,820);
        statsView=1;Page(1);SaveFrame("daily-history",940,620);
        settingsPanel=equipmentView=statsView=0;
        GoToArticle(4620);SaveFrame("ring",1160,820);
        GoToArticle(10001);SaveFrame("compass",1160,820);
        GoToArticle(7401);SaveFrame("support",940,620);
        GoToArticle(-200);SaveFrame("board",1160,820);
        Page(6);LookUp(7065);SaveFrame("quick",940,620);
        if(tab!=6||QuickInfo.Visibility!=Visibility.Visible||InfoBody.Children.Count==0)throw new InvalidOperationException("角色详情离开了当前页");
        HideInfo();
        if(!Scroll.IsEnabled||QuickInfo.Visibility!=Visibility.Collapsed||tab!=6)throw new InvalidOperationException("无法返回原页");
        SaveOverlay();
        Page(10);SaveFrame("roadmap",1160,820);SaveFrame("roadmap-small",940,620);
        ShowDay();SaveFrame("daily",1160,820);SaveFrame("daily-small",940,620);
        manualPlan=true;
        OpenGrowth(true);SaveFrame("growth",1160,820);SaveFrame("growth-small",940,620);
        var plan=Growth();
        plan.PickTalent(plan.Nodes.First(x=>x.Node.Parent!=0));
        OpenGrowth(false);SaveFrame("talent-pick",1160,820);
        sample=false;data=new();ClearContext();Page(0);
        SaveFrame("start",1160,820);
    }
}
