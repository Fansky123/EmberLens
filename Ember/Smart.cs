using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using static Ember.UI;
using static Ember.Report;

namespace Ember;
public partial class MainWindow
{
    Action? refreshGuide;
    readonly TriggerGate gate=new();
    bool autoGear,autoGuide,autoInFlight;
    string lastDecision="",autoReply="",autoKey="",lastUsage="",pendingPrompt="",autoConsent="";
    DateTime decisionAfter;
    string ServiceLabel=>useWallet?$"{member.Endpoint} / {ActiveModel}":$"{Coach.Destination(prefs.Endpoint).Host} / {ActiveModel}";
    string InputKey()=>DecisionKey()+"|"+data.Role.Revision+"|"+string.Join('|',before,after,prefs.Build,prefs.Budget?.ToString(),range.ToString(),focusId.ToString(),wikiId.ToString(),days.ToString(),string.Join(',',materials.OrderBy(x=>x.Key)));
    string ServiceVersion()=>useWallet?$"{member.Endpoint}|{member.Current?.User.ID}|{member.Current?.Quote}|{ActiveModel}":prefs.Endpoint+"|"+prefs.Model;
    internal string DecisionKey()
    {
        var c=data.Role;
        return $"{data.LoginGeneration}:{data.Season}:{c.Level}:{c.Trait}:{c.CurrentTrial?.Signature}:"+
            string.Join(",",c.Skills.OrderBy(p=>p.Key).Select(p=>p.Key+"/"+p.Value))+"|"+
            string.Join(",",data.Gear.OrderBy(p=>p.Key).Select(p=>p.Key+"/"+p.Value.Base))+"|"+
            string.Join(",",c.Talents.OrderBy(p=>p.Key))+$"|{report.Deaths}|{data.Runs.LastOrDefault()?.Key}:{data.Current==null}";
    }
    bool CheckService()
    {
        if(useWallet)
        {
            if(member.Available)return true;
            Tell("请在个人中心检查平台余额和模型状态。");Page(8);return false;
        }
        try
        {
            var uri=Coach.Destination(prefs.Endpoint);
            if(uri.IsLoopback||sessionKey!="")return true;
            Tell("请在设置中填写本次使用的 API Key，或在个人中心启用平台模型。");Page(5);
        }
        catch(ArgumentException e){Tell(e.Message);}
        return false;
    }
    void StopAuto()
    {
        autoGear=autoGuide=false;autoConsent=pendingPrompt="";
        if(autoInFlight)cancel?.Cancel();
    }
    StackPanel AutoControls()
    {
        var group=V(Header("自动分析",Badge($"{gate.Sent} / {TriggerGate.Cap} 次",autoGear||autoGuide)),
            WrapText("每次启动需单独开启。按装备或成长变化发送最小摘要，最多每分钟一次，每次启动合计至多 10 次。不会自动发截图。").Gap(top:7,bottom:10));
        void Switch(bool gear)
        {
            if(gear?autoGear:autoGuide){if(gear)autoGear=false;else autoGuide=false;pendingPrompt="";if(autoInFlight)cancel?.Cancel();Draw();return;}
            if(sample||file==null){Tell("请退出示例并连接实际游戏日志。");return;}
            if(gate.Sent>=TriggerGate.Cap){Tell("本次启动的自动分析已达上限。");return;}
            if(!CheckService())return;
            string purpose=gear?"自动装备鉴定":"自动开荒与刷图建议";
            string terms=useWallet?member.Current!.PriceHint:"服务商可能按用量收取费用。";
            if(MessageBox.Show(this,$"本次运行允许「{purpose}」自动调用 {ServiceLabel}？\n{terms}\n每次都会发送角色、游戏内装备比较、流派与刷图摘要。不会发送原日志、手填装备词条或截图。每分钟最多一次，本次还可调用 {TriggerGate.Cap-gate.Sent} 次。这是次数上限，不是金额上限。","确认自动调用与计费",MessageBoxButton.OKCancel,MessageBoxImage.Warning)!=MessageBoxResult.OK)return;
            autoConsent=ServiceVersion();
            if(gear)autoGear=true;else autoGuide=true;
            lastDecision=DecisionKey();previousTrial=data.Role.CurrentTrial?.Signature;pendingPrompt="";
            Draw();
        }
        group.Put(new WrapPanel().With(Btn(autoGear?"关闭自动鉴定":"开启自动鉴定",()=>Switch(true),autoGear).Gap(right:8,bottom:6),
            Btn(autoGuide?"关闭自动教练":"开启自动教练",()=>Switch(false),autoGuide).Gap(bottom:6)));
        if(autoReply!=""&&autoKey==DecisionKey())group.Put(WrapText(autoReply,White).Gap(top:8));
        return group;
    }
    string? previousTrial;
    void ProcessDecisions()
    {
        if(disposed||loading||sample||file==null||file.Pending||data.Busy)return;
        var key=DecisionKey();
        if(lastDecision!=key)
        {
            bool gear=previousTrial!=data.Role.CurrentTrial?.Signature;
            previousTrial=data.Role.CurrentTrial?.Signature;
            lastDecision=key;autoKey=autoReply=pendingPrompt="";
            decisionAfter=DateTime.UtcNow.AddSeconds(2);
            if(gear&&autoGear&&data.Role.CurrentTrial!=null)pendingPrompt="只分析这一次游戏内装备比较，给出是否试穿及一条保留、出售或分解的依据，80 字以内。";
            else if(!gear&&autoGuide)pendingPrompt="结合最新成长、穿戴和地图，给出最优先的一步、代价及验证方式，80 字以内。";
            if(tab==4&&cancel==null&&(autoGear||autoGuide))Draw();
            UpdateOverlay();
        }
        if(data.Offline||DateTime.UtcNow-file.LastWrite>TimeSpan.FromSeconds(20)||data.Logging==false){pendingPrompt="";return;}
        if(pendingPrompt==""||cancel!=null||DateTime.UtcNow<decisionAfter)return;
        string prompt=pendingPrompt;pendingPrompt="";
        if(autoConsent!=ServiceVersion()||useWallet&&!member.Available){StopAuto();return;}
        if(!gate.Allow(key,DateTime.UtcNow,autoGear||autoGuide))return;
        _=RunQuestion(Snapshot(true),prompt,key,true,null);
    }
    internal async Task RunQuestion(string context,string prompt,string signature,bool automatic,BitmapSource? picture,HttpClient? transport=null)
    {
        int rev=requestId;var current=data;
        string inputKey=InputKey();
        var source=new CancellationTokenSource();
        string service=ServiceVersion();
        bool Valid()=>!disposed&&rev==requestId&&current==data&&service==ServiceVersion()&&signature==DecisionKey()&&
            (automatic?autoConsent==service:prompt==question&&picture==image&&inputKey==InputKey());
        cancel=source;autoInFlight=automatic;
        if(tab==4)Draw();
        string answer="";
        try
        {
            if(useWallet)
            {
                using var doc=JsonDocument.Parse(context);
                answer=await member.Ask(new{Snapshot=doc.RootElement,Question=prompt},source.Token);
                if(member.LastBill is {} bill)lastUsage=$"输入 {bill.InputTokens}    缓存 {bill.CachedTokens}    输出 {bill.OutputTokens}    本次 {Yuan(bill.FeeNano)}";
            }
            else
            {
                string usage="服务未返回 Token 统计";
                answer=await Coach.Ask(Coach.Destination(prefs.Endpoint),prefs.Model,sessionKey,context,prompt,Encode(picture),source.Token,
                    http:transport,usage:(input,cache,output)=>usage=$"自备模型    输入 {input}    缓存 {cache}    输出 {output}");
                lastUsage=usage;
            }
            if(source.IsCancellationRequested)answer="请求已取消，实际用量以服务端为准。";
        }
        catch(OperationCanceledException){answer=source.IsCancellationRequested?"请求已取消，实际用量以服务端为准。":"请求超时，请先核对账单。";}
        catch(Exception ex)
        {
            answer=ex is AccountError or InvalidOperationException or ArgumentException?ex.Message:"未能获取回答，请检查当前网络和模型。";
            if(automatic){autoGear=autoGuide=false;answer+=" 自动分析已暂停。";}
        }
        finally
        {
            if(Valid())
            {
                if(automatic){autoKey=signature;autoReply=answer;}
                else reply=answer;
            }
            else if(!disposed&&current==data&&!automatic)reply="角色、装备或问题已变化，已丢弃旧回复。实际用量以服务端为准。";
            source.Dispose();cancel=null;autoInFlight=false;
            if(!disposed){if(tab==4||tab==8&&member.SignedIn)Draw();UpdateOverlay();}
        }
    }
    internal Border OverlayView()
    {
        void Main(int page)=>OpenAt(page);
        var c=data.Role;
        var t=c.CurrentTrial;
        activeUpgrade=c.LastUpgrade is {} candidate&&LiveTrial(candidate)?candidate:null;
        var run=data.Current??data.Runs.LastOrDefault();
        int pickups=report.Maps.Sum(x=>x.Pickups);
        bool priced=report.EstimatedNet!=null&&(report.Loot.Length>0||report.Costs.Length>0);
        bool passive=ClickThrough;
        string secondary=passive?"#E2E9F9":Muted;
        var title=Row(new Image{Source=Art("mark.png"),Width=21},T("  焰镜  ·  "+Label,12,Orange,true));
        Button Tool(string label,Action action)
        {
            var b=Btn(label,action,false,"",true);
            b.Padding=new Thickness(6,6,6,6);
            return b;
        }
        var head=passive?Cols([1,0],title,T(UnlockHint,12,secondary,true)):
            Cols([1,0,0,0,0],title,Tool("穿透",()=>SetClickThrough(true)),Tool(prefs.Folded?"展开":"收起",ToggleFolded),
                 Tool("主界面",()=>Main(0)),Tool("×",ToggleOverlay));
        var contents=V(head);
        if(overlayModeFailed)contents.Put(T("穿透切换未成功，请重新打开悬浮窗。",12,Orange).Gap(top:6));
        Border RuleLine()=>passive?new Border{Height=1,Margin=new Thickness(0,9,0,9),Background=ColorOf("#45FFFFFF")}:Divider();
        Grid Changes(Trial trial)
        {
            TextBlock Metric(string label,decimal value,decimal original)
            {
                string delta=Trial.Delta(value,original);
                // On a narrow overlay keep the percentage intact. The full pair
                // and absolute delta remain available in Equipment.
                if(delta.Length>13&&delta.IndexOf('（') is >0 and var open)
                    delta=delta[(open+1)..^1];
                return T(label+" "+delta,13,value<0?Orange:value>0?Mint:secondary,true);
            }
            return Cols([1.07,1],Metric("DPS",trial.Offense,trial.Attack),Metric("防御",trial.Survival,trial.Defense));
        }
        bool recent=t!=null&&LiveTrial(t);
        if(prefs.Folded)
            contents.Put(T(activeUpgrade is {} up?"建议更换  ·  "+book.Name(up.Id):alertNote!=""?alertNote:recent?$"{book.Name(t!.Id)}   ·   {t.Decision}":
                run==null?MapStatus:$"{(run.Closed?"上一张 · ":"")}{run.DisplayMap}   ·   "+
                    (priced&&report.Hourly!=null?$"{Num(report.Hourly)} 火 / 时":$"拾取 {run.Pickups} 次"),13,Mint,true).Gap(top:6));
        else
        {
            if(run==null)
                contents.Put(T(MapStatus,15,White,true).Gap(top:10),WrapText(MapHint,secondary).Gap(top:5));
            else
            {
                string rate=priced?(report.Hourly!=null?Num(report.Hourly)+" 火 / 时":"满 30 秒显示时薪"):
                    report.Missing.Length>0?"暂无报价":"等待首次拾取";
                string value=run.Gains.Count==0&&run.Costs.Count==0?"":run.Estimate(book) is decimal net?Num(net)+" 火":"未计价";
                contents.Put(Cols([1,0],T(priced?"已计净收益":"累计拾取",13,secondary),T(priced?Num(report.EstimatedNet)+" 火":$"{pickups} 次",20,White,true,true)).Gap(top:8),
                    Cols([1,0],T($"{report.Maps.Length} 张    {Duration(report.Seconds)}",12,secondary),T(rate,13,priced?Mint:secondary,true)).Gap(top:4),
                    RuleLine(),Cols([1,0],T((run.Closed?"上一张  ":"")+run.MapLabel,14,White,true),T(value,14,Orange,true)),
                    Cols([1,0],T($"{(run.Partial?"部分记录":"本图用时")}    {Duration(run.Seconds)}",12,run.Partial?Orange:secondary),
                        T($"拾取 {run.Pickups} 次",12,secondary)).Gap(top:5));
                if(run.Partial)contents.Put(T($"从 {run.Start.ToLocalTime():HH:mm:ss} 起统计，仅含日志记录的时段",12,secondary).Gap(top:5));
                if(data.LastMapGuide!="")contents.Put(WrapText("最近指引    "+data.LastMapGuide,Mint).Gap(top:5));
            }
            if(report.Missing.Length>0)contents.Put(T($"{report.Missing.Length} 种未计价"+(data.Season<=0&&!sample?"    ·    重进角色可读取赛季":""),12,secondary).Gap(top:6));
            if(alertNote!="")contents.Put(passive?T(alertNote,13,Orange,true):LineButton(T(alertNote,13,Orange,true),()=>{marketTab=3;Main(2);}));
            if(t!=null)
            {
                contents.Put(RuleLine(),Cols([1,0],T((recent?"":"上次 · ")+book.Name(t.Id),14,White,true),
                    passive?T(!recent&&t.Upgrade?"历史对比":t.Decision,13,t.Upgrade&&recent?Mint:secondary,true):Btn(!recent&&t.Upgrade?"历史对比":t.Decision,()=>Main(3),t.Upgrade&&recent,"",!(t.Upgrade&&recent))),Changes(t).Gap(top:4));
            }
            if(activeUpgrade is {} earlier&&earlier!=t)
                contents.Put(T("刚才可换  ·  "+book.Name(earlier.Id),14,Mint,true).Gap(top:6),Changes(earlier));
            var tips=Guidance.For(data,report,prefs.Budget);
            var advice=report.Deaths>0?tips.FirstOrDefault(a=>a.Title.Contains("死亡"))??tips.First():tips.First();
            string text=recent&&t!.Upgrade?t.Guidance(report.Deaths):autoKey==DecisionKey()&&autoReply!=""?autoReply:recent?t!.Guidance(report.Deaths):advice.Text;
            string role=data.LoginGeneration==0&&!sample&&c.Trait>0?c.Title:Growth() is {Main:not null} plan&&plan.Main.Id!=c.Layout().FirstOrDefault()?.Id?plan.MainName+" · 主输出":c.Direction(book);
            var heading=T(c.Level>0?$"Lv.{c.Level}    {role}":"开荒教练",13,Orange,true);
            contents.Put(RuleLine(),passive?heading:Cols([1,0],heading,Btn("详情",()=>Main(4),false,"",true)),
                T(text.Length>95?text[..95]+"…":text,13,White).Gap(top:4));
            if(prefs.ShowGrowth&&c.Skills.Count>0&&data.Logging!=false&&Growth() is {Main:not null} g)
            {
                contents.Put(RuleLine());
                void Hint(string label,string line,bool skill)
                {
                    var content=T(line,12.5,White);
                    contents.Put(Cols([-43,1],T(label,12.5,Mint,true),passive?content:LineButton(content,()=>{growthSkills=skill;Main(9);})).Gap(top:skill?6:0));
                }
                Hint("天赋",g.TalentHint,false);Hint("技能",g.SkillHint,true);
            }
        }
        if(passive)
        {
            // Only tint the background. Keep text fully opaque over the game.
            var alpha=(byte)Math.Round(prefs.OverlayBackground*2.55);
            var glass=Panel(contents,12,$"#{alpha:X2}101421");
            glass.IsHitTestVisible=false;
            contents.Effect=new DropShadowEffect{Color=Colors.Black,Opacity=1,BlurRadius=3,ShadowDepth=0};
            glass.Effect=new DropShadowEffect{Color=Colors.Black,Opacity=0.95,BlurRadius=2,Direction=270,ShadowDepth=1};
            return glass;
        }
        var wrap=Panel(contents,12,"#F1131828");
        wrap.BorderBrush=ColorOf("#755140");wrap.BorderThickness=new(1);
        return wrap;
    }
}
