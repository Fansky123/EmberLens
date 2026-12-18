using System.Windows;
using System.Windows.Controls;
using static Ember.UI;
namespace Ember;

public partial class MainWindow
{
    int focusSkill;
    bool growthSkills;
    GrowthGoal growthGoal;
    (Character Role,int Revision,int Deaths,int Selected,GrowthGoal Goal)? growthKey;
    GrowthPlan? growthCache;
    internal GrowthPlan Growth()
    {
        var key=(data.Role,data.Role.Revision,report.Deaths,focusSkill,growthGoal);
        if(growthCache!=null&&growthKey==key)return growthCache;
        growthKey=key;
        return growthCache=new GrowthPlan(data,report.Deaths,growthGoal,focusSkill);
    }
    void OpenGrowth(bool skills)
    {
        growthSkills=skills;Page(9);
    }
    void GrowthPage()
    {
        var g=Growth();var c=data.Role;
        Button Switch(string text,bool active,Action set)
        {
            var b=Btn(text,()=>{set();Draw();Scroll.ScrollToTop();},active);
            b.Padding=new(14,8,14,8);b.FontSize=14;
            return b.Gap(right:9,bottom:5);
        }
        var tabs=Row(Switch("天赋助手",!growthSkills,()=>growthSkills=false),
            Switch("技能加点助手",growthSkills,()=>growthSkills=true));
        var goals=Row();
        foreach(var (mode,label) in new[]{(GrowthGoal.Balanced,"均衡"),(GrowthGoal.Clear,"清图"),(GrowthGoal.Damage,"攻坚"),(GrowthGoal.Survival,"生存")})
            goals.Put(Switch(label,growthGoal==mode,()=>growthGoal=mode));
        Body.Put(Cols([1,0],tabs,goals).Gap(bottom:10));
        var banner=V(Cols([1,0],T((c.Level>0?"Lv."+c.Level+"    ":"")+g.MainName+(g.Main!=null?"   ·   "+GrowthPlan.Level(c,g.Main.Id):""),21,White,true),
            Badge("离线建议 · 不消耗余额",true)),WrapText(g.Strategy,Muted).Gap(top:8));
        if(g.Choices.Length>1)
        {
            var pick=new WrapPanel{Margin=new(0,13,0,0)};
            pick.Children.Add(T("主输出  ",14,Muted,true));
            foreach(var skill in g.Choices)
                pick.Children.Add(Switch(book.Name(skill.Id),skill.Id==g.Main?.Id,()=>focusSkill=skill.Id));
            banner.Put(pick);
        }
        if(g.Main==null)
        {
            banner.Put(Divider(),WrapText("没有识别到可判断的输出技能。请开启游戏本地日志，进入角色后查看技能栏。位移、药水和未装备的商店技能不会当成主输出。",White),
                Row(Btn("我的角色",()=>Page(6)),Btn("查看设置",()=>Page(5)).Gap(9)).Gap(top:12));
        }
        Body.Put(Panel(banner,18).Gap(bottom:14));
        if(growthSkills)DrawSkillPlan(g,c);else DrawTalents(g,c);
        Body.Put(WrapText("数据来自角色登录快照和后续明确的变更记录。日志不一定包含最新等级、可用点数或能量，操作前在游戏内核对。重新进入角色可更新快照。").Gap(top:12));
    }
    void DrawTalents(GrowthPlan g,Character c)
    {
        var list=V(Header("下一点怎么投",Badge("从中选一项")),Divider());
        for(int i=0;i<g.Nodes.Count;i++)
        {
            var o=g.Nodes[i];var n=o.Node;
            string head=i==0?"优先  ·  ":"备选  ·  ";
            var row=V(Cols([1,0],T(head+n.Effect,16,i==0?Mint:White,true),T($"{o.Spent} → {o.Spent+1} / {n.Max}",15,Orange,true)),
                T($"{n.Name}    {n.Location}    本板 {o.Invested} 点 / 门槛 {n.Gate} 点",13,Muted).Gap(top:6),
                WrapText(o.Reason+(n.Parent!=0?"，已读前置节点点满。":"。")+"点击查天赋板。").Gap(top:4));
            list.Put(LineButton(row,()=>LookUp(n.Board),i==0));
            if(i+1<g.Nodes.Count)list.Put(Divider());
        }
        if(g.Nodes.Count==0)
        {
            string reason=g.Main==null?"等待读取主输出。":g.Boards.Length==0?"尚未读到已选择的天赋板，先按主技能核对右侧方向。":
                "当前记录中没有可以明确推荐的下一点。检查前置连线、核心天赋与已投入点数，必要时重新登录角色同步。";
            list.Put(WrapText(reason,White));
        }
        list.Put(Divider(),WrapText("有空余点数时再投入。以上是同一份快照的备选，不能按列表一次点完。"));
        var info=V(Header("天赋板与进度",Badge(g.Boards.Length==0?"等待快照":"已投入 "+g.Spent+" 点",g.Spent>0)),Divider());
        foreach(var group in g.Boards)
        {
            var taken=c.Talents.Where(x=>TalentNode.All.GetValueOrDefault(x.Key)?.Board==group).OrderBy(x=>x.Key).ToList();
            info.Put(Cols([1,0],T(Library.Index[group].Name+"   ·   "+taken.Sum(x=>x.Value)+" 点",17,Orange,true),
                Btn("查天赋板",()=>LookUp(group),false,"",true)));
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
                info.Put(LineButton(Cols([1,0],T(article.Name,14,White,true),T(article.Tags,13,Muted)),()=>LookUp(id)).Gap(top:6));
            }
            info.Put(WrapText("按实际开放的天赋板选择，不需要重置已有路线。").Gap(top:9));
        }
        if(g.Boards.Length==0&&g.Main==null)info.Put(WrapText("进入角色后读取已分配节点。"));
        Body.Put(Cols([1.22,1],Panel(list).Gap(right:14),Panel(info)));
    }
    void DrawSkillPlan(GrowthPlan g,Character c)
    {
        var order=V(Header("技能升级顺序",Badge("已装备",true)),Divider());
        if(g.Upgrades.Count==0)order.Put(WrapText("读取主技能后显示升级顺序。"));
        int index=0;
        foreach(var step in g.Upgrades)
        {
            index++;
            string next=c.SkillLevels.TryGetValue(step.Id,out int current)&&current is >0 and <200?
                "如可升级，先核对 Lv."+(current+1)+" 的需求。":"先核对游戏中的升级条件。";
            var line=V(Cols([1,0],T(index.ToString("00")+"    "+step.Name,16,index==1?Mint:White,true),T(step.Status,13,Orange,true)),
                WrapText(step.Action).Gap(top:5),T(next,12,Muted).Gap(top:4));
            order.Put(LineButton(line,()=>LookUp(step.Id),index==1),Divider());
        }
        order.Put(WrapText("点击技能查看百科。只列主技能、已连辅助及相关生存技能，升级前留足资源。"));
        var links=V(Header("主技能连法",Badge(g.Main==null?"待同步":g.Main.Links.Length+" 个已连",g.Main!=null)),Divider());
        if(g.Main is {} main)
        {
            links.Put(T(g.MainName,18,Orange,true),WrapText(string.Join("  ·  ",g.Tags)).Gap(top:6));
            links.Put(T(main.Links.Length==0?"尚未读到辅助连接":string.Join("    +    ",main.Links.Select(book.Name)),15,Mint,true).Gap(top:10),
                Divider(),T(main.Links.Length>=5?"可对比的替换方案":"下一组可试辅助",16,White,true));
            foreach(var step in g.Supports)
            {
                var line=V(Cols([1,0],T(step.Name,15,White,true),T(step.Status,12,Muted)),WrapText(step.Action).Gap(top:4));
                links.Put(LineButton(line,()=>LookUp(step.Id)).Gap(top:8));
            }
            if(g.Supports.Count==0)links.Put(WrapText("没有足够可靠的新增候选，先检查现有辅助是否生效。").Gap(top:9));
            links.Put(Divider(),WrapText("候选按技能标签筛选，不代表已经拥有或当前可以连接。先核对辅助限制、能量及空槽。一次只换一个辅助。"));
        }
        else links.Put(WrapText("等待读取连接关系。"));
        Body.Put(Cols([1.13,1],Panel(order).Gap(right:14),Panel(links)));
    }
}
