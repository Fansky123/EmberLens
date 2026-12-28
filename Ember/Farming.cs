using static Ember.UI;
using static Ember.Report;
using System.Windows;
using System.Windows.Controls;
namespace Ember;

public partial class MainWindow
{
    int range,statsView,stockFilter;
    Run[] SelectedRuns()=>archive.Choose(data,range,DateTime.Today);
    internal Run[] ExportSelection()
    {
        if(tab!=1||statsView==3)return report.Maps;
        if(statsView!=4)return SelectedRuns();
        var date=reportDay??DateTime.Today;
        return AllRuns().Where(r=>r.Start.ToLocalTime().Date==date).ToArray();
    }
    static WrapPanel Switches(IEnumerable<(int Id,string Label)> items,int selected,Action<int> onSelect)
    {
        var tabs=new WrapPanel();
        foreach(var (id,name) in items)
        {
            var b=TabButton(name,selected==id,()=>onSelect(id));
            tabs.Put(b.Gap(right:6,bottom:4));
        }
        return tabs;
    }
    static ScrollViewer Scrolling(UIElement body,double max)=>new(){Content=body,MaxHeight=max,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    void Farming()
    {
        var nav=Switches([(0,"收益分析"),(4,"每日收益"),(1,"每张图收支"),(2,"掉落排行"),(3,"背包与仓库")],statsView,i=>{statsView=i;Draw();});
        var durations=Switches([(0,"本次游戏"),(1,"今天"),(7,"7 天"),(30,"30 天"),(-1,"全赛季")],range,i=>{range=i;selection=-1;Draw();});
        if(statsView is not (3 or 4)&&!sample&&data.Season>0)Body.Put(Cols([1,0],nav,durations).Gap(bottom:12));
        else Body.Put(nav.Gap(bottom:12));
        if(archive.Failed&&!sample)Body.Put(T("部分本机归档读写失败，以下数据可能不完整。",13,Red).Gap(bottom:10));
        if(statsView==3){Inventory();return;}
        if(statsView==4){DailyPage();return;}
        var rows=SelectedRuns();
        UpdateExport(rows.Length,"当前时间范围");
        if(rows.Any(x=>x.Partial))Body.Put(WrapText("含部分记录。只统计日志可见时段的拾取、消耗和用时，未完整记录的地图不参与效率排名。").Gap(bottom:10));
        if(statsView==1){History(rows.ToList());return;}
        var r=new Report(rows,book);
        if(rows.Length==0)
        {
            Body.Put(Panel(V(Title("暂无地图记录"),WrapText(MapHint+" 只归档已结束且已确认赛季的地图。").Gap(top:10))));return;
        }
        if(statsView==2){Ranking(r);return;}
        Body.Put(Cols([1,1,1,1],
            Tile($"已计价净收益（火） ·   {r.Maps.Length} 张",Num(r.EstimatedNet),Orange).Gap(right:10),
            Tile("图内每小时收益（火）",Num(r.Hourly),Mint).Gap(right:10),
            Tile("含回城每小时收益（火）",Num(r.SessionHourly),Mint).Gap(right:10),
            Tile("死亡  /  拾取",r.Deaths+" 次   /   "+r.Maps.Sum(x=>x.Pickups)+" 次",White,18)));
        var routes=RouteStats.Rank(rows,book);
        var comparison=V(Header("地图收益对比",Badge("按剔除最高收益后的时薪排序",true)),Divider());
        double[] widths=[1.48,.9,.93,1,1,1,1.32,.58];
        comparison.Put(Table(widths,["地图","有效 / 总","平均投入","平均净赚","收益中位数","时薪","去掉最高后","死亡"],true));
        foreach(var row in routes)
        {
            var b=LineButton(Table(widths,[row.Map,$"{row.Valid}/{row.Total}",Num(row.Cost),Num(row.Average),Num(row.Median),Num(row.Rate),Num(row.StableRate),row.Deaths.ToString()],false,Muted),
                ()=>{selection=Array.FindLastIndex(rows,x=>x.Map==row.Map);statsView=1;Draw();});
            b.Describe("查看"+row.Map+"最近一张的收支",$"单图最高净收益 {Num(row.Peak)} 火。点击查看该地图最近一次记录。");
            comparison.Put(b);
        }
        if(routes.Length==0)comparison.Put(T("结束地图后计算。",13,Muted));
        comparison.Put(T("金额单位为火。每种地图去掉净收益最高的那一张，再算时薪，方便判断平常能赚多少。点一行查看最近一张的收支。",13,Muted).Gap(top:7),Divider(),WrapText(RouteStats.Suggest(routes),White));
        Body.Put(Panel(comparison).Gap(top:14));
        var best=rows.Where(x=>x.Closed&&!x.Partial&&x.Seconds>=10&&!x.Unknown(book).Any()).MaxBy(x=>x.Net(book));
        var balance=V(Header("收支拆解",Badge($"未计价 {r.Missing.Length} 种",r.Missing.Length==0)),Divider());
        void Entry(string name,string value)=>balance.Put(Cols([1,0],T(name,14,Muted),T(value,14,White,true,true)).Gap(bottom:9));
        Entry("已估掉落",Num(r.Income)+" 火");Entry("开图消耗",Num(r.Expense)+" 火");
        Entry("预计卖出手续费  "+Num(100*book.FeeRate)+"%",Num(r.Fees)+" 火");
        Entry("图内用时",Duration(r.Seconds));Entry("含回城用时",Duration(r.SessionSeconds));
        Entry("已计价的最佳单图",best==null?"—":best.Map+"  "+Num(best.Net(book))+" 火");
        var tips=V(Header("刷图复盘",Btn("带到 AI 教练提问",()=>AskAbout("对比本次路线的平均值、去最高单图时薪与死亡风险，给出下一轮地图和投入安排。"),false,"",true)),Divider());
        foreach(string tip in r.Advice(book).Take(3))tips.Put(WrapText(tip,White).Gap(bottom:8));
        tips.Put(T("图内时薪按各图时长求和。含回城时薪按每次登录首图开始到末图结束计算，含中途整理与停留。跨日按本机开图日期归类，按当前报价重估。",12,Muted).Gap(top:6));
        Body.Put(Cols([1,1.35],Panel(balance).Gap(right:14),Panel(tips)).Gap(top:14));
    }
    void Ranking(Report r)
    {
        var drops=V(Header("掉落排行",T($"按已估总价排序    {r.Loot.Length} 种",13,Muted)),
            T("点击物品看报价。装备和初火源质会在原页打开详情。",13,Muted).Gap(top:7),Divider());
        double[] width=[1.6,1,1,1,1,1];
        drops.Put(Table(width,["物品","数量","掉落图数","单价 / 火","总价 / 火","已估占比"],true));
        foreach(var i in r.Loot)
        {
            int maps=r.Maps.Count(m=>m.Gains.ContainsKey(i.Id));
            drops.Put(LineButton(Table(width,[book.Name(i.Id),"× "+i.Count,maps.ToString(),Num(i.Price),Num(i.Value),r.Income>0&&i.Value!=null?(i.Value/r.Income)?.ToString("P1")??"—":"—"],false,i.Value==null?Muted:Mint),()=>ViewQuote(i.Id)).Describe(QuoteAction(i.Id),"点击查看"+book.Name(i.Id)+"的资料。"));
        }
        if(r.Loot.Length==0)drops.Put(WrapText("等待首次拾取。"));
        Body.Put(Panel(drops));
    }
    void Inventory()
    {
        var stock=data.Stock.Where(x=>stockFilter==0?x.Page<200:x.Page>=200).GroupBy(x=>x.Id)
            .Select(g=>new LineItem(g.Key,g.Sum(x=>x.Quantity),book.Price(g.Key))).OrderByDescending(x=>x.Value).ToArray();
        var names=Switches([(0,"背包"),(1,"仓库页")],stockFilter,i=>{stockFilter=i;Draw();});
        var value=stock.Any(x=>x.Price!=null)?Num(stock.Sum(x=>x.Value))+" 火":"暂无报价";
        var list=V(Header("当前库存",names),Divider(),Cols([1,1,1],Tile("已知总值",value,Orange).Gap(right:8),Tile("物品种类",stock.Length.ToString()).Gap(right:8),
            Tile("未计价",stock.Count(x=>x.Price==null)+" 种")),WrapText("仅统计日志实际写出的槽位，排除穿戴、技能商店与已移除物品。200 至 9999 页按储物候选页单列，页码以游戏实测为准。库存不计入刷图收益。").Gap(top:10));
        if(stock.Length==0)list.Put(T(stockFilter==0?"等待背包数据。":"暂无仓库快照。可打开游戏仓库并切换分页。若客户端未写出该页，则无法估价。",14,Orange).Gap(top:14));
        else
        {
            double[] w=[1.7,1.4,1,1,1];
            list.Put(Divider(),Table(w,["物品","日志页","数量","单价 / 火","折合 / 火"],true));
            var rows=V();
            var pages=data.Stock.GroupBy(x=>x.Id).ToDictionary(g=>g.Key,g=>string.Join(", ",g.Select(x=>x.Page).Where(n=>stockFilter==0?n<200:n>=200).Distinct()));
            foreach(var i in stock)rows.Put(LineButton(Table(w,[book.Name(i.Id),pages[i.Id],"× "+i.Count,Num(i.Price),Num(i.Value)],false,i.Value==null?Muted:Mint),()=>ViewQuote(i.Id)).Describe(QuoteAction(i.Id),"点击查看"+book.Name(i.Id)+"的资料。"));
            list.Put(Scrolling(rows,450));
        }
        Body.Put(Panel(list));
    }
    bool HasOnlyDetails(int id)=>id==Book.Flame||Book.BaseItem(id)||book.EquipmentIds.Contains(id);
    string QuoteAction(int id)=>"查看"+book.Name(id)+(HasOnlyDetails(id)?"的物品详情":"的报价");
    void ViewQuote(int id)
    {
        if(HasOnlyDetails(id)){LookUp(id);return;}
        marketTab=0;focusId=id;filter=id.ToString();priceScope=0;pricePage=0;Page(2);
    }
}
