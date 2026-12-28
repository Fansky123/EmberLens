using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Ember.Report;
using static Ember.UI;
namespace Ember;

public partial class MainWindow
{
    string before="",after="",comparison="",sessionKey="",filter="";
    internal string reply="",question="";
    BitmapSource? image;
    CancellationTokenSource? cancel;
    int pricePage;
    // Only update this card when the decision arrives. Keep typed affixes,
    // filters, keyboard focus and the user's scroll position intact.
    FrameworkElement CoachSummary(bool equipment)
    {
        var panel=V();
        void Fill()
        {
            panel.Children.Clear();
            var route=RouteForCoach();var order=CurrentPlan(route);
            var step=equipment?order.FirstOrDefault(x=>x.Move.Gear!=null):order[0];
            bool wait=AwaitingCoach(route);
            string heading=wait?equipment?"AI 正在核对换装":"AI 正在选择下一步":
                step==null?"保留当前装备":(step.FromModel?"AI 已选":"本地建议")+"  ·  第 "+(Array.IndexOf(order,step)+1)+" 步  ·  "+step.Move.Short;
            string detail=wait?equipment?"先不换装备，稍后会在这里显示结论。":"教练正在安排加点和换装顺序。":
                step==null?NoMoveReason(CoachTopic.Gear,route):step==order[0]?step.Move.Instruction:
                "先完成「"+order[0].Move.Short+"」。轮到这件时再换。";
            panel.Put(Header(heading,Btn(equipment?"看换装步骤":"看第一步",
                ()=>ShowCoachTopic(equipment?CoachTopic.Gear:CoachTopic.Now),false,"",true)),WrapText(detail,White).Gap(top:6));
        }
        refreshGuide=Fill;Fill();
        return Panel(panel,16);
    }
    int equipmentView;
    void OpenEquipment(int section)
    {
        equipmentView=section;
        Page(3);
    }
    void Equipment()
    {
        Body.Put(Switches([(0,"背包装备对比"),(1,"手动对比词条"),(2,"计算打造成本")],equipmentView,
            index=>{equipmentView=index;Draw();Scroll.ScrollToTop();}).Gap(bottom:10));
        if(equipmentView==2){CraftPlan();return;}
        if(equipmentView==1){CompareAffixes();return;}
        if(OnlineReady)Body.Put(CoachSummary(true).Gap(bottom:14));
        if(!OnlineReady)
        {
            var priority=Investment.Rank(VisibleSwaps(),book,prefs.Budget,Growth().NeedsDefense).FirstOrDefault();
            var reason=priority!=null?$"{priority.Verdict}  ·  {ItemLabel(priority.Choice)}    {priority.Funding}    {priority.Choice.Change}":
                data.Offline?"这是上次游戏的对比记录。进入角色后打开背包，再查看想换的装备。":
                file==null&&!sample?"先进入角色，打开游戏本地日志。还没进游戏也可以手动对比两件装备的词条。":
                "在游戏里按 B 打开背包，查看一件新装备。读到伤害和防御的变化后，这里会显示结果。";
            Body.Put(Panel(V(Header(priority==null?"暂时保留现装":"先看这件装备",Btn("查看换装预算和排序",()=>OpenDetails(10),false,"",true)),
                WrapText(reason,White).Gap(top:5)),16).Gap(bottom:14));
        }
        SwapCard();
        AnalysisCard();
    }
    void CompareAffixes()
    {
        var a=Input(before,126);var b=Input(after,126);
        var info=T(comparison==""?"输入两件装备的词条后，点击「计算换装变化」。":comparison,14,White);
        void Edit(){comparison="";info.Text="词条已修改，点击「计算换装变化」重新计算。";}
        a.TextChanged+=(_,_)=>{before=a.Text;Edit();};
        b.TextChanged+=(_,_)=>{after=b.Text;Edit();};
        Body.Put(Panel(V(Header("换上新装备会变多少？",Badge("本地计算，免费",true)),
            WrapText("每行输入一个词条和数值，两边使用相同的名称和单位。").Gap(top:6,bottom:14),
            Cols([1,1],V(T("身上穿的装备",14,White,true).Gap(bottom:8),PromptBox(a,"当前装备词条","最大生命 120\n冰冷抗性 18%")).Gap(right:7),
                V(T("想换上的装备",14,White,true).Gap(bottom:8),PromptBox(b,"新装备词条","最大生命 155\n冰冷抗性 22%")).Gap(7)),
            Row(Btn("计算换装变化",()=>{comparison=Coach.Compare(before,after);info.Text=comparison;},true),
                Btn("把对比带到 AI 教练",()=>AskAbout("结合我的流派、预算、词条和面板，直接决定这件换不换。只给一个结论，写出操作和最关键的原因。证据不足就保留现装。")).Gap(11),
                T("先填好问题，点发送后才计费。",13,Muted).Gap(12)).Gap(top:14),
            Divider(),Title("换装前后变化").Gap(bottom:8),info)));
    }
}
