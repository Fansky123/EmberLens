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
    internal bool Guided=>prefs.LiveCoach&&(!manualPlan||OnlineReady);
    CoachTopic coachTopic;
    readonly HashSet<string> skippedSteps=[];
    CoachChoice[] onlineChoices=[];
    string coachNotice="",progressNote="";
    int progressLevel,latestSkills;
    Character? progressRole;
    bool latestTalent;
    void ResetSteps()
    {
        skippedSteps.Clear();progressRole=null;progressNote="";reviewExit=false;
        coachTopic=CoachTopic.Now;
        if(tab!=9||OnlineReady)manualPlan=false;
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
            if(c.Points.Skills>latestSkills)skippedSteps.RemoveWhere(k=>k.StartsWith('s'));
            if(c.Points.Talent!=latestTalent)skippedSteps.RemoveWhere(k=>k.StartsWith('t'));
        }
        progressRole=c;progressLevel=c.Level;latestSkills=c.Points.Skills;latestTalent=c.Points.Talent;
        if(!data.Offline)reviewExit=false;
        var plan=focusSkill==0&&growthGoal==GrowthGoal.Balanced?Growth():new GrowthPlan(data,report.Deaths);
        return new(data,plan,VisibleSwaps(),report,prefs.Budget,skippedSteps,reviewExit);
    }
    internal CoachChoice[] CurrentPlan(CoachRoute route)
    {
        if(!OnlineReady||autoKey!=route.Key||onlineChoices.Length==0)return route.Order();
        // A new quest marker on the same map can replace the instruction
        // locally without repeating the model call or changing its order.
        if(route.First.Topic==CoachTopic.Play)return [onlineChoices[0] with{Move=route.First}];
        return onlineChoices;
    }
    internal CoachChoice CurrentStep(CoachRoute route)=>CurrentPlan(route)[0];
    static bool IsOnlineStep(CoachChoice choice)=>choice.FromModel;
    bool AwaitingCoach(CoachRoute route)=>OnlineReady&&route.Active&&autoKey!=route.Key&&coachNotice=="";
    FrameworkElement Thinking(CoachRoute route)=>V(
        T("AI 正在选择下一步",19,White,true),
        WrapText(route.Review?"正在分析退出前的技能、天赋和穿戴。":"正在核对技能、天赋和背包提升，选好后会直接告诉你怎么做。").Gap(top:9),
        T(route.Points.Summary,14,Mint,true).Gap(top:10));
    void StepChanged()
    {
        coachTopic=CoachTopic.Now;ResetDecision();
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
        manualPlan=manual&&!OnlineReady;
        coachTopic=CoachTopic.Now;
        if(!manualPlan)
        {
            focusSkill=0;growthGoal=GrowthGoal.Balanced;growthKey=null;growthCache=null;
        }
        Page(9);UpdateOverlay();
    }
    void ShowCoachTopic(CoachTopic topic)
    {
        coachTopic=topic;manualPlan=false;
        focusSkill=0;growthGoal=GrowthGoal.Balanced;growthKey=null;growthCache=null;
        Page(9);
    }
    void BeginCoaching(bool platform)
    {
        if(platform&&!member.Available){Page(8);return;}
        if(!platform&&ServiceIssue()!=""){OpenSettings(3);return;}
        StopAuto();
        useWallet=platform;
        prefs.LiveCoach=true;prefs.ManualAIOnly=false;
        Save();EnableOnlineCoach();reviewExit=CanReview&&OnlineReady;PlanMode(false);
    }
    FrameworkElement CoachControl(bool showTitle=true)
    {
        bool wallet=useWallet||member.Available&&ServiceIssue()!="";
        bool ready=wallet?member.Available:ServiceIssue()=="";
        string cost=wallet?member.Current?.PriceHint??"按实际用量计费":"按自备模型费率计费";
        bool active=OnlineReady;
        string status=active?data.Offline?(reviewExit?"AI 带练 · 上次角色":"AI 带练 · 等待上线"):"AI 带练中":
            sample?"示例 · 本地演示":prefs.ManualAIOnly?"仅手动提问":"免费本地指导";
        string bill=wallet&&member.Current is {Metered:false}?"":"（按量计费）";
        string caption=active?"暂停 AI 带练":ready?(CanReview?"开启并分析上次角色":"开启 AI 带练")+bill:
            member.SignedIn?(member.Current==null?"去个人中心重试连接":"查看平台模型与余额"):"登录使用 AI 带练";
        var toggle=Btn(caption,()=>{
            if(active){StopAuto();coachTopic=CoachTopic.Now;Draw();UpdateOverlay();}
            else if(ready)BeginCoaching(wallet);
            else Page(8);
        },!active);
        AutomationProperties.SetAutomationId(toggle,active?"PauseCoach":"StartCoach");
        string info=sample?"示例角色只演示操作，不自动请求模型。":active?
            ActiveModel+"  ·  "+cost+"  ·  已分析 "+gate.Sent+" 次":
            ready?(wallet?member.Current!.Model:ActiveModel)+"  ·  "+cost+"。"+
                (CanReview?"先发送上次角色摘要。":"开启后自动发送角色摘要。")+(bill==""?"升级、加点和换装后自动更新。":"升级、加点和换装后会再次分析并计费。"):
            member.SignedIn?(member.Current==null?"平台账号暂未连上。重试连接不会提交分析。":"平台模型暂不可用，请检查可用余额和模型状态。"):"登录后可让 AI 决定下一步，开启带练前会显示费率。登录不扣费。";
        var actions=Row();
        if(!sample)
        {
            if(active&&CanReview&&!reviewExit)actions.Put(Btn("分析上次角色"+bill,()=>{
                if(!OnlineReady||!CanReview||reviewExit)return;
                reviewExit=true;StepChanged();
            },true).Gap(right:8));
            actions.Put(toggle);
        }
        var text=V();
        if(showTitle)text.Put(Row(T(active?"操作顺序":"下一步",17,White,true),Badge(status,active).Gap(12)));
        text.Put(WrapText(info).Gap(top:showTitle?6:0));
        var bar=V(Cols([1,0],text.Gap(right:10),actions));
        if(active&&coachUsage!="")bar.Put(T("上次带练    "+coachUsage,12,Muted).Gap(top:5));
        if(coachNotice!="")bar.Put(WrapText(coachNotice,Orange).Gap(top:6));
        return bar;
    }

    static string NoMove(CoachTopic topic,CoachRoute route)=>topic switch{
        CoachTopic.Talent when route.Points.Talent||route.Points.Bonus=>"这点先留着",
        CoachTopic.Talent=>"天赋保持不动",
        CoachTopic.Skill=>"技能和辅助保持不动",
        _=>"保留当前装备"
    };
    static string NoMoveReason(CoachTopic topic,CoachRoute route)
    {
        if(!route.Active)return route.First.Instruction;
        bool missing=route.Steps.Any(x=>x.Topic==topic);
        if(missing)return "教练这轮没安排这项。先做下面这一步，进度更新后再安排。";
        return topic switch{
            CoachTopic.Talent when route.Points.Talent||route.Points.Bonus=>"日志有点数提示，还不能确定可点的节点。先不洗点，读到节点进度后再安排。",
            CoachTopic.Talent=>"没有读到未分配的天赋点。获得新点数后，教练会标出要点的位置。",
            CoachTopic.Skill when route.Points.Skills>0=>"游戏提示能升级，当前记录还不能定位到新的升级目标。先不拆下任何辅助。",
            CoachTopic.Skill=>"暂时没有能定位的技能升级。保留当前技能和连法，等下次升级。",
            _=>"没有能确认位置且确实有提升的背包装备。现装继续用，不花初火。"
        };
    }
    FrameworkElement SkillDecision(GrowthPlan plan,CoachMove? move,bool review)
    {
        var c=data.Role;
        var links=plan.Main?.Links??[];
        var pane=V(Header("主技能连法",Badge(review?"上次角色":plan.Reference?"历史参考":"当前技能栏",!plan.Reference&&!review)),Divider());
        if(plan.Main==null)
        {
            pane.Put(T("保留现在的连法",17,White,true),WrapText("日志还没有写出主技能。不要拆下任何辅助。").Gap(top:6));
            return Panel(pane,16);
        }
        var main=plan.Main;
        var level=c.SkillLevels.GetValueOrDefault(main.Id);
        var slot=main.Slot is >0 and <100?$"第 {main.Slot} 栏  ·  ":"";
        pane.Put(Cols([1,0],T(slot+plan.MainName,18,White,true),T(level>0?$"Lv.{level}":"",15,Mint,true)));
        if(links.Length>0)
        {
            pane.Put(T(plan.Reference?"上次的辅助先保留":"这组辅助全部保留",14,Mint,true).Gap(top:11));
            foreach(int id in links)
                pane.Put(Cols([1,0],T(book.Name(id),15,White,true),
                    T(move?.Skill==id?"升 1 级":"保留",13,move?.Skill==id?Orange:Muted,true)).Gap(top:6));
        }
        else pane.Put(WrapText("没有读到完整的辅助连接，现有辅助先不要拆。").Gap(top:10));
        if(move is {Support:>0})pane.Put(T("只加到空槽   "+book.Name(move.Support),14,Orange,true).Gap(top:10));
        else pane.Put(WrapText("不换辅助，不买新技能。").Gap(top:9));
        if(plan.Reference)pane.Put(WrapText("来自同角色较早的记录。本局技能栏写入后会自动校正。",Orange).Gap(top:7));
        return Panel(pane,16);
    }
    FrameworkElement StepDetail(CoachMove move,GrowthPlan plan,CoachRoute route)
    {
        if(move.Talent is {} value)
        {
            if(!move.Historical)return TalentPreview(value,data.Role,guided:true);
            var n=value.Node;
            return Panel(V(Header(n.Name,Badge("上次节点",false)),T(n.Location,15,Orange,true).Gap(top:7),
                T(n.Effect,18,White,true).Gap(top:7),TalentMap(n,new Character()).Gap(top:10),
                WrapText("橙点只标上次的目标位置，本局投入尚未写出。").Gap(top:5)));
        }
        if(move.Topic==CoachTopic.Skill)return SkillDecision(plan,move,route.Review);
        if(move.Gear is {} item)
        {
            var t=item.Trial;
            var info=V(Header(item.Place,Badge(item.Part,true)),Divider(),
                T(book.Name(t.Id),19,White,true),T(item.Change,15,Mint,true).Gap(top:6));
            if(data.Gear.TryGetValue(item.Wear,out var current))
                info.Put(T("换下   "+book.Name(current.Unique>0?current.Unique:current.Base),14,Muted).Gap(top:6));
            info.Put(Divider(),T("背包格号从 0 开始。旧件先留在背包里。",13,Muted),
                Btn("查看装备对比",()=>OpenEquipment(0)).Gap(top:10));
            return Panel(info,16);
        }
        var state=V(Header("当前进度",Badge(route.Review?"上次角色":"跟随日志",route.Active)),Divider());
        if(plan.Main!=null)state.Put(T("主输出   "+plan.MainName,15,White,true).Gap(bottom:8));
        if(plan.Spent>0)state.Put(T("已投入天赋   "+plan.Spent+" 点",14,Muted).Gap(bottom:8));
        state.Put(T("保留当前装备和辅助。",14,Mint,true));
        if(!route.Active)state.Put(Btn("检查游戏连接",()=>OpenSettings(0)).Gap(top:9));
        return Panel(state,16);
    }
    void GuidedPage(bool timeline=false)
    {
        var g=Growth();var c=data.Role;
        var route=RouteForCoach();var order=CurrentPlan(route);var first=order[0];
        var topic=timeline?CoachTopic.Now:coachTopic;
        var choice=topic==CoachTopic.Now?first:order.FirstOrDefault(p=>p.Move.Topic==topic);
        bool ahead=choice!=first;
        string role=(c.Level>0?$"Lv.{c.Level}   ":"")+(g.Main!=null?g.MainName:c.Trait>0?c.Title:"角色成长");
        var menu=Row();
        void Section(string title,CoachTopic item)
        {
            var button=TabButton(title,!timeline&&topic==item,()=>ShowCoachTopic(item));
            button.Padding=new(11,7,11,7);button.FontSize=13;
            AutomationProperties.SetAutomationId(button,"CoachTab-"+item);
            menu.Put(button.Gap(right:6));
        }
        Section("先做这步",CoachTopic.Now);Section("天赋怎么点",CoachTopic.Talent);
        Section("技能升哪个",CoachTopic.Skill);Section("装备换哪件",CoachTopic.Gear);
        if(OnlineReady)menu.Put(TabButton("完整顺序",timeline,()=>Page(10)));
        else menu.Put(Btn("手动规划",()=>PlanMode(true),false,"",true));
        Body.Put(Cols([1,0],menu,Row(T(role,15,White,true),
            Badge(data.Offline?"上次角色":g.Source,!data.Offline&&!g.Reference&&g.Main!=null).Gap(9))).Gap(bottom:10),
            Panel(CoachControl(),12).Gap(bottom:12));
        if(AwaitingCoach(route)){Body.Put(Panel(Thinking(route)));return;}
        if(timeline)
        {
            Body.Put(PlanSummary(order,route));
            Body.Put(Cols([1,1],DeathCard(data.Runs).Gap(right:12),MemoryCard()).Gap(top:12));
            return;
        }
        if(choice==null)
        {
            var idle=V(T(NoMove(topic,route),21,White,true),WrapText(NoMoveReason(topic,route),White).Gap(top:10),
                Divider(),T("现在先做",13,Mint,true),T(first.Move.Short,16,White,true).Gap(top:5),
                Btn("看第一步",()=>ShowCoachTopic(CoachTopic.Now),true).Gap(top:12));
            Body.Put(topic==CoachTopic.Skill?Cols([1.1,1],Panel(idle).Gap(right:12),SkillDecision(g,null,route.Review)):Panel(idle));
            return;
        }
        var move=choice.Move;
        int position=Array.IndexOf(order,choice)+1;
        string stage=(route.Review?"下次上线  ·  ":"")+(ahead?$"第 {position} 步":"第 1 步")+"  ·  "+move.Stage;
        var next=V(Cols([1,0],T(stage,14,Mint,true),Badge(choice.FromModel?"AI 已选":"本地建议",choice.FromModel)));
        if(ahead)
            for(int i=0;i<position-1;i++)
                next.Put(WrapText((i==0?"先完成   ":"再完成   ")+order[i].Move.Short,Orange).Gap(top:7));
        next.Put(T(move.Title,22,White,true).Gap(top:8),WrapText(move.Instruction,White).Gap(top:7));
        if(route.Review)next.Put(T("按上次退出前的记录预习，开日志后自动更新。",13,Muted).Gap(top:9));
        else if(move.Key!="play"&&!ahead)
            next.Put(Row(Btn("已完成，下一步",()=>Advance(route,move,true),true),
                Btn("这步做不了",()=>Advance(route,move,false)).Gap(9)).Gap(top:12),
                T(OnlineReady?"标记完成或跳过会让 AI 重新分析，按当前费率结算。":"只更新本次建议，请在游戏里完成操作。",12,Muted).Gap(top:6));
        if(ahead)next.Put(Btn("看第一步",()=>ShowCoachTopic(CoachTopic.Now)).Gap(top:9));
        next.Put(Divider(),T(ahead?"为什么这样做":"为什么先做这一步",14,Orange,true),
            WrapText(choice.Reason,White).Gap(top:5));
        if(!route.Review&&!ahead&&move.Key!="play")next.Put(WrapText(move.Check).Gap(top:8));
        if(!route.Review&&skippedSteps.Count>0)next.Put(Cols([1,0],T(progressNote,12,Muted),
            Btn("撤销本轮标记",()=>{skippedSteps.Clear();progressNote="";StepChanged();},false,"",true)).Gap(top:7));
        AutomationProperties.SetAutomationId(next,"CoachNextStep");
        Body.Put(Cols([1.12,1],Panel(next,16).Gap(right:12),StepDetail(move,g,route)));
        if(route.Points.Summary!="")Body.Put(T((route.Review?"上次退出前    ":"")+route.Points.Summary,13,Mint,true).Gap(top:10));
        Body.Put(T("按顺序在游戏中操作。进度写入日志后，教练会自动安排下一步。",12,Muted).Gap(top:8));
    }
    FrameworkElement PlanSummary(CoachChoice[] order,CoachRoute route)
    {
        var list=V(Header("按这个顺序做",Badge(route.Review?"上线后执行":"随进度更新",true)));
        for(int i=0;i<order.Length;i++)
        {
            var choice=order[i];var item=choice.Move;
            var title=T(item.Short,16,i==0?Mint:White,true);
            var line=V(title,WrapText(choice.Reason).Gap(top:4));
            list.Put(Divider(),Cols([-52,1,0],T((i+1).ToString("00"),21,i==0?Orange:Muted,true,true),
                line.Gap(right:12),Btn(i==0?"看第一步":"查看这一步",()=>ShowCoachTopic(item.Topic==CoachTopic.Play?CoachTopic.Now:item.Topic),i==0)));
        }
        if(!order.Any(x=>x.Move.Gear!=null))list.Put(Divider(),T("装备先不换，保留当前穿戴。",14,Muted));
        list.Put(Divider(),Header("刷图记录",Btn("查看每日收益",ShowDay,false,"",true)));
        return Panel(list,18);
    }
}
