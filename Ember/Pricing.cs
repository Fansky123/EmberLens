using System.Text.Json;
using System.Globalization;

namespace Ember;
public sealed record Listing(decimal Price,int Samples,DateTime Time,string Source="游戏查价")
{
    public bool Usable(DateTime now)=>Price>0 && Price<=100000000m && Time>=now.AddHours(-24) && Time<=now.AddMinutes(5);
}

public sealed class Book
{
    public const int Flame=100300;
    public decimal FeeRate {get;set;}
    public static IEnumerable<int> Codes=>Items.Keys;
    public static bool BaseItem(int id)=>GearNames.Data.ContainsKey(id);
    public const string Community="易火行情";
    public readonly Dictionary<int,Listing> Market=[];
    readonly Queue<(int,Listing)> observations=[];
    internal IEnumerable<(int Id,Listing Quote)> Unrecorded()=>observations;
    internal void Recorded()=>observations.Clear();
    public readonly HashSet<int> EquipmentIds=[];
    public readonly Dictionary<int,Listing> PublicQuotes=[];
    public int Season {get;private set;}
    public bool Demo {get;set;}
    public DateTime Now {get;private set;}=DateTime.UtcNow;
    public int Observations {get;private set;}
    public bool Dirty {get;set;}
    public DateTime Synced {get;set;}
    public bool Online {get;set;}=true;
    public DateTime? NextExpiry {get;private set;}
    static readonly Dictionary<int,(string Name,string Type)> Items=Catalog();
    static Dictionary<int,(string,string)> Catalog()
    {
        Dictionary<int,(string,string)> result=[];
        using var sr=new StreamReader(typeof(Book).Assembly.GetManifestResourceStream("Items.tsv")!);
        while(sr.ReadLine() is {} line)
        {
            var p=line.Split('\t');
            if(p.Length==3&&int.TryParse(p[0],out int id))result[id]=(p[1],p[2]);
        }
        return result;
    }
    public string Name(int id)=>id==Flame?"初火源质":GearNames.Data.TryGetValue(id,out var gear)?gear.Name:Items.TryGetValue(id,out var item)?item.Name:EquipmentIds.Contains(id)?$"装备 #{id}":$"物品 #{id}";
    public string Kind(int id)=>GearNames.Data.TryGetValue(id,out var gear)?gear.Type:Items.TryGetValue(id,out var item)?item.Type:EquipmentIds.Contains(id)?"装备基底":"未收录";
    public void UseSeason(int id)
    {
        if(id<=0||id==Season)return;
        if(Season!=0){Market.Clear();observations.Clear();}
        PublicQuotes.Clear();Season=id;Synced=default;NextExpiry=null;
        Dirty=Market.Count>0;
    }
    public bool Advance(DateTime now)
    {
        bool expired=NextExpiry is {} due&&now>due;
        Now=now;
        if(expired)NextExpiry=null;
        return expired;
    }
    public bool Observe(int id,Listing q,bool cached=false)
    {
        if(id<=0||id==Flame||q.Price<=0||q.Price>100000000||q.Samples<=0||q.Time==default||q.Time>Now.AddMinutes(5))return false;
        if(Market.TryGetValue(id,out var last)&&last.Time>=q.Time)return false;
        Market[id]=q;
        if(!cached)
        {
            Dirty=true;Observations++;
            if(!Demo&&q.Time>=Now.AddDays(-30))
            {
                if(observations.Count>=50000)observations.Dequeue();
                observations.Enqueue((id,q));
            }
        }
        return true;
    }
    public Listing? Quote(int id)
    {
        var local=Market.GetValueOrDefault(id);
        var remote=Online?PublicQuotes.GetValueOrDefault(id):null;
        var best=local!=null&&(remote==null||local.Time>=remote.Time)?local:remote;
        if(best!=null&&best.Usable(Now))
        {
            var until=best.Time.AddHours(24);
            if(NextExpiry==null||until<NextExpiry)NextExpiry=until;
        }
        return best;
    }
    public decimal? Price(int id)=>id==Flame?1m:BaseItem(id)||EquipmentIds.Contains(id)?null:Quote(id) is {} q&&(Demo||q.Usable(Now))?q.Price:null;
    public void Merge(Snapshot snapshot)
    {
        if(Demo||Season<=0||Season!=snapshot.Season)return;
        foreach(var (id,q) in snapshot.Local)
            if(q!=null&&q.Source=="游戏查价")Observe(id,q,true);
        if(snapshot.Synced<Synced||snapshot.Synced>Now.AddMinutes(5))return;
        if(snapshot.Public.Count>0)
        {
            PublicQuotes.Clear();
            foreach(var (id,q) in snapshot.Public)
                if(id>0&&id!=Flame&&q!=null&&q.Source==Community&&q.Price is >0 and <=100000000&&q.Time>default(DateTime)&&q.Time<=Now.AddMinutes(5))
                    PublicQuotes[id]=q;
            Synced=snapshot.Synced;
        }
    }
}

