using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static Ember.Report;
using static Ember.UI;
namespace Ember;
public partial class MainWindow
{
    void Dashboard()
    {
        bool empty=data.Runs.Count==0;
        AddPointBanner(false);
        StackPanel hero=V();
        hero.VerticalAlignment=VerticalAlignment.Center;hero.HorizontalAlignment=HorizontalAlignment.Left;
        if(empty&&data.Stats.Count>0)
        {
            var stats=data.Stats;
            StackPanel Metric(string s,int id)=>V(T(s,12,Muted),T(stats.Display(id),22,White,true,true).Gap(top:5)).Gap(right:34);
            hero.Put(Row(T("角色属性快照",16,White,true),Badge($"已识别 {stats.Count} 项",true).Gap(12)),
                Row(Metric("每秒法术伤害",10103),Metric("每秒攻击伤害",10100),Metric("总生命",40900),Metric("总魔力",40910)).Gap(top:18,bottom:16),
                Row(Btn("全部属性",()=>Page(6),true),Btn("问 AI 教练",()=>Page(4)).Gap(10),T(MapStatus,13,Muted).Gap(15)));
        }
        else if(empty)
        {
            hero.Put(Row(Badge(Label,file!=null),T("火炬之光：无限   /   PC",13,Muted,true).Gap(12)),
                T(file==null?"记录每一张图的收获":MapStatus,28,White,true).Gap(top:14),
                T(MapHint,14,Muted).Gap(top:8),
                Row(Btn(file==null?"选择游戏目录":"检查日志",file==null?Folder:()=>Page(5),true,"\uE8B7"),Btn("查看示例",Demo).Gap(10)).Gap(top:21));
        }
        else if(report.EstimatedNet==null)
        {
            hero.Put(Row(T(data.Role.Level>0?$"Lv.{data.Role.Level}   {GrowthHeading()}":"本次刷图",16,White,true),Badge(Label,file!=null).Gap(12)),
                Row(T(data.Runs.Sum(r=>r.Pickups).ToString(),40,Orange,true,true),T("次拾取",15,White,true).Gap(10,9),
                    T(data.Runs.Count+" 张地图     "+Duration(report.Seconds),14,Muted,true,true).Gap(19,9)).Gap(top:10),
                T($"{report.Missing.Length} 种物品待估价，暂无可计算的净收益。",14,Muted).Gap(top:4),
                Row(Btn("查看掉落",()=>{range=0;statsView=2;Page(1);},true),Btn("装备鉴定",()=>Page(3)).Gap(9)).Gap(top:15));
        }
        else
        {
            StackPanel Metric(string s,string v,string color=White)=>V(T(s,12,Muted),T(v,21,color,true,true).Gap(top:4)).Gap(right:28);
            hero.Put(Row(T(report.Missing.Length==0?"本次净收益":"已计价净收益",15,White,true),Badge(Label,file!=null).Gap(12)),
              Row(T(Num(report.EstimatedNet),42,report.Net>=0?Orange:Red,true,true),T("初火源质",14,Orange,true).Gap(10,10)).Gap(top:6),
              Row(Metric("图内火 / 时",Num(report.Hourly),Mint),Metric("总消耗 / 火",Num(report.Expense)),Metric("地图数量",report.Maps.Length+" 张"),Metric("图内用时",Duration(report.Seconds))).Gap(top:16));
        }
        var banner=Panel(Cols([1,0],hero,LaunchActions()),24);
        banner.Background=new ImageBrush(Art("rift.png")){Stretch=Stretch.Fill};
        banner.Height=212;
        Body.Put(banner);
        AddShortcuts();
        if(data.Role.Level>0||data.Gear.Count>0)
        {
            var character=data.Role;
            Body.Put(Panel(Cols([1,0],V(T(character.Title+(character.Level>0?"    Lv."+character.Level:""),16,White,true),
                T(character.Digest(book) is {Length:>0} s?s:Growth().Main==null?Growth().Source:Growth().MainName+" · "+Growth().Source,13,Muted).Gap(top:5)),
                Row(Btn("我的角色",()=>Page(6)),Btn(character.Last!=null?"上次对比":"装备鉴定",()=>Page(3)).Gap(8),Btn("问教练",()=>Page(4),true).Gap(8))),15).Gap(top:12));
        }
        if(empty&&data.Stats.Count>0)
        {
            StackPanel Block(string title,params int[] keys)
            {
                var col=V(Title(title),Divider());
                foreach(int key in keys)
                    if(data.Stats.Get(key) is {} v)col.Put(Table([1.65,1],[v.Name,v.Value],false,Mint));
                if(col.Children.Count==2)col.Put(WrapText("打开游戏中的对应属性分页后刷新。"));
                return col;
            }
            Body.Put(Cols([1,1],Panel(Block("输出",11800,12100,12200,21000,21212,21400)).Gap(right:8),
                Panel(Block("生存",30100,30200,30300,30400,40920,41200)).Gap(8)).Gap(top:16),
                Panel(V(Header("更新快照",Btn("查看刷图示例",Demo,false,"",true)),
                     WrapText("按 B 打开背包，点「信息」，依次切换伤害、生存、其他。更换装备后请重新查看对应分页。尚未识别到地图时，不推算掉落与收益。"))).Gap(top:16));
            return;
        }
        if(empty)
        {
            var a=V(Title("连接游戏日志"),Divider());
            void Step(int i,string label,string help)=>a.Put(Cols([-45,1],T("0"+i,20,Orange,true,true),V(T(label,15,White,true),WrapText(help).Gap(top:3))).Gap(top:10,bottom:12));
            Step(1,"先选择角色进入游戏","进入角色后，在游戏设置中开启本地日志，无需上传。");
            Step(2,"自动连接或选择日志","焰镜会查找 UE_game.log。若未找到，可从安装目录中的 TorchLight\\Saved\\Logs 手动选择。");
            Step(3,"读取属性，再进图","按 B → 信息，依次打开伤害、生存、其他分页。入图后拾取物品，回城时核对本次收益。");
            Body.Put(Cols([1.48,1],Panel(a).Gap(right:15),V(
                Panel(V(Title("还没进游戏？"),WrapText("可以先输入两件装备的词条，对比换装前后的增减。也可以用示例数据体验刷图复盘。").Gap(top:12),Row(Btn("对比装备",()=>Page(3)),Btn("试用教练",()=>Page(4)).Gap(10)).Gap(top:19))),
                Panel(V(Header("数据来源",Btn("设置",()=>Page(5),false,"",true)),WrapText("自动按赛季同步易火公开行情。游戏日志留在本机，仅在你确认后向 AI 发送摘要。").Gap(top:6))).Gap(top:15)) ).Gap(top:16));
            return;
        }
        bool byPick=report.EstimatedNet==null;
        var left=V(Header(byPick?"逐图拾取":"逐图净收益",T((byPick?"拾取次数":"初火源质")+"  /  最近 "+Math.Min(20,data.Runs.Count)+" 张",12,Muted)),Chart(byPick).Gap(top:16),Divider(),
            Header("最近地图",Btn("全部记录  ›",()=>Page(1),false,"",true)));
        double[] sizes=[1.35,1,1,.9,.9];
        left.Put(Table(sizes,["地图","图内用时","掉落","消耗","净收益"],true));
        foreach(var run in data.Runs.TakeLast(4).Reverse())
        {
            var b=Btn("",()=>{range=0;statsView=1;selection=data.Runs.IndexOf(run);Page(1);},false,"",true);
            b.Padding=new(0);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Content=Table(sizes,[run.DisplayMap+(run.Closed?"":" · 进行中"),Duration(run.Seconds),Num(run.GrossEstimate(book)),Num(run.CostEstimate(book)),Num(run.Estimate(book))+(run.Unknown(book).Any()?" *":"")],false,run.Net(book)>=0?Mint:Red);
            left.Put(b);
        }
        var loot=V(Header("掉落构成",Btn("交易行情  ›",()=>Page(2),false,"",true)));
        string[] colors=[Orange,"#8C9BFF",Mint,"#EF839E","#78BAEC"];
        int n=0;
        foreach(var i in report.Loot.Take(5))
        {
            var bar=new Grid{Height=4,Background=ColorOf("#2F384B")};
            double v=report.Income>0?(double)((i.Value??0)/report.Income):0;
            bar.ColumnDefinitions.Add(new(){Width=new(v,GridUnitType.Star)});
            bar.ColumnDefinitions.Add(new(){Width=new(1-v,GridUnitType.Star)});
            bar.Children.Add(new Border{Background=ColorOf(colors[n++]),CornerRadius=new(2)});
            loot.Put(Cols([1,0,0],T(book.Name(i.Id)),T("× "+i.Count,13,Muted,true,true).Gap(8,0,18),T(i.Value!=null?Num(i.Value)+" 火":"暂无报价",14,i.Price==null?Orange:White,true)).Gap(top:10),bar.Gap(top:7));
        }
        if(!report.Loot.Any())loot.Put(T("等待本次地图的首次拾取。",14,Muted).Gap(top:10));
        var tips=V(Header("刷图建议",Btn("问 AI  ›",()=>Page(4),false,"",true)),WrapText(report.Advice(book)[0],White).Gap(top:9));
        Body.Put(Cols([1.56,1],Panel(left).Gap(right:16),V(Panel(loot),Panel(tips).Gap(top:15))).Gap(top:16));
        if(sample){Status.Text="示例数据   ·   掉落和价格仅供演练，未写入真实账本"; }
    }
    FrameworkElement Chart(bool picks)
    {
        var canvas=new Canvas {Height=128};
        var maps=data.Runs.TakeLast(20).ToArray();
        canvas.SizeChanged+=(_,_)=>{
            canvas.Children.Clear();
            decimal Value(Run r)=>picks?r.Pickups:r.Net(book);
            var max=Math.Max(1,maps.Max(Value));
            var min=Math.Min(0,maps.Min(Value));
            double W=canvas.ActualWidth,each=W/maps.Length;
            double Y(decimal v)=>14+87*(double)((max-v)/(max-min));
            foreach(decimal d in new[]{min,0,(min+max)/2,max}.Distinct())
                canvas.Put(new Line{X1=0,Y1=Y(d),X2=W,Y2=Y(d),Stroke=ColorOf(d==0?"#4C566F":Rule),StrokeThickness=1});
            for(int i=0;i<maps.Length;i++)
            {
                var r=maps[i];var v=Value(r);bool known=picks||r.Estimate(book)!=null;double y=Y(known?v:0);
                double width=Math.Min(35,each*.60),x=(i+.5)*each;
                var block=new Border{Width=width,Height=Math.Max(2,Math.Abs(y-Y(0))),CornerRadius=new(3,3,1,1),
                  Background=ColorOf(!known?Muted:v<0?Red:i==maps.Length-1?Orange:"#7085C9"),ToolTip=$"{r.DisplayMap}    {r.Pickups} 次拾取   {Num(r.Estimate(book))} 火    {Duration(r.Seconds)}",
                  Cursor=System.Windows.Input.Cursors.Hand};
                block.MouseLeftButtonUp+=(_,_)=>{range=0;statsView=1;selection=data.Runs.IndexOf(r);Page(1);};
                Canvas.SetLeft(block,x-width/2);Canvas.SetTop(block,Math.Min(y,Y(0)));canvas.Put(block);
                var label=T((data.Runs.IndexOf(r)+1).ToString(),11,Muted,false,true);
                label.Width=each;label.TextAlignment=TextAlignment.Center;Canvas.SetLeft(label,i*each);Canvas.SetTop(label,109);canvas.Put(label);
                if(each>35&&v>=0)
                {
                    var val=T(known?v.ToString("0.#"):"—",11,White,true,true);val.Width=each;val.TextAlignment=TextAlignment.Center;Canvas.SetLeft(val,i*each);Canvas.SetTop(val,y-15);canvas.Put(val);
                }
            }
        };
        return canvas;
    }
    void History(List<Run> runs)
    {
        if(runs.Count==0){Body.Put(Panel(T("这个时间范围内暂无地图记录。")));return;}
        selection=selection<0?runs.Count-1:Math.Clamp(selection,0,runs.Count-1);
        var r=runs[selection];
        var list=V(Header($"共 {runs.Count} 张",Btn("查看最新",()=>{selection=runs.Count-1;Draw();},false,"",true)),Divider());
        int start=Math.Max(0,runs.Count-(1+(runs.Count-1-selection)/15)*15);
        int end=runs.Count-((runs.Count-1-selection)/15)*15;
        for(int i=end-1;i>=start;i--)
        {
            int j=i;var x=runs[i];
            var b=Btn("",()=>{selection=j;Draw();},false,"",true);
            b.Content=Table([1.55,1,.83,1],[$"{j+1}. {x.DisplayMap}",x.Start.ToLocalTime().ToString("MM-dd HH:mm"),Duration(x.Seconds),x.Estimate(book) is decimal value?Num(value)+" 火":"暂无报价"],false,x.Net(book)>=0?Mint:Red);
            b.Background=ColorOf(i==selection?"#303956":Base);b.Padding=new(8,3,8,3);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            list.Put(b);
        }
        if(runs.Count>15)
        {
            list.Put(Row(Btn("更早",()=>{selection=Math.Max(start-1,0);Draw();}),Btn("更新",()=>{selection=Math.Min(end,runs.Count-1);Draw();}).Gap(10)).Gap(top:10));
        }
        var details=V(Header(r.DisplayMap,Badge(r.Closed?"已结束":"进行中",true)),T($"{r.Start.ToLocalTime():MM-dd HH:mm:ss}    用时 {Duration(r.Seconds)}    死亡 {r.Deaths} 次",13,Muted).Gap(top:8),Divider(),
            Header("已计价净收益",T(r.Estimate(book) is decimal net?Num(net)+" 火":"暂无报价",22,r.Net(book)<0?Red:Orange,true)),Divider());
        foreach(bool cost in new[]{false,true})
        {
            details.Put(T(cost?"开图消耗":"地图掉落",14,Muted,true).Gap(top:8,bottom:5));
            var rows=cost?r.Costs:r.Gains;
            if(rows.Count==0)details.Put(T("未记录",13,Muted).Gap(bottom:8));
            foreach(var i in rows.OrderByDescending(i=>book.Price(i.Key)*i.Value))
                details.Put(Table([1.4,1,1],[book.Name(i.Key),"× "+i.Value,book.Price(i.Key) is decimal p?Num(i.Value*p)+" 火":"暂无报价"]));
        }
        details.Put(Divider(),T($"预计手续费  {Num(r.Fee(book))} 火    ·    拾取 {r.Pickups} 次",13,Muted),Btn("查看行情",()=>Page(2)).Gap(top:14));
        Body.Put(Cols([1.25,1],Panel(list).Gap(right:16),Panel(details)));
    }
}
