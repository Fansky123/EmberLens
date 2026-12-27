using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static Ember.UI;

namespace Ember;

public partial class MainWindow
{
    bool manualPlan,reviewExit;
    bool CanReview=>data.Offline&&data.AtExit!=null&&!loading&&file?.Pending==false&&
        (DateTime.UtcNow-data.Clock).TotalHours is >=-0.01 and <=24;
    internal bool Guided=>prefs.LiveCoach&&!manualPlan;
    readonly HashSet<string> skippedSteps=[];
    CoachChoice? onlineChoice;
    string coachNotice="",progressNote="";
    int progressLevel,latestSkills;
    Character? progressRole;
    bool latestTalent;
    void ResetSteps()
    {
        skippedSteps.Clear();progressRole=null;progressNote="";reviewExit=false;
        if(tab!=9)manualPlan=false;
    }
    // Local completion only steers this session. It never writes game data or
    // fabricates a skill rank, equipment change or a spent point.
    internal CoachRoute RouteForCoach()
    {
        var c=data.Role;
        if(progressRole!=c||progressLevel!=c.Level)
        {
            skippedSteps.Clear();
            progressNote="";
        }
        else
        {
            if(c.Points.Skills>latestSkills)skippedSteps.RemoveWhere(k=>k.StartsWith('s')||k=="marked");
            if(c.Points.Talent!=latestTalent)skippedSteps.RemoveWhere(k=>k.StartsWith('t')||k=="direction");
        }
        progressRole=c;progressLevel=c.Level;latestSkills=c.Points.Skills;latestTalent=c.Points.Talent;
        if(!data.Offline)reviewExit=false;
        var plan=focusSkill==0&&growthGoal==GrowthGoal.Balanced?Growth():new GrowthPlan(data,report.Deaths);
        return new(data,plan,VisibleSwaps(),report,prefs.Budget,skippedSteps,reviewExit);
    }
    internal CoachChoice CurrentStep(CoachRoute route)=>onlineChoice!=null&&autoKey==route.Key&&OnlineReady?
        onlineChoice:new(route.First,route.First.Why);
    bool IsOnlineStep(CoachChoice choice)=>choice==onlineChoice&&OnlineReady;
    bool AwaitingCoach(CoachRoute route)=>OnlineReady&&route.Active&&autoKey!=route.Key&&coachNotice=="";
    FrameworkElement Thinking(CoachRoute route)=>V(
        T("AI 正在选择下一步",19,White,true),
        WrapText(route.Review?"正在分析退出前的技能、天赋和穿戴。":"正在核对技能、天赋和背包提升，选好后会直接告诉你怎么做。").Gap(top:9),
        T(route.Points.Summary,14,Mint,true).Gap(top:10));
    void StepChanged()
    {
        ResetDecision();
        Draw();Scroll.ScrollToTop();UpdateOverlay();
    }
    void Advance(CoachRoute route,CoachMove move,bool done)
    {
        if(route.Key!=RouteForCoach().Key||CurrentStep(route).Move.Key!=move.Key)return;
        skippedSteps.Add(move.Key);
        progressNote=(done?"已标记完成  ·  ":"已跳过  ·  ")+move.Title;
        StepChanged();
    }
    void PlanMode(bool manual)
    {
        manualPlan=manual;
        if(!manual)
        {
            focusSkill=0;growthGoal=GrowthGoal.Balanced;growthKey=null;growthCache=null;
        }
        Page(9);UpdateOverlay();
    }
    void BeginCoaching(bool platform)
    {
        if(platform&&!member.Available){Page(8);return;}
        if(!platform&&ServiceIssue()!=""){Page(5);return;}
        StopAuto();
        useWallet=platform;
        prefs.LiveCoach=true;prefs.ManualAIOnly=false;
        Save();EnableOnlineCoach();reviewExit=CanReview&&OnlineReady;PlanMode(false);
    }
    FrameworkElement CoachControl()
    {
        bool wallet=useWallet||member.Available&&ServiceIssue()!="";
        bool ready=wallet?member.Available:ServiceIssue()=="";
        string cost=wallet?member.Current?.PriceHint??"按实际用量计费":"按自备模型费率计费";
        bool active=OnlineReady;
        string status=active?data.Offline?(reviewExit?"AI 带练 · 上次角色":"AI 带练 · 等待上线"):"AI 带练中":
            sample?"示例 · 本地演示":prefs.ManualAIOnly?"仅手动提问":"本地指导";
        string caption=active?"暂停带练":ready?prefs.ManualAIOnly?"改为自动带练":CanReview?"开启并分析上次角色":"开启 AI 带练":"启用平台模型";
        var toggle=Btn(caption,()=>{
            if(active){StopAuto();Draw();UpdateOverlay();}
            else if(ready)BeginCoaching(wallet);
            else Page(8);
        },!active);
        AutomationProperties.SetAutomationId(toggle,active?"PauseCoach":"StartCoach");
        string info=sample?"示例角色只演示操作，不自动请求模型。":active?
            ActiveModel+"  ·  "+cost+"  ·  已分析 "+gate.Sent+" 次":
            ready?(wallet?member.Current!.Model:ActiveModel)+"  ·  "+cost+"。"+
                (CanReview?"先发送上次角色摘要。":"开启后自动发送角色摘要。")+"升级、加点和换装时再次计费。":
            "登录并启用平台模型后，AI 会直接告诉你下一步怎么做。当前使用免费本地指导。";
        var actions=Row();
        if(!sample)actions.Put(toggle);
        var bar=V(Cols([1,0],V(Row(T("下一步",18,White,true),Badge(status,active).Gap(12)),
            T(info,13,Muted).Gap(top:7)).Gap(right:10),actions));
        if(coachNotice!="")bar.Put(WrapText(coachNotice,Orange).Gap(top:6));
        return bar;
    }

