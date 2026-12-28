using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static Ember.UI;
namespace Ember;

public partial class MainWindow
{
    int focusSkill;
    bool growthSkills;
    GrowthGoal growthGoal;
    (CharacterStatus Status,int Deaths,int Selected,GrowthGoal Goal)? growthKey;
    GrowthPlan? growthCache;
    internal GrowthPlan Growth()
    {
        var key=(data.Status,report.Deaths,focusSkill,growthGoal);
        if(growthCache!=null&&growthKey==key)return growthCache;
        var plan=new GrowthPlan(data,report.Deaths,growthGoal,focusSkill);
        if(growthKey is {} last&&last.Status.Role==data.Role&&last.Goal==growthGoal&&last.Selected==focusSkill&&
            growthCache is {PickedTalent:{} choice} previous&&previous.Main?.Id==plan.Main?.Id&&previous.Spent==plan.Spent)
            plan.PickTalent(choice);
        growthKey=key;
        return growthCache=plan;
    }
    void OpenGrowth(bool skills)
    {
        if(Guided)
        {
            ShowCoachTopic(skills?CoachTopic.Skill:CoachTopic.Talent);return;
        }
        growthSkills=skills;manualPlan=prefs.LiveCoach;Page(9);
    }
    string GrowthHeading()
    {
        var g=Growth();var c=data.Role;
        if(g.Main==null)return c.Trait>0?c.Title:c.Level>0?"角色已识别":"技能栏尚未同步";
        if(g.PriorUpgrade)return g.MainName+" · 上次升级";
        return g.Reference?g.MainName+(c.Leveled.Contains(g.Main.Id)?" · 本次升级":" · 上次技能栏"):
            g.Main.Id==c.Layout().FirstOrDefault()?.Id?c.Direction(book):g.MainName+" · 主输出";
    }
    void AddPointBanner(bool includeIdle)
    {
        var p=data.Role.Points;
        if(data.Offline||data.Logging==false||!includeIdle&&!p.Any)return;
        if(!p.Any&&!p.Known)return;
        var talents=p.TalentLabel;
        var skills=p.SkillLabel;
        if(p.Skills>0&&p.Slot)skills+=" · 可调整技能槽";
        Border Tile(string title,string label,bool skill)
        {
            bool available=label!="";
            string fallback=p.Known?"暂无新提醒":"正在同步";
            var row=Cols([0,1,0],T(title,14,Muted,true).Gap(right:16),
                T(available?label:fallback,16,available?Mint:White,true),
                Btn(skill?"查看技能升级":"查看天赋加点",()=>OpenGrowth(skill),false,"",true)
                    .Describe(skill?"查看技能升级":"查看天赋加点","打开加点助手，定位到对应步骤。",skill?"PointSkills":"PointTalents"));
            return Panel(row,12,available?"#153333":Base);
        }
        Body.Put(Cols([1,1],Tile("天赋",talents,false).Gap(right:7),Tile("技能",skills,true).Gap(7)).Gap(top:tab==6?12:0,bottom:tab==6?0:14));
    }
    void GrowthPage()
    {
        if(Guided){GuidedPage();return;}
        var g=Growth();var c=data.Role;
        Button Switch(string text,bool active,Action set)
        {
            var b=TabButton(text,active,()=>{set();Draw();Scroll.ScrollToTop();});
            b.Padding=new(14,8,14,8);b.FontSize=14;
            return b.Gap(right:9,bottom:5);
        }
        var tabs=Row(Switch("天赋助手",!growthSkills,()=>growthSkills=false),
            Switch("技能加点助手",growthSkills,()=>growthSkills=true),Btn("成长规划  ›",()=>Page(10)).Gap(bottom:5));
        if(prefs.LiveCoach)tabs.Put(Btn("返回带练",()=>PlanMode(false),false,"",true).Gap(7,bottom:5));
        var goals=Row();
        foreach(var (mode,label) in new[]{(GrowthGoal.Balanced,"均衡"),(GrowthGoal.Clear,"清图"),(GrowthGoal.Damage,"攻坚"),(GrowthGoal.Survival,"生存")})
            goals.Put(Switch(label,growthGoal==mode,()=>growthGoal=mode));
        Body.Put(Cols([1,0],tabs,goals).Gap(bottom:10));
        AddPointBanner(true);
        var banner=V(Cols([1,0],T((c.Level>0?"Lv."+c.Level+"    ":"")+g.MainName+(g.Main!=null?"   ·   "+GrowthPlan.Level(c,g.Main.Id):""),21,White,true),
            Badge(data.Offline?"上次游戏":g.Source,!data.Offline&&!g.Reference&&!g.MissingLogin&&g.Main!=null)),WrapText(g.Strategy,Muted).Gap(top:8));
        if(g.Reference&&g.Main?.Slot>0&&c.EarlierAt!=default)
            banner.Put(T($"技能连接参考同一角色 {c.EarlierAt.ToLocalTime():MM-dd HH:mm} 的记录。本次技能调整和升级记录优先。",13,Orange).Gap(top:7));
        if(c.Leveled.Count>0)
        {
            var upgrades=new WrapPanel().With(T("本次已升级",13,Muted).Gap(right:14,top:6));
            foreach(int id in c.Leveled)upgrades.Put(T(book.Name(id)+" "+GrowthPlan.Level(c,id),13,Mint).Gap(right:14,top:6));
            banner.Put(upgrades);
        }
        if(g.Choices.Length>1)
        {
            var pick=new WrapPanel{Margin=new(0,13,0,0)};
            pick.Children.Add(T("主输出  ",14,Muted,true));
            foreach(var skill in g.Choices)
                pick.Children.Add(Switch(book.Name(skill.Id),skill.Id==g.Main?.Id,()=>focusSkill=skill.Id));
            banner.Put(pick);
        }
        if(!data.ReadingLogin&&(g.Main==null||growthSkills&&g.MissingLogin))
        {
            if(c.Skills.Count>0&&(g.Main==null||g.Main.Slot==0))
            {
                var slots=new WrapPanel();
                foreach(var (slot,id) in c.Skills.OrderBy(p=>Character.MainFor(p.Key)).ThenBy(p=>p.Key))
                {
                    int root=Character.MainFor(slot);
                    string label=root>=1001?$"槽 {slot}":$"第 {root} 栏"+(slot==root?"":$" · 辅助 {slot%100}");
                    slots.Put(Panel(Row(T(label,13,Muted),T(book.Name(id),14,Mint,true).Gap(10)),10,Dark).Gap(right:9,top:8));
                }
                banner.Put(slots);
            }
            string why=data.Offline?"游戏已结束，以上是上次读取的记录。":g.MissingLogin?g.SyncHint:
                data.Logging==false||file==null?"进入角色后，在游戏设置里开启本地日志。焰镜会自动连接。":
                "当前记录中没有可确认的主输出。正常升级或更换输出技能后，焰镜会自动更新。";
            banner.Put(Divider(),WrapText(why,White));
            if(g.Main==null)banner.Put(Row(Btn("查看我的角色",()=>Page(6)),Btn("检查游戏连接",()=>OpenSettings(0)).Gap(9)).Gap(top:12));
        }
        Body.Put(Panel(banner,18).Gap(bottom:14));
        if(!growthSkills)DrawTalents(g,c);
        else if(g.Main!=null)DrawSkillPlan(g,c);
        else if(c.Points.Skills>0)Body.Put(WrapText("打开技能页查看带有升级标记的技能。优先核对主输出，再看已连接的辅助和消耗。",Mint));
        Body.Put(WrapText("提醒跟随游戏的加点面板更新。日志只提示有无天赋点，具体点数和能量请以游戏为准。建议在本机计算，不消耗余额。").Gap(top:12));
    }
    void DrawTalents(GrowthPlan g,Character c)
    {
        var list=V(Header("下一点怎么投",Badge(g.Nodes.Count>0?"点选查看":"加点方向")),Divider());
        var preview=V();
        AutomationProperties.SetAutomationId(preview,"TalentPreview");
        var rows=new List<(NodeOption Option,Button Button)>();
        void RenderSelection()
        {
            if(g.NextTalent is not {} current)return;
            foreach(var (o,button) in rows)
            {
                var n=o.Node;
                bool active=o==current;
                string label=o==g.Nodes[0]?"优先":"备选";
                button.Background=active?ColorOf("#303B57"):Brushes.Transparent;
                AutomationProperties.SetName(button,$"{label}，{n.Effect}，{n.Name}，{n.Location}");
                AutomationProperties.SetItemStatus(button,active?"已选中":"未选中");
                button.Content=V(
                    Cols([1,0],T(label+"  ·  "+n.Effect,16,active?Mint:White,true),
                        T($"{o.Spent} → {o.Spent+1} / {n.Max}",15,Orange,true).Gap(8)),
                    Cols([1,0],T($"{n.Name}    {n.Location}",13,Muted),
                        T(active?"✓ 已选":"",13,Mint,true)).Gap(top:6),
                    WrapText(o.Reason+"。").Gap(top:3));
            }
            preview.Children.Clear();
            preview.Put(TalentPreview(current,c).Gap(bottom:14));
        }
        foreach(var option in g.Nodes)
        {
            if(rows.Count>0)list.Put(Divider());
            var button=LineButton(V(),()=>{
                if(!ReferenceEquals(Growth(),g))return;
                g.PickTalent(option);
                RenderSelection();
                if(preview.IsVisible)
                {
                    preview.UpdateLayout();
                    preview.BringIntoView();
                }
                UpdateOverlay();
            });
            AutomationProperties.SetAutomationId(button,"TalentOption-"+option.Node.Id);
            rows.Add((option,button));
            list.Put(button);
        }
        RenderSelection();
        if(g.Nodes.Count==0)
        {
            string reason=g.Main==null?(c.Points.Talent?"你有天赋点可分配。打开游戏天赋页，先核对已点路线和前置条件。":"缺少主技能记录，暂不推荐具体节点。"):g.Boards.Length==0?g.Direction:
                "请先检查前置连线、核心天赋与已投入点数。当前记录中没有可以明确推荐的下一点。";
            list.Put(WrapText(reason,White));
        }
        if(g.Nodes.Count>0)list.Put(Divider(),WrapText("每次只选一个节点。选择会同步到本地提示，实际加点请在游戏内完成。"));
        var info=V(Header("天赋板与进度",Badge(g.Boards.Length==0?"节点未同步":"已投入 "+g.Spent+" 点",g.Spent>0)),Divider());
        if(g.Boards.Length==0&&c.EarlierBoards.Length>0)
            info.Put(T("上次天赋板    "+string.Join(" / ",c.EarlierBoards.Select(TalentNode.BoardName)),15,White,true),
                WrapText("本次未读到各节点的新点数，先按技能方向选择。").Gap(top:6,bottom:12));
        foreach(var group in g.Boards)
        {
            var taken=c.Talents.Where(x=>TalentNode.All.GetValueOrDefault(x.Key)?.Board==group).OrderBy(x=>x.Key).ToList();
            info.Put(Cols([1,0],T(Library.Index[group].Name+"   ·   "+taken.Sum(x=>x.Value)+" 点",17,Orange,true),
                Btn("查看天赋板详情",()=>LookUp(group),false,"",true)));
            foreach(var row in taken)
            {
                var node=TalentNode.All[row.Key];
                info.Put(Cols([1,0],T(node.Effect+"  ·  "+node.Location,14,White),T($"{row.Value} / {node.Max}",14,Mint,true)).Gap(top:6));
            }
            info.Put(Divider());
        }
        if(g.HasUnmapped)info.Put(WrapText("存在未识别节点，未计入推荐门槛。可在「我的角色」查看编号。").Gap(bottom:12));
        if(g.Preferred.Length>0)
        {
            info.Put(T("按主技能查天赋方向",15,White,true));
            foreach(var id in g.Preferred)
            {
                var article=Library.Index[id];
                info.Put(LineButton(Cols([1,0],T(article.Name,14,White,true),T(article.Tags,13,Muted)),()=>LookUp(id)).Describe("查看"+article.Name+"的天赋板详情").Gap(top:6));
            }
            info.Put(WrapText("按实际开放的天赋板选择，不需要重置已有路线。").Gap(top:9));
        }
        if(g.Boards.Length==0&&g.Main==null&&c.EarlierBoards.Length==0)info.Put(WrapText("当前日志没有已分配节点，天赋点提醒仍可单独更新。"));
        Body.Put(Cols([1.1,1],Panel(list).Gap(right:14),V(preview,Panel(info))));
    }
    void DrawSkillPlan(GrowthPlan g,Character c)
    {
        var order=V(Header("技能升级顺序",Badge(g.Reference?"参考顺序":g.Main==null?"未同步":"已装备",g.Main!=null&&!g.Reference)),Divider());
        int index=0;
        foreach(var step in g.Upgrades)
        {
            index++;
            string next=c.SkillLevels.TryGetValue(step.Id,out int current)&&current is >0 and <200?
                "如可升级，先核对 Lv."+(current+1)+" 的需求。":"先核对游戏中的升级条件。";
            var line=V(Cols([1,0],T(index.ToString("00")+"    "+step.Name,16,index==1?Mint:White,true),T(step.Status,13,Orange,true)),
                WrapText(step.Action).Gap(top:5),T(next,12,Muted).Gap(top:4));
            order.Put(LineButton(line,()=>LookUp(step.Id),index==1).Describe("查看"+step.Name+"的技能详情","查看技能效果和当前连接。"),Divider());
        }
        order.Put(WrapText("点击技能查看效果与当前连接。可升级的技能以游戏内标记为准。"));
        var links=V(Header("主技能连法",Badge(g.Main==null||g.Main.Slot==0?"待同步":g.Main.Links.Length+(g.Reference?" 个参考连接":" 个已连"),g.Main!=null&&!g.Reference)),Divider());
        if(g.Main is {} main)
        {
            links.Put(T(g.MainName,18,Orange,true),WrapText(string.Join("  ·  ",g.Tags)).Gap(top:6));
            links.Put(T(main.Links.Length==0?"尚未读到辅助连接":string.Join("    +    ",main.Links.Select(book.Name)),15,Mint,true).Gap(top:10),
                Divider(),T(g.MissingLogin||g.Reference?"先核对以下辅助":main.Links.Length>=5?"可对比的替换方案":"下一组可试辅助",16,White,true));
            foreach(var step in g.Supports)
            {
                var line=V(Cols([1,0],T(step.Name,15,White,true),T(step.Status,12,Muted)),WrapText(step.Action).Gap(top:4));
                links.Put(LineButton(line,()=>LookUp(step.Id)).Describe("查看"+step.Name+"的辅助效果").Gap(top:8));
            }
            if(g.Supports.Count==0)links.Put(WrapText("没有足够可靠的新增候选，先检查现有辅助是否生效。").Gap(top:9));
            links.Put(Divider(),WrapText("候选按技能标签筛选，不代表已经拥有或当前可以连接。先核对辅助限制、能量及空槽。一次只换一个辅助。"));
        }
        Body.Put(Cols([1.13,1],Panel(order).Gap(right:14),Panel(links)));
    }
}
