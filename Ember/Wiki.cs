using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using static Ember.Report;
using static Ember.UI;
namespace Ember;

public sealed record Article(int Id,string Name,string Kind,string Tags,string Text,string Path)
{
    public string Source=>"https://tlidb.com/cn/"+Path;
}

public static class Library
{
    public static readonly Book Names=new();
    public static readonly IReadOnlyDictionary<int,Article> Index=Load();
    static Dictionary<int,Article> Load()
    {
        var index=new Dictionary<int,Article>();
        foreach(int id in Book.Codes.Concat(GearNames.Data.Keys).Distinct())
        {
            string kind=Names.Kind(id);
            var gear=GearNames.Data.GetValueOrDefault(id);
            string note=gear.Name!=null?"这是装备基底。成品还需核对物等、前后缀和特殊效果。同一编号的装备不共享成品价格。":
                kind.Contains("技能")?"核对等级、能量与辅助条件。标签一致只能筛选候选，还要在技能界面确认能否连接。":
                kind=="传奇装备"?"相同名称的装备可能有不同数值和特殊效果，查看交易行时逐条比对。":
                kind is "罗盘" or "探针"?"比较投入前后，固定地图、时长与其他消耗，至少各记录三张，核对稳定收益。":
                kind is "灰烬" or "化石" or "燃料"?"可在装备鉴定中按消耗数量试算材料费用。核对游戏打造预览，保留必要的开图预算。":
                "可核对本次拾取、当前库存与赛季参考价。缺少有效报价时只计数量。";
            index[id]=new(id,Names.Name(id),kind,"",note,gear.Url??(kind=="传奇装备"?"Legendary_Gear":kind.Contains("技能")?"Active_Skill":kind is "灰烬" or "化石" or "燃料"?"Craft":""));
        }
        using var reader=new StreamReader(typeof(Library).Assembly.GetManifestResourceStream("Reference.tsv")!);
        while(reader.ReadLine() is {} line)
        {
            var f=line.Split('\t');
            if(f.Length!=4||!int.TryParse(f[0],out int id))continue;
            string kind=id<=-200?"天赋板":id<0?"英雄特性":Names.Kind(id);
            string note=id<=-200?"按主技能标签筛选匹配节点，再检查路径、点数和触发条件。面板未读到节点时请在游戏中核对。":
                id<0?"比较特性需要的技能、资源与触发条件。下方资料页可核对各阶段效果和可用技能。":
                index.GetValueOrDefault(id)?.Text??"请核对游戏内的技能描述。";
            index[id]=new(id,f[1],kind,f[3],note,f[2]);
        }
        void Explain(int id,string text){if(index.TryGetValue(id,out var a))index[id]=a with {Text=text};}
        Explain(-111,"冰冷技能可以为吉玛积攒冰能量。能量蓄满时会释放冰霜脉冲。开荒时先保证主技能持续施放，再比较爆发和清群效率。");
        Explain(7065,"冰冷法术，发射可弹射的冰锥。搭配散射可以增加覆盖，但不要把投射物数量直接当作对单增伤倍数。分别测试清群和精英耗时。");
        Explain(7401,"为匹配的投射物技能增加投射物。连接后观察耗蓝和覆盖，单体收益还取决于主技能的命中规则。");
        Explain(7406,"先对照主技能的直射、抛射标签，在连接槽查看这枚辅助是否可选。仅凭投射物标签不能确定能否连接。可连接时，固定主技能与地图，只换这一枚辅助，对比清群时间和消耗。");
        Explain(7074,"冰冷位移法术。先用它规避危险地面和拉开距离，注意冷却，避免把脱离手段全部用于赶路。");
        Explain(7169,"一段时间内回复生命与魔力。提前留意资源消耗和回复窗口，不要把持续回复当作瞬间回满。");
        Explain(Book.Flame,"焰镜的估值单位。1 个初火源质按 1 火计算，直接拾取不扣交易手续费。");
        void Guide(int id,string title,string type,string tags,string note,string page)=>index[id]=new(id,title,type,tags,note,page);
        Guide(-1,"困兽赛季 · 塔罗斯","赛季玩法","SS14、典狱、囚徒名牌","在异界收集囚徒名牌，进入典狱后安排同稀有度囚犯之间的克制与成长。留意 20 天的限制，优先保证最后能完成镇压，再追求更高稀有度的秘藏。","Tartarus_Season");
        Guide(-2,"追随者与塔罗斯技能","赛季玩法","困兽、追随者","招募追随者后先确定队伍缺口。生存不足就先看防护，清图停顿多再考虑增益或削弱敌人的技能。比较同图死亡次数和耗时。","Follower");
        Guide(-3,"冰结之心 · 冰锥开荒","流派攻略","吉玛、冰冷、投射物、法术","① 冰锥术作主输出，能连接时试用散射。② 用复合药水缓解续航压力，保留寒冰传送脱离。③ 武器先看适用于冰冷法术的词缀，天赋先核对知识之神和元素师。④ 分开记录精英战与清群用时。","Frostbitten_Heart");
        Guide(-4,"投射物 · 清图与单体","流派攻略","投射物、直射、弹射","先用多目标场景测试覆盖，再记录单体耗时。比较两套连接时固定主技能等级、地图和消耗。多投射物能否重复命中要看具体技能说明。","Multiple_Projectiles");
        Guide(-5,"打造前的成本清单","打造","装备、灰烬、化石、词缀","锁定一条必须保留的核心词缀，再检查底材和能出现的目标词缀。按打造界面的每次用量试算，设好停止预算。随机结果不能用材料价格直接推算。","Craft");
        Guide(-6,"生存与抗性排查","流派攻略","抗性、生命、护盾、死亡","先核对角色面板中最低的抗性、有效生命或护盾和持续回复，记录死亡发生的地图。每轮只换一个部位，再对比同图死亡与时薪。","Talent");
        Guide(-7,"召唤 · 输出覆盖","流派攻略","召唤、机械之神、哨卫","先分清增益目标是角色自身、召唤物还是哨卫。按技能标签检查辅助，再测召唤物在精英战的存活和有效攻击时间。","God_of_Machines");
        Guide(-8,"打造与侵蚀","打造","高投入、基底、侵蚀","先为当前装备保留可用替代品。操作前核对界面的结果范围、限制与消耗。没有可靠成功率和成品价时，不计算预期利润。","Corrosion");
        Guide(-9,"地图投入怎么比","流派攻略","搬砖、罗盘、探针、收益","同一地图做低投入与高投入两组，各至少三张。对比中位净火、死亡、图内时薪与含整理时薪。去掉最高单图后仍占优，再扩大样本。","Netherrealm");
        return index;
    }
    public static string Evidence(int id)=>Index.TryGetValue(id,out var a)?$"{a.Name} [{a.Kind} · {a.Tags}] {a.Text} {a.Source}":"";
}
public partial class MainWindow
{
    int wikiId,wikiPage,wikiType;
    string wikiQuery="";
    void WikiCategory(int type){wikiType=type;wikiId=wikiPage=0;wikiQuery="";Page(7);}
    void Wiki()
    {
        var search=Input(wikiQuery);
        var rows=V();var side=V();
        var selectedGear=data.Gear.Values.FirstOrDefault(x=>x.Base==wikiId);
        var types=new[]{"全部","技能","英雄与天赋","装备","材料","流派攻略","打造","赛季"};
        var count=T("",13,Muted);
        var nav=Switches(types.Select((s,i)=>(i,s)),wikiType,WikiCategory);
        var mine=data.Role.Skills.Values.Concat(data.Gear.Values.Select(x=>x.Base)).ToHashSet();
        if(data.Role.Trait==5001)mine.Add(-111);
        int Group(Article a)=>a.Kind switch{
            "英雄特性" or "天赋板"=>2,"流派攻略"=>5,"打造"=>6,"赛季玩法"=>7,
            _=>a.Kind.Contains("技能")?1:a.Kind=="传奇装备"||Book.BaseItem(a.Id)?3:4};
        void ShowInfo(Article a)
        {
            wikiId=a.Id;side.Children.Clear();
            side.Put(Header(a.Name,Badge(a.Kind,true)),T(a.Tags+(a.Id>0?"    #"+a.Id:""),13,Orange).Gap(top:8),Divider(),WrapText(a.Text,White));
            if(a.Id>0)
            {
                long held=data.Stock.Where(x=>x.Id==a.Id).Sum(x=>x.Quantity);
                var price=book.Price(a.Id);
                side.Put(Divider(),T($"背包及储物  {held}    ·    本次获得  {report.Loot.FirstOrDefault(x=>x.Id==a.Id)?.Count??0}",13,Muted),
                    T(price!=null?$"有效单价    {Num(price)} 火":"没有通用有效报价",14,price==null?Muted:Mint).Gap(top:8));
                if(mine.Contains(a.Id))side.Put(T("当前已穿戴或已连接",13,Mint).Gap(top:8));
                if(!Book.BaseItem(a.Id)&&a.Id!=Book.Flame)side.Put(Btn("查看交易行情",()=>ViewQuote(a.Id)).Gap(top:10));
            }
            if(a.Kind=="主动技能")
            {
                var tags=a.Tags.Split('、');
                var aux=Library.Index.Values.Where(x=>x.Kind=="辅助技能"&&x.Tags.Split('、').Intersect(tags).Any(t=>t!="")).OrderByDescending(x=>mine.Contains(x.Id)).Take(4);
                side.Put(Divider(),T("相关辅助   ·   需核对连接条件",13,Muted));
                foreach(var link in aux)side.Put(Btn(link.Name+(mine.Contains(link.Id)?"    已装配":""),()=>LookUp(link.Id),false,"",true));
            }
            side.Put(Divider(),Btn("结合我的角色问教练",()=>AskAbout($"请结合百科「{a.Name}」和当前角色给出具体用法、前提条件与一个验证方法。",a.Id),true),
                Btn(a.Path==""?"资料索引  ↗":"查阅编年史  ↗",()=>OpenSource(a.Source),false,"",true).Gap(top:9),
                T("参考火炬编年史 SS14。流派建议由焰镜整理，具体数值请以游戏当前版本为准。",12,Muted).Gap(top:6));
        }
        void Render()
        {
            rows.Children.Clear();
            var q=wikiQuery.Trim();
            var list=Library.Index.Values.Where(a=>(wikiType==0||Group(a)==wikiType)&&
                (q==""||a.Id>0&&a.Id.ToString().Contains(q)||$"{a.Name} {a.Kind} {a.Tags}".Contains(q,StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(a=>a.Id.ToString()==q).ThenByDescending(a=>a.Name==q)
                .ThenByDescending(a=>mine.Contains(a.Id)).ThenByDescending(a=>a.Id<0&&a.Id>-100).ThenBy(a=>Math.Abs(a.Id)).ToArray();
            const int take=10;
            int max=Math.Max(1,(list.Length+take-1)/take);
            wikiPage=Math.Clamp(wikiPage,0,max-1);
            var page=list.Skip(wikiPage*take).Take(take).ToArray();
            var selected=page.FirstOrDefault(a=>a.Id==wikiId)??page.FirstOrDefault();
            count.Text=$"{list.Length:N0} 条    {wikiPage+1}/{max}";
            if(selected!=null)ShowInfo(selected);
            else if(wikiId>0&&selectedGear?.Base==wikiId)
            {
                side.Children.Clear();
                side.Put(Title($"装备 #{wikiId}"),Divider(),WrapText($"已穿戴在{GearNames.Slot(selectedGear.Slot)}。尚无可靠中文名称，保留原编号。可粘贴游戏中的物品截图，结合流派分析。"),
                    Btn("去教练页",()=>AskAbout($"我会附上基底 #{wikiId} 的装备截图，请识别关键词缀并判断是否需要更换。"),true).Gap(top:12));
            }
            else {wikiId=0;side.Children.Clear();side.Put(WrapText("暂未收录该条目。请换一个关键词，或按物品编号搜索。"));}
            foreach(var a in page)rows.Put(LineButton(Table([1.7,1],[a.Name,mine.Contains(a.Id)?"当前角色":a.Kind],false,mine.Contains(a.Id)?Mint:Muted,false),()=>{wikiId=a.Id;Render();},a==selected));
            var prev=Btn("上一页",()=>{wikiPage--;Render();});var next=Btn("下一页",()=>{wikiPage++;Render();});
            prev.IsEnabled=wikiPage>0;next.IsEnabled=wikiPage<max-1;
            rows.Put(Row(prev,next.Gap(9)).Gap(top:10));
        }
        search.TextChanged+=(_,_)=>{wikiQuery=search.Text;wikiPage=wikiId=0;Render();};
        Body.Put(nav.Gap(bottom:9),Cols([1.15,1],Panel(V(Header("名称、标签、编号",count),search.Gap(top:12,bottom:8),rows)).Gap(right:14),Panel(side)));
        Render();
    }
    void OpenSource(string url)
    {
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.Host!="tlidb.com")return;
        try{Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});}
        catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){Tell("未能打开资料页。"+uri.AbsoluteUri);}
    }
}
