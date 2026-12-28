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
        if(chatDraft!=null)
        {
            chatDraft.Focus();chatDraft.CaretIndex=question.Length;
            chatDraft.BringIntoView();
        }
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
        var links=Row();
        if(data.Offline||data.Logging==false||!c.Points.Any)
            links.Put(Btn("查看天赋加点",()=>OpenGrowth(false)).Gap(right:9),Btn("查看技能升级",()=>OpenGrowth(true)).Gap(right:9));
        links.Put(Btn("对比装备",()=>OpenEquipment(0)),Btn("设置流派与预算",()=>OpenSettings(2)).Gap(9));
        var banner=Panel(V(Row(Badge(c.Level>0?"Lv. "+c.Level:"等级待同步",true),
            T(data.Season>0?"赛季 "+data.Season:sample?"演练角色":"赛季待同步",13,Muted).Gap(12)),
            T(c.Title,25,White,true).Gap(top:9),T(GrowthHeading(),15,Orange,true).Gap(top:6),
            links.Gap(top:14)),22);
        banner.Background=new ImageBrush(Art("rift.png")){Stretch=Stretch.Fill};
        Body.Put(banner);
        if(OnlineReady)Body.Put(CoachSummary(false).Gap(top:12));
        AddPointBanner(false);
        var equip=V(Header(data.Offline?"上次穿戴":"当前穿戴",Badge("已读取 "+data.Gear.Count+" 件",data.Gear.Count>0)));
        if(data.Gear.Count>0)equip.Put(T("点一件装备查看基础属性、物品等级和词条。",13,Muted).Gap(top:7));
        equip.Put(Divider());
        if(data.Gear.Count==0)equip.Put(WrapText("等待登录或穿戴记录。打开背包，在游戏里正常查看装备即可。"));
        foreach(var p in data.Gear.Values.OrderBy(x=>x.Slot))
        {
            int id=p.Base;
            string name=p.Unique>0?book.Name(p.Unique):book.Name(id);
            equip.Put(LineButton(Table([.87,1.6,1],[GearNames.Slot(p.Slot),name,p.Level>0?$"物等 {p.Level}  ›":"#"+id+"  ›"],false,Muted,false),
                ()=>ShowInfoCard(p.Unique>0?p.Unique:id,p)).Describe("查看"+name+"的装备详情","在这里查看基础属性和已读取的词条。"));
        }
        var skills=V(Header("技能连接",Badge("已读取 "+c.Skills.Count+" 个技能")),Divider());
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
            skills.Put(LineButton(group,()=>LookUp(id)).Describe("查看"+book.Name(id)+"的技能详情","查看技能说明和当前连接。").Gap(bottom:7));
        }
        foreach(var (slot,id) in c.Skills.Where(x=>!included.Contains(x.Value)))
            skills.Put(LineButton(T($"槽 {slot}    {book.Name(id)}",14,Muted),()=>LookUp(id)).Describe("查看"+book.Name(id)+"的技能详情"));
        if(c.EarlierSlots.Count>0)
        {
            skills.Put(T("同角色上次技能栏 · 待核对",14,Orange,true).Gap(top:8),
                WrapText(string.Join("  ·  ",c.EarlierSlots.OrderBy(p=>p.Key).Select(p=>book.Name(p.Value)))).Gap(top:4));
        }
        if(c.Leveled.Count>0)skills.Put(T("本次技能升级",14,Mint,true).Gap(top:8),
            WrapText(string.Join("  ·  ",c.Leveled.Select(id=>book.Name(id)+" "+GrowthPlan.Level(c,id)))).Gap(top:4));
        if(Growth() is {MissingLogin:true} plan)skills.Put(WrapText(plan.SyncHint).Gap(top:8));
        else if(c.Skills.Count+c.EarlierSlots.Count+c.Leveled.Count==0)skills.Put(WrapText("本次还没有技能栏记录。正常升级或更换技能后会自动更新。"));
        skills.Put(Divider(),Header("英雄特性与天赋",Btn("查看英雄与天赋百科",()=>WikiCategory(2),false,"",true)));
        if(c.Trait==5001)skills.Put(WrapText("冰结之心利用冰冷技能积攒冰能量，满能量触发冰霜脉冲。",White).Gap(top:8));
        if(c.Careers.Count>0)skills.Put(WrapText("天赋板    "+string.Join("  ·  ",c.Careers.Values.Select(TalentNode.BoardName))).Gap(top:8));
        skills.Put(WrapText(c.Talents.Count>0?string.Join("   ",c.Talents.Select(x=>TalentNode.Describe(x.Key,x.Value))):
            "还没读到已点的天赋。正常加点后，这里会同步新记录。").Gap(top:8));
        Body.Put(Cols([1.1,1],Panel(equip).Gap(right:14),Panel(skills)).Gap(top:10));
        if(!OnlineReady)
        {
            var tip=Guidance.For(data,report,prefs.Budget).First();
            Body.Put(Panel(V(Header("角色分析   ·   "+tip.Title,Btn("打开 AI 教练",()=>Page(4),false,"",true)),WrapText(tip.Text,White).Gap(top:4))).Gap(top:14));
        }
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
        card.Put(Cols([1,1],count,SearchBox(search,"属性搜索","例如，最大生命、冰冷抗性")).Gap(top:10,bottom:10),
            new ScrollViewer{Content=result,MaxHeight=350,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        Body.Put(Panel(card).Gap(top:14));
    }
    void AnalysisCard()
    {
        var c=data.Role;
        var auto=V(Header("游戏内换装预览",Badge(c.Inspections+" 次对比",c.Last!=null)),Divider());
        if(c.CurrentTrial is {} t)
        {
            auto.Put(Cols([1,0],T(book.Name(t.Id),21,White,true),Badge(OnlineReady?"面板变化":t.Decision,t.Upgrade)),
                T($"基底 #{t.Id}   ·   {(t.Gold>0?"金色编号 #"+t.Gold:"品质未确认")}   ·   {t.At.ToLocalTime():MM-dd HH:mm:ss}",12,Muted).Gap(top:6));
            void Pair(string name,decimal old,decimal next)
            {
                auto.Put(Cols([1,1.3],V(T(name,12,Muted),T($"{Num(old)}  →  {Num(next)}",16,White,true,true).Gap(top:5)),
                    T(Trial.Delta(next-old,old),15,next<old?Red:next>old?Mint:Muted,true,true)).Gap(top:13));
            }
            Pair("每秒伤害（DPS）",t.Attack,t.NextAttack);Pair("防御评分",t.Defense,t.NextDefense);
            auto.Put(Divider(),WrapText(OnlineReady?"跟随上方的带练步骤换装。这里记录的是刚才查看的装备。":t.Guidance(report.Deaths),White),WrapText(Guidance.Value(data,t)).Gap(top:8),
                Row(Btn("带到 AI 教练提问",()=>AskAbout("分析最新装备对比，先判断换装，再结合已知词缀和预算判断保留、出售或分解。缺少品级或价格请明确说明。"),true),
                Btn("查看基础属性",()=>LookUp(t.Id)).Gap(9)).Gap(top:14));
        }
        else auto.Put(WrapText("在游戏背包里查看装备。游戏写出同一件装备的 DPS 和防御对比后，这里会自动显示面板变化。"),Btn("查看当前穿戴",()=>Page(6)).Gap(top:14));
        if(!c.Recent.Any()){Body.Put(Panel(auto));return;}
        var recent=V(Header("最近对比",Badge("相同结果合并")),Divider(),
            Table([1.28,.83,.83,1.15],["装备","伤害变化","防御变化",OnlineReady?"时间":"建议"],true));
        foreach(var r in c.Recent.Take(7))
            recent.Put(LineButton(Table([1.28,.83,.83,1.15],[book.Name(r.Id),r.Offense.ToString("+0.##;-0.##;0"),r.Survival.ToString("+0.##;-0.##;0"),OnlineReady?r.At.ToLocalTime().ToString("HH:mm:ss"):r.Decision],
                false,r.Upgrade?Mint:Muted,false),()=>ShowText($"{book.Name(r.Id)}    {r.At.ToLocalTime():MM-dd HH:mm:ss}\n{r.Summary}\n{(OnlineReady?"换装按带练顺序执行。":r.Guidance(report.Deaths))}\n{Guidance.Value(data,r)}")).Describe("查看"+book.Name(r.Id)+"的对比记录","查看这次对比的面板变化和估价。"));
        recent.Put(WrapText("点击一条记录查看详情。面板变化不包含部分条件词条和实战效果。").Gap(top:10));
        Body.Put(Cols([1.16,1],Panel(auto).Gap(right:14),Panel(recent)));
    }
    void CraftPlan()
    {
        int[] ids=CraftItems;
        var tabs=new WrapPanel();
        var rows=V();
        var qty=Input(materials.GetValueOrDefault(craftMaterial,1).ToString());
        var note=T("",15,White,true);
        var chosen=T("",14,Mint,true);
        Button apply=null!;
        void Apply()
        {
            if(!int.TryParse(qty.Text,out int n)||n is <1 or >100000){Feedback(note,"请输入 1 到 100000 的材料数量。",false);return;}
            materials[craftMaterial]=n;Refresh();
        }
        apply=Btn("添加材料",Apply,true);
        void Refresh()
        {
            tabs.Children.Clear();rows.Children.Clear();
            foreach(int id in ids)
            {
                var btn=TabButton(book.Name(id),id==craftMaterial,()=>{craftMaterial=id;qty.Text=materials.GetValueOrDefault(id,1).ToString();Refresh();});
                btn.Padding=new(9,6,9,6);btn.FontSize=13;
                tabs.Put(btn.Gap(right:6,bottom:6));
            }
            chosen.Text=book.Name(craftMaterial)+" 的用量";
            apply.Content=materials.ContainsKey(craftMaterial)?"更新用量":"添加材料";
            if(materials.Count>0)rows.Put(Table([1,1,1,.4],["已添加的材料","用量","小计",""],true));
            foreach(var (id,num) in materials)
                rows.Put(Cols([1,1,1,.4],T(book.Name(id)),T("× "+num),T(book.Price(id) is decimal price?Num(price*num)+" 火":"暂无报价",14,White,true),
                    Btn("移除",()=>{materials.Remove(id);Refresh();},false,"",true).Describe("移除"+book.Name(id),"从本次试算中移除。")));
            note.Foreground=ColorOf(White);
            note.Text=materials.Count==0?"添加材料后，这里会显示总成本。":Guidance.Craft(materials,book,prefs.Budget,data.Role.CurrentTrial);
        }
        refreshPrices=Refresh;Refresh();
        Body.Put(Panel(V(Header("选择打造材料",Badge("按最新报价试算",true)),tabs.Gap(top:12),
            Cols([0,1,0],chosen.Gap(right:12),PromptBox(qty,"材料用量","输入正整数"),apply.Gap(9)).Gap(top:11),rows.Gap(top:14),
            Divider(),Header("预计总成本",Btn("设置初火预算",()=>OpenSettings(2),false,"",true)),note.Gap(top:6))));
    }
}
