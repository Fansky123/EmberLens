using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ember;

public sealed class Run
{
    public string Map {get;set;}="";
    public DateTime Session {get;set;}
    [System.Text.Json.Serialization.JsonIgnore]
    public string Key=>Start.Ticks+"|"+Map;
    public DateTime Start {get;set;}
    public DateTime Last {get;set;}
    public bool Closed {get;set;}
    public bool Partial {get;set;}
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayMap=>Partial?MapLabel+" · 部分记录":MapLabel;
    public int MapId {get;set;}
    [System.Text.Json.Serialization.JsonIgnore]
    public string MapLabel=>Map.Contains('_')&&Map.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_')?
        MapId>0?$"地图 {MapId}":"战斗地图":Map;
    public int Deaths {get;set;}
    public int Hero {get;set;}
    public int Trait {get;set;}
    public int MainSkill {get;set;}
    public List<Fall> Falls {get;set;}=[];
    public int Pickups {get;set;}
    public Dictionary<int,long> Gains {get;set;}=[];
    public Dictionary<int,long> Costs {get;set;}=[];
    public double Seconds => Math.Max(0,(Last-Start).TotalSeconds);
    public decimal Gross(Book b)=>Gains.Sum(x=>(b.Price(x.Key)??0)*x.Value);
    public decimal Cost(Book b)=>Costs.Sum(x=>(b.Price(x.Key)??0)*x.Value);
    public decimal? GrossEstimate(Book b)=>Gains.Count>0&&Gains.Keys.All(i=>b.Price(i)==null)?null:Gross(b);
    public decimal? CostEstimate(Book b)=>Costs.Count>0&&Costs.Keys.All(i=>b.Price(i)==null)?null:Cost(b);
    public decimal? Estimate(Book b)=>GrossEstimate(b)-CostEstimate(b)-Fee(b);
    public decimal Fee(Book b)=>Gains.Where(x=>x.Key!=Book.Flame).Sum(x=>(b.Price(x.Key)??0)*x.Value)*b.FeeRate;
    public decimal Net(Book b)=>Gross(b)-Cost(b)-Fee(b);
    public IEnumerable<int> Unknown(Book b)=>Gains.Keys.Union(Costs.Keys).Where(id=>b.Price(id)==null);
}


public record Piece(int Slot,int Base,int Level,int Unique, Dictionary<string,string> Mods)
{
    public string Summary => $"槽位 {Slot}    基底 {Base}    物等 {(Level>0?Level:"—")}"+(Unique>0?$"    传奇编号 {Unique}":"");
}

public record LineItem(int Id,long Count,decimal? Price)
{
    public decimal? Value=>Count*Price;
}
public class Report
{
    public Run[] Maps;
    public LineItem[] Loot,Costs;
    public int[] Missing;
    public decimal Income,Expense;
    public decimal Fees;
    public decimal Net=>Income-Expense-Fees;
    public double SessionSeconds=>Maps.GroupBy(x=>x.Session).Sum(g=>Math.Max(0,(g.Max(x=>x.Last)-g.Min(x=>x.Start)).TotalSeconds));
    public decimal? SessionHourly=>SessionSeconds>=30?EstimatedNet*3600/(decimal)SessionSeconds:null;
    public int Deaths=>Maps.Sum(x=>x.Deaths);
    public double Seconds=>Maps.Sum(x=>x.Seconds);
    public decimal? EstimatedNet=>(Loot.Length>0&&Loot.All(i=>i.Price==null))||(Costs.Length>0&&Costs.All(i=>i.Price==null))?null:Net;
    public decimal? Hourly=>Seconds>=30?EstimatedNet*3600/(decimal)Seconds:null;
    public static string Num(decimal? amount)=>amount?.ToString(Math.Abs(amount.Value)<1?"0.####":"#,0.##",CultureInfo.InvariantCulture)??"—";
    public static string Duration(double seconds)=>$"{(int)seconds/3600:00}:{(int)seconds/60%60:00}:{(int)seconds%60:00}";
    public Report(IEnumerable<Run> runs,Book book)
    {
        Maps=runs.ToArray();
        LineItem[] Total(bool costs)=>Maps.SelectMany(r=>costs?r.Costs:r.Gains)
            .GroupBy(k=>k.Key).Select(g=>new LineItem(g.Key,g.Sum(t=>t.Value),book.Price(g.Key)))
            .OrderByDescending(i=>i.Value).ToArray();
        Loot=Total(false);
        Costs=Total(true);
        Missing=Costs.Concat(Loot).Where(x=>x.Price==null).Select(x=>x.Id).Distinct().ToArray();
        Income=Loot.Sum(i=>i.Value??0);
        Expense=Costs.Sum(i=>i.Value??0);
        Fees=Maps.Sum(r=>r.Fee(book));
    }

