using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.Json;
using static Ember.UI;
using static Ember.Report;
namespace Ember;
public partial class MainWindow
{
    readonly PriceCache cache=new(Settings.Home);
    readonly CancellationTokenSource stopFeed=new();
    Action? refreshPrices;
    int priceScope,focusId,boundSeason,defaultSeason;
    Book? bound;
    DateTime nextPull,saveAfter,defaultChecked;
    bool fetching;
    string feedInfo="等待同步";
    void PersistPrices()
    {
        if(sample||capture||book.Season<=0||!book.Dirty)return;
        tape.Capture(book);
        if(!cache.Store(book))feedInfo="缓存写入失败，本次报价仍可使用";
    }
    Button? priceSync;
    Button PriceSyncButton()
    {
        priceSync=Btn("",()=>SyncPrices(true),false,"",true);
        UpdateSyncButton();return priceSync;
    }
    void UpdateSyncButton()
    {
        if(priceSync==null)return;
        priceSync.Content=fetching?"正在同步报价…":"同步最新报价";
        priceSync.IsEnabled=!fetching&&!loading;
        priceSync.Describe((string)priceSync.Content,"向易火获取当前赛季公开物价。不会上传游戏日志。","PriceSync");
    }
    void RedrawPrices()
    {
        RecordQuotes();
        if(tab is 0 or 1 or 7 or 10||tab==3&&equipmentView==0)Draw();
        else{RefreshReport();refreshPrices?.Invoke();}
    }
    async void SyncPrices(bool force=false)
    {
        if(disposed||loading||sample||capture)return;
        var b=book;
        DateTime now=DateTime.UtcNow;
        b.Online=prefs.OnlinePrices;
        bool changed=b.Advance(now);
        int observed=data.Season;
        if(bound!=b||observed!=boundSeason)
        {
            bound=b;boundSeason=observed;
            nextPull=default;
            if(observed>0)
            {
                b.UseSeason(observed);
                var saved=cache.Restore(observed);
                if(saved!=null)b.Merge(saved);
                nextPull=b.Synced.AddMinutes(10);
            }
            feedInfo=!b.Online?"仅采集游戏查价":b.Synced!=default?"已读取赛季缓存":"等待同步";
            changed=true;
        }
        if(changed)RedrawPrices();
        if(b.Dirty&&now>=saveAfter){RecordQuotes();PersistPrices();saveAfter=now.AddSeconds(5);}
        if(fetching||!b.Online||!force&&now<nextPull)return;
        fetching=true;UpdateSyncButton();
        int stamp=requestId;
        bool Current()=>!disposed&&!sample&&requestId==stamp&&book==b&&data.Season==observed&&prefs.OnlinePrices;
        feedInfo="正在同步易火行情…";refreshPrices?.Invoke();
        try
        {
            int season=observed;
            if(season==0)
            {
                if(defaultSeason==0||now-defaultChecked>TimeSpan.FromMinutes(10)||force)
                {
                    int active=await PriceFeed.DefaultSeason(stopFeed.Token);
                    if(!Current())return;
                    defaultSeason=active;defaultChecked=now;
                }
                season=defaultSeason;
            }
            var snapshot=await PriceFeed.Download(season,stopFeed.Token);
            if(!Current())return;
            if(observed==0)
            {
                // Unknown season: browsing only, don't use default-server quotes in a user's ledger.
                browseSeason=season;browseSnapshot=snapshot;
            }
            else
            {
                b.Advance(DateTime.UtcNow);
                b.Merge(snapshot);b.Dirty=true;
            }
            nextPull=DateTime.UtcNow.AddMinutes(10);
            feedInfo="已同步易火行情";
            PersistPrices();
        }
        catch(Exception ex)when(ex is HttpRequestException or IOException or JsonException or InvalidOperationException or KeyNotFoundException or OperationCanceledException or InvalidDataException or FormatException)
        {
            if(!Current())return;
            nextPull=DateTime.UtcNow.AddMinutes(2);
            feedInfo="行情暂不可用，2 分钟后重试";
        }
        finally
        {
            fetching=false;UpdateSyncButton();
            if(Current())RedrawPrices();
        }
    }
    int browseSeason;
    Snapshot? browseSnapshot;
    void OpenPrices()
    {
        marketTab=0;focusId=0;filter="";priceScope=0;pricePage=0;Page(2);
    }
    void Market()
    {
        Body.Put(Switches([(0,"查物价"),(1,"价格走势"),(2,"涨跌排行"),(3,"我的关注")],marketTab,i=>{marketTab=i;Draw();}).Gap(bottom:10));
        if(marketTab!=0){Trends();return;}
        var search=Input(filter);
        var results=V();
        var filters=Row();
        var pages=V();
        var details=V();
        var summary=V();
        var note=T("",12,Muted);
        var left=Panel(V(Header("物品价格",note),SearchBox(search,"物价搜索","输入物品名称、类别或编号").Gap(top:12,bottom:11),filters,results.Gap(top:9),pages.Gap(top:10)));
        Body.Put(Cols([1.84,1],left.Gap(right:16),V(Panel(summary),Panel(details).Gap(top:15))));
        string PriceText(decimal? p)=>p==null?"—":p.Value.ToString("#,0.########",System.Globalization.CultureInfo.InvariantCulture);
        string Stamp(DateTime t)=>t.ToLocalTime().ToString("MM-dd HH:mm");
        void Render()
        {
            if(tab!=2)return;
            bool preview=!sample&&data.Season==0&&book.Online;
            var list=preview?browseSnapshot?.Public:null;
            var held=report.Loot.Concat(report.Costs).Select(i=>i.Id).Where(i=>i!=Book.Flame).ToHashSet();
            bool Gear(int id)=>book.EquipmentIds.Contains(id)||Book.BaseItem(id);
            Listing? Lookup(int id)=>Gear(id)?null:book.Quote(id)??list?.GetValueOrDefault(id);
            var all=held.Union(filter!=""?Book.Codes.Where(k=>k!=Book.Flame):[]).Union(book.Market.Keys).Union(book.Online?book.PublicQuotes.Keys:[]).Union(list?.Keys.AsEnumerable()??[])
                .Select(id=>new {Id=id, Q=Lookup(id), Held=held.Contains(id), Name=book.Name(id), Type=book.Kind(id)})
                .Select(i=>new {i.Id,i.Q,i.Held,i.Name,i.Type,Valid=i.Q!=null&&(sample||i.Q.Usable(book.Now))}).ToArray();
            bool Match(string value)=>value.Contains(filter,StringComparison.OrdinalIgnoreCase);
            var items=all.Where(x=>(priceScope==0||priceScope==1&&x.Held||priceScope==2&&x.Held&&book.Price(x.Id)==null||priceScope==3&&x.Q?.Samples>0&&!sample)
                &&(Match(x.Name)||Match(x.Id.ToString())||Match(x.Type)))
                .OrderByDescending(x=>x.Valid).ThenByDescending(x=>x.Held).ThenByDescending(x=>x.Q?.Time).ThenBy(x=>x.Id).ToArray();
            int per=9,count=Math.Max(1,(items.Length+per-1)/per);
            pricePage=Math.Clamp(pricePage,0,count-1);
            var slice=items.Skip(pricePage*per).Take(per).ToArray();
            var chosen=slice.FirstOrDefault(x=>x.Id==focusId)??slice.FirstOrDefault();
            focusId=chosen?.Id??0;
            note.Text="1 火 = 1 个初火源质";
            filters.Children.Clear();results.Children.Clear();pages.Children.Clear();summary.Children.Clear();details.Children.Clear();
            string[] scope=["全部","本次掉落与消耗","缺少报价","游戏内查价"];
            for(int i=0;i<scope.Length;i++)
            {
                int idx=i;
                var btn=Btn(scope[i],()=>{priceScope=idx;pricePage=0;focusId=0;Render();},false,"",true);
                if(i==priceScope){btn.Background=ColorOf("#40302B");btn.Foreground=ColorOf(Orange);}
                filters.Put(btn.Gap(right:4));
            }
            double[] widths=[1.85,.75,.96,.92,1.1];
            results.Put(Table(widths,["物品","编号","单价 / 火","来源","报价时间"],true),Divider().Gap(top:3,bottom:3));
            foreach(var i in slice)
            {
                var quote=i.Q;string via=quote==null?Gear(i.Id)?"看词条":"无报价":!i.Valid?"已过期":sample?"示例":quote.Samples>0?"本机":"易火";
                var btn=Btn("",()=>{focusId=i.Id;Render();},false,"",true);
                btn.Content=Table(widths,[i.Name,i.Id.ToString(),PriceText(quote?.Price),via,quote==null?"—":Stamp(quote.Time)],false,i.Valid?Mint:Muted);
                btn.Background=ColorOf(i.Id==focusId?"#303B54":Base);
                btn.Padding=new(5,3,5,3);btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                results.Put(btn.Describe("查看"+i.Name+"价格","在右侧查看报价、来源和有效时间。"));
            }
            if(slice.Length==0)
                results.Put(WrapText(filter!=""?"没有匹配的物品。可换一个名称或编号搜索。":priceScope switch
                {
                    1=>"本次还未记录到可估值的掉落或开图消耗。",
                    2=>"本次没有缺少报价的物品。",
                    3=>"还没有普通查价记录。检测到游戏内报价后会自动收录。",
                    _=>sample?"暂无演练报价。":book.Online?feedInfo:"仅采集本机交易行的查价记录。"
                }).Gap(top:13,bottom:16));
            var prev=Btn("上一页",()=>{pricePage--;Render();});
            var next=Btn("下一页",()=>{pricePage++;Render();});
            prev.IsEnabled=pricePage>0;next.IsEnabled=pricePage+1<count;
            pages.Put(Cols([1,0],T($"共 {items.Length:N0} 项    {pricePage+1} / {count}",13,Muted),Row(prev,next.Gap(9))));
            var updated=preview?browseSnapshot?.Synced??default:book.Synced;
            var status=sample?"演练":!book.Online?"本机":fetching?"同步中":updated!=default?"自动采集":"等待行情";
            summary.Put(Header("报价状态",Badge(status,updated!=default&&!sample)),Row(T(all.Count(i=>i.Valid).ToString("N0"),29,White,true,true),
                T("  项有效报价",13,Muted).Gap(top:6)).Gap(top:14,bottom:5));
            if(sample)
                summary.Put(WrapText("演练价格只用于示例。退出示例后自动读取游戏查价和易火赛季行情。"));
            else
            {
                string season=data.Season>0?$"角色赛季 {data.Season}":preview&&browseSeason>0?$"当前赛季 {browseSeason} · 仅浏览":"等待角色赛季";
                summary.Put(T(season,13,Muted).Gap(bottom:7),T(book.Online?feedInfo:"仅采集本机查价",13,Orange));
                if(book.Online&&updated!=default)summary.Put(T("最近同步  "+Stamp(updated),12,Muted).Gap(top:6));
                summary.Put(Divider(),WrapText(preview?"角色赛季未确认，易火报价暂不计入收益。":book.Online?"每 10 分钟同步一次，只请求赛季行情，不上传日志。":"暂停易火同步，继续监听游戏内查价。"),
                    Btn(book.Online?"暂停同步易火报价":"开启易火报价同步",()=>{
                        prefs.OnlinePrices=!prefs.OnlinePrices;Save();book.Online=prefs.OnlinePrices;nextPull=default;
                        feedInfo=book.Online?"等待同步":"仅采集本机查价";Draw();SyncPrices(true);
                    },false,"",true).Gap(top:6));
            }
            if(chosen!=null)
            {
                details.Put(Header(chosen.Name,Badge(chosen.Type)),T("物品 #"+chosen.Id,12,Muted).Gap(top:7),Divider());
                if(chosen.Q is {} q)
                {
                    details.Put(T(PriceText(q.Price)+" 火",23,chosen.Valid?Orange:Muted,true,true),
                        T(q.Source+(q.Samples>0&&!sample?$"   ·   {q.Samples} 条挂牌的中位数":""),13,Muted).Gap(top:6),
                        T("报价时间  "+Stamp(q.Time),13,Muted).Gap(top:6));
                    if(!chosen.Valid)details.Put(T("超过 24 小时，仅供参考",13,Orange).Gap(top:8));
                }
                if(!sample&&!preview&&!Gear(chosen.Id)&&data.Season>0)
                    details.Put(Btn("看走势和设置提醒",()=>{marketTab=1;Draw();},true).Gap(top:12));
                if(chosen.Q==null)details.Put(WrapText(Gear(chosen.Id)?"仅识别到装备基底编号。品质、词条会影响价格，暂不计入收益。":"暂无可靠报价，暂不计入收益。收到有效报价后自动重算。"));
            }
            else details.Put(Title("估值规则"));
            details.Put(Divider(),WrapText("同一物品采用更新的有效报价。挂牌和社区参考价不代表实际成交价。超过 24 小时的报价不参与估值。"));
        }
        search.TextChanged+=(_,_)=>{filter=search.Text.Trim().TrimStart('#','＃').Trim();pricePage=0;focusId=0;Render();};
        refreshPrices=Render;Render();
    }
}
