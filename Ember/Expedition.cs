using static Ember.Report;

namespace Ember;

// Only a dated, numeric snapshot. Do not keep raw lines, character IDs or names.
public sealed record Fall(DateTime At,DateTime? Measured,decimal? Life,decimal? Shield,int Resistance,decimal? Percent)
{
    static readonly int[] ids=[30100,30200,30300,30400];
    public static Fall Capture(StatPanel stats,DateTime at)
    {
        Stat? Read(int key)=>stats.Get(key) is {} item&&item.When!=default&&item.When<=at?item:null;
        var low=ids.Select(Read).OfType<Stat>().OrderBy(x=>x.First).FirstOrDefault();
        var life=Read(40900);
        var shield=stats.Ordered.Where(x=>x.Name is "总护盾" or "最大护盾" or "护盾上限").Select(x=>Read(x.Id)).OfType<Stat>().FirstOrDefault();
        var dates=new[]{life,shield,low}.OfType<Stat>().Select(x=>(DateTime?)x.When);
        return new(at,dates.Min(),life?.First,shield?.First,low?.Id??0,low?.First);
    }
    public string Findings()
    {
        if(Measured==null)return "死亡前没有可用的生存面板。按 B → 信息 → 生存，下一张图开始前重新读取。";
        string resist=Resistance switch{30100=>"火焰",30200=>"冰冷",30300=>"闪电",30400=>"腐蚀",_=>""};
        var points=new List<string>();
        if(Life!=null)points.Add("生命 "+Num(Life));
        if(Shield!=null)points.Add("护盾 "+Num(Shield));
        if(Percent!=null&&resist!="")points.Add("已读最低抗性  "+resist+" "+Num(Percent)+"%");
        var age=(At-Measured.Value).TotalMinutes;
        return (age>10?$"较早面板（最早约 {(int)age} 分钟前）":"死亡前面板")+"    "+string.Join("    ·    ",points);
    }
    public string Suggestion=>Measured==null?"补齐生存面板，先用低投入地图复测。":
        (At-Measured.Value).TotalMinutes>10?"面板较早，先刷新生存页再判断。":
        Percent is <0?"已记录到负抗性，先核对减抗和装备词缀。":
        "核对抗性、回复和位移冷却。一次只调整一项，复刷同图比较死亡次数。";
}

public sealed record DropEvent(DateTime At,int Id,int Amount,bool Pickup)
{
    public decimal? Value(Book book)=>book.Price(Id)*Amount;
    public string Display(Book b)=>$"{(Pickup?"拾取":"奖励")}  {b.Name(Id)} × {Amount}    {Num(Value(b))} 火";
}
public sealed record DayRecord(DateTime Date,Report Counted,int Partial,int Missing,int Active,int TotalDeaths)
{
    public static DayRecord For(DateTime date,IEnumerable<Run> runs,Book b)
    {
        var all=runs.Where(x=>x.Start.ToLocalTime().Date==date.Date).DistinctBy(x=>x.Key).ToArray();
        var done=all.Where(x=>x.Closed&&!x.Partial).ToArray();
        var priced=done.Where(x=>!x.Unknown(b).Any()).ToArray();
        return new(date.Date,new Report(priced,b),all.Count(x=>x.Closed&&x.Partial),done.Length-priced.Length,
            all.Count(x=>!x.Closed),all.Sum(x=>x.Deaths));
    }
    public string Summary=>Counted.Maps.Length==0?"尚无可结算地图":
        $"{Counted.Maps.Length} 张，净收益 {Num(Counted.Net)} 火，图内 {Num(Counted.Hourly)} 火/时";
    public string Excluded=>$"未纳入    缺价 {Missing} 张   ·   部分记录 {Partial} 张   ·   进行中 {Active} 张";
    public string Trend(DayRecord prior)
    {
        if(Counted.Hourly==null||prior.Counted.Hourly==null)return "两天都要有完整计价记录并满 30 秒，才能比较图内时薪。";
        var change=Counted.Hourly.Value-prior.Counted.Hourly.Value;
        return $"较前一日  {(change>0?"+":"")}{Num(change)} 火/时    ·    前一日 {prior.Summary}";
    }
}

