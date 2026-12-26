using static Ember.Report;
namespace Ember;

internal record Investment(Swap Choice,decimal? Cost,decimal AttackPct,decimal DefensePct,bool Affordable,decimal Index)
{
    public string Funding=>Choice.Cell!=null?"已有 · 0 火":Cost==null?"待核价":Num(Cost)+" 火参考";
    public string Verdict=>Choice.Cell!=null?"先试穿":Cost==null?"核对报价":Affordable?"可比较":"超出预算";
    public string Efficiency=>Cost>0?$"{Num(AttackPct/Cost)} / {Num(DefensePct/Cost)}":"—";
    public static Investment[] Rank(IEnumerable<Swap> choices,Book b,decimal? budget,bool defense)
    {
        var list=new List<Investment>();
        foreach(var x in choices.Where(s=>!s.Recheck&&s.Trial.Upgrade))
        {
            var t=x.Trial;
            decimal? cost=x.Cell!=null?0m:t.Gold>0&&b.Kind(t.Gold)=="传奇装备"?b.Price(t.Gold):null;
            decimal a=t.Offense/Math.Max(t.Attack,.00000001m)*100;
            decimal d=t.Survival/Math.Max(t.Defense,.00000001m)*100;
            decimal gain=defense?a+2*d:2*a+d;
            list.Add(new(x,cost,a,d,cost!=null&&(budget==null||cost<=budget),cost is >0?gain/cost.Value:gain));
        }
        return list.OrderBy(x=>x.Choice.Cell!=null?0:x.Affordable?1:x.Cost==null?2:3)
            .ThenByDescending(x=>x.Index).ThenBy(x=>x.Choice.Cell).ToArray();
    }
}

internal record PlanStep(string Name,string Status,string Action,bool Done);
internal record Roadmap(string Target,PlanStep[] Steps,Investment[] Upgrades,string Prompt)
{
    public static Roadmap Build(LogReader d,GrowthPlan g,NavigatorPlan maps,IEnumerable<Swap> bag,decimal? budget,GrowthGoal goal)
    {
        var b=d.Prices;
        var recent=d.Runs.Where(r=>r.Closed&&!r.Partial).TakeLast(3).ToArray();
        var defense=goal==GrowthGoal.Survival||goal==GrowthGoal.Balanced&&recent.Any(x=>x.Deaths>0);
        var options=Investment.Rank(bag,b,budget,defense);
        var first=options.FirstOrDefault(x=>x.Affordable);
        bool equipped=g.Main is {Slot:>0}&&!g.Reference;
        string target=goal switch { GrowthGoal.Clear=>"清图",GrowthGoal.Damage=>"攻坚",GrowthGoal.Survival=>"生存",_=>"均衡" };
        string core=g.MainName;
        string boards=string.Join(" / ",g.Preferred.Where(Library.Index.ContainsKey).Select(i=>Library.Index[i].Name));
        string support=string.Join("、",g.Supports.Take(2).Select(x=>x.Name));
        string links=equipped?string.Join("、",g.Main!.Links.Select(b.Name)):"";
        string equip=first!=null?$"{first.Choice.Place} · {b.Name(first.Choice.Trial.Id)}，{first.Choice.Change}。核对抗性、技能词缀后试穿。":
            options.Length==0?"先在游戏里查看候选装备。优先比较"+(defense?"生命、护盾和已读最低抗性。":g.Tags.Contains("法术")?"主技能等级、法术伤害和施法速度。":g.Tags.Contains("召唤")?"召唤物专属增益。":"与主技能匹配的伤害和速度。"):
            "候选缺少有效报价或超出预算，暂不建议购买。优先比较背包里的替代品。";
        var shape=g.Main==null?"先确定主输出":core+"  ·  "+target;
        var plan=new[]{
            new PlanStep("确定主输出",equipped?"技能栏已确认":g.Source,equipped?$"{core}  ·  {GrowthPlan.Level(d.Role,g.Main!.Id)}。{g.Direction}":
                g.MissingLogin?g.SyncHint:g.Main==null?"选择角色并开启本地日志，装上输出技能后查看技能栏。":"先在游戏里确认「"+core+"」已装备，当前记录不足以确认全部连接。",equipped),
            new PlanStep("搭配辅助",links!=""?"已连 "+links:"待确认连接",support!=""?"可对比 "+support+"。"+g.Supports[0].Action:"对照主技能标签检查辅助，保留位移和回复。",links!=""),
            new PlanStep("规划天赋",g.Spent>0?$"已读 {g.Spent} 点":"待同步",boards==""?g.TalentHint:"目标板参考 "+boards+"。有余点时，"+g.TalentHint+"。",g.Boards.Intersect(g.Preferred).Any()&&g.Spent>0&&!d.Role.Points.Talent),
            new PlanStep("筛选换装",defense?"优先生存":"优先输出",equip,false),
            new PlanStep("验证成型",recent.Length+" / 3 张复测",recent.Length<3?"保持地图和消耗一致，连续完成 3 张，记录死亡和清图时间。":
                $"近 3 张平均 {Duration(recent.Average(x=>x.Seconds))}，死亡 {recent.Sum(x=>x.Deaths)} 次。"+(recent.Select(r=>r.Map).Distinct().Count()>1?"地图不同，请再做同图对照。":maps.Next+"。"),
                recent.Length==3&&recent.All(r=>r.Deaths==0&&r.Map==recent[0].Map&&r.Seconds>=10&&r.Gains.Count>0&&!r.Unknown(b).Any()))
        };
        string prompt=$"按{target}目标规划从现状到毕业的流派。按顺序写主技能与辅助、天赋板与下一点、先换哪个部位和词缀、预算内的过渡与毕业方向、用三张图怎么验证。"+
            "区分已装备和待核对的候选，不编造装备和价格。"+(equipped?$"主技能选用{core}。":"主技能连接请以本次确认为准。")+
            (boards==""?"":"本机建议核对天赋板 "+boards+"。")+
            (first==null?"":$"本机优先候选为{first.Choice.Place}的{b.Name(first.Choice.Trial.Id)}，{first.Choice.Change}，{first.Funding}，请独立核对。");
        return new(shape,plan,options,prompt);
    }
}

internal sealed class DropWatch
{
    public static DropEvent[] Select(IEnumerable<DropEvent> events,Book b,decimal threshold,DateTime now)
        =>threshold<=0?[]:events.Where(e=>(now-e.At).TotalSeconds is >=-3 and <=30&&e.Value(b)>=threshold)
            .OrderByDescending(e=>e.Value(b)).ThenByDescending(e=>e.At).Take(3).ToArray();
}
