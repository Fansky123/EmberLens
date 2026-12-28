using System.Windows;
using System.Windows.Controls;
using static Ember.UI;
using static Ember.Report;

namespace Ember;

public partial class MainWindow
{
    DateTime? reportDay;
    DateTime alertExpires;
    void ShowDay(){statsView=4;reportDay=null;Page(1);}
    Run[] AllRuns()=>archive.Choose(data,-1,DateTime.Today);
    NavigatorPlan Route()=>NavigatorPlan.Build(data.Runs,book,prefs.Budget);
    BuildMemory? Memory()
    {
        if(!prefs.UseHistory||!sample&&data.Season<=0)return null;
        var c=data.Role;
        var skill=Coach.Primary(c,focusSkill);
        return skill is {Slot:>0}?BuildMemory.Read(AllRuns(),c.Hero,c.Trait,skill.Id,prefs.ForgetBefore):null;
    }
    DropEvent[] Valuable()
    {
        if(loading||file?.Pending==true||data.Offline||data.Logging==false||sample)return [];
        return DropWatch.Select(data.Drops,book,prefs.DropMinimum,DateTime.UtcNow);
    }
    void GoalButtons(StackPanel bar)
    {
        foreach(var (goal,title) in new[]{(GrowthGoal.Balanced,"均衡"),(GrowthGoal.Clear,"清图"),(GrowthGoal.Damage,"攻坚"),(GrowthGoal.Survival,"生存")})
            bar.Put(TabButton(title,goal==growthGoal,()=>{growthGoal=goal;Draw();}).Gap(7));
    }
    void AddShortcuts()
    {
        if(!prefs.LiveCoach){AddPointBanner(false);return;}
        var route=RouteForCoach();
        var choice=CurrentStep(route);
        bool waiting=AwaitingCoach(route);
        string source=waiting?"AI 正在分析":!route.Active?data.Offline?"上次游戏":"连接状态":
            choice.FromModel?"AI 已选":OnlineReady?"本地建议 · AI 暂不可用":"本地建议";
        string action=waiting?"正在选择下一步，请稍候。":route.Active?choice.Move.Short:
            data.Offline?"再次进入角色后，焰镜会接着指导你。":data.Logging==false?"进入角色后在游戏设置里开启本地日志。":"在游戏里打开背包，点「信息」查看角色属性。";
        string target=!route.Active?(data.Offline?"查看带练设置":"查看连接状态"):waiting?"查看带练进度":choice.Move.Topic switch{
            CoachTopic.Talent=>"查看加点位置",CoachTopic.Skill=>"查看技能步骤",CoachTopic.Gear=>"查看换装步骤",_=>"查看下一步"};
        var next=Btn(target,()=>{
            if(!route.Active){if(data.Offline)Page(4);else OpenSettings(0);}
            else PlanMode(false);
        },route.Active&&!waiting).Describe(target,"","HomeNext");
        var guide=Panel(Cols([0,1,0],Badge(source,choice.FromModel),T(action,16,White,true).Gap(14,0,14),next),15);
        guide.Background=ColorOf("#20283B");
        Body.Put(guide.Gap(bottom:13));
    }
    void RoadmapPage()
    {
        if(OnlineReady){GuidedPage(true);return;}
        var goals=Row();GoalButtons(goals);
        var g=Growth();
        var plan=Roadmap.Build(data,g,Route(),VisibleSwaps(),prefs.Budget,growthGoal);
        var head=V(Cols([1,0],T(plan.Target,21,White,true),goals),WrapText(g.Strategy,Muted).Gap(top:6));
        if(g.Choices.Length>1)
        {
            var skills=new WrapPanel();
            foreach(var choice in g.Choices)
                skills.Put(Btn(book.Name(choice.Id),()=>{focusSkill=choice.Id;Draw();},g.Main?.Id==choice.Id).Gap(right:7,top:10));
            head.Put(skills);
        }
        Body.Put(Panel(head,18));
        var route=V(Header("从开荒到成型",Btn("带到 AI 教练提问",()=>AskAbout(plan.Prompt),true)));
        int i=0;
        foreach(var step in plan.Steps)
        {
            var n=i++;
            var row=V(Cols([1,0],T(step.Name,15,White,true),T(step.Status+"  ›",12,step.Done?Mint:Orange,true)),WrapText(step.Action).Gap(top:4));
            route.Put(Divider(),LineButton(Cols([-40,1],T($"{n+1:00}",19,step.Done?Mint:Orange,true,true),row),()=>{
                if(n==0||n==1)OpenGrowth(true);else if(n==2)OpenGrowth(false);else if(n==3)OpenEquipment(0);else ShowDay();
            }).Describe("查看"+step.Name+"的步骤",n<2?"查看技能升级和连接。":n==2?"查看天赋加点位置。":n==3?"查看背包装备对比。":"查看每日收益。"));
        }
        var nav=Route();
        var side=V(Panel(V(Header("下一张图",Btn("查看每日收益",ShowDay,false,"",true)),T(nav.Next,16,Mint,true).Gap(top:6),WrapText(nav.Why).Gap(top:8))),
            DeathCard(data.Runs).Gap(top:13),MemoryCard().Gap(top:13));
        Body.Put(Cols([1.36,1],Panel(route).Gap(right:14),side).Gap(top:14));
        InvestmentPanel(plan.Upgrades);
    }
    void InvestmentPanel(Investment[]? values=null)
    {
        var rows=values??Investment.Rank(VisibleSwaps(),book,prefs.Budget,Growth().NeedsDefense);
        var list=V(Header("换装性价比",Btn(prefs.Budget is decimal budget?$"修改预算（{Num(budget)} 火）":"设置初火预算",()=>OpenSettings(2),false,"",true)));
        if(rows.Length==0)list.Put(WrapText("在游戏里查看候选装备。只排列当前面板有提升、另一项未下降的候选。").Gap(top:6));
        else
        {
            double[] w=[1.5,1.25,1.9,1.45,1.85,1.1];
            list.Put(Table(w,["名称","位置","面板增幅","投入","每火增幅 % 攻 / 防","建议"],true));
            var items=V();
            foreach(var row in rows)
            {
                var x=row.Choice;
                items.Put(LineButton(Table(w,[ItemLabel(x),x.Place,x.Change,row.Funding,row.Efficiency,row.Verdict],false,row.Affordable?Mint:Orange,false),
                    ()=>ShowText($"{ItemLabel(x)}    {x.Place}    {x.Part}\n{x.Trial.Summary}\n{Guidance.Value(data,x.Trial)}\n先核对词缀、抗性和技能适配，再做决定。")).Describe("查看"+ItemLabel(x)+"的换装成本","查看这件装备的变化和估价依据。"));
            }
            list.Put(Scrolling(items,200),WrapText("背包优先，不重复计算购入价。仅对有同名传奇报价的预览计算每火增幅。目标项权重为另一项的两倍，分别比较每件，提升不能相加。").Gap(top:12));
        }
        Body.Put(Panel(list,16).Describe("换装预算和排序","","InvestmentPanel").Gap(top:14));
    }
    Border MemoryCard()
    {
        var memo=Memory();
        var group=V(Header("教练记忆",Badge(!prefs.UseHistory?"已关闭":prefs.ShareHistory?"可随提问发送":"仅本机",prefs.UseHistory)));
        group.Put(WrapText(!prefs.UseHistory?"启用后，结合本机同赛季、同英雄特性和主技能的刷图习惯给建议。":
            memo?.Text??"读到相同英雄特性、已装备主技能和至少 3 张完整地图后生成。按流派汇总，不区分同流派的不同角色。").Gap(top:9));
        void Options()
        {
            var local=new CheckBox{Content="用本机历史生成建议",IsChecked=prefs.UseHistory,Foreground=ColorOf(White)};
            var share=new CheckBox{Content="手动提问时附上习惯摘要",IsChecked=prefs.ShareHistory&&prefs.UseHistory,IsEnabled=prefs.UseHistory,Foreground=ColorOf(White)};
            void Changed()
            {
                prefs.UseHistory=local.IsChecked==true;
                prefs.ShareHistory=prefs.UseHistory&&share.IsChecked==true;Save();Draw();
            }
            local.Click+=(_,_)=>Changed();share.Click+=(_,_)=>Changed();
            group.Put(local.Gap(top:13),share.Gap(top:11),Btn("从现在重新记录习惯",()=>{
                prefs.ForgetBefore=DateTime.UtcNow;Save();Draw();
            },false,"",true).Gap(top:8),T("只影响教练参考的历史习惯。保留刷图记录，不增加提问次数。",12,Muted).Gap(top:4));
        }
        if(!sample)Options();else group.Put(T("示例数据不计入个人记忆。",12,Orange).Gap(top:9));
        return Panel(group);
    }
    Border DeathCard(IEnumerable<Run> maps)
    {
        var rows=maps.Where(r=>r.Deaths>0).OrderByDescending(r=>r.Start).ToArray();
        var list=V(Header("死亡复盘",Badge($"{rows.Sum(x=>x.Deaths)} 次",rows.Length==0)));
        if(rows.Length==0)list.Put(WrapText("暂无死亡记录。出现死亡时，保留最近读取的生存面板用于排查。").Gap(top:9));
        else
        {
            foreach(var r in rows.Take(3))
            {
                var fall=r.Falls.LastOrDefault();
                list.Put(Divider(),T($"{r.MapLabel}    ·    {r.Deaths} 次",14,White,true),
                    WrapText(fall==null?"该图仅记录了死亡次数。":$"{fall.At.ToLocalTime():HH:mm:ss}    "+fall.Findings()).Gap(top:5));
                if(fall!=null&&!OnlineReady)list.Put(T(fall.Suggestion,13,Orange).Gap(top:6));
            }
            list.Put(T("每图显示最近一次。面板只提供排查方向，无法确定致死伤害来源。",12,Muted).Gap(top:10));
        }
        return Panel(list);
    }
    void DailyPage()
    {
        var rows=AllRuns();
        var today=DateTime.Today;
        var date=reportDay??today;
        var dates=rows.Select(r=>r.Start.ToLocalTime().Date).Where(x=>x<=today).Append(today).Distinct().Order().ToList();
        var prev=dates.LastOrDefault(x=>x<date);
        var next=dates.FirstOrDefault(x=>x>date);
        UpdateExport(rows.Count(r=>r.Start.ToLocalTime().Date==date),date.ToString("yyyy-MM-dd"));
        var current=DayRecord.For(date,rows,book);
        var prior=DayRecord.For(date.AddDays(-1),rows,book);
        var r=current.Counted;
        void SetDay(DateTime day){reportDay=day==today?null:day;Draw();}
        var back=Btn("‹  上个有记录的日期",()=>SetDay(prev));back.IsEnabled=prev!=default;
        var forward=Btn("下个日期  ›",()=>SetDay(next));forward.IsEnabled=next!=default;
        var list=V(Cols([1,0],T($"{date:yyyy.MM.dd}   每日收益",20,White,true),Row(back,forward.Gap(6),Btn("今天",()=>SetDay(today),true).Gap(6))),
            T(current.Summary,17,Mint,true).Gap(top:12),
            Cols([1,1,1,1],Tile("掉落 / 火",Num(r.Income)).Gap(right:6),Tile("开图成本 / 火",Num(r.Expense)).Gap(right:6),
                Tile("预计手续费 / 火",Num(r.Fees)).Gap(right:6),Tile("图内用时",Duration(r.Seconds))).Gap(top:14),
            WrapText(current.Trend(prior),White).Gap(top:12),T(current.Excluded,13,Orange).Gap(top:7));
        if(r.Loot.FirstOrDefault() is {} top)list.Put(WrapText($"掉落贡献最高    {book.Name(top.Id)} × {top.Count}   ·   {Num(top.Value)} 火，未扣手续费。").Gap(top:7));
        Body.Put(Panel(list));
        var route=Route();
        var left=V(Header("本次路线建议",Btn("带到 AI 教练提问",()=>AskAbout("按本次已结算的地图，结合去最高单图时薪、死亡率和预算列出下一轮测试路线。"),false,"",true)),
            T(route.Next,17,Mint,true).Gap(top:6),WrapText(route.Why).Gap(top:8));
        double[] widths=[1.5,1.22,1,1.12,1];
        if(route.Candidates.Length>0)
        {
            left.Put(Divider(),Table(widths,["地图","去掉最高后","零死亡","均耗 / 火","平均用时"],true));
            foreach(var row in route.Candidates.Take(8))left.Put(Table(widths,[row.Name,Num(row.Stable),$"{row.SafeMaps}/{row.Maps}",Num(row.TypicalCost),Duration(row.Seconds)],false,Mint,false));
        }
        left.Put(Divider(),T("按本次最近 90 张记录，每图取最近 12 张。至少 3 张且价格齐全。去掉收益最高的那张后计算时薪，再结合零死亡比例排名。隐藏单图超预算的路线。",13,Muted),
            T("日报按本机开图日期归档，以当前有效报价重算，包含同赛季各角色。左右按钮切换有记录的日期。",13,Muted).Gap(top:9));
        Body.Put(Cols([1.38,1],Panel(left).Gap(right:13),DeathCard(rows.Where(x=>x.Start.ToLocalTime().Date==date))).Gap(top:13));
    }
}
