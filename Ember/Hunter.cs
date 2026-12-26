using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Ember.Report;
using static Ember.UI;
namespace Ember;
public partial class MainWindow
{
    readonly Dictionary<int,int> materials=[];
    string statFilter="";
    bool pastStats;
    int craftMaterial=200003;
    static readonly int[] CraftItems=[200003,200028,200029,200030,200021,300005,300006,100200,100300];
    void AskAbout(string prompt,int article=0)
    {
        question=prompt;questionArticle=article;reply=lastUsage="";image=null;Page(4);
    }
    static Border Tile(string label,string value,string color=White,double size=20)
        =>Panel(V(T(label,12,Muted),T(value,size,color,true,true).Gap(top:5)),15,"#20283B");
    static Button LineButton(UIElement view,Action click,bool selected=false)
    {
        var b=Btn("",click,false,"",true);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new(7,3,7,3);b.Content=view;
        if(selected)b.Background=ColorOf("#303B57");
        return b;
    }
    void LookUp(int id)
    {
        ShowInfoCard(id);
    }
    void MyHero()
    {
        var c=data.Role;
        var banner=Panel(V(Row(Badge(c.Level>0?"Lv. "+c.Level:"等级待同步",true),
            T(data.Season>0?"赛季 "+data.Season:sample?"演练角色":"赛季待同步",13,Muted).Gap(12)),
            T(c.Title,25,White,true).Gap(top:9),T(GrowthHeading(),15,Orange,true).Gap(top:6),
            Row(Btn("天赋助手",()=>OpenGrowth(false),true),Btn("技能加点助手",()=>OpenGrowth(true)).Gap(10),Btn("开荒建议",()=>Page(4)).Gap(10),Btn("装备鉴定",()=>Page(3)).Gap(10),Btn("流派与预算",()=>Page(5)).Gap(10)).Gap(top:14)),22);
        banner.Background=new ImageBrush(Art("rift.png")){Stretch=Stretch.Fill};
        Body.Put(banner);
        AddPointBanner(false);
        var equip=V(Header("当前穿戴",Badge(data.Gear.Count+" 个槽位",true)),Divider());
        if(data.Gear.Count==0)equip.Put(WrapText("等待登录或穿戴记录。打开背包，在游戏里正常查看装备即可。"));
        foreach(var p in data.Gear.Values.OrderBy(x=>x.Slot))
        {
            int id=p.Base;
            string name=p.Unique>0?book.Name(p.Unique):book.Name(id);
            equip.Put(LineButton(Table([.87,1.6,1],[GearNames.Slot(p.Slot),name,p.Level>0?$"物等 {p.Level}":"#"+id],false,Muted,false),
                ()=>ShowInfoCard(p.Unique>0?p.Unique:id,p)));
            if(p.Mods.Count>0)
                equip.Put(WrapText(string.Join("   ",p.Mods.Take(16).Select(x=>ModLabel(x.Key)+" "+x.Value))).Gap(9,4,0,8));
        }
        if(data.Gear.Count>0)equip.Put(Divider(),T("点击装备查看基底属性、物等和已读到的词缀。",12,Muted));
        var skills=V(Header("技能连接",Badge(c.Skills.Count+" 个当前记录")),Divider());
        var included=new HashSet<int>();
        foreach(var slot in c.Layout())
        {
            int id=slot.Id;included.Add(id);
            var group=V(Cols([1,0],T(book.Name(id),16,White,true),
                T("槽 "+slot.Slot+(c.SkillLevels.TryGetValue(id,out var lv)?"   Lv."+lv:""),12,Muted)));
            foreach(int link in slot.Links)
            {
                included.Add(link);
                group.Put(Row(Glyph("\uE71B",13,Mint),T(book.Name(link),14,Mint).Gap(9)).Gap(top:8));
            }
            if(slot.Links.Length==0)group.Put(T("未读到辅助连接",12,Muted).Gap(top:6));
            skills.Put(LineButton(group,()=>LookUp(id)).Gap(bottom:7));
        }
        foreach(var (slot,id) in c.Skills.Where(x=>!included.Contains(x.Value)))
            skills.Put(LineButton(T($"槽 {slot}    {book.Name(id)}",14,Muted),()=>LookUp(id)));
        if(c.EarlierSlots.Count>0)
        {
            skills.Put(T("同角色上次技能栏 · 待核对",14,Orange,true).Gap(top:8),
                WrapText(string.Join("  ·  ",c.EarlierSlots.OrderBy(p=>p.Key).Select(p=>book.Name(p.Value)))).Gap(top:4));
        }
        if(c.Leveled.Count>0)skills.Put(T("本次技能升级",14,Mint,true).Gap(top:8),
            WrapText(string.Join("  ·  ",c.Leveled.Select(id=>book.Name(id)+" "+GrowthPlan.Level(c,id)))).Gap(top:4));
        if(Growth() is {MissingLogin:true} plan)skills.Put(WrapText(plan.SyncHint).Gap(top:8));
        else if(c.Skills.Count+c.EarlierSlots.Count+c.Leveled.Count==0)skills.Put(WrapText("本次还没有技能栏记录。正常升级或更换技能后会自动更新。"));
        skills.Put(Divider(),Header("英雄特性与天赋",Btn("查百科",()=>WikiCategory(2),false,"",true)));
        if(c.Trait==5001)skills.Put(WrapText("冰结之心利用冰冷技能积攒冰能量，满能量触发冰霜脉冲。",White).Gap(top:8));
        if(c.Careers.Count>0)skills.Put(WrapText("天赋板    "+string.Join("  ·  ",c.Careers.Values.Select(TalentNode.BoardName))).Gap(top:8));
        skills.Put(WrapText(c.Talents.Count>0?string.Join("   ",c.Talents.Select(x=>TalentNode.Describe(x.Key,x.Value))):
            "没有读到已分配节点。可在教练页粘贴天赋截图补充。").Gap(top:8));
        Body.Put(Cols([1.1,1],Panel(equip).Gap(right:14),Panel(skills)).Gap(top:14));
        var tip=Guidance.For(data,report,prefs.Budget).First();
        Body.Put(Panel(V(Header("下一步   /   "+tip.Title,Btn("完整诊断",()=>Page(4),false,"",true)),WrapText(tip.Text,White).Gap(top:4))).Gap(top:14));
        StatTable();
    }
    void StatTable()
    {
        var source=pastStats&&data.PreviousStats!=null?data.PreviousStats:data.Stats;
        var search=Input(statFilter);
        var result=V();
        var count=T("",13,Muted);
        var card=V(Header(pastStats?"上次面板  ·  仅供核对":"角色属性",data.PreviousStats==null?
            T("B → 信息 → 伤害 / 生存 / 其他",13,Muted):
            Btn(pastStats?"返回本次属性":"查看上次面板",()=>{pastStats=!pastStats;Draw();},false,"",true)));
        if(pastStats)card.Put(WrapText($"读取于 {source.Last.ToLocalTime():MM-dd HH:mm}，可能来自其他角色。上次面板不会用于当前诊断或发送给 AI。",Orange));
        void Fill()
        {
            result.Children.Clear();
            var q=statFilter.Trim();
            var rows=source.Ordered.Where(s=>s.Name.Contains(q,StringComparison.OrdinalIgnoreCase)||s.Id.ToString().Contains(q)).ToArray();
            count.Text=$"按名称或编号查找     {rows.Length} / {source.Count}";
            foreach(var stat in rows)
            {
                var row=Table([1.65,.72,1.25,1],[stat.Name,"#"+stat.Id,stat.Value,stat.When==default?"—":stat.When.ToLocalTime().ToString("HH:mm:ss")],false,Muted);
                row.ToolTip=$"{stat.First}   {stat.Second}";
                result.Put(row);
            }
            if(rows.Length==0)result.Put(T(source.Count>0?"没有匹配项":"按 B 打开背包，点「信息」，依次查看伤害、生存和其他分页。",14,Muted));
        }
        search.TextChanged+=(_,_)=>{statFilter=search.Text;Fill();};
        Fill();refreshStats=Fill;
        card.Put(Cols([1,1],count,search).Gap(top:10,bottom:10),
            new ScrollViewer{Content=result,MaxHeight=350,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        Body.Put(Panel(card).Gap(top:14));
    }
    void AnalysisCard()
    {
        var c=data.Role;
        var auto=V(Header("游戏内换装预览",Badge(c.Inspections+" 次对比",c.Last!=null)),Divider());
        if(c.CurrentTrial is {} t)
        {
            auto.Put(Cols([1,0],T(book.Name(t.Id),21,White,true),Badge(t.Decision,t.Upgrade)),
                T($"基底 #{t.Id}   ·   {(t.Gold>0?"金色编号 #"+t.Gold:"品质未确认")}   ·   {t.At.ToLocalTime():MM-dd HH:mm:ss}",12,Muted).Gap(top:6));
            void Pair(string name,decimal old,decimal next)
            {
                auto.Put(Cols([1,1.3],V(T(name,12,Muted),T($"{Num(old)}  →  {Num(next)}",16,White,true,true).Gap(top:5)),
                    T(Trial.Delta(next-old,old),15,next<old?Red:next>old?Mint:Muted,true,true)).Gap(top:13));
            }
            Pair("DPS",t.Attack,t.NextAttack);Pair("防御评分",t.Defense,t.NextDefense);
            auto.Put(Divider(),WrapText(t.Guidance(report.Deaths),White),WrapText(Guidance.Value(data,t)).Gap(top:8),
                Row(Btn("结合流派鉴定",()=>AskAbout("分析最新装备对比，先判断换装，再结合已知词缀和预算判断保留、出售或分解。缺少品级或价格请明确说明。"),true),
                Btn("查看基底",()=>LookUp(t.Id)).Gap(9)).Gap(top:14));
        }
        else auto.Put(WrapText("在游戏背包里查看装备。游戏写出同一件装备的 DPS 和防御对比后，这里会自动显示试穿建议。"),Btn("查看当前穿戴",()=>Page(6)).Gap(top:14));
        var recent=V(Header("最近比较",Badge("相同结果合并")),Divider());
        foreach(var r in c.Recent.Take(7))
            recent.Put(LineButton(Table([1.28,.83,.83,1.15],[book.Name(r.Id),r.Offense.ToString("+0.##;-0.##;0"),r.Survival.ToString("+0.##;-0.##;0"),r.Decision],
                false,r.Upgrade?Mint:Muted,false),()=>ShowText($"{book.Name(r.Id)}    {r.At.ToLocalTime():MM-dd HH:mm:ss}\n{r.Summary}\n{r.Guidance(report.Deaths)}\n{Guidance.Value(data,r)}")));
        recent.Put(WrapText("依次为装备、DPS 变化、防御变化与建议。面板未覆盖技能机制、条件词缀与实际战斗表现。").Gap(top:10));
        Body.Put(Cols([1.16,1],Panel(auto).Gap(right:14),Panel(recent)));
    }
    void CraftPlan()
    {
        int[] ids=CraftItems;
        var tabs=new WrapPanel();
        var rows=V();
        var qty=Input(materials.GetValueOrDefault(craftMaterial,1).ToString());
        var note=T("",14,White);
        void Refresh()
        {
            tabs.Children.Clear();rows.Children.Clear();
            foreach(int id in ids)
            {
                var btn=Btn(book.Name(id),()=>{craftMaterial=id;qty.Text=materials.GetValueOrDefault(id,1).ToString();Refresh();},id==craftMaterial);
                btn.Padding=new(9,6,9,6);btn.FontSize=13;
                tabs.Put(btn.Gap(right:6,bottom:6));
            }
            foreach(var (id,num) in materials)
                rows.Put(Cols([1,0],Table([1,1,1],[book.Name(id),"× "+num,Num(book.Price(id)*num)+" 火"]),
                    Btn("移除",()=>{materials.Remove(id);Refresh();},false,"",true)));
            note.Text=Guidance.Craft(materials,book,prefs.Budget,data.Role.CurrentTrial);
        }
        Refresh();
        Body.Put(Panel(V(Header("打造试算",Badge("自动取价",true)),tabs.Gap(top:12),
            Cols([1,0],qty,Btn("添加或更新数量",()=>{
                if(!int.TryParse(qty.Text,out int n)||n is <1 or >100000){Tell("请输入 1 到 100000 的材料数量。");return;}
                materials[craftMaterial]=n;Refresh();}).Gap(9)).Gap(top:5),rows.Gap(top:8),Divider(),note)).Gap(top:14));
    }
}
