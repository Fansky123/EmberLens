using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static Ember.Report;
using static Ember.UI;
namespace Ember;
public partial class MainWindow
{
    void Welcome()
    {
        bool disabled=file!=null&&data.Logging==false&&!data.Offline;
        var intro=V(T("火炬之光：无限    /    PC",13,Muted,true),
            T(disabled?"打开本地日志，继续记录":"先选角色，再开启本地日志",27,White,true).Gap(top:14),
            T("在游戏设置里打开日志，留在当前角色就行。",15,White).Gap(top:10),
            T("焰镜会自动查找日志，读到新记录就更新。",14,Muted).Gap(top:5));
        intro.VerticalAlignment=VerticalAlignment.Center;
        var banner=Panel(Cols([1,0],intro,LaunchActions()),24);
        banner.Background=new ImageBrush(Art("rift.png")){Stretch=Stretch.Fill};
        banner.MinHeight=194;
        var connect=V(Title("连接后怎么开始"),Divider());
        void Step(int i,string title,string help)=>connect.Put(Cols([-40,1],T("0"+i,19,Orange,true,true),
            V(T(title,15,White,true),WrapText(help).Gap(top:4))).Gap(top:7,bottom:10));
        Step(1,"打开背包，读取角色属性","按 B 打开背包，点「信息」，依次查看伤害、生存和其他。");
        Step(2,"打开「加点助手」","先看下一步点哪里。技能和天赋会随游戏写入的记录逐步补全。");
        Step(3,"进图后看「刷图收益」","自动记录用时、掉落和消耗。打开悬浮窗，玩的时候也能看到。");
        var connectHelp=V(Title("已开启日志，还没连上？"),
            WrapText("先重新查找。仍找不到时，选择游戏安装目录。").Gap(top:8),
            Row(Btn("重新查找日志",()=>Search(true)),Btn("选择游戏目录",Folder).Gap(9)).Gap(top:13));
        var local=V(Title("先体验免费功能"),WrapText("无需登录。示例不会写入你的刷图记录。").Gap(top:8),
            Row(Btn("查看示例",Demo),Btn("手动对比词条",()=>OpenEquipment(1)).Gap(9)).Gap(top:13));
        Body.Put(banner,Cols([1.36,1],Panel(connect).Gap(right:15),
            V(Panel(connectHelp),Panel(local).Gap(top:13))).Gap(top:16));
    }
    void Dashboard()
    {
        bool empty=data.Runs.Count==0;
        if(!sample&&(file==null||empty&&data.Logging==false&&!data.Offline)){Welcome();return;}
        AddShortcuts();
        StackPanel hero=V();
        hero.VerticalAlignment=VerticalAlignment.Center;hero.HorizontalAlignment=HorizontalAlignment.Left;
        if(empty&&data.Stats.Count>0)
        {
            var stats=data.Stats;
            StackPanel Metric(string s,int id)=>V(T(s,12,Muted),T(stats.Display(id),22,White,true,true).Gap(top:5)).Gap(right:34);
            hero.Put(Row(T("角色属性快照",16,White,true),Badge($"已识别 {stats.Count} 项",true).Gap(12)),
                Row(Metric("每秒法术伤害",10103),Metric("每秒攻击伤害",10100),Metric("总生命",40900),Metric("总魔力",40910)).Gap(top:18,bottom:16),
                Row(Btn("查看角色属性",()=>OpenDetails(6)),T(MapStatus,13,Muted).Gap(15)));
        }
        else if(empty)
        {
            hero.Put(Row(Badge(Label,file!=null),T("火炬之光：无限   /   PC",13,Muted,true).Gap(12)),
                T(MapStatus,25,White,true).Gap(top:14),
                T(MapHint,14,Muted).Gap(top:8),
                Row(Btn("查看连接状态",()=>OpenSettings(0)),Btn("查看示例",Demo).Gap(10)).Gap(top:21));
        }
        else if(report.EstimatedNet==null)
        {
            hero.Put(Row(T(data.Role.Level>0?$"Lv.{data.Role.Level}   {GrowthHeading()}":"本次刷图",16,White,true),Badge(Label,file!=null).Gap(12)),
                Row(T(data.Runs.Sum(r=>r.Pickups).ToString(),40,Orange,true,true),T("次拾取",15,White,true).Gap(10,9),
                    T(data.Runs.Count+" 张地图     "+Duration(report.Seconds),14,Muted,true,true).Gap(19,9)).Gap(top:10),
                T($"{report.Missing.Length} 种物品待估价，暂无可计算的净收益。",14,Muted).Gap(top:4),
                Row(Btn("查看掉落",()=>{range=0;statsView=2;Page(1);},true),Btn("对比背包装备",()=>OpenEquipment(0)).Gap(9)).Gap(top:15));
        }
        else
        {
            StackPanel Metric(string s,string v,string color=White)=>V(T(s,12,Muted),T(v,21,color,true,true).Gap(top:4)).Gap(right:28);
            hero.Put(Row(T(report.Missing.Length==0?"本次净收益":"已计价净收益",15,White,true),Badge(Label,file!=null).Gap(12)),
              Row(T(Num(report.EstimatedNet),42,report.Net>=0?Orange:Red,true,true),T("初火源质",14,Orange,true).Gap(10,10)).Gap(top:6),
              Row(Metric("每小时收益（火）",Num(report.Hourly),Mint),Metric("总消耗（火）",Num(report.Expense)),Metric("地图数量",report.Maps.Length+" 张"),Metric("图内用时",Duration(report.Seconds))).Gap(top:16));
        }
        var banner=Panel(Cols([1,0],hero,LaunchActions()),24);
        banner.Background=new ImageBrush(Art("rift.png")){Stretch=Stretch.Fill};
        banner.MinHeight=191;
        Body.Put(banner);
        if(data.Role.Level>0||data.Gear.Count>0)
        {
            var character=data.Role;
            Body.Put(Panel(Cols([1,0],V(T(character.Title+(character.Level>0?"    Lv."+character.Level:""),16,White,true),
                T(character.Digest(book) is {Length:>0} s?s:Growth().Main==null?Growth().Source:Growth().MainName+" · "+Growth().Source,13,Muted).Gap(top:5)),
                Row(Btn("查看角色",()=>Page(6)),Btn("查看装备对比",()=>OpenEquipment(0)).Gap(8),Btn("查看每日收益",ShowDay).Gap(8))),15).Gap(top:12));
        }
        if(empty&&data.Stats.Count>0)
        {
            StackPanel Block(string title,params int[] keys)
            {
                var col=V(Title(title),Divider());
                foreach(int key in keys)
                    if(data.Stats.Get(key) is {} v)col.Put(Table([1.65,1],[v.Name,v.Value],false,Mint));
                if(col.Children.Count==2)col.Put(WrapText("在游戏中打开对应的属性页，焰镜会自动更新。"));
                return col;
            }
            Body.Put(Cols([1,1],Panel(Block("输出",11800,12100,12200,21000,21212,21400)).Gap(right:8),
                Panel(Block("生存",30100,30200,30300,30400,40920,41200)).Gap(8)).Gap(top:16),
                Panel(V(Header("如何更新属性",Btn("查看刷图示例",Demo,false,"",true)),
                     WrapText("按 B 打开背包，点「信息」，依次切换伤害、生存、其他。更换装备后请重新查看对应分页。尚未识别到地图时，不推算掉落与收益。"))).Gap(top:16));
            return;
        }
        if(empty)
        {
            Body.Put(Panel(V(Title("查看角色属性"),WrapText("在游戏中按 B 打开背包，点「信息」，依次查看伤害、生存和其他。读取到的属性会显示在「我的角色」。").Gap(top:9),
                Btn("查看我的角色",()=>Page(6)).Gap(top:12))).Gap(top:14));
            return;
        }
        bool byPick=report.EstimatedNet==null;
        var left=V(Header(byPick?"逐图拾取":"逐图净收益",T((byPick?"拾取次数":"初火源质")+"  /  最近 "+Math.Min(20,data.Runs.Count)+" 张",12,Muted)),T("点击柱形查看这张地图的收支。",12,Muted).Gap(top:4),Chart(byPick).Gap(top:6),Divider(),
            Header("最近地图",Btn("查看全部地图  ›",()=>{range=0;statsView=1;selection=-1;Page(1);},false,"",true)));
        double[] sizes=[1.35,1,1,.9,.9];
        left.Put(Table(sizes,["地图","图内用时","掉落","消耗","净收益"],true));
        foreach(var run in data.Runs.TakeLast(4).Reverse())
        {
            var b=Btn("",()=>{range=0;statsView=1;selection=data.Runs.IndexOf(run);Page(1);},false,"",true);
            b.Describe("查看"+run.DisplayMap+"收支","查看这张地图的掉落与开图消耗");b.Padding=new(0);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Content=Table(sizes,[run.DisplayMap+(run.Closed?"":" · 进行中"),Duration(run.Seconds),Num(run.GrossEstimate(book)),Num(run.CostEstimate(book)),Num(run.Estimate(book))+(run.Unknown(book).Any()?" *":"")],false,run.Net(book)>=0?Mint:Red);
            left.Put(b);
        }
        var loot=V(Header("掉落构成",Btn("查物品价格  ›",OpenPrices,false,"",true)));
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
        var tips=V(Header("刷图建议",Btn("打开 AI 教练  ›",()=>Page(4),false,"",true)),WrapText(report.Advice(book)[0],White).Gap(top:9));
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
        var list=V(Header($"共 {runs.Count} 张",Btn("查看最新一张",()=>{selection=runs.Count-1;Draw();},false,"",true)),Divider());
        int start=Math.Max(0,runs.Count-(1+(runs.Count-1-selection)/15)*15);
        int end=runs.Count-((runs.Count-1-selection)/15)*15;
        for(int i=end-1;i>=start;i--)
        {
            int j=i;var x=runs[i];
            var b=Btn("",()=>{selection=j;Draw();},false,"",true);
            b.Content=Table([1.55,1,.83,1],[$"{j+1}. {x.DisplayMap}",x.Start.ToLocalTime().ToString("MM-dd HH:mm"),Duration(x.Seconds),x.Estimate(book) is decimal value?Num(value)+" 火":"暂无报价"],false,x.Net(book)>=0?Mint:Red);
            b.Describe($"第 {j+1} 张 {x.DisplayMap}","查看这张地图的收支");b.Background=ColorOf(i==selection?"#303956":Base);b.Padding=new(8,3,8,3);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            list.Put(b);
        }
        if(runs.Count>15)
        {
            var earlier=Btn("较早的记录",()=>{selection=Math.Max(start-1,0);Draw();});
            var newer=Btn("较新的记录",()=>{selection=Math.Min(end,runs.Count-1);Draw();});
            earlier.IsEnabled=start>0;newer.IsEnabled=end<runs.Count;
            list.Put(Row(earlier,newer.Gap(10)).Gap(top:10));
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
        details.Put(Divider(),T($"预计手续费  {Num(r.Fee(book))} 火    ·    拾取 {r.Pickups} 次",13,Muted),Btn("查物品价格",OpenPrices).Gap(top:14));
        Body.Put(Cols([1.25,1],Panel(list).Gap(right:16),Panel(details)));
    }
}
