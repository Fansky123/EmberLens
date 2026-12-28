using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static Ember.Report;
using static Ember.UI;

namespace Ember;

public record FactSheet(string Path,string Section,string Level,string[] Lines)
{
    public string Keywords {get;}=string.Join(" ",Lines);
    public static readonly IReadOnlyDictionary<int,FactSheet> All=Read();
    static Dictionary<int,FactSheet> Read()
    {
        var result=new Dictionary<int,FactSheet>();
        using var reader=new StreamReader(typeof(FactSheet).Assembly.GetManifestResourceStream("Facts.tsv")!);
        while(reader.ReadLine() is {} row)
        {
            var cells=row.Split('\t');
            if(cells.Length<5||!int.TryParse(cells[0],out int id))continue;
            result.Add(id,new(cells[1],cells[2],cells[3],cells[4..]));
        }
        return result;
    }
}

public partial class MainWindow
{
    static string ModLabel(string key)
    {
        var parts=key.Split('.');
        if(parts.Length<3)return key;
        var category=parts[0] switch{
            "Prefix"=>"前缀","Suffix"=>"后缀","BaseAttrAffix"=>"基础属性","FixedBaseAffix"=>"固定基底",
            "ChipAffix"=>"芯片词缀","EnchantAffixs"=>"附魔","extAffix"=>"附加词缀","BaseAffix"=>"基底词缀",_=>parts[0]};
        return category+" "+parts[1]+(parts[^1]=="Id"?" 编号":" 参数 "+parts[^1]);
    }
    IInputElement? beforeInfo;
    void HideInfo()
    {
        if(QuickInfo.Visibility!=Visibility.Visible)return;
        QuickInfo.Visibility=Visibility.Collapsed;
        InfoBody.Children.Clear();
        Scroll.IsEnabled=true;
        if(beforeInfo is UIElement {IsVisible:true} prev)prev.Focus();
        beforeInfo=null;
    }
    void CloseQuick(object sender,RoutedEventArgs e)=>HideInfo();
    void QuickKey(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape){e.Handled=true;HideInfo();}
    }
    void QuickOutside(object sender,MouseButtonEventArgs e)
    {
        if(e.OriginalSource==QuickInfo)HideInfo();
    }
    void ShowInfoCard(int id,Piece? piece=null)
    {
        if(QuickInfo.Visibility!=Visibility.Visible)beforeInfo=Keyboard.FocusedElement;
        var a=Library.Index.GetValueOrDefault(id)??new Article(id,book.Name(id),book.Kind(id),"","","");
        InfoLabel.Text=piece!=null?"当前穿戴  /  "+GearNames.Slot(piece.Slot):sections[tab]+"  /  详情";
        InfoBody.Children.Clear();
        FillArticle(InfoBody,a,piece);
        if(tab!=7&&Library.Index.ContainsKey(id))
            InfoBody.Put(Btn("在游戏百科中查看",()=>GoToArticle(id),false,"",true).Gap(top:8));
        Scroll.IsEnabled=false;
        QuickInfo.Visibility=Visibility.Visible;
        InfoScroll.ScrollToTop();
        CloseInfo.Focus();
    }
    void GoToArticle(int id)
    {
        wikiQuery=id.ToString();wikiId=id;wikiPage=0;wikiType=0;Page(7);
    }
    void FillArticle(StackPanel side,Article a,Piece? piece=null)
    {
        int id=a.Id;
        var fact=FactSheet.All.GetValueOrDefault(id);
        var kind=a.Kind;
        bool isBase=Book.BaseItem(id);
        bool isSkill=kind.Contains("技能");
        var worn=data.Gear.Values.Where(p=>p.Base==id||p.Unique==id&&id>0).OrderBy(p=>p.Slot).ToList();
        if(piece!=null)worn=[piece];
        side.Put(Header(a.Name,Badge(kind,true)));
        var meta=new List<string>();
        if(fact?.Level is {Length:>0} level)meta.Add("需求等级 "+level);
        if(id>0)meta.Add("#"+id);
        if(meta.Count>0)side.Put(T(string.Join("    ·    ",meta),13,Muted).Gap(top:7));
        if(a.Tags!=""&&a.Tags!=kind)side.Put(WrapText(a.Tags,Orange).Gap(top:5));
        if(fact!=null)
        {
            var stats=V(T(fact.Section+"    ·    SS14 参考",12,Muted,true));
            foreach(var line in fact.Lines)
                stats.Put((isBase?T(line,18,Mint,true):WrapText(line,White)).Gap(top:7));
            side.Put(Panel(stats,15,"#111827").Gap(top:13));
        }
        if(id<=-200)
        {
            var nodes=TalentNode.All.Values.Where(n=>n.Board==id).OrderBy(n=>n.Gate).ToArray();
            if(nodes.Length>0)
            {
                side.Put(Divider(),T($"天赋路径    ·    {nodes.Length} 个节点",14,White,true));
                foreach(var group in nodes.GroupBy(n=>n.Gate))
                    side.Put(WrapText($"{group.Key} 点    "+string.Join("、",group.Select(n=>n.Effect).Distinct().Take(5))).Gap(top:5));
            }
        }
        foreach(var p in worn)
        {
            side.Put(Divider(),Header(GearNames.Slot(p.Slot)+(data.Offline?"  ·  上次穿戴":"  ·  当前穿戴"),Badge(p.Level>0?"物等 "+p.Level:"物等未读取",p.Level>0)));
            if(p.Base!=id&&p.Base>0)
            {
                side.Put(T("基底    "+book.Name(p.Base),14,Mint).Gap(top:7));
                if(FactSheet.All.TryGetValue(p.Base,out var b))side.Put(WrapText(b.Keywords).Gap(top:4));
            }
            if(p.Unique>0&&p.Unique!=id)side.Put(T("传奇    "+book.Name(p.Unique),14,Orange).Gap(top:7));
            if(p.Mods.Count==0)side.Put(WrapText("本次日志未记录随机词缀。").Gap(top:7));
            else
            {
                var raw=V();
                foreach(var pair in p.Mods)raw.Put(WrapText(ModLabel(pair.Key)+"    "+pair.Value,White).Gap(top:5));
                raw.Visibility=Visibility.Collapsed;
                Button show=Btn("查看词条原始编号",()=>{},false,"",true);
                show.Click+=(_,_)=>{
                    bool open=raw.Visibility!=Visibility.Visible;
                    raw.Visibility=open?Visibility.Visible:Visibility.Collapsed;
                    show.Content=open?"收起原始编号":"查看词条原始编号";
                };
                side.Put(WrapText("日志记录了词条编号和参数。随机词条的实际效果请在游戏背包里查看。").Gap(top:7),show.Gap(top:5),raw);
            }
        }
        if(isSkill)
        {
            var c=data.Role;
            var links=c.Layout().Where(s=>s.Id==id||s.Links.Contains(id)).ToList();
            if(c.SkillLevels.TryGetValue(id,out var lv))side.Put(T("已记录等级    Lv."+lv,14,Mint).Gap(top:10));
            if(links.Count>0)side.Put(Divider(),T("当前技能连接",14,White,true));
            foreach(var s in links)
            {
                side.Put(WrapText("槽 "+s.Slot+"    "+book.Name(s.Id),Mint).Gap(top:5));
                foreach(int link in s.Links)
                    side.Put(Btn("↳   "+book.Name(link),()=>LookUp(link),false,"",true));
            }
        }
        if(id>0&&!isSkill)
        {
            long held=data.Stock.Where(x=>x.Id==id).Sum(x=>x.Quantity);
            var count=report.Loot.FirstOrDefault(x=>x.Id==id)?.Count??0;
            var price=book.Price(id);
            if(!isBase||held>0||count>0)
                side.Put(Divider(),T($"背包及储物  {held}    ·    本次获得  {count}",13,Muted));
            var maps=report.Maps.Where(m=>m.Gains.GetValueOrDefault(id)>0)
                .GroupBy(m=>m.Map).Select(g=>new {Name=g.Key,Count=g.Sum(m=>m.Gains[id]),Runs=g.Count()})
                .OrderByDescending(x=>x.Count).Take(3).ToArray();
            if(maps.Length>0)
            {
                side.Put(T("本次拾取地点",13,White,true).Gap(top:12));
                foreach(var m in maps)
                    side.Put(Cols([1,0],T(m.Name,13,Muted),T($"{m.Runs} 张图    × {m.Count}",13,Mint)).Gap(top:5));
            }
            if(!isBase&&!book.EquipmentIds.Contains(id))
            {
                if(price!=null)side.Put(WrapText($"单价  {Num(price)} 火    ·    持有估值  {Num(price*held)} 火",Mint).Gap(top:6));
                else side.Put(T("本赛季暂无有效报价",13,Muted).Gap(top:6));
                if(id!=Book.Flame)side.Put(Btn("查看交易行情",()=>ViewQuote(id)).Gap(top:9));
                if(CraftItems.Contains(id))side.Put(Btn("计算打造成本",()=>{craftMaterial=id;OpenEquipment(2);}).Gap(top:7));
            }
        }
        if(a.Text!=""&&(fact==null||id is 7065 or 7401 or 7406 or 7074 or 7169))
            side.Put(Divider(),WrapText(a.Text));
        if(fact==null&&a.Text=="")side.Put(WrapText("暂未收录此编号的基础资料，以上为实际记录。").Gap(top:9));
        if(isBase&&fact!=null)
        {
            var peers=GearNames.Data.Where(x=>x.Key!=id&&x.Value.Type==a.Kind&&FactSheet.All.ContainsKey(x.Key))
                .OrderByDescending(x=>data.Gear.Values.Any(p=>p.Base==x.Key))
                .ThenBy(x=>Math.Abs(x.Key-id)).Take(3).ToList();
            if(peers.Count>0)side.Put(Divider(),T("同部位基底对比",14,White,true));
            foreach(var (key,item) in peers)
                side.Put(LineButton(Cols([1,1.45],V(T(item.Name,13,White),T("需求等级 "+FactSheet.All[key].Level,12,Muted)),T(FactSheet.All[key].Keywords,13,Mint)),()=>LookUp(key)).Describe("查看"+item.Name+"的基础属性").Gap(top:4));
        }
        if(kind=="主动技能")
        {
            var tags=a.Tags.Split('、');
            var aux=Library.Index.Values.Where(x=>x.Kind=="辅助技能"&&x.Tags.Split('、').Intersect(tags).Any(t=>t!=""))
              .OrderByDescending(x=>data.Role.Skills.ContainsValue(x.Id)).Take(3).ToArray();
            if(aux.Length>0)side.Put(Divider(),T("标签相关辅助   ·   需核对连接条件",13,Muted));
            foreach(var link in aux)side.Put(Btn(link.Name,()=>LookUp(link.Id),false,"",true));
        }
        side.Put(Divider(),Btn("带到 AI 教练提问",()=>AskAbout($"请结合百科「{a.Name}」和当前角色给出具体用法、前提条件与一个验证方法。",a.Id),true));
        if(a.Path!="")side.Put(Btn("查阅编年史  ↗",()=>OpenSource(a.Source),false,"",true).Gap(top:7));
        if(fact!=null)side.Put(T("火炬编年史 SS14 参考数据，实际数值以游戏内为准。",12,Muted).Gap(top:5));
    }
}