    public string[] Advice(Book book)
    {
        List<string> tips=[];
        if(Maps.Length==0)return ["先完成一张地图，回城后对比开图消耗和拾取。"];
        if(Missing.Length>0)
        {
            var u=Costs.Concat(Loot).First(x=>x.Price==null);
            tips.Add($"有 {Missing.Length} 种物品缺价。「{book.Name(u.Id)}」等暂不计入，采集到有效报价后会自动重算。");
        }
        var done=Maps.Where(x=>x.Closed&&!x.Partial&&x.Seconds>=10&&!x.Unknown(book).Any()).ToArray();
        if(done.Length>=3)
        {
            var best=done.MaxBy(x=>x.Net(book))!;
            decimal net=done.Sum(x=>x.Net(book));
            if(net>0&&best.Net(book)>.45m*net)
                tips.Add($"单张地图贡献了 {best.Net(book)/net:P0} 的已结算净收益。去掉它后每图只剩 {Num((net-best.Net(book))/(done.Length-1))} 火，先别加大投入。");
            var routes=done.GroupBy(r=>r.Map).Where(g=>g.Count()>=3)
                .Select(g=>new {g.Key, Count=g.Count(), Rate=g.Sum(r=>r.Net(book))*3600/(decimal)g.Sum(x=>x.Seconds)}).OrderByDescending(x=>x.Rate).ToArray();
            if(routes.Length>=2)
            {
                var a=routes[0];var b=routes[^1];
                tips.Add($"{a.Key}（{a.Count} 张）比{b.Key}（{b.Count} 张）每小时多 {Num(a.Rate-b.Rate)} 火。保持罗盘投入一致，再各刷 3 张核对差距。");
            }
        }
        if(Income>0&&Expense/Income>.45m)tips.Add($"已知成本占掉落价值的 {Expense/Income:P0}。试着减一档罗盘，比较同一地图的净收益。");
        if(Deaths>0)tips.Add($"记录到 {Deaths} 次死亡。先检查抗性和回复，再用低一档地图比较每小时收益。");
        if(tips.Count==0)tips.Add(done.Length<3?"同一地图至少完成 3 张，补齐单价后再比较效率。":"目前没有明显异常。可以固定消耗，换一组地图测试单位时间收益。");
        return tips.ToArray();
    }
    public string Export(Book book)
    {
        static string Q(string x)=>"\""+("=+-@\t\r".Contains(x.FirstOrDefault())?"'":"")+x.Replace("\"","\"\"")+"\"";
        var b=new StringBuilder("地图,统计起始日志时间,地图秒数,已结算,掉落折火,消耗折火,预计手续费,已计价净火,缺价种数,死亡,拾取次数,物品清单,部分记录\r\n");
        foreach(var r in Maps)
        {
            string Lines(Dictionary<int,long> m)=>string.Join(" / ",m.Select(x=>$"{book.Name(x.Key)} ×{x.Value}"));
            b.AppendLine(FormattableString.Invariant($"{Q(r.Map)},{r.Start:yyyy-MM-dd HH:mm:ss},{(int)r.Seconds},{r.Closed},{r.GrossEstimate(book)},{r.CostEstimate(book)},{r.Fee(book)},{r.Estimate(book)},{r.Unknown(book).Count()},{r.Deaths},{r.Pickups},{Q("掉落 "+Lines(r.Gains)+" 消耗 "+Lines(r.Costs))},{r.Partial}"));
        }
        return b.ToString();
    }
}

public class Settings
{
    public string FilePath {get;set;}="";
    public bool OnlinePrices {get;set;}=true;
    public string Endpoint {get;set;}="https://midcode.cc/v1";
    public string Model {get;set;}="gpt-6.2-sol";
    public string Build {get;set;}="";
    public decimal FeePercent {get;set;}
    public decimal? Budget {get;set;}
    public bool Folded {get;set;}
    public bool RememberOverlay {get;set;}
    public bool OverlayClickThrough {get;set;}=true;
    int overlayBackground;
    public int OverlayBackground {get=>overlayBackground;set=>overlayBackground=Math.Clamp(value,0,100);}
    public bool MinimizeToTray {get;set;}=true;
    public bool CloseToTray {get;set;}
    public bool PriceBubble {get;set;}=true;
    public bool GearBubble {get;set;}=true;
    public bool ShowGrowth {get;set;}=true;
    public decimal DropMinimum {get;set;}=5;
    public bool UseHistory {get;set;}=true;
    public bool ShareHistory {get;set;}
    public DateTime ForgetBefore {get;set;}
    public bool LiveCoach {get;set;}=true;
    public bool ManualAIOnly {get;set;}
    public string Session {get;set;}="";
    public Dictionary<string,Threshold> Alerts {get;set;}=[];
    public double? X {get;set;}
    public double? Y {get;set;}
    public static string Home=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EmberLens");
    static string FileName=>Path.Combine(Home,"options.json");
    public static Settings Load()
    {
        try {return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName))??new();}
        catch(Exception e) when(e is IOException or JsonException or UnauthorizedAccessException){return new();}
    }
    public void Save()
    {
        Directory.CreateDirectory(Home);
        var temp=FileName+Guid.NewGuid().ToString("N");
        File.WriteAllText(temp,JsonSerializer.Serialize(this));
        File.Move(temp,FileName,true);
    }
}
