using System.Text.Json;
using System.Globalization;
namespace Ember;

// Maps are immutable once closed. Keep quantities so old maps can be valued at the
// same season's current prices. The log can be replayed freely without duplication.
public sealed class Archive(string root)
{
    int season;
    readonly Dictionary<string,Run> history=[];
    public bool Failed {get;private set;}
    public int Count=>history.Count;
    string FileName=>Path.Combine(root,"runs-v2-"+season+".jsonl");
    public void Select(int id)
    {
        if(season==id)return;
        season=id;history.Clear();Failed=false;
        if(id<=0||!File.Exists(FileName))return;
        try
        {
            foreach(string row in File.ReadLines(FileName))
            {
                if(row.Length>1_000_000)continue;
                try
                {
                    var r=JsonSerializer.Deserialize<Run>(row);
                    if(r!=null&&Valid(r))history[r.Key]=r;
                }catch(JsonException){Failed=true;}
            }
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){Failed=true;}
    }
    static bool Valid(Run r)=>r.Closed&&r.Start.Year>=2020&&r.Last>=r.Start&&r.Map is {Length:>0 and <=512}
        &&r.Falls is {Count:<=12}&&r.Falls.All(x=>x!=null)&&r.Deaths>=0
        &&r.Gains!=null&&r.Costs!=null&&r.Gains.Concat(r.Costs).All(p=>p.Key>0&&p.Value is >0 and <1_000_000_000_000L);
    public void Save(LogReader d)
    {
        if(d.Prices.Demo||d.Season<=0)return;
        Select(d.Season);
        var added=d.Runs.Where(x=>Valid(x)&&!history.ContainsKey(x.Key)).DistinctBy(x=>x.Key).ToArray();
        if(added.Length==0)return;
        try
        {
            Directory.CreateDirectory(root);
            File.AppendAllLines(FileName,added.Select(r=>JsonSerializer.Serialize(r)));
            foreach(var r in added)history[r.Key]=r;
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){Failed=true;}
    }
    public Run[] Choose(LogReader d,int days,DateTime localToday)
    {
        if(days==0||d.Prices.Demo||d.Season<=0||d.Season!=season)return d.Runs.ToArray();
        return d.Runs.Concat(history.Values).DistinctBy(x=>x.Key)
            .Where(r=>days<0||r.Start.ToLocalTime().Date>=localToday.Date.AddDays(1-days)&&r.Start.ToLocalTime().Date<=localToday.Date)
            .OrderBy(r=>r.Start).ToArray();
    }
}
public record RouteStats(string Map,int Total,int Valid,int Deaths,decimal? Average,decimal? Median,decimal? Cost,decimal? Rate,decimal? StableRate,decimal? Peak)
{
    public static RouteStats[] Rank(IEnumerable<Run> runs,Book prices)
    {
        return runs.Where(r=>r.Closed&&!r.Partial).GroupBy(r=>r.Map).Select(g=>
        {
            var good=g.Where(r=>r.Seconds>=10&&!r.Unknown(prices).Any()).OrderBy(r=>r.Net(prices)).ToArray();
            var n=good.Length;
            decimal? Hour(IEnumerable<Run> rows)
            {
                double t=rows.Sum(r=>r.Seconds);
                return t<30?null:rows.Sum(r=>r.Net(prices))*3600/(decimal)t;
            }
            return new RouteStats(g.Key,g.Count(),n,g.Sum(r=>r.Deaths),n==0?null:good.Average(r=>r.Net(prices)),
                n==0?null:(good[n/2].Net(prices)+good[(n-1)/2].Net(prices))/2,n==0?null:good.Average(r=>r.Cost(prices)),
                Hour(good),n<3?null:Hour(good.Take(n-1)),n>0?good[^1].Net(prices):null);
        }).OrderByDescending(r=>r.StableRate).ThenByDescending(r=>r.Rate).ThenByDescending(r=>r.Total).ToArray();
    }
    public static string Suggest(RouteStats[] all)
    {
        var valid=all.Where(r=>r.StableRate!=null&&r.Valid==r.Total).ToArray();
        if(valid.Length==0)return "每种地图至少完成 3 张，补齐价格后再比较。未计价掉落、消耗和短于 10 秒的样本不参与排名。";
        var a=valid[0];
        return $"{a.Map} 记录了 {a.Valid} 张，去掉净收益最高的一张后，仍有 {Report.Num(a.StableRate)} 火/时。"+
            (valid.Length==1?"再用相同投入测试另一张地图。":$"比 {valid[1].Map} 多 {Report.Num(a.StableRate-valid[1].StableRate)} 火/时。建议同投入再各测 3 张。");
    }
}
public sealed record Threshold(decimal? Low=null,decimal? High=null,int State=0)
{
    public int Check(decimal? value)=>value==null?State:value<=Low?-1:value>=High?1:0;
}
public record PointInTime(DateTime When,decimal Price,bool Local);
public record Movement(int Id,PointInTime[] Rows)
{
    public decimal? Percent=>Rows.Length<2||Rows[0].Price<.000000000000000001m?null:(Rows[^1].Price/Rows[0].Price-1)*100;
    public string Summary=>Rows.Length==0?"暂无历史":$"{Rows.Length} 个样本  ·  低 {Report.Num(Rows.Min(x=>x.Price))}   高 {Report.Num(Rows.Max(x=>x.Price))}  ·  "+
        (Percent is decimal q?$"{q:+0.##;-0.##;0}%":"等待下一次报价");
}

