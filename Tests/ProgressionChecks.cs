using Ember;

static class ProgressionChecks
{
    public static void CheckAll(Action<bool,string> check)
    {
        const string start="----Socket RecvMessage STT----GetPlayerData----SynId = 12",end="----Socket RecvMessage End----";
        var data=new LogReader();
        void Feed(params string[] lines){foreach(var s in lines)data.Read(s);}
        var index=TalentNode.All;
        check(index.Count==882&&index.Values.Select(n=>n.Board).Distinct().Count()==30&&
            index.Values.All(n=>Library.Index.ContainsKey(n.Board)&&n.Gate>=0&&n.Max>0&&
                (n.Parent==0||index.TryGetValue(n.Parent,out var p)&&p.Board==n.Board&&p.Id!=n.Id)),
            "talent index has valid board IDs, levels and prerequisites");
        check(new GrowthPlan(data,0) is {Main:null,Nodes.Count:0,Upgrades.Count:0,Supports.Count:0},
            "no skill recommendations inferred from missing data");
        Feed(start,"+player+Level [13]","+geniusInfos+info+1+geniusCareerId [3]",
            "+geniusInfos+info+1+geniusList+1+point [3]","+geniusInfos+info+1+geniusList+1+geniusId [30010300]",
            "+geniusInfos+info+1+geniusList+2+geniusId [30020300]","+geniusInfos+info+1+geniusList+2+point [3]",
            "+geniusInfos+info+1+geniusList+3+point [2]","+geniusInfos+info+1+geniusList+3+geniusId [30020400]",
            "+geniusInfos+info+1+geniusList+4+point [3]","+geniusInfos+info+1+geniusList+4+geniusId [30030100]",
            "+geniusInfos+info+1+geniusList+5+geniusId [30030300]","+geniusInfos+info+1+geniusList+6+geniusId [30020200]",
            "+skills+skills+1+Id [7065_abc]","+skills+skills+1+Level [4]",
            "+skills+skills+2+Level [3]","+skills+skills+2+BaseId [7401]",
            "+skillLayout+slots+1+value+skillId [7065_fake]","+skillLayout+slots+1+key [1]",
            "+skillLayout+slots+2+key [101]","+skillLayout+slots+2+value+skillId [7401_fake]",
            "+skillLayout+slots+3+key [102]","+skillLayout+slots+3+value+skillId [7412_fake]",
            "+skillLayout+slots+4+key [2]","+skillLayout+slots+4+value+skillId [7169_fake]",
            "+skillLayout+slots+5+key [3]","+skillLayout+slots+5+value+skillId [7074_fake]",end);
        var c=data.Role;
        var safe=new GrowthPlan(data,1);
        check(c.Careers[1]==3&&c.BoardNodes.Count==6&&c.Talents.Count==4&&safe.Spent==11&&safe.Boards.SequenceEqual([-202]),
            "login keeps unallocated nodes separate and reads lower-case geniusId and point in either order");
        check(safe.NeedsDefense&&safe.Nodes[0] is {Node.Id:30030300,Spent:0,Invested:11}&&safe.TalentHint.Contains("最大生命")&&
            safe.Nodes.All(o=>c.BoardNodes.Contains(o.Node.Id)&&o.Node.Max>o.Spent&&o.Invested>=o.Node.Gate),
            "survival option respects snapshot, cap and board gates");
        check(safe.Main?.Id==7065&&safe.Choices.Length==1&&safe.Upgrades.Select(x=>x.Id).SequenceEqual([7065,7169,7074,7401,7412])&&
            safe.Supports[0].Id==7432&&!safe.Supports.Any(s=>s.Id is 7401 or 7412)&&safe.SkillHint.Contains("Lv.4"),
            "prioritize recovery after deaths without re-suggesting linked supports, potions or movement");
        var fast=new GrowthPlan(data,2,GrowthGoal.Clear);
        check(!fast.NeedsDefense&&fast.Nodes[0].Node.Id==30020200&&fast.Upgrades[1].Id==7401,
            "explicit clear goal favors mobility and moves supports earlier");
        var picks=safe.Nodes.Select(n=>n.Node.Id).ToArray();
        var other=safe.Nodes.Single(n=>n.Node.Id==30020200);
        safe.PickTalent(other);
        check(safe.NextTalent==other&&safe.TalentHint.Contains("施法速度")&&safe.Nodes.Select(n=>n.Node.Id).SequenceEqual(picks)&&
            !c.Talents.ContainsKey(other.Node.Id),"preview changes local hint without reordering choices or investing points");
        check(index.Values.Select(n=>(n.Board,n.Column,n.Row)).Distinct().Count()==index.Count&&
            index.Values.All(n=>n.Column is >=1 and <=7&&n.Row is >=1 and <=5),
            "all board nodes occupy distinct cells within the seven columns and five rows");
        safe.PickTalent(other with {Spent=1});
        check(safe.PickedTalent==null&&safe.NextTalent==safe.Nodes[0],"outdated pick falls back to the current recommendation");
        Feed("GeniusMgr@: Update GeniusId = 30030300 Point = 1","SkillMgr@: Update SkillId = 7065_abc Level = 5",
            "SkillMgr@: Shop SkillId = 7042 Level = 99");
        var next=new GrowthPlan(data,0,GrowthGoal.Survival);
        check(next.Nodes[0].Spent==1&&next.Spent==12&&next.SkillHint.Contains("Lv.5")&&!c.SkillLevels.ContainsKey(7042),
            "explicit point and equipped skill updates refresh the plan");
        Feed("GeniusMgr@: Update GeniusId = 30030300 Point = 0","TalentMgr: NodeId=30010300 Level=2",
            "TalentMgr: NodeId=30020300 Level=0","TalentMgr: NodeId=30030100 Level=0");
        check(!new GrowthPlan(data,1).Nodes.Any(o=>o.Node.Id is 30020300 or 30030300),
            "skip unfilled prerequisites and locked columns after a refund");
        c.Skills[4]=7052;
        var sword=new GrowthPlan(data,0,GrowthGoal.Damage,7052);
        check(sword.Main?.Id==7052&&sword.Supports.Any(x=>x.Id==7431)&&!sword.Supports.Any(x=>x.Id==7432),
            "selected melee skill changes support suggestions");
        c.Talents[30010300]=4;c.Talents[99999999]=1;
        check(new GrowthPlan(data,0) is {HasUnmapped:true,Nodes.Count:0},"suppress recommendations on an inconsistent board");
        Feed(start,"+player+Level [9]",end);
        check(new GrowthPlan(data,1) is {Main:null,Spent:0,Boards.Length:0}&&data.Role.SkillLevels.Count==0,
            "new character clears the previous build");
        var role=data.Role;
        var at=new DateTime(2026,1,2,3,4,5,DateTimeKind.Utc);
        var mixed=new Trial(17,0,133.57m,126.17m,298.6m,302.87m,at);
        var gain=new Trial(18,0,100,116,80,80,at);
        check(mixed.Decision=="按需求取舍"&&!mixed.Upgrade&&mixed.Offense==-7.4m&&mixed.Survival==4.27m,
            "losing damage for armor is a trade-off");
        check(gain.Decision=="建议更换"&&(gain with {NextAttack=100,NextDefense=81}).Upgrade&&
            !(gain with {Defense=0}).Upgrade&&!(gain with {NextAttack=100}).Upgrade&&!(gain with {NextDefense=79}).Upgrade,
            "only nonzero Pareto gains trigger a swap reminder");
        string Dps="AttributeMgr:Log(BaseId=18, GoldId=0) DPS: 100 -> 116";
        string Def="AttributeMgr:Log(BaseId=18, GoldId=0) DEF: 80 -> 80";
        role.Feed(Dps,at);role.Feed(Def.Replace("18","17"),at);
        role.Feed(Dps,at);role.Feed(Def,at.AddSeconds(3));
        check(role.LastUpgrade==null&&role.Inspections==0,"do not mix equipment or stale DPS and DEF lines");
        role.Feed(Dps,at);role.Feed(Def,at);
        role.Inspect(mixed with {Attack=100,NextAttack=94,Defense=80,NextDefense=81});
        check(role.LastUpgrade==gain&&role.CurrentTrial?.Id==17,"keep a recent gain if a mixed preview follows");
        role.Inspect(mixed);
        check(role.LastUpgrade==null,"forget previous upgrade when the comparison baseline changes");
        role.Inspect(gain);
        Feed("ItemChange@ Add Id=18_def BagNum=1 in PageId=-1 SlotId=3");
        check(role.LastUpgrade==null&&role.CurrentTrial==null&&role.Last==gain,"actual equipment change invalidates active advice, preserving history");
        role.Inspect(gain);
        Feed("Log file closed");
        check(role.LastUpgrade==null&&role.CurrentTrial==null,"no active swap after logout");
        var gate=new UpgradeGate();
        check(!gate.Admit(mixed,at)&&gate.Admit(gain,at)&&!gate.Admit(gain with {Id=19},at.AddSeconds(4))&&
            gate.Admit(gain with {Id=19},at.AddSeconds(7))&&!gate.Admit(gain with {At=at.AddSeconds(15)},at.AddSeconds(15))&&
            gate.Admit(gain,at.AddMinutes(1)),"tray alerts have global spacing and per-comparison deduplication");
    }
}
