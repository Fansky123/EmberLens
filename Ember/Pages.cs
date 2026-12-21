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
    void Equipment()
    {
        SwapCard();
        var priority=Investment.Rank(VisibleSwaps(),book,prefs.Budget,Growth().NeedsDefense).FirstOrDefault();
        var reason=priority==null?"查看背包或交易行里的候选装备，比较每一点预算带来的提升。":
            $"{priority.Verdict}  ·  {ItemLabel(priority.Choice)}    {priority.Funding}    {priority.Choice.Change}";
        Body.Put(Panel(V(Header("换装性价比",Btn("查看预算与排序",()=>Page(10),false,"",true)),WrapText(reason).Gap(top:6)),16).Gap(bottom:14));
        AnalysisCard();
        var a=Input(before,142);var b=Input(after,142);
        var info=WrapText(comparison==""?"每行输入一个词条，如「最大生命 120」「火焰伤害 18%」。请使用相同名称和单位。":comparison,White);
        a.TextChanged+=(_,_)=>{before=a.Text;comparison="";((TextBlock)info).Text="词条已改变，点击本地对比重新计算。";};
        b.TextChanged+=(_,_)=>{after=b.Text;comparison="";((TextBlock)info).Text="词条已改变，点击本地对比重新计算。";};
        Body.Put(Panel(V(Header("补充词条对比",Badge("本地计算",true)),WrapText("每行一个词条，使用相同的名称和单位。例如「冰冷抗性 18%」。").Gap(top:9,bottom:18),
            Cols([1,1],V(T("当前装备",14,Muted,true).Gap(bottom:8),a).Gap(right:7),V(T("候选装备",14,Muted,true).Gap(bottom:8),b).Gap(7)),
            Row(Btn("本地对比",()=>{comparison=Coach.Compare(before,after);((TextBlock)info).Text=comparison;},true),
                Btn("结合流派问 AI",()=>AskAbout("结合我的流派、预算和面板，换这件装备会损失什么？请指出优先核对的词条。")).Gap(12)).Gap(top:16),
            Divider(),Title("词条变化").Gap(bottom:10),info)).Gap(top:14));
        CraftPlan();
    }

    void Options()
    {
        var url=Input(prefs.Endpoint);var model=Input(prefs.Model);
        var password=new PasswordBox{Password=sessionKey,Background=ColorOf(Dark),Foreground=ColorOf(White),BorderBrush=ColorOf("#3A4359"),Padding=new(11,9,11,9),MaxLength=1024};
        var status=T("密钥仅本次运行有效，退出后清除。",13,Muted);
        var build=Input(prefs.Build,72);
        var budget=Input(prefs.Budget?.ToString()??"");
        var fee=Input(prefs.FeePercent.ToString());
        var threshold=Input(prefs.DropMinimum.ToString(System.Globalization.CultureInfo.InvariantCulture));
        url.TextChanged+=(_,_)=>{password.Clear();status.Text="接口已修改，请为新地址重新填写密钥。";};
        void Apply()
        {
            try
            {
                var dst=Coach.Destination(url.Text.Trim());
                if(string.IsNullOrWhiteSpace(model.Text))throw new ArgumentException("模型不可为空。");
                if(budget.Text.Trim()!=""&&!LogReader.Money(budget.Text.Trim(),out _))throw new ArgumentException("预算请填写非负数字，或留空。");
                if(!LogReader.Money(fee.Text.Trim(),out decimal tax)||tax>100)throw new ArgumentException("手续费请填 0 到 100 的百分数。");
                if(!LogReader.Money(threshold.Text.Trim(),out var minimum))throw new ArgumentException("掉落提醒请填写非负数字，填 0 可关闭。");
                prefs.DropMinimum=minimum;
                prefs.Budget=LogReader.Money(budget.Text.Trim(),out var value)?value:null;
                prefs.FeePercent=tax;
                bool apiChanged=prefs.Endpoint!=url.Text.Trim()||prefs.Model!=model.Text.Trim()||sessionKey!=password.Password.Trim();
                if(apiChanged)
                {
                    StopAuto();
                    if(password.Password.Trim()!=""||dst.IsLoopback)useWallet=false;
                }
                prefs.Endpoint=url.Text.Trim();prefs.Model=model.Text.Trim();sessionKey=password.Password.Trim();
                prefs.Build=build.Text.Trim();Save();RefreshReport();
                if(apiChanged&&!useWallet)EnableOnlineCoach();
                status.Text=useWallet?"设置已保存，当前仍使用平台模型。":$"自备 API   ·   {dst.Host}    {prefs.Model}";
            }catch(ArgumentException e){status.Text=e.Message;}
        }
        Body.Put(Cols([1,1],V(
            Panel(V(Header("本地游戏日志",Badge(Label,file!=null)),WrapText(file?.PathName??"选择 UE_game.log 或游戏安装目录。").Gap(top:15,bottom:14),
                Row(Btn("自动查找",()=>Search(true),true),Btn("选择目录",Folder).Gap(9),Btn("打开日志",SelectLog).Gap(9)),
                Divider(),WrapText($"已读字节    {file?.Offset??0:N0}\n事件条数    {data.Records:N0}          上下文缺失    {data.Incomplete:N0}\n已识别的地图    {report.Maps.Length}          当前穿戴    {data.Gear.Count}"),
                WrapText("本机自动保留有赛季编号的已结束地图。按赛季和开图时间归档，重新读日志不会重复计入。").Gap(top:10))),
            OverlayOptions().Gap(top:16),TrayOptions().Gap(top:16),
            Panel(V(Title("统计口径"),WrapText("净收益 = 已计价掉落 − 开图消耗 − 预计手续费。仅对非初火源质掉落模拟卖出扣费。默认 0%，实际费率请按游戏调整。低于 30 秒不估算时薪。所有地图按最新有效报价重算。").Gap(top:11),Divider(),
                T($"焰镜   v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}     独立制作的非官方工具",12,Muted))).Gap(top:16)).Gap(right:15),
            Panel(V(Header("自备 API",Badge("密钥仅本次有效",true)),WrapText("兼容 Chat Completions。保存可用的接口后，实时教练开启时会按变化发送摘要，每分钟最多一次。服务商可能按用量计费。").Gap(top:10),
                ManualOnlyOption(false).Gap(top:9),
                T("接口地址",13,Muted).Gap(top:13,bottom:6),url,T("模型",13,Muted).Gap(top:13,bottom:6),model,
                T("API Key",13,Muted).Gap(top:13,bottom:6),password,
                T("流派与目标（可选）",13,Muted).Gap(top:13,bottom:6),build,
                T("悬浮窗高价值掉落提醒 / 火    ·    单次获得达到此值提示 30 秒，填 0 关闭",13,Muted).Gap(top:13,bottom:6),threshold,
                Cols([1,1],V(T("预算 / 火",13,Muted).Gap(bottom:5),budget).Gap(right:8),V(T("卖出手续费 / %",13,Muted).Gap(bottom:5),fee)).Gap(top:12),status.Gap(top:14),Btn("保存设置",Apply,true).Gap(top:15)))));
    }
}
