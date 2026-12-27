using Ember;
using System.Text.Json;

static class LiveChecks
{
    const string on="Log@ SetAllLogsOn! USE_GAME_LOG = true";
    const string off="Log@ SetAllLogsOff! USE_GAME_LOG = false";
    const string tal="PlayerData:GetTalentPoint() ~= 0";
    const string slots="SkillSlotList == ";
    static string Panel(int frame,string message)=>$"[2026.04.10-07.00.05:00{frame%10}][{frame,3}]TLLua: Display: [Game] HomePointItem@ UpdateAddPanel  {message}";
    const string login="----Socket RecvMessage STT----GetPlayerData----SynId = 12";
    const string end="----Socket RecvMessage End----";
    const string select="PlayerIdTrace@SelectRoleNetMgr:_UserLoginStep3 buildLoginParm playerId=";
    const string level="MsgMgr@:Show MsgValue = 技能【冰锥术】已升到5级";
    public static void CheckAll(Action<bool,string> check)
    {
        var d=new LogReader();
        void Feed(params string[] lines){foreach(var l in lines)d.Read(l);}
        Feed(off,select+"1234567890123456789",on,"AttrUtils:SetPlayerLv = 15",Panel(16,tal),Panel(16,slots+"5"));
        var p=d.Role.Points;
        check(d.LoginGeneration==0&&d.Role.Level==15&&d.Role.Skills.Count==0&&p.Talent&&p.Skills==5,
            "mid-game log alerts without a layout, including a partially read frame");
        Feed(Panel(16,slots+"0"));
        check(p.Known&&p.Talent&&p.Skills==5,"second empty skill list does not replace the positive first list");
        Feed(Panel(17,"PlayerData:GetContractPoint() ~= 0"),Panel(17,"HasEmptyServantEquipSlot"),Panel(17,slots+"3"),Panel(17,slots+"0"));
        check(!p.Talent&&!p.Bonus&&p.Skills==3,"spending the last talent clears it while upgrades remain");
        Feed(Panel(18,tal),Panel(18,slots+"0"),Panel(18,slots+"0"));
        check(p.Talent&&p.Skills==0,"after upgrades talent reminder remains");
        Feed(Panel(19,"TalentMgr:CheckExsitBounsTalent() == true"),Panel(19,"UpdateSlotPoint"),Panel(19,slots+"0"),Panel(19,slots+"0"));
        check(!p.Talent&&p.Bonus&&p.Slot&&p.Skills==0,"extra talent and skill slot are distinct from points and levels");
        Feed(Panel(20,"SumPointNum == 0 Hide RootView"));
        check(p.Known&&!p.Any,"hidden add panel clears both reminders");
        Feed("SkillMgr@:GetSkillUpState Level No Upgrade","MsgMgr@:Show MsgValue = 技能【散射】已升到5级",
            "MsgMgr@:Show MsgValue = 技能【寒冰传送】已升到5级","MsgMgr@:Show MsgValue = 技能【复合药水】已升到5级");
        check(new GrowthPlan(d,0).Main==null,"support, movement and potion upgrades do not invent a main");
        Feed(level,level);
        var plan=new GrowthPlan(d,0);
        check(plan.Reference&&plan.Main?.Id==7065&&plan.Main.Links.Length==0&&d.Role.SkillLevels[7065]==5&&d.Role.Leveled.Count==4&&d.Role.Skills.Count==0,
            "upgrade messages supply a planning skill without inventing equipped links");
        Feed("ItemChange@ Add Id=7052_current BagNum=1 in PageId=-6 SlotId=1");
        check(new GrowthPlan(d,0).Main?.Id==7052,"current main overrides inferred skill");
        Feed(Panel(21,tal),off,Panel(22,tal));
        check(!p.Any&&!p.Known,"disable logging cancels active points and suppresses stale messages");
        Feed(on,Panel(23,tal),login,"+player+Level [9]",end);
        check(!d.Role.Points.Any&&d.Role.Leveled.Count==0,"new login drops old talent and skill state");
        CheckHistory(check);
        d=new LogReader();Feed(on,"[2026.04.10-07.00.05:123] AttrUtils:SetPlayerLv = 15");
        void Bag(int id,int cell,string token)=>Feed($"ItemChange@ Add Id={id}_{token} BagNum=1 in PageId=100 SlotId={cell}",
            $"BagMgr@:Modfy BagItem PageId = 100 SlotId = {cell} ConfigBaseId = {id} Num = 1");
        void Compare(int id,int wear,int next,int defense=100)=>Feed(
            $"AttributeMgr:SetPlayerEquipment(BaseId={id}, GoldId=0, {wear})",
            "AttributeMgr:SetPlayerEquipment(BaseId=nil, GoldId=nil, nil)",
            $"AttributeMgr:Log(BaseId={id}, GoldId=0) DPS: 100 -> {next}",
            $"AttributeMgr:Log(BaseId={id}, GoldId=0) DEF: 100 -> {defense}");
        var items=d.Role.Swaps.Items;
        Bag(3101,0,"gearA");Compare(3101,4,110);
        Bag(3101,1,"gearB");Compare(3101,4,110);
        Bag(3501,3,"gearC");Compare(3501,9,100,128);
        Bag(4101,4,"gearD");Compare(4101,10,95,110);
        check(items.Count==3&&items.Any(s=>s is {Cell:0,Wear:4})&&items.Any(s=>s is {Cell:1,Wear:4})&&
            items.First().Cell==3&&items.First().Wear==9&&d.Role.CurrentTrial?.Id==4101,
            "distinct rolls, even identical results in two cells, survive later mixed comparisons");
        Feed("[2026.04.10-07.05.05:123] idle");Compare(3501,9,100,128);
        check(items.Count==3&&items.All(x=>!x.Recheck),"upgrades persist across time and repeated hovers");
        Feed("ItemChange@ Delete Id=3101_gearA in PageId=100 SlotId=0","BagMgr@:RemoveBagItem PageId = 100 SlotId = 0");
        check(items.Count==2&&items.All(s=>s.Cell!=0),"salvage removes the matching item only");
        Feed("ItemChange@ Delete Id=3101_gearB in PageId=100 SlotId=1");
        Bag(3101,6,"gearB");
        check(items.Any(s=>s.Cell==6&&s.Trial.Id==3101),"move follows exact item token to a new slot");
        Bag(3101,6,"gearE");Compare(3101,4,105);
        Feed("ItemChange@ Delete Id=3101_gearB in PageId=100 SlotId=6");
        check(items.Count==2&&items.Single(x=>x.Cell==6).Trial.NextAttack==105,"old same-base delete cannot remove a replacement");
        Feed("ItemChange@ Add Id=3101_gearE BagNum=1 in PageId=-1 SlotId=4");
        check(items.Count==1&&items[0] is {Cell:3,Recheck:true},"equipping removes that item and marks the other for recheck");
        Compare(3501,9,112);
        check(items.Count==1&&!items[0].Recheck,"fresh comparison revalidates the remaining item");
        Feed("AttrUtils:SetPlayerLv = 16");
        check(items.Count==1&&items[0].Recheck,"level changes retain position with an explicit recheck");
        Compare(3501,9,90);
        check(items.Count==0,"new non-upgrade for the same bag cell retires its advice");
        Bag(4101,8,"test");Compare(4101,10,113);
        Feed("ItemChange@ Reset PageId=100");
        check(items.Count==0&&d.Role.CurrentTrial==null,"bag reset clears active candidates");
        Bag(4101,8,"test2");Compare(4101,10,120);
        Feed(Panel(30,tal),"NetGame LogoutDone");
        check(items.Count==0&&!d.Role.Points.Any&&d.Offline,"logout clears points and all live gear");
        CheckAdvice(check);
    }
    static void CheckHistory(Action<bool,string> check)
    {
        var tmp=Directory.CreateTempSubdirectory("ember-links-");
        try
        {
            const string who="1234567890123456789";
            var file=Path.Combine(tmp.FullName,"UE_game.log");
            var backup=Path.Combine(tmp.FullName,"UE_game-backup-2026.04.09-12.00.00.log");
            string[] history=["[2026.04.09-12.00.00:001] "+select+who,login,"+player+PlayerId ["+who+"]","+player+Level [13]",
                "+geniusInfos+info+1+geniusCareerId [3]","+geniusInfos+info+1+geniusList+1+point [3]",
                "+geniusInfos+info+1+geniusList+1+geniusId [30010300]","+skillLayout+slots+1+value+skillId [7065_test]",
                "+skillLayout+slots+1+key [1]","+skillLayout+slots+2+key [101]","+skillLayout+slots+2+value+skillId [7401_test]",end];
            File.WriteAllLines(backup,history);
            LogReader Read(string id,params string[] extra)
            {
                File.WriteAllLines(file,((string[])["[2026.04.10-07.00.00:001] "+select+id,on,"AttrUtils:SetPlayerLv = 15",Panel(2,tal),Panel(2,slots+"5"),Panel(2,slots+"0")]).Concat(extra));
                var stream=new StreamLog(file);
                do{stream.Poll(93);}while(stream.Pending);
                return stream.Data;
            }
            var d=Read(who,"ItemChange@ Add Id=7507_test BagNum=1 in PageId=-6 SlotId=201");
            var p=new GrowthPlan(d,0);
            check(p is {Reference:true,Main.Id:7065}&&p.Main.Links.SequenceEqual([7401])&&d.Role.Skills.Count==1&&
                d.Role.Level==15&&p.Spent==0&&d.Role.Points.Skills==5&&d.Role.EarlierBoards.SequenceEqual([3]),
                "recover same character links only, without old levels, investments or reminders");
            var snapshot=Coach.Context(d,false,"","","");
            check(!snapshot.Contains(who)&&!snapshot.Contains("7401")&&!snapshot.Contains("7065"),"never send selection id or historical links as live equipment");
            check(new GrowthPlan(Read("9876543210123456789"),0).Main==null,"unrelated backup cannot supply a build");
            check(new GrowthPlan(Read(who,"ItemChange@ Delete Id=7065_test in PageId=-6 SlotId=1"),0).Main==null,
                "explicit removal overrides a historical slot even before recovery");
            check(new GrowthPlan(Read(who,"ItemChange@ Reset PageId=-6"),0).Main==null,"explicit layout reset wins over history");
            var changed=Read(who,"ItemChange@ Add Id=7052_current BagNum=1 in PageId=-6 SlotId=1");
            check(new GrowthPlan(changed,0).Main is {Id:7052,Links.Length:0},"primary replacement cannot inherit links of the old main");
            var later=Read(who,level);
            check(new GrowthPlan(later,0).Main?.Id==7065&&later.Role.SkillLevels[7065]==5,"live upgrade levels take precedence over historical references");
            later.Read(select+"9876543210123456789");
            check(later.Role.EarlierSlots.Count==0&&!later.Role.Points.Any&&new GrowthPlan(later,0).Main==null,"character selection alone clears prior role context");
            File.WriteAllLines(backup,history[..^1]);
            check(new GrowthPlan(Read(who),0).Main==null,"truncated history never supplies a build");
            string[] partial=["[2026.04.09-12.00.00:001] "+select+who,on,"AttrUtils:SetPlayerLv = 14",level,
                "MsgMgr@:Show MsgValue = 技能【散射】已升到5级","NetGame LogoutDone"];
            File.WriteAllLines(backup,partial);
            var hinted=Read(who);
            var plan=new GrowthPlan(hinted,0);
            var step=new CoachRoute(hinted,plan,[],new Report(hinted.Runs,hinted.Prices),null,new HashSet<string>());
            check(plan is {PriorUpgrade:true,PriorOnly:true,Main.Id:7065,Main.Slot:0,Main.Links.Length:0}&&
                hinted.Role.SkillLevels.Count==0&&hinted.Role.Skills.Count==0&&hinted.Role.EarlierLevel==5&&
                step.First is {Skill:7065,Historical:true}&&step.First.Title.Contains("冰锥术"),
                "late start gives one local main skill using a unique upgrade from the same player");
            check(!step.Prompt().Contains("冰锥术")&&!step.Prompt().Contains(who)&&
                !Coach.Context(hinted,false,"","","").Contains("冰锥术"),"prior-only name, level and identity stay on the device");
            check(new GrowthPlan(Read("112233"),0).Main==null&&
                new GrowthPlan(Read(who,"ItemChange@ Delete Id=7065_test in PageId=-6 SlotId=1"),0).Main==null&&
                new GrowthPlan(Read(who,"ItemChange@ Reset PageId=-6"),0).Main==null,"another player, a removed main and reset all suppress inferred skills");
            hinted.Read("ItemChange@ Add Id=7052_current BagNum=1 in PageId=-6 SlotId=1");
            check(new GrowthPlan(hinted,0) is {PriorUpgrade:false,Main.Id:7052}&&hinted.Role.EarlierOutput==0,
                "fresh slot takes priority over the historical hint");
            File.WriteAllLines(backup,[..partial[..^1],"ItemChange@ Add Id=7052_other BagNum=1 in PageId=-6 SlotId=2"]);
            check(new GrowthPlan(Read(who),0).Main==null,"a second possible main in the partial session leaves the main unknown");
            File.WriteAllLines(backup,[partial[0].Replace("04.09","03.09"),..partial[1..]]);
            check(new GrowthPlan(Read(who),0).Main==null,"outdated prior upgrade excluded");
            File.WriteAllLines(backup,[..partial[..^1],"AttrUtils:SetPlayerLv = 17"]);
            check(new GrowthPlan(Read(who),0).Main==null,"higher level in prior log is incompatible with the current character");
            File.WriteAllLines(file,["[2026.04.10-07.00.00:001] "+select+who,on]);
            var early=new StreamLog(file);
            early.Poll();
            check(new GrowthPlan(early.Data,0).PriorOnly,"matching selection can recover before a delayed level packet");
            File.AppendAllLines(file,["AttrUtils:SetPlayerLv = 15"]);early.Poll();
            check(new GrowthPlan(early.Data,0).Main==null,"a later conflicting level invalidates prior hints");
        }
        finally{foreach(var file in tmp.GetFiles())file.Delete();tmp.Delete();}
    }
    static void CheckAdvice(Action<bool,string> check)
    {
        var d=new LogReader();
        var b=d.Prices;
        d.Role.Level=19;d.Role.Skills[1]=7065;
        LiveAdvice Now()=>LiveAdvice.For(d,new(d.Runs,b),new(d,0),d.Role.Swaps.Items);
        d.Read(Panel(2,tal));d.Read(Panel(2,slots+"5"));d.Read(Panel(2,slots+"0"));
        check(Now().Stage=="投天赋"&&Now().Action.Contains("冰冷"),"local growth action is skill-specific before any route data");
        d.Read(Panel(3,slots+"5"));d.Read(Panel(3,slots+"0"));
        check(Now().Stage=="升技能","without spare talent prompt, coach moves to skill upgrades");
        d.Read(Panel(4,"SumPointNum == 0 Hide RootView"));
        var now=DateTime.UtcNow;
        void Add(int gain,int cost,bool partial=false,int id=Book.Flame)
        {
            d.Runs.Add(new(){Start=now,Last=now.AddSeconds(60),Map="测试图",Closed=true,Partial=partial,
                Gains=new(){{id,gain}},Costs=new(){{Book.Flame,cost}}});
        }
        Add(1,3);
        check(Now().Stage=="刷图收益"&&Now().Action.Contains("净亏 2"),"coach includes entry cost");
        Add(10000,1,true);Add(6,1);Add(100,1);
        check(Now().Stage=="刷图收益"&&Now().Action.Contains("90 火/时"),"exclude partial maps and remove peak before recommending farm");
        Add(1000,1,false,999999);
        check(!Now().Action.Contains("火/时")&&!Now().Farm.Contains("火/时"),"unknown prices suspend the route comparison");
        check(Now().Action.Contains("核价")&&!Now().Action.Contains("净得"),"latest missing prices never reuse the previous map profit");
        d.Runs.Last().Deaths=1;
        check(Now().Stage=="先保命","new deaths take priority over farming");
        var settings=JsonSerializer.Deserialize<Settings>("{}")!;
        check(settings.LiveCoach,"existing settings inherit the free real-time coach");
        settings.LiveCoach=false;
        check(!JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(settings))!.LiveCoach,"one switch persists the off preference");
    }
}
