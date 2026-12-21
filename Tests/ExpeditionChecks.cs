using Ember;
using System.Text.Json;

static class ExpeditionChecks
{
    public static void Run(Action<bool,string> check)
    {
        var t=DateTime.Today.AddHours(9).ToUniversalTime();
        var b=new Book{FeeRate=.1m};
        b.Advance(t);
        b.Observe(6007,new(2,5,t));
        Ember.Run Trip(string name,int i,int gain=6,int cost=1,int death=0)
        {
            var at=t.AddMinutes(2*i);
            return new(){Map=name,Start=at,Last=at.AddMinutes(1),Closed=true,Session=t,Deaths=death,
                Gains=new(){[Book.Flame]=gain},Costs=new(){[Book.Flame]=cost},Hero=1,Trait=2,MainSkill=3};
        }
        var partial=Trip("A",2);partial.Partial=true;
        var live=Trip("A",3);live.Closed=false;
        var unknown=Trip("A",4);unknown.Costs[888888881]=1;
        var complete=Trip("A",0);complete.Gains[6007]=5;
        var yesterday=Trip("A",-720);
        var day=DayRecord.For(DateTime.Today,[complete,complete,partial,live,unknown,yesterday],b);
        var prior=DayRecord.For(DateTime.Today.AddDays(-1),[complete,yesterday],b);
        check(day.Counted.Maps.Length==1&&day.Counted.Net==14&&day.Counted.Fees==1&&day.Counted.Hourly==840&&
            day.Partial==1&&day.Missing==1&&day.Active==1&&day.Trend(prior).Contains("+540"),"daily ledger deduplicates by start, handles local dates, omissions and fees");
        var time=DateTime.Today.AddSeconds(-10).ToUniversalTime();
        yesterday.Start=time;yesterday.Last=time.AddMinutes(2);
        check(DayRecord.For(DateTime.Today,[yesterday],b).Counted.Maps.Length==0,"overnight run belongs to previous opening day");
        var a=new[]{Trip("A",0),Trip("A",1),Trip("A",2,10000)};
        var risky=new[]{Trip("B",3,10,1,2),Trip("B",4,10,1,1),Trip("B",5,10)};
        var costly=new[]{Trip("C",6,25,10),Trip("C",7,25,10),Trip("C",8,25,10)};
        var plan=NavigatorPlan.Build([..a,..risky,..costly,live,partial],b,3);
        check(plan.Pick is {Name:"A",Stable:300}&&plan.Candidates.Length==3&&plan.Candidates.First().Name=="C"&&
            decimal.Round(plan.Candidates.Last().Score,2)==180,"navigation trims a jackpot, accounts for deaths, time and budget");
        check(NavigatorPlan.Build([..a,unknown],b,null).Pick==null&&NavigatorPlan.Build(a.Take(2),b,null).Pick==null&&
            NavigatorPlan.Build(costly,b,5).Pick==null,"no navigation recommendation on missing costs, thin samples or low budget");
        var profile=BuildMemory.Read([..a,partial,live],1,2,3,default);
        check(profile is {Count:3}&&BuildMemory.Read(a,1,2,3,t)==null&&BuildMemory.Read(a,1,4,3,default)==null&&
            BuildMemory.Read(a,1,2,5,default)==null&&BuildMemory.Read([a[0],a[0],a[1]],1,2,3,default)==null,
            "habits require distinct complete maps from the same build after reset");
        var gear=Book.Codes.First(i=>b.Kind(i)=="传奇装备"&&!Book.BaseItem(i));
        b.Observe(gear,new(5,4,t));
        var preview=new Swap(new(3101,gear,100,115,100,105,t),null,0);
        var owned=new Swap(new(3101,0,100,102,100,100,t),4,0);
        var weaker=owned with {Trial=owned.Trial with {NextDefense=90}};
        var unpriced=preview with {Trial=preview.Trial with {Gold=0}};
        var buys=Investment.Rank([unpriced,preview,weaker,owned,preview with {Recheck=true}],b,5,false);
        check(buys.Length==3&&buys[0].Choice.Cell==4&&buys[0].Cost==0&&buys[1].Affordable&&buys[1].Index==7&&buys[2].Cost==null&&
            !Investment.Rank([preview],b,4,true).Single().Affordable,"owned first, only supported legendary quotes, no stale or weaker previews");
        var stats=new StatPanel();
        stats.Set(40900,"总生命",300,time:t);stats.Set(30200,"冰冷抗性",-12,time:t);stats.Set(30300,"闪电抗性",-20,time:t.AddSeconds(2));
        var fall=Fall.Capture(stats,t.AddSeconds(1));
        stats.Set(30200,"冰冷抗性",75,time:t.AddSeconds(10));
        check(fall.Life==300&&fall.Percent==-12&&fall.Suggestion.Contains("负抗性")&&fall.Findings().Contains("冰冷")&&
            Fall.Capture(stats,t.AddMinutes(15)).Suggestion.Contains("较早")&&Fall.Capture(new(),t).Measured==null,
            "death analysis uses only prior stats, handles stale and missing data");
        var log=new LogReader();
        foreach(string line in new[]{"[2026.12.15-13.00.00:000][ 17]TLGame: Display: [Game]","SwitchBattleAreaUtil:_JoinFightSuccess()",
            "+areaId [100_unique]","+mapId [100]","+maptype [S4Map]","ItemChange@ ProtoName=PickItems start",
            "ItemChange@ Add Id=100300 BagNum=7 in PageId=102 SlotId=1","BagMgr@:Modfy BagItem PageId = 102 SlotId = 1 ConfigBaseId = 100300 Num = 7",
            "ItemChange@ ProtoName=PickItems end","RoleAttrMgr@Attri.Id  总生命  40900","RoleAttrMgr@[1] = 320.0, [2] = 0.0","GetDeathDesc KilledSkill: 1"})
            log.Read(line);
        var drop=log.Drops.Single();
        check(log.Runs.Single().Falls.Single().Life==320&&drop.Amount==7&&DropWatch.Select(log.Drops,b,7,drop.At).Length==1&&
            DropWatch.Select(log.Drops,b,0,drop.At).Length==0&&DropWatch.Select(log.Drops,b,5,drop.At.AddSeconds(31)).Length==0,
            "live delta only once, threshold inclusive, expiring alerts and captured death panel");
        log.Split();check(!log.Drops.Any(),"session reset clears high value alerts");
        var prefs=new Settings();
        check(!prefs.ShareHistory&&prefs.UseHistory&&prefs.DropMinimum>0,"history summary never shared by default");
        var prompt=Coach.Context(log,false,"","","",null,memory:"local-summary");
        using var doc=JsonDocument.Parse(prompt);
        check(doc.RootElement.GetProperty("统计").GetProperty("历史习惯").GetString()=="local-summary"&&
            !Coach.Context(log,false,"","","",null).Contains("local-summary"),"manual history included only when supplied, inside existing schema");
    }
}