    void GuidedPage()
    {
        var plan=Growth();var c=data.Role;
        var route=RouteForCoach();var choice=CurrentStep(route);var move=choice.Move;var points=route.Points;
        bool online=IsOnlineStep(choice);
        string source=online?"AI 已选":"本地建议";
        string context=(c.Level>0?$"Lv.{c.Level}   ":"")+(plan.Main!=null?plan.MainName:c.Trait>0?c.Title:"角色成长");
        var top=Cols([1,0],Row(T(context,18,White,true),Badge(data.Offline?"上次角色":plan.Source,!data.Offline&&!plan.Reference&&plan.Main!=null).Gap(10)),
            Btn("手动规划",()=>PlanMode(true)));
        Body.Put(top.Gap(bottom:9),Panel(CoachControl(),13).Gap(bottom:10));
        if(AwaitingCoach(route)){Body.Put(Panel(Thinking(route)));return;}

        var next=V(Cols([1,0],T(move.Stage,14,Mint,true),T(source,12,Muted)),
            T(move.Title,23,White,true).Gap(top:7),WrapText(move.Instruction,White).Gap(top:6),
            Divider(),T("为什么先做这一步",14,Orange,true),WrapText(choice.Reason,White).Gap(top:5),
            WrapText(move.Check).Gap(top:8));
        if(route.Review)
            next.Put(WrapText("按上次退出前的记录预习。上线后打开游戏日志，教练会按新进度继续。",Mint).Gap(top:12));
        else if(move.Key!="play")
        {
            next.Put(Row(Btn("已完成，下一步",()=>Advance(route,move,true),true),
                Btn("这步做不了",()=>Advance(route,move,false)).Gap(10)).Gap(top:10));
            next.Put(T("游戏记录会自动更新，没变化时可手动标记。",12,Muted).Gap(top:8));
        }
        if(skippedSteps.Count>0)next.Put(Cols([1,0],T(progressNote,12,Muted),
            Btn("重看建议",()=>{skippedSteps.Clear();progressNote="";StepChanged();},false,"",true)).Gap(top:8));
        AutomationProperties.SetAutomationId(next,"CoachNextStep");
        var details=V();
        if(move.Talent is {} talent&&!move.Historical)
            details.Put(TalentPreview(talent,c));
        else if(move.Gear is {} equip)
        {
            var t=equip.Trial;
            details.Put(Panel(V(Header(equip.Place,Badge(equip.Part,true)),Divider(),
                T(book.Name(t.Id),18,White,true),T(equip.Change,16,Mint,true).Gap(top:9),
                WrapText("这是游戏给出的试穿预览。先看抗性和技能等级，再决定是否保留。").Gap(top:10),
                Btn("查看装备对比",()=>Page(3)).Gap(top:12))));
        }
        else
        {
            var info=V(Header(route.Review?"上次进度":"当前进度",Badge(data.Offline?"上次角色":data.HasSnapshot?"本次角色":plan.Reference?"历史参考":"跟随日志",!data.Offline&&data.HasSnapshot)),Divider());
            if(move.Skill!=0)
            {
                int id=move.Skill;
                var slot=c.Layout().FirstOrDefault(x=>x.Id==id||x.Links.Contains(id));
                string rank=c.SkillLevels.TryGetValue(id,out int level)?"Lv."+level:
                    plan.PriorUpgrade&&c.EarlierLevel>0?"上次 Lv."+c.EarlierLevel:"以游戏为准";
                info.Put(Cols([1,0],T(book.Name(id),18,White,true),T(rank,15,Mint,true)));
                if(slot!=null&&slot.Links.Length>0)info.Put(WrapText("已连接   "+string.Join("   +   ",slot.Links.Select(book.Name)),Mint).Gap(top:8));
                if(move.Historical)info.Put(WrapText("依据同一角色上次的记录。请看本局技能栏里是否还有这个技能。").Gap(top:7));
                info.Put(Divider());
            }
            if(points.Talent||points.Bonus)info.Put(T(points.TalentLabel,14,Mint,true).Gap(bottom:7));
            if(points.Skills>0||points.Slot)info.Put(T(points.SkillLabel,14,Mint,true).Gap(bottom:7));
            if(plan.Spent>0)info.Put(T("已读天赋   "+plan.Spent+" 点",14,Muted).Gap(bottom:7));
            if(move.Historical&&move.Talent!=null)info.Put(WrapText("节点按上次记录定位。当前投入和前置以游戏内显示为准。",Orange));
            else if(plan.MissingLogin)info.Put(WrapText("开日志后直接玩就行。读到新的技能或天赋时会接着指导。").Gap(top:6));
            if(move.Key=="play"&&!route.Active)info.Put(Btn("查看日志设置",()=>Page(5)).Gap(top:9));
            if(move.Skill!=0)info.Put(Btn("看技能效果",()=>LookUp(move.Skill),false,"",true).Gap(top:8));
            details.Put(Panel(info));
        }
        Body.Put(Cols([1.13,1],Panel(next).Gap(right:14),details));
        if(move.Talent!=null||move.Gear!=null)
            Body.Put(T((route.Review?"上次退出前   ":"")+points.Summary,13,Mint,true).Gap(top:12));
        Body.Put(T("教练只给操作指引，加点和换装由你在游戏中完成。",12,Muted).Gap(top:10));
    }
}
