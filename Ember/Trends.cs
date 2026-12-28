using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using static Ember.UI;
using static Ember.Report;
namespace Ember;
public partial class MainWindow
{
    int marketTab,days=1;
    string alertNote="";
    string WatchKey(int id)=>book.Season+"/"+id;
    void RecordQuotes()
    {
        if(sample||capture||book.Season<=0)return;
        tape.Capture(book);
        bool changed=false;
        var notices=new List<string>();
        foreach(var (key,limit) in prefs.Alerts.ToArray())
        {
            if(limit==null||!key.StartsWith(book.Season+"/"))continue;
            int id=LogReader.Number(key.Split('/').Last());
            var price=book.Price(id);
            int state=limit.Check(price);
            if(state==limit.State)continue;
            prefs.Alerts[key]=limit with {State=state};changed=true;
            if(state!=0)notices.Add($"{book.Name(id)} {Num(price)} 火，已{(state<0?"跌至下限":"达到上限")}");
        }
        if(changed)Save();
        if(notices.Count>0)
        {
            alertNote=string.Join("  ·  ",notices.Take(3))+(notices.Count>3?$" 等 {notices.Count} 条提醒":"");
            RefreshStatus();UpdateOverlay();NotifyPrice(alertNote);
        }
    }
    void Trends()
    {
        refreshPrices=Draw;
        if(sample||data.Season<=0)
        {
            Body.Put(Panel(V(Title("等待赛季行情"),WrapText(sample?"演练数据不会写入真实行情历史。退出示例后查看角色赛季。":"角色赛季确认后，开始保存真实采样并跟踪到价提醒。可以先到「查物价」看现价。").Gap(top:10))));return;
        }
        if(tape.Failed)Body.Put(T("历史报价部分读写失败，当前样本可能不完整。",13,Red));
        if(alertNote!="")Body.Put(Header(alertNote,Btn("关闭本次提示",()=>{alertNote="";Draw();},false,"",true)).Gap(bottom:10));
        Body.Put(Cols([1,0],T($"赛季 {data.Season}    ·    {book.Now.ToLocalTime():MM-dd HH:mm}    ·    本机采集",13,Muted),
            Switches([(1,"24 小时"),(7,"7 天"),(30,"30 天")],days,i=>{days=i;Draw();})).Gap(bottom:11));
        void Select(int id){focusId=id;marketTab=1;Draw();}
        if(marketTab==2)
        {
            var ranked=tape.Ranked(days,book).ToArray();
            Border Side(string name,IEnumerable<Movement> list,string color)
            {
                var rows=V(Title(name),Divider(),Table([1.4,1,1],["物品","现价 / 火","区间涨跌"],true));
                foreach(var m in list.Take(20))
                    rows.Put(LineButton(Table([1.4,1,1],[book.Name(m.Id),Num(book.Price(m.Id)),m.Percent?.ToString("+0.##;-0.##;0")+"%"],false,color),()=>Select(m.Id)));
                if(rows.Children.Count==3)rows.Put(WrapText("暂无符合条件的物品。需要两个不同时间的有效样本。"));
                return Panel(rows);
            }
            Body.Put(Cols([1,1],Side("涨幅前 20",ranked.Where(r=>r.Percent>0),Mint).Gap(right:14),
                Side("跌幅前 20",ranked.Where(r=>r.Percent<0).Reverse(),Red)),
                WrapText("比较所选时段内首末观测价，仅展示最新报价仍有效的物品。样本跨度可能不足完整区间，点击查看实际起止时间。").Gap(top:13));return;
        }
        if(marketTab==3)
        {
            var list=V(Header("我的关注",Badge("本机提醒",true)),Divider());
            double[] widths=[1.6,1,1,1,1,1.2];
            list.Put(Table(widths,["物品","当前","低于等于","高于等于","涨跌","状态"],true));
            foreach(var (key,threshold) in prefs.Alerts.Where(k=>k.Key.StartsWith(book.Season+"/")))
            {
                if(threshold==null)continue;
                int id=LogReader.Number(key.Split('/').Last());
                var p=book.Price(id);var move=tape.Get(id,days,book);
                list.Put(LineButton(Table(widths,[book.Name(id),Num(p),Num(threshold.Low),Num(threshold.High),
                    move.Percent is {} delta?Num(delta)+"%":"—",p==null?"等待报价":threshold.State<0?"到达下限":threshold.State>0?"到达上限":"关注中"],
                    false,threshold.State==0?Muted:Orange),()=>Select(id)));
            }
            if(list.Children.Count==3)list.Put(WrapText("还没关注物品。选中物品后，点「看走势和设置提醒」就能添加。"),Btn("去查物价",OpenPrices).Gap(top:10));
            Body.Put(Panel(list));return;
        }
        if(focusId<=0)focusId=book.Market.Keys.Concat(book.PublicQuotes.Keys).FirstOrDefault(x=>book.Price(x)>0);
        if(focusId<=0){Body.Put(Panel(V(WrapText("还没选中物品。先查找要看走势的物品。"),Btn("去查物价",OpenPrices).Gap(top:10))));return;}
        int item=focusId;
        var history=tape.Get(item,days,book);
        var chart=V(Header(book.Name(item),Btn("选择其他物品",OpenPrices,false,"",true)),
            T(Num(book.Price(item))+" 火",25,Orange,true,true).Gap(top:8),
            T(history.Summary,14,White,true).Gap(top:9,bottom:13));
        if(history.Rows.Length>=2)
        {
            chart.Put(Spark(history),Cols([1,0],T(history.Rows[0].When.ToLocalTime().ToString("MM-dd HH:mm"),12,Muted),
                T(history.Rows[^1].When.ToLocalTime().ToString("MM-dd HH:mm"),12,Muted)));
        }
        else chart.Put(WrapText("现在只有一个时间点的报价。收到下一时段的价格后，这里会显示走势图。").Gap(top:30,bottom:30));
        chart.Put(Divider(),WrapText("每 10 分钟保留同一来源的最新样本。涨跌按首末实测价计算，断档期间无报价。"),
            Btn("带到 AI 教练提问",()=>AskAbout($"分析{book.Name(item)}的实测行情和样本跨度，结合库存与消耗，判断自用、暂存或出售的取舍，不要预测未来价格。")).Gap(top:10));
        var keyName=WatchKey(item);
        var previous=prefs.Alerts.GetValueOrDefault(keyName);
        var low=Input(previous?.Low?.ToString()??"");var high=Input(previous?.High?.ToString()??"");
        bool edited=false;
        low.TextChanged+=(_,_)=>edited=true;
        high.TextChanged+=(_,_)=>edited=true;
        refreshPrices=()=>{if(!edited)Draw();};
        var hint=T("只想关注可以都留空。焰镜运行时，价格越过设定值会提醒一次。",13,Muted);
        void Apply()
        {
            bool Try(TextBox box,out decimal? val)
            {
                val=null;
                if(box.Text.Trim()=="")return true;
                if(!LogReader.Money(box.Text.Trim(),out var n)||n<=0)return false;
                val=n;return true;
            }
            if(!Try(low,out var a)||!Try(high,out var b)||a>=b){Feedback(hint,"金额要大于 0，低价提醒的金额要小于高价提醒。",false);return;}
            prefs.Alerts[keyName]=new(a,b);Save();RecordQuotes();
            marketTab=3;Draw();
        }
        var side=V(Header("到价提醒",Badge(previous==null?"未关注":"已关注",previous!=null)),Divider(),
            T("低价提醒（火）",13,Muted),PromptBox(low,"低价提醒","跌到多少时提醒").Gap(top:7,bottom:10),T("高价提醒（火）",13,Muted),PromptBox(high,"高价提醒","涨到多少时提醒").Gap(top:7,bottom:12),hint,
            Btn(previous==null?"关注并保存提醒":"保存提醒设置",Apply,true).Gap(top:14));
        if(previous!=null)side.Put(Btn("取消关注和提醒",()=>{prefs.Alerts.Remove(keyName);Save();Draw();},false,"",true).Gap(top:7));
        Body.Put(Cols([1.65,1],Panel(chart).Gap(right:14),Panel(side)));
    }
    Canvas Spark(Movement m)
    {
        var canvas=new Canvas{Height=186};
        var points=m.Rows;
        var min=points.Min(q=>q.Price);var max=points.Max(q=>q.Price);
        canvas.SizeChanged+=(_,_)=>{
            canvas.Children.Clear();double w=Math.Max(1,canvas.ActualWidth-14);
            var line=new Polyline{Stroke=ColorOf(Mint),StrokeThickness=2};
            for(int i=0;i<4;i++)canvas.Put(new Line{X1=6,X2=w+6,Y1=12+i*52,Y2=12+i*52,Stroke=ColorOf(Rule)});
            canvas.Put(line);
            var first=points[0].When;
            double total=(points[^1].When-first).TotalSeconds;
            int step=Math.Max(1,points.Length/60);
            for(int i=0;i<points.Length;i++)
            {
                var p=points[i];
                double x=6+w*(p.When-first).TotalSeconds/total;
                double y=max==min?90:12+156*(double)((max-p.Price)/(max-min));
                line.Points.Add(new(x,y));
                if(i%step!=0&&i!=points.Length-1)continue;
                var dot=new Ellipse{Width=8,Height=8,Fill=ColorOf(p.Local?Orange:Mint),
                    ToolTip=$"{p.When.ToLocalTime():MM-dd HH:mm}    {Num(p.Price)} 火    {(p.Local?"本机查价":"易火")}"};
                Canvas.SetLeft(dot,x-4);Canvas.SetTop(dot,y-4);canvas.Put(dot);
            }
        };
        return canvas;
    }
}