public record FarmChoice(string Name,int Maps,int Deaths,int SafeMaps,decimal Stable,decimal TypicalCost,double Seconds)
{
    public decimal Survival=>SafeMaps/(decimal)Maps;
    // Discount unstable runs by the observed fraction without deaths. This
    // is a ranking metric only, never the hourly figure shown in the ledger.
    public decimal Score=>Stable>=0?Stable*Survival:Stable*(2-Survival);
}
public sealed record NavigatorPlan(FarmChoice[] Candidates,FarmChoice? Pick,string Next,string Why)
{
    public static NavigatorPlan Build(IEnumerable<Run> runs,Book book,decimal? budget)
    {
        var done=runs.Where(r=>r.Closed&&!r.Partial&&r.Seconds>=10&&(r.Gains.Count+r.Costs.Count>0))
            .TakeLast(90).ToArray();
        var choices=new List<FarmChoice>();
        foreach(var group in done.GroupBy(x=>x.Map))
        {
            var recent=group.TakeLast(12).ToArray();
            if(recent.Length<3||recent.Any(x=>x.Unknown(book).Any()))continue;
            var trimmed=recent.OrderBy(x=>x.Net(book)).SkipLast(1).ToArray();
            var duration=trimmed.Sum(x=>x.Seconds);
            if(duration<30)continue;
            choices.Add(new(recent[^1].MapLabel,recent.Length,recent.Sum(x=>x.Deaths),recent.Count(x=>x.Deaths==0),
                trimmed.Sum(x=>x.Net(book))*3600/(decimal)duration,recent.Average(x=>x.Cost(book)),recent.Average(x=>x.Seconds)));
        }
        var ranked=choices.OrderByDescending(x=>x.Score).ThenBy(x=>x.TypicalCost).ToArray();
        var pick=ranked.FirstOrDefault(x=>x.Score>0&&(budget==null||x.TypicalCost<=budget));
        if(pick!=null)
            return new(ranked,pick,$"下一张刷 {pick.Name}  ·  先测 3 张",
                $"去掉最高一张后 {Num(pick.Stable)} 火/时，{pick.SafeMaps}/{pick.Maps} 张零死亡。每张平均投入 {Num(pick.TypicalCost)} 火。");
        if(ranked.Any(x=>x.Score>0))return new(ranked,null,"降低单图投入","正收益路线的平均消耗超过当前预算。先去掉高价罗盘再试。");
        if(ranked.Length>0)return new(ranked,null,"先换低风险地图","这些路线去掉最高一张后亏损、持平，或每张都有死亡。先降低投入，复测生存。");
        if(done.Length==0)return new([],null,"先完整刷一张图","记录开图消耗、掉落和时间，回城后再看路线。");
        var last=done[^1];
        var same=done.Where(x=>x.Map==last.Map).TakeLast(12).ToArray();
        var unknown=same.SelectMany(x=>x.Unknown(book)).Distinct().ToArray();
        return unknown.Length>0?new([],null,$"先核价  ·  {book.Name(unknown[0])}",
            $"{last.MapLabel} 有 {unknown.Length} 种物品缺价。取得有效行情后再排路线。"):
            new([],null,same.Length<3?$"{last.MapLabel} 再测 {3-same.Length} 张":"延长刷图样本",
                $"当前 {same.Length} 张，去掉最高一张后还需满 30 秒。保持罗盘投入相近。");
    }
}

// Rebuild a small, bounded profile from the local season archive. Older files
// without build evidence remain usable for reports, never for personalization.
public record BuildMemory(int Count,int Deaths,string Text)
{
    public static BuildMemory? Read(IEnumerable<Run> archive,int hero,int trait,int skill,DateTime since)
    {
        if(hero<=0&&trait<=0||skill<=0)return null;
        var rows=archive.Where(x=>x.Start>since&&x.Closed&&!x.Partial&&x.Hero==hero&&x.Trait==trait&&x.MainSkill==skill&&x.Seconds>=10)
            .DistinctBy(x=>x.Key).OrderBy(x=>x.Start).TakeLast(60).ToArray();
        if(rows.Length<3)return null;
        var deaths=rows.Sum(r=>r.Deaths);
        var often=rows.GroupBy(x=>x.Map).OrderByDescending(g=>g.Count()).ThenByDescending(g=>g.Last().Start).First().ToArray();
        var hint=deaths>0?"优先核对生存，再追加投入。":"可对比同图清图速度。";
        if(often.Length>=6)
        {
            var recent=often.TakeLast(3).ToArray();
            var earlier=often.SkipLast(3).TakeLast(3).ToArray();
            var delta=recent.Average(x=>x.Seconds)-earlier.Average(x=>x.Seconds);
            hint=$"同图最近 3 张较前 3 张平均{(Math.Abs(delta)<1?"用时接近":(delta>0?"慢":"快")+Math.Round(Math.Abs(delta))+" 秒")}。"+
                (recent.Sum(x=>x.Deaths)>earlier.Sum(x=>x.Deaths)?"死亡增加，先复核生存。":delta>=10?"复查路线、清怪和拾取时间。":"保持投入相同再复测。");
        }
        return new(rows.Length,deaths,$"同赛季、同英雄特性与主技能，近 {rows.Length} 张完整记录，常刷 {often[^1].MapLabel}，平均 {Duration(rows.Average(r=>r.Seconds))}，死亡 {deaths} 次。{hint}");
    }
}
