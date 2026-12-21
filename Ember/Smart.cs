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
    bool autoInFlight;
    string lastDecision="",autoReply="",autoKey="",lastUsage="",pendingPrompt="",autoConsent="";
    DateTime decisionAfter;
    string InputKey()=>DecisionKey()+"|"+data.Role.Revision+"|"+string.Join('|',before,after,prefs.Build,prefs.Budget?.ToString(),prefs.UseHistory.ToString(),prefs.ShareHistory.ToString(),prefs.ForgetBefore.Ticks.ToString(),range.ToString(),focusId.ToString(),questionArticle.ToString(),days.ToString(),string.Join(',',materials.OrderBy(x=>x.Key)));
    string ServiceVersion()=>useWallet?$"{member.Endpoint}|{member.Current?.User.ID}|{member.Current?.Quote}|{ActiveModel}":prefs.Endpoint+"|"+prefs.Model;
    internal string DecisionKey()
    {
        var c=data.Role;
        return $"{data.LoginGeneration}:{data.Season}:{c.Level}:{c.Trait}:{focusSkill}:{c.CurrentTrial?.Signature}:"+
            string.Join(",",c.Skills.OrderBy(p=>p.Key).Select(p=>p.Key+"/"+p.Value))+"|"+
            string.Join(",",data.Gear.OrderBy(p=>p.Key).Select(p=>p.Key+"/"+p.Value.Base))+"|"+
            string.Join(",",c.Talents.OrderBy(p=>p.Key))+"|"+string.Join(",",c.SkillLevels.OrderBy(p=>p.Key))+"|"+
            string.Join(",",c.Swaps.Items.Where(x=>x.Cell!=null&&!x.Recheck).OrderBy(x=>x.Cell).Select(x=>x.Cell+"/"+x.Trial.Signature))+
            $"|{c.Points.Summary}|{report.Deaths}|{data.Runs.LastOrDefault()?.Key}:{data.Current==null}:{data.Offline}:{data.Logging}";
    }
    string ServiceIssue()
    {
        if(useWallet)
            return member.Available?"":"请在个人中心检查平台余额和模型状态。";
        try
        {
            var uri=Coach.Destination(prefs.Endpoint);
            if(string.IsNullOrWhiteSpace(prefs.Model))return "请在模型设置中填写模型名称。";
            return uri.IsLoopback||sessionKey!=""?"":"请在个人中心启用平台模型，或在模型设置中填写本次使用的 API Key。";
        }
        catch(ArgumentException e){return e.Message;}
    }
    bool OnlineReady=>prefs.LiveCoach&&!prefs.ManualAIOnly&&autoConsent!=""&&autoConsent==ServiceVersion()&&(!useWallet||member.Available);
    void ResetDecision()
    {
        pendingPrompt=autoKey=autoReply=lastDecision="";previousTrial=null;
        if(autoInFlight)cancel?.Cancel();
    }
    void StopAuto(){autoConsent="";ResetDecision();}
    void SetLiveCoach(bool enabled)
    {
        prefs.LiveCoach=enabled;
        StopAuto();Save();
        if(enabled)EnableOnlineCoach();
        UpdateOverlay();
        if(tab==4)Draw();
    }
    // Explicit service activation and the real-time switch are the user's
    // controls. Opening a page or restoring an account must not start billing.
    void EnableOnlineCoach()
    {
        if(!prefs.LiveCoach||prefs.ManualAIOnly||disposed||OnlineReady||ServiceIssue()!="")return;
        autoConsent=ServiceVersion();lastDecision=DecisionKey();previousTrial=data.Role.CurrentTrial?.Signature;
    }
    CheckBox ManualOnlyOption(bool wallet)
    {
        var box=new CheckBox{Content="仅手动提问时使用在线模型",IsChecked=prefs.ManualAIOnly,
            VerticalContentAlignment=VerticalAlignment.Center,Foreground=ColorOf(White)};
        box.Click+=(_,_)=>{
            prefs.ManualAIOnly=box.IsChecked==true;
            if(prefs.ManualAIOnly)StopAuto();
            else if(wallet==useWallet)EnableOnlineCoach();
            Save();UpdateOverlay();
        };
        return box;
    }
    StackPanel AutoControls()
    {
        bool enabled=prefs.LiveCoach;
        var toggle=new System.Windows.Controls.Primitives.ToggleButton{Style=(Style)Resources["LiveSwitch"],IsChecked=enabled,
            ToolTip="跟随日志分析成长、装备与刷图收益"};
        System.Windows.Automation.AutomationProperties.SetName(toggle,"实时教练");
        toggle.Click+=(_,_)=>SetLiveCoach(toggle.IsChecked==true);
        string status=!enabled?"已关闭":OnlineReady?"本地 + 在线":"本地 · 免费";
        string note=!enabled?(prefs.ManualAIOnly||ServiceIssue()!=""?"自动建议已关闭。天赋点、技能和换装提醒仍独立显示。":"开启后将按变化发送摘要，每分钟最多一次，按模型用量计费。"):
            OnlineReady?$"本机即时分析，在线按变化补充建议。每分钟最多一次，按用量计费。本次已调用 {gate.Sent} 次。":
                "跟随日志在悬浮窗提示怎么变强、何时换装和下一张刷哪。当前只在本机分析，不限次数。";
        var group=V(Cols([1,0],Row(Title("实时教练"),Badge(status,enabled).Gap(12)),toggle),
            WrapText(note).Gap(top:5));
        if(enabled&&autoReply!=""&&autoKey==DecisionKey())group.Put(WrapText(autoReply,White).Gap(top:8));
        return group;
    }
    string? previousTrial;
    void ProcessDecisions()
    {
        if(capture||disposed||loading||sample||file==null||file.Pending||data.Busy||!prefs.LiveCoach)return;
        if(data.Offline||data.Logging==false)
        {
            pendingPrompt=autoReply=autoKey="";
            if(autoInFlight)cancel?.Cancel();
            return;
        }
        if(!OnlineReady)return;
        var key=DecisionKey();
        if(lastDecision!=key)
        {
            bool gear=previousTrial!=data.Role.CurrentTrial?.Signature&&data.Role.CurrentTrial!=null;
            previousTrial=data.Role.CurrentTrial?.Signature;
            lastDecision=key;autoKey=autoReply=pendingPrompt="";
            if(autoInFlight)cancel?.Cancel();
            decisionAfter=DateTime.UtcNow.AddSeconds(2);
            pendingPrompt=gear?"根据本次装备比较，说明是否更换、换前核对什么。只给一步建议，60 字以内。":
                "结合升级提醒、技能、死亡和装备给出最有效的一步变强建议。有定价完整的重复刷图数据时，再给出扣除成本后的下一图选择。缺价时不推算利润。总计 90 字以内。";
            UpdateOverlay();
        }
        if((DateTime.UtcNow-data.Clock).TotalSeconds is <-3 or >20){pendingPrompt="";return;}
        if(pendingPrompt==""||cancel!=null||DateTime.UtcNow<decisionAfter)return;
        // Preserve the newest decision during cooldown instead of dropping it.
        if(!gate.Allow(key,DateTime.UtcNow,OnlineReady))return;
        string prompt=pendingPrompt;pendingPrompt="";
        _=RunQuestion(Snapshot(true),prompt,key,true,null);
    }
    internal async Task RunQuestion(string context,string prompt,string signature,bool automatic,BitmapSource? picture,HttpClient? transport=null)
    {
        int rev=requestId;var current=data;
        string inputKey=InputKey();
        var source=new CancellationTokenSource();
        string service=ServiceVersion();
        bool Valid()=>!disposed&&rev==requestId&&current==data&&service==ServiceVersion()&&signature==DecisionKey()&&
            (automatic?prefs.LiveCoach&&!prefs.ManualAIOnly&&autoConsent==service&&!source.IsCancellationRequested:prompt==question&&picture==image&&inputKey==InputKey());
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
            if(automatic)answer+=" 在线分析暂停，继续使用本地建议。";
        }
        finally
        {
            if(Valid())
            {
                if(automatic)
                {
                    autoKey=signature;autoReply=answer;
                    if(answer.EndsWith("继续使用本地建议。",StringComparison.Ordinal))autoConsent=pendingPrompt="";
                }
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
        var swaps=VisibleSwaps();
        var swapRows=SwapRows(swaps,ClickThrough);
        bool showPoints=prefs.ShowGrowth&&c.Points.Any&&!data.Offline&&data.Logging!=false&&!loading&&file?.Pending!=true;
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
        if(showPoints)
        {
            var line=T(c.Points.Summary,13,Mint,true);
            contents.Put((passive?(FrameworkElement)line:LineButton(line,()=>{growthSkills=!c.Points.Talent&&!c.Points.Bonus;Main(9);})).Gap(top:7));
        }
        var drops=Valuable();
        if(drops.Length>0)
        {
            alertExpires=drops.Min(x=>x.At).AddSeconds(30);
            foreach(var item in drops.Take(prefs.Folded?1:3))
                contents.Put(T("★  "+item.Display(book),13,Orange,true).Gap(top:5));
        }
        if(swaps.Length>0)contents.Put(swapRows.Gap(top:8));
        if(prefs.Folded)
        {
            if(swaps.Length==0||alertNote!="")contents.Put(T(alertNote!=""?alertNote:recent?$"{book.Name(t!.Id)}   ·   {t.Decision}":
                run==null?MapStatus:$"{(run.Closed?"上一张 · ":"")}{run.DisplayMap}   ·   "+
                    (priced&&report.Hourly!=null?$"{Num(report.Hourly)} 火 / 时":$"拾取 {run.Pickups} 次"),13,Mint,true).Gap(top:6));
        }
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
            if(report.Missing.Length>0)contents.Put(T($"{report.Missing.Length} 种未计价"+(data.Season<=0&&!sample?"    ·    赛季待同步":""),12,secondary).Gap(top:6));
            if(alertNote!="")contents.Put(passive?T(alertNote,13,Orange,true):LineButton(T(alertNote,13,Orange,true),()=>{marketTab=3;Main(2);}));
            if(t!=null&&(!t.Upgrade||!swaps.Any(s=>s.Trial==t)))
            {
                contents.Put(RuleLine(),Cols([1,0],T((recent?"":"上次 · ")+book.Name(t.Id),14,White,true),
                    passive?T(!recent&&t.Upgrade?"历史对比":t.Decision,13,t.Upgrade&&recent?Mint:secondary,true):Btn(!recent&&t.Upgrade?"历史对比":t.Decision,()=>Main(3),t.Upgrade&&recent,"",!(t.Upgrade&&recent))),Changes(t).Gap(top:4));
            }
            if(prefs.LiveCoach)
            {
                var advice=LiveAdvice.For(data,report,Growth(),swaps,prefs.ShowGrowth,prefs.Budget);
                bool online=OnlineReady&&autoKey==DecisionKey()&&autoReply!="";
                string role=GrowthHeading();
                var heading=T((c.Level>0?$"Lv.{c.Level}  ·  ":"")+(online?"AI 建议":advice.Stage)+"    "+role,13,Orange,true);
                contents.Put(RuleLine(),passive?heading:Cols([1,0],heading,Btn("详情",()=>Main(4),false,"",true)));
                string text=online?autoReply:advice.Action;
                contents.Put(T(text.Length>95?text[..95]+"…":text,13,White).Gap(top:4));
                if(advice.Farm!=""&&!online)contents.Put(T("刷图    "+advice.Farm,12.5,secondary).Gap(top:6));
            }
            if(prefs.LiveCoach&&prefs.ShowGrowth&&!data.Offline&&data.Logging!=false&&Growth() is {Main:not null} g)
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