public sealed record Snapshot(int Season,DateTime Synced,Dictionary<int,Listing> Local,Dictionary<int,Listing> Public);

public sealed class PriceCache(string folder)
{
    string Name(int season)=>Path.Combine(folder,"quotes-v1-"+season+".json");
    public Snapshot? Restore(int season)
    {
        if(season<=0)return null;
        try
        {
            var f=new FileInfo(Name(season));
            if(!f.Exists||f.Length>8_000_000)return null;
            var result=JsonSerializer.Deserialize<Snapshot>(File.ReadAllBytes(f.FullName));
            return result is {Local:not null,Public:not null}&&result.Season==season?result:null;
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException){return null;}
    }
    public bool Store(Book b)
    {
        if(b.Season<=0||b.Demo)return false;
        var dest=Name(b.Season);var temp=dest+"."+Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(folder);
            using(var f=File.Create(temp))JsonSerializer.Serialize(f,new Snapshot(b.Season,b.Synced,b.Market,b.PublicQuotes));
            File.Move(temp,dest,true);b.Dirty=false;return true;
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return false;}
        finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
}

// Only anonymous, read-only, season-wide GETs. No player data or item IDs go to the feed.
public static class PriceFeed
{
    const string Api="https://etor-beta.710421059.xyz/etor-api/api/";
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=System.Net.DecompressionMethods.All})
        {Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=3000000};
    public static async Task<int> DefaultSeason(CancellationToken token)
    {
        using var json=JsonDocument.Parse(await Client.GetByteArrayAsync(Api+"player/season-status",token).ConfigureAwait(false));
        int n=LogReader.Number(json.RootElement.GetProperty("currentSeasonId").ToString());
        return n>0?n:throw new InvalidDataException("未获取到当前赛季");
    }
    public static async Task<Snapshot> Download(int season,CancellationToken token)
    {
        if(season<=0)throw new ArgumentOutOfRangeException(nameof(season));
        var bytes=await Client.GetByteArrayAsync(Api+"prices-snapshot/"+season.ToString(CultureInfo.InvariantCulture),token).ConfigureAwait(false);
        return Parse(season,bytes,DateTime.UtcNow);
    }
    public static Snapshot Parse(int season,byte[] bytes,DateTime now)
    {
        using var doc=JsonDocument.Parse(bytes);
        var root=doc.RootElement;
        if(season<=0||root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("success",out var ok)||ok.ValueKind!=JsonValueKind.True||
           !root.TryGetProperty("data",out var rows)||rows.ValueKind!=JsonValueKind.Array||
           root.TryGetProperty("seasonId",out var supplied)&&LogReader.Number(supplied.ToString())!=season||
           root.TryGetProperty("priceMode",out var mode)&&mode.ToString()!="full"||
           root.TryGetProperty("priceTotalCount",out var count)&&LogReader.Number(count.ToString())!=rows.GetArrayLength())
            throw new InvalidDataException("行情数据不完整");
        Dictionary<int,Listing> result=[];
        foreach(var row in rows.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object||!row.TryGetProperty("id",out var code)||!int.TryParse(code.ToString(),NumberStyles.None,CultureInfo.InvariantCulture,out var id)||
               id<=0||id==Book.Flame||!row.TryGetProperty("price",out var price)||!LogReader.Money(price.ToString(),out var unit)||unit<=0||
               !row.TryGetProperty("updatedAt",out var updated)||updated.ValueKind!=JsonValueKind.String||
               !updated.TryGetDateTimeOffset(out var when)||when.UtcDateTime>now.AddMinutes(5)||when.Year<2020)continue;
            var time=when.UtcDateTime;
            if(!result.TryGetValue(id,out var old)||time>old.Time)result[id]=new(unit,0,time,Book.Community);
        }
        if(result.Count==0)throw new InvalidDataException("该赛季暂无公开报价");
        return new(season,now,[],result);
    }
}
