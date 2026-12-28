using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using static Ember.UI;

namespace Ember;

public partial class MainWindow
{
    Border TalentPreview(NodeOption choice,Character role,bool guided=false)
    {
        var node=choice.Node;
        string action=data.Offline?"上次游戏记录。重新进入游戏后再核对点数。":
            data.Logging==false?"日志已关闭。恢复同步后再核对可用点数。":
            !role.Points.Known?"点数待同步。有空余天赋点时，在这里加 1 点。":
            !role.Points.Talent?"暂未提示有普通天赋点。获得下一点后再投入。":
            choice.Spent==0?"对照下方位置，在游戏内给这个节点加 1 点。":"在已点亮的这个节点上再加 1 点。";
        bool ready=!data.Offline&&data.Logging!=false&&role.Points.Talent;
        var heading=Cols([1,0],T(node.Effect,17,White,true),
            Badge(guided?"橙点位置":ready?"下一点":"加点预览",ready).Gap(8));
        var target=Cols([1,0],T(node.Name+"    "+node.Location,14,Orange,true),
            T($"{choice.Spent} → {choice.Spent+1} / {node.Max}",16,Mint,true).Gap(6));
        var card=V(heading,target.Gap(top:8));
        if(guided)card.Put(TalentMap(node,role).Gap(top:9,bottom:9));
        else card.Put(WrapText(action,ready?White:Muted).Gap(top:4),Divider());
        var gate=node.Gate==0?"无点数门槛":$"需要 {node.Gate} 点，已满足";
        card.Put(T($"本板已投 {choice.Invested} 点    ·    {gate}",14,White));
        if(node.Parent==0)card.Put(T("无指定前置节点",14,Muted).Gap(top:7));
        else
        {
            var pre=TalentNode.All[node.Parent];
            int spent=role.Talents.GetValueOrDefault(pre.Id);
            card.Put(Cols([1,0],T($"前置    {pre.Location}    {pre.Effect}",14,White),
                T($"已满 {spent}/{pre.Max}",13,Mint,true).Gap(6)).Gap(top:7));
        }
        if(!guided)card.Put(TalentMap(node,role).Gap(top:13));
        return guided?Panel(card,16):Panel(card);
    }

    // Layout uses the same row and column as the in-game node reference.
    static Border TalentMap(TalentNode selected,Character role)
    {
        var board=TalentNode.All.Values.Where(n=>n.Board==selected.Board).ToArray();
        var map=new Canvas{Width=298,Height=121,HorizontalAlignment=HorizontalAlignment.Center};
        AutomationProperties.SetAutomationId(map,"TalentMap");
        AutomationProperties.SetName(map,selected.Name+"  "+selected.Location+"  "+selected.Effect);
        static double X(int column)=>32+(column-1)*42;
        static double Y(int row)=>26+(row-1)*21;
        void Add(FrameworkElement item,double x,double y)
        {
            Canvas.SetLeft(item,x);Canvas.SetTop(item,y);
            map.Children.Add(item);
        }
        for(int col=1;col<=7;col++)
            Add(T(col.ToString(),11,col==selected.Column?Orange:Muted,true),X(col)-3,0);
        for(int row=1;row<=5;row++)
            Add(T(row.ToString(),11,row==selected.Row?Orange:Muted,true),3,Y(row)-8);
        var line=ColorOf("#41506A");
        var active=ColorOf(Orange);
        var spent=ColorOf(Mint);
        var empty=ColorOf("#34415A");
        var border=ColorOf("#667890");
        foreach(var n in board.Where(n=>n.Parent>0).OrderBy(n=>n.Id==selected.Id))
        {
            var pre=TalentNode.All[n.Parent];
            bool highlighted=n.Id==selected.Id;
            map.Children.Add(new Line{
                X1=X(pre.Column),Y1=Y(pre.Row),X2=X(n.Column),Y2=Y(n.Row),
                Stroke=highlighted?active:line,StrokeThickness=highlighted?2.5:1.4,IsHitTestVisible=false});
        }
        foreach(var n in board)
        {
            int used=role.Talents.GetValueOrDefault(n.Id);
            bool pick=n.Id==selected.Id;
            double size=pick?15:10;
            var dot=new Ellipse{Width=size,Height=size,Fill=pick?active:used>0?spent:empty,
                Stroke=pick||n.Id==selected.Parent?active:used>0?spent:border,
                StrokeThickness=n.Id==selected.Parent?2:1,
                ToolTip=$"{n.Location}    {n.Effect}"+(used>0?$"    已投 {used}/{n.Max}":"")};
            AutomationProperties.SetAutomationId(dot,"TalentNode-"+n.Id);
            AutomationProperties.SetName(dot,(pick?"已选  ":n.Id==selected.Parent?"前置  ":"")+dot.ToolTip);
            Add(dot,X(n.Column)-size/2,Y(n.Row)-size/2);
        }
        return Panel(V(Cols([1,0],T("节点位置示意",12,Muted,true),
            Row(T("●  已选",12,Orange),T("●  已投入",12,Mint).Gap(14))),map.Gap(top:3)),10,"#111827");
    }
}