// Daily append-only observation log. Bucket older quotes in memory and expire
// files by UTC date. Stored timestamps always come from the source.
public sealed class Tape(string root)
{
    int season;
    readonly Dictionary<int,SortedDictionary<long,PointInTime>> series=[];
    public bool Failed {get;private set;}
    string Folder=>Path.Combine(root,"trends-v1-"+season);
    public int Season=>season;
    public void Select(int id,DateTime now,bool persist=true)
    {
        if(season==id)return;
        season=id;series.Clear();Failed=false;
        if(id<=0||!Directory.Exists(Folder))return;
        try
        {
            foreach(string path in Directory.EnumerateFiles(Folder,"*.tsv"))
            {
                if(!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(path),"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var day))continue;
                if(day<now.Date.AddDays(-30)){if(persist)File.Delete(path);continue;}
                foreach(string row in File.ReadLines(path))
                {
                    var f=row.Split('\t');
                    if(f.Length!=4||!long.TryParse(f[1],out var ticks)||ticks<now.AddDays(-30).Ticks||ticks>now.AddMinutes(5).Ticks||
                        !LogReader.Money(f[2],out var value)||value<=0)continue;
                    Put(LogReader.Number(f[0]),new(new DateTime(ticks,DateTimeKind.Utc),value,f[3]=="1"),now);
                }
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){Failed=true;}
    }
    bool Put(int id,PointInTime p,DateTime now)
    {
        if(id<=0||p.When<now.AddDays(-30)||p.When>now.AddMinutes(5)||p.Price is <=0 or >100000000)return false;
        if(!series.TryGetValue(id,out var rows))series[id]=rows=[];
        long bucket=p.When.Ticks/TimeSpan.TicksPerMinute/10*2+(p.Local?1:0);
        if(rows.TryGetValue(bucket,out var latest)&&latest.When>=p.When)return false;
        rows[bucket]=p;return true;
    }
    public void Capture(Book b,bool persist=true)
    {
        if(b.Demo||b.Season<=0)return;
        Select(b.Season,b.Now,persist);
        var added=new List<(int Id,PointInTime P)>();
        foreach(var (id,q) in b.Unrecorded().Concat(b.Market.Concat(b.Online?b.PublicQuotes:[]).Select(p=>(p.Key,p.Value))))
        {
            var p=new PointInTime(q.Time,q.Price,q.Source=="游戏查价");
            if(Put(id,p,b.Now))added.Add((id,p));
        }
        if(!persist)return;
        if(added.Count==0){b.Recorded();return;}
        try
        {
            Directory.CreateDirectory(Folder);
            foreach(var group in added.GroupBy(x=>x.P.When.ToString("yyyyMMdd",CultureInfo.InvariantCulture)))
                File.AppendAllLines(Path.Combine(Folder,group.Key+".tsv"),group.Select(x=>FormattableString.Invariant($"{x.Id}\t{x.P.When.Ticks}\t{x.P.Price}\t{(x.P.Local?1:0)}")));
            b.Recorded();
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException)
        {
            Failed=true;
            // Reload after a failed append so the next sync can retry the affected bucket.
            season=0;series.Clear();
        }
    }
    public Movement Get(int id,int days,Book b)
    {
        if(b.Demo||b.Season!=season||!series.TryGetValue(id,out var r))return new(id,[]);
        return new(id,r.Values.Where(p=>(p.Local||b.Online)&&p.When>=b.Now.AddDays(-days))
            .OrderBy(p=>p.When).ThenByDescending(p=>p.Local).DistinctBy(p=>p.When).ToArray());
    }
    public IEnumerable<Movement> Ranked(int days,Book b)=>series.Keys.Where(id=>b.Price(id)!=null)
        .Select(id=>Get(id,days,b)).Where(x=>x.Percent.HasValue).OrderByDescending(x=>x.Percent);
}
