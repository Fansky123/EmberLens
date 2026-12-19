namespace Ember;

// Local suggestions react to the current run and build without a model request.
// Keep incomplete runs and unknown prices out of profit comparisons.
public sealed record LiveAdvice(string Stage,string Action,string Farm)
{
    public static LiveAdvice For(LogReader d,Report report,GrowthPlan g,IReadOnlyList<Swap> swaps,bool growth=true)
    {
        var c=d.Role;var b=d.Prices;var p=c.Points;
        if(d.Offline)return new("上次游戏","进入角色后会继续根据本次记录给建议。","");
        if(d.Logging==false)return new("连接游戏","先选角色，再在游戏设置中开启本地日志。","");
        var current=d.Current;
        var recent=report.Maps.TakeLast(3).ToArray();
        int deaths=recent.Sum(x=>x.Deaths);
        var gear=swaps.FirstOrDefault(x=>!x.Recheck);
        var done=report.Maps.Where(x=>x.Closed&&!x.Partial&&x.Seconds>=10&&(x.Gains.Count>0||x.Costs.Count>0)).TakeLast(60).ToArray();
        var valid=done.Where(x=>!x.Unknown(b).Any()).ToArray();
        var best=RouteStats.Rank(done,b).Where(x=>x.Valid==x.Total&&x.Valid>=3&&x.StableRate!=null).ToArray();
        string farm="";
        if(best.Length>0)
        {
            var top=best[0];
            string map=done.First(x=>x.Map==top.Map).MapLabel;
            farm=top.StableRate<=0?$"{map} 去掉最高一张后每小时 {Report.Num(top.StableRate)} 火。先降低开图成本。":
                $"{map} 去掉最高一张后约 {Report.Num(top.StableRate)} 火/时。"+
                (best.Length>1?$"领先次选 {Report.Num(top.StableRate-best[1].StableRate)} 火/时，按相同投入复测。":"同投入再测另一张图。");
        }
        else if(valid.LastOrDefault() is {} last)
        {
            int count=valid.Count(x=>x.Map==last.Map);
            farm=last.Net(b)<0?$"{last.MapLabel} 上次净亏 {Report.Num(-last.Net(b))} 火。先减开图投入，再试一次。":
                $"{last.MapLabel} 上次净得 {Report.Num(last.Net(b))} 火。"+
                (count<3?$"同投入再刷 {3-count} 张看效率。":"先补齐缺价物品或延长样本，再比较时薪。");
        }
        else if(done.Length>0)
        {
            var lastRun=done[^1];
            var missing=lastRun.Unknown(b).FirstOrDefault();
            farm=missing>0?$"{lastRun.MapLabel} 还有 {lastRun.Unknown(b).Count()} 种缺价，先核价再追加投入。":
                "固定开图成本，比较同图三次用时和拾取。";
        }
        else if(current!=null&&current.Pickups>0)
            farm=$"本图已拾取 {current.Pickups} 次。"+(current.Partial?"从下一张完整地图开始比较。":"回城结算后再比较用时和消耗。");
        string action,stage;
        if(deaths>0)
        {
            var resist=new[]{30100,30200,30300,30400}.Select(i=>d.Stats.Get(i)).OfType<Stat>().OrderBy(x=>x.First).ToArray();
            stage="先保命";action=$"最近 {recent.Length} 张图死亡 {deaths} 次。"+(resist.Length>1?
                $"先核对最低的{resist[0].Name}（{resist[0].Value}），再用低一档图复测。":
                "按 B → 信息 → 生存，检查最低抗性和回复，再降一档试刷。");
        }
        else if(growth&&p.Talent)
        {
            stage="投天赋";action=g.Nodes.FirstOrDefault() is {} n?
                $"优先核对{n.Node.Name}{n.Node.Location}「{n.Node.Effect}」{n.Spent}→{n.Spent+1}，再看下一点。":
                g.Main==null?"先核对天赋板前置和主输出的伤害类型，再投入空余点数。":g.MainName+"方向，"+g.Direction;
        }
        else if(growth&&(p.Skills>0||p.Bonus||p.Slot))
        {
            stage=p.Skills>0?"升技能":p.Bonus?"选天赋":"查技能槽";
            action=p.Skills>0?(g.Main==null?"打开技能页，先升带升级标记的主输出，再核对已连辅助和消耗。":
                $"先看{g.MainName}是否有升级标记，再看辅助。升级后留意能量和消耗。"):
                p.Bonus?"天赋页有额外选项。核对节点条件和主技能标签再选。":"打开技能页，核对可用槽位与辅助技能的能量需求。";
        }
        else if(gear!=null)
        {
            stage="试换装";action=$"{gear.Place} · {b.Name(gear.Trial.Id)}，{gear.Change}。换前核对抗性和技能词缀。";
        }
        else if(best.Length>0||valid.LastOrDefault()?.Net(b)<0)
        {
            stage="刷图收益";action=farm;farm="";
        }
        else if(d.LastMapGuide!="")
        {
            stage="推主线";action=$"先{d.LastMapGuide.TrimEnd('。')}。"+(g.Main==null?"沿途拾取装备，优先比较武器和生存部位。":$"用{g.MainName}清群，保留位移和回复。");
        }
        else if(g.Main!=null)
        {
            stage="提输出";action=g.Supports.FirstOrDefault() is {} link?
                $"核对{g.MainName}能否连接{link.Name}。换前后用同图清怪时间验证。":
                $"先核对{g.MainName}的辅助连接和能量，再对比同图用时。";
        }
        else
        {
            stage="变强";action=c.Level>0?"先固定一项主输出和匹配辅助。用背包里的武器试穿，确认伤害提升且防御不降。":
                "进入角色并开启本地日志。按 B 查看装备，打开信息页读取伤害和生存。";
        }
        return new(stage,action,farm);
    }
}
