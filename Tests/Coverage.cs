using Ember;
using System.Text.Json;

static class Coverage
{
    public static async Task Wallet(string url,string tier,bool shared=false)
    {
        if(!new Uri(url).IsLoopback)throw new Exception("loopback test only");
        var config=new Settings();
        using var m=new Membership(config,false,url);
        await m.Login(shared?"牌桌测试员":"开荒测试员","Test-Account-2026",false,false);
        if(!m.SignedIn||!m.Available||m.Current!.User.BalanceNano<=0||!m.Current.Metered||m.Current.Rate==null)throw new Exception("login or balance");
        await m.SelectModel(tier);
        var profile=m.Current!;
        if(profile.User.Choice!=tier)throw new Exception("model");
        var sample=tier=="standard"?Preview.Build():CoachChecks.UpgradeOnly();
        using var context=JsonDocument.Parse(Coach.Context(sample,tier=="standard","","","",article:tier=="premium"?7406:0));
        if(!CoachChecks.Compatible(context.RootElement))throw new Exception("shared API fields or size");
        var req=new {Snapshot=context.RootElement,Question=tier=="premium"?CoachChecks.WikiQuestion:"如何选择冰冷法术装备？"};
        var id=Guid.NewGuid().ToString("N");
        var answer=await m.Ask(req,default,id);
        var bill=m.LastBill!;
        if(!answer.Contains("本地联调通过")||bill.Model!=profile.Model||bill.InputTokens!=1000||bill.OutputTokens!=100||bill.CachedTokens!=200||bill.FeeNano<=0||bill.BalanceNano!=profile.User.BalanceNano-bill.FeeNano)throw new Exception("meter");
        try{await m.Ask(req,default,id);throw new Exception("replay billed");}
        catch(AccountError e)when(e.Message.Contains("已处理")){}
        await m.Refresh();
        var ledger=await m.Movements(1);
        if(m.Current!.User.BalanceNano!=bill.BalanceNano||ledger.Items.Count(i=>i.Kind=="usage"&&i.Note=="焰镜"&&i.DeltaNano==-bill.FeeNano)!=1||m.Current.Tokens<1100)throw new Exception("ledger");
        string checkoutId=Guid.NewGuid().ToString("N");
        var order=await m.TopUp("alipay",500,checkoutId);
        var again=await m.TopUp("alipay",500,checkoutId);
        if(order.ID!=again.ID||order.Amount!=500||!order.URL.StartsWith("https://pay.example.invalid/")||(await m.History(1)).Items.Single().Paid!=0)throw new Exception("checkout");
        await m.Logout();
        if(m.SignedIn||m.Current!=null||config.Session!="")throw new Exception("logout");
        Console.WriteLine("wallet OK "+tier);
    }
    static void CheckSceneTracking(Action<bool,string> check)
    {
        var d=new LogReader();
        void Feed(int second,string record)=>d.Read($"[2026.11.10-09.00.{second:00}:000][  1]TLLua: Display: [Game] "+record);
        string Scene(string name)=>$"PageStack@ ScenePath  = World'/Game/Art/Maps/01SD/{name}/{name}.{name}'";
        const string on="Log@ SetAllLogsOn! USE_GAME_LOG = true";
        const string off="Log@ SetAllLogsOff! USE_GAME_LOG = false";
        const string zone="SD_ShangGuZhanChang301";
        d.Read("Log file closed, 11/10/26 17:00:00");
        Feed(1,off);Feed(2,Scene(zone));
        check(!d.Offline&&d.Logging==false&&d.Runs.Count==0,"startup close superseded by live disabled logger");
        Feed(2,"Loading@ PreLoadHeroId = 5001");
        check(d.Role.Trait==5001&&d.Role.Hero==0&&d.Season==0,"CN preload can identify a known trait without inferring a season");
        Feed(3,on);Feed(4,"PageStack@ ScenePath  = Loading");Feed(5,Scene("LoginScene"));
        Feed(6,"PageStack@ ScenePath = World'/Game/Art/UIV2/LoginV2/Level/Maps/LoginScene.LoginScene'");
        check(d.Logging==true&&!d.Offline&&d.Current==null,"mid-session logging skips menu and loading screens");
        Feed(7,Scene(zone));Feed(8,Scene(zone));Feed(9,Scene(zone));
        check(d.Runs.Count==1&&d.Current is {Partial:true,Map:"上古战场",Seconds:2},"first observed scene starts one partial run");
        Feed(10,"ItemChange@ ProtoName=PickItem start");
        Feed(10,"ItemChange@ Add Id=100300 BagNum=2 in PageId=102 SlotId=3");
        Feed(10,"ItemChange@ ProtoName=PickItem end");
        Feed(19,Scene(zone));
        check(d.Pickups==1&&d.Current!.Gains[100300]==2,"mid-map capture keeps confirmed pickup");
        Feed(19,"TaskMiniMapMgr:UpdateMiniMapGuide:RegisterCirclePos TaskId, CircleId, CombId, Title = 12 1 12_1 寻找出口");
        Feed(19,"Chat: Title = 42 1 42_1 无关消息");
        check(d.LastMapGuide=="寻找出口","overlay hint uses only the game map guide");
        Feed(21,"LevelMgr@:LevelPath, Model = Content/Art/Maps/01SD/SD_DuiLongJuQiang211.umap");
        Feed(22,Scene(zone));Feed(23,Scene("SD_DuiLongJuQiang211"));
        check(d.Runs.Count==2&&d.Runs[0].Closed&&d.Current is {Partial:false,Map:"对龙巨墙"},"explicit map takes precedence over repeated scene snapshots");
        check(d.LastMapGuide=="","next map drops the previous guide");
        check(RouteStats.Rank(d.Runs,d.Prices).Length==0&&new Report(d.Runs,d.Prices).Export(d.Prices).Contains("部分记录"),"partial run marked in CSV and excluded from route comparisons");
        Feed(24,off);Feed(25,on);Feed(28,Scene("SD_DuiLongJuQiang211"));
        check(d.Runs.Count==2&&d.Current!.Partial&&d.Current.Start.Second==28,"stop and resume excludes unobserved map time");
        Feed(30,"NetGame LogoutDone");Feed(31,Scene(zone));
        check(d.Offline&&d.Current==null,"stale scene cannot revive logged out player");
        check(d.Runs.Count==1&&d.Runs[0].Pickups==1,"empty partial scenes do not persist or skew totals");
        Feed(32,on);Feed(33,Scene("MainCity"));Feed(34,Scene(zone));
        check(!d.Offline&&d.InTown&&d.Current==null,"town is not a map and suppresses stale menus");
        Feed(35,"LevelMgr@:LevelPath, Model = Content/Art/SD_YuanGuTongDao201.umap");
        check(!d.InTown&&d.Current?.Map=="远古通道","next level exits town");
        d.Read("Log file closed, 11/10/26 17:00:36");
        check(d.Offline&&d.Current==null,"final close still ends the session");
        Feed(37,on);
        Feed(38,"LevelMgr@:LevelPath, Model = Content/Art/SD_Example999.umap");
        Feed(39,"SwitchBattleAreaUtil:_JoinFightSuccess()");Feed(40,"+areaId [999999]");Feed(41,"+mapId [110099]");
        check(d.Current is {Map:"SD_Example999",MapLabel:"地图 110099"},"show scene map ID without changing the archive key or exposing an instance ID");
    }
    public static void CheckAll(Action<bool,string> check)
    {
        CheckSceneTracking(check);
        DateTime now=DateTime.UtcNow;
        var d=new LogReader();
        void Feed(params string[] rows){foreach(var row in rows)d.Read(row);}
        void Time(int seconds)=>Feed($"[{now.AddSeconds(seconds-500):yyyy.MM.dd-HH.mm.ss:fff}]");
        Time(0);
        Feed("LevelMgr@:LevelPath, Model = Content/Art/XZ_YuJinZhiXi200.umap");
        Time(2);
        Feed("----Socket RecvMessage STT----GetPlayerData----SynId = 30",
            "+player+ChannelId [taptap]","|      +HeroId [900]","|      +HeroPurchaseId [5001]","|      +Level [1]","|      +SeasonId [1601]",
            "|      +GeniusCareerId+1 [24]","+geniusInfos+info+1+GeniusId [27]","+geniusInfos+info+1+Level [2]",
            "+skills+skills+1+Level [3]","+skills+skills+1+BaseId [7065]",
            "+skillLayout+slots+1+value+skillId [7065_fake-token]","+skillLayout+slots+1+key [1]",
            "+Equipment+1+PageId [-1]","+Equipment+1+Index [2]","+Equipment+1+Item+Id [923_game-id]","+Equipment+1+Item+Level [7]",
            "----Socket RecvMessage End----");
        check(d.Current?.Map=="余烬之息"&&d.Runs.Count==1,"initial scene survives delayed CN login");
        check(d.Role.Trait==5001&&d.Role.Level==1&&d.Role.Skills[1]==7065&&d.Role.SkillLevels[7065]==3,"hero and active skill from login");
        check(d.Role.Talents[27]==2&&d.Role.Careers[1]==24,"talent and specialization read from numeric fields");
        Feed("ItemChange@ Reset PageId=-1","ItemChange@ Update Id=923_abc BagNum=1 in PageId=-1 SlotId=2",
            "ItemChange@ Add Id=2000_def BagNum=1 in PageId=-1 SlotId=3","BagMgr@:AddEquipItem PageId = -1 SlotId = 3 ConfigBaseId = 2000 Num = 1",
            "ItemChange@ Reset PageId=-6","ItemChange@ Update Id=7065_tok BagNum=1 in PageId=-6 SlotId=1",
            "ItemChange@ Add Id=7401_tok BagNum=1 in PageId=-6 SlotId=101","ItemChange@ Add Id=7074 BagNum=1 in PageId=-96 SlotId=2",
            "AttrUtils:SetPlayerLv = 5","ItemChange@ ProtoName=PutOn start","ItemChange@ ProtoName=PutOn start");
        check(!d.Busy&&d.Role.Level==5&&d.Gear.Count==2&&d.Gear[2].Level==7,"live equipment, no duplicate, level updates, incomplete PutOn");
        check(d.Role.Digest(d.Prices)=="冰锥术 + 散射","supports grouped, skill catalog ignored");
        Feed("ItemChange@ ProtoName=PickItem start","ItemChange@ Add Id=3001_abc BagNum=1 in PageId=100 SlotId=1",
            "BagMgr@:Modfy BagItem PageId = 100 SlotId = 1 ConfigBaseId = 3001 Num = 1","ItemChange@ ProtoName=PickItem end",
            "ItemChange@ ProtoName=Push2 start","ItemChange@ Add Id=7401 BagNum=1 in PageId=101 SlotId=2","ItemChange@ ProtoName=Push2 end",
            "ItemChange@ Add Id=6007 BagNum=4 in PageId=201 SlotId=6");
        check(d.Pickups==1&&d.Rewards==1&&d.Current!.Gains.Count==2&&d.Stock.Single(x=>x.Page==201).Quantity==4,"inventory, warehouse and drops are distinct");
        Feed("ItemChange@ Reset PageId=201","ItemChange@ Delete Id=7401 in PageId=-6 SlotId=101");
        check(d.Stock.All(s=>s.Page!=201)&&d.Role.Layout().Single().Links.Length==0,"stash invalidation and support removal");
        string attack="AttributeMgr:Log(BaseId=3001, GoldId=0) DPS: 35.016 -> 35.016";
        string defense="AttributeMgr:Log(BaseId=3001, GoldId=0) DEF: 124.394 -> 122.784";
        Feed(attack,defense.Replace("3001","3011"));
        check(d.Role.Last==null,"reject unrelated defense line");
        Feed(attack,defense,attack,defense);
        check(d.Role.Inspections==2&&d.Role.Recent.Count==1&&d.Role.Last?.Decision=="保留现装"&&d.Role.Last.Survival==-1.610m,"paired trial deduplicates without losing decimal changes");
        Feed(attack,defense.Replace("122.","128."));
        check(d.Role.Recent.Count==2&&d.Role.Last!.Decision=="建议更换","same base different roll stays distinct");
        Feed(attack);Time(90);Feed(defense);
        check(d.Role.Inspections==3,"late panel pair ignored");
        Feed("FPlatformMisc::RequestExit(0)");
        check(d.Offline&&d.Current==null&&d.Runs.Single().Seconds==90,"close map at game exit");
        var b=d.Prices;
        b.Advance(now);
        b.Observe(3001,new(5,1,now));b.Observe(6007,new(5,1,now.AddHours(-2)));
        check(b.Price(3001)==null&&b.Name(3001)=="方阵兵胸铠","base is never priced like finished equipment");
        string ctx=Coach.Context(d,false,"冰冷","","",50);
        check(ctx.Contains("冰锥术")&&ctx.Contains("吉玛")&&!ctx.Contains("game-id")&&!ctx.Contains("fake-token"),"only sanitized role details reach model");
        check(Library.Index[7065].Tags.Contains("投射物")&&Library.Index[-111].Source.EndsWith("Frostbitten_Heart")&&Library.Index.Count>2300,"material, skill and talent reference index");
        check(GearNames.Data.All(g=>FactSheet.All.TryGetValue(g.Key,out var f)&&f.Path==g.Value.Url&&f.Level!=""&&f.Lines.Length>0),"every named base has exact attributes and a requirement");
        check(FactSheet.All[4620] is {Level:"1",Path:"Burning_Flame_Ring"} ring&&ring.Lines.Contains("+3% 火焰抗性"),"burning flame ring innate resistance");
        check(Library.Evidence(4620).Contains("+3% 火焰抗性")&&Library.Evidence(4620).Contains("需求等级 1"),"coach sees explicit reference facts");
        check(FactSheet.All[200030].Keywords.Contains("至臻词缀")&&FactSheet.All[10001].Keywords.Contains("+40%")&&
            FactSheet.All[10320].Path=="Afterlight_Compass"&&Library.Index[10320].Name=="守夜罗盘","materials include uses, map effects and current seasonal IDs");
        check(FactSheet.All.All(p=>Library.Index.ContainsKey(p.Key)&&p.Value.Lines.All(line=>line.Trim()!=""&&!line.Contains("%s"))),
            "all embedded details resolve to a named article with meaningful lines");
        check(FactSheet.All[7401].Keywords.Contains("+2 投射物")&&FactSheet.All[7406].Keywords.Contains("抛射")&&FactSheet.All[-111].Keywords.Contains("冰能量"),"skill and hero effects");
        check(Guidance.Craft(new Dictionary<int,int>{{6007,3}},b,10,null).Contains("超过预算")&&Guidance.Craft(new Dictionary<int,int>{{3001,1}},b,50,null).Contains("缺价"),"budget and missing-price safeguards");
        var gate=new TriggerGate();
        check(!gate.Allow("A",now,false)&&gate.Allow("A",now,true)&&!gate.Allow("B",now.AddSeconds(4),true)&&!gate.Allow("A",now.AddMinutes(2),true),"automatic opt-in, cooldown and repeated decision guard");
        for(int i=1;i<=12;i++)gate.Allow(i.ToString(),now.AddMinutes(i+2),true);
        check(gate.Sent==13,"automatic requests continue after the tenth decision");
        var sample=Preview.Build();var tmp=Directory.CreateTempSubdirectory("ember-history-");
        try
        {
            var archive=new Archive(tmp.FullName);
            archive.Save(sample);check(archive.Count==0,"no demo persistence");
            archive.Save(d);archive.Save(d);
            var stored=new Archive(tmp.FullName);stored.Select(1601);
            check(stored.Count==1&&stored.Choose(d,-1,now).Length==1,"relaunch and replay deduplicate closed maps");
            stored.Select(1701);check(stored.Count==0,"season isolation for maps");
            var series=new Tape(tmp.FullName);
            series.Capture(b);series.Capture(b);
            b.Observe(6007,new(7.5m,1,now));series.Capture(b);
            var restored=new Tape(tmp.FullName);restored.Select(1601,now);
            var mv=restored.Get(6007,1,b);
            check(mv.Rows.Length==2&&mv.Percent==50m&&restored.Ranked(1,b).First().Id==6007,"market history and top movers survive restart");
            b.Observe(8310,new(9,1,now.AddDays(-5)));restored.Capture(b);
            check(restored.Get(8310,1,b).Rows.Length==0&&restored.Get(8310,7,b).Rows.Length==1,"market history windows");
            var many=new Book();many.UseSeason(1601);many.Advance(now);
            many.Observe(8350,new(2,1,now.AddHours(-9)));many.Observe(8350,new(4,1,now.AddHours(-4)));many.Observe(8350,new(3,1,now));
            restored.Capture(many);var batch=restored.Get(8350,1,many);
            check(batch.Rows.Length==3&&batch.Rows[1].Price==4,"snapshot replay preserves intermediate local quotes");
            var limit=new Threshold(1,5);
            check(limit.Check(6)==1&&limit.Check(.99m)==-1&&limit.Check(3)==0&&(limit with{State=1}).Check(null)==1,"price threshold crossing, cooldown while missing");
            restored.Select(1701,now);check(restored.Get(6007,30,b).Rows.Length==0,"isolated market history");
        }finally{tmp.Delete(true);}
        b.FeeRate=.1m;
        var runs=Enumerable.Range(1,3).Select(i=>new Run{Session=now,Map="A",Start=now.AddSeconds(i*90),Last=now.AddSeconds(i*90+60),Closed=true,Gains=new(){[Book.Flame]=i==3?100:10,[6007]=4}}).ToArray();
        var r=new Report(runs,b);
        var route=RouteStats.Rank(runs,b).Single();
        check(r.Fees==9&&r.Net==201&&r.SessionSeconds==240&&r.Seconds==180&&r.Hourly>r.SessionHourly,"sale fees exclude currency, town time accounted separately");
        check(route.Valid==3&&route.Median==37&&route.StableRate==2220&&route.Peak==127,"stable rate excludes best run");
        d.Stats.Set(30100,"火焰抗性",20);
        Feed("----Socket RecvMessage STT----GetPlayerData----SynId = 37","+SeasonId [1801]","----Socket RecvMessage End----");
        check(d.Stats.Count==0&&d.PreviousStats?.Count==1&&d.Role.Skills.Count==0&&d.Gear.Count==0&&d.Runs.Count==0,"relogin cannot leak stats or equipment into next season");
        var prior=JsonSerializer.Deserialize<Settings>("""{"Hub":"http://127.0.0.1:17863"}""")!;
        string oldService=Membership.Platform.TrimEnd('/')=="http://127.0.0.1:17863"?"https://old.example.invalid":"http://127.0.0.1:17863";
        prior.Session=Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect(
            System.Text.Encoding.UTF8.GetBytes(new string('a',64)),System.Text.Encoding.UTF8.GetBytes(oldService),
            System.Security.Cryptography.DataProtectionScope.CurrentUser));
        using var switched=new Membership(prior,true);
        check(switched.Endpoint==Membership.Platform.TrimEnd('/')&&!switched.SignedIn&&prior.Session==""&&!JsonSerializer.Serialize(prior).Contains("\"Hub\""),"source-configured service rejects other backend sessions");
        check(!Membership.Allowed("http://outside.example.com")&&!Membership.Allowed("https://x.example/?token=abc")&&Membership.Allowed("http://127.0.0.1:17863"),"platform URL restrictions");
    }
}
