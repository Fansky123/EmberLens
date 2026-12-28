using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text;
using System.Text.Json;
using static Ember.UI;
namespace Ember;
public partial class MainWindow
{
    int questionArticle;
    TextBox? chatDraft;
    internal string Snapshot(bool automatic=false)=>Coach.Context(data,sample,prefs.Build,automatic?"":before,automatic?"":after,prefs.Budget,
        automatic?report:new Report(SelectedRuns(),book),!automatic&&focusId>0?tape.Get(focusId,days,book):null,
        automatic?0:questionArticle,!automatic&&materials.Any()?Guidance.Craft(materials,book,prefs.Budget,data.Role.CurrentTrial):"",automatic?0:focusSkill,
        !sample&&!automatic&&prefs.UseHistory&&prefs.ShareHistory?Memory()?.Text:null);
    void PreviewQuestion()
    {
        using var doc=JsonDocument.Parse(Snapshot());
        ShowText(JsonSerializer.Serialize(doc.RootElement,new JsonSerializerOptions{
            WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}),"随问题发送的角色摘要（只读）");
    }
    string SendTerms()
    {
        if(useWallet)return $"平台钱包  ·  {new Uri(member.Endpoint).Authority}  ·  {member.Current?.PriceHint??"等待费率"}";
        try
        {
            var dst=Coach.Destination(prefs.Endpoint);
            return $"自备 API  ·  {dst.Authority}  ·  按服务商费率结算";
        }
        catch(ArgumentException){return "请检查「设置 → 自备 API」中的接口地址。";}
    }
    void Chat()
    {
        Body.Put(Panel(AutoControls(),16).Gap(bottom:14));
        var left=V(Title(prefs.LiveCoach?"先做这一步":"免费本地建议"),Divider());
        var guide=V();
        var included=T("",13,Mint,true);
        var available=T("",13,Muted);
        void UpdateIncluded()
        {
            var c=data.Role;
            var skill=Coach.Primary(c,focusSkill);
            var level=c.Level>0?$"Lv.{c.Level}  ":"";
            var topic=Library.Index.TryGetValue(questionArticle,out var article)?"  ·  百科「"+article.Name+"」":"";
            included.Text=$"{Coach.Scope(data,sample)}  ·  {level}{Coach.SkillLabel(data,skill)}{topic}";
            int stats=data.Stats.Summary().Count;
            var parts=new List<string>();
            if(c.Leveled.Count>0)parts.Add($"已升级 {Math.Min(c.Leveled.Count,12)} 个技能");
            if(data.Gear.Count>0)parts.Add($"{Math.Min(data.Gear.Count,14)} 件穿戴");
            parts.Add(stats>0?$"{stats} 项属性":data.Records==0?"先进入角色并开启游戏本地日志，仍可直接提问。":"属性未读取，按 B → 信息查看伤害、生存、其他。");
            available.Text=string.Join("  ·  ",parts);
        }
        void Fill()
        {
            UpdateIncluded();
            guide.Children.Clear();
            if(prefs.LiveCoach)
            {
                var route=RouteForCoach();
                if(AwaitingCoach(route)){guide.Put(Thinking(route));return;}
                var choice=CurrentStep(route);var move=choice.Move;
                guide.Put(T((IsOnlineStep(choice)?"AI 已选":"本地建议")+"  ·  "+move.Stage,14,Mint,true),
                    T(move.Title,19,White,true).Gap(top:7),WrapText(move.Instruction,White).Gap(top:7),
                    WrapText(choice.Reason,Orange).Gap(top:10),WrapText(route.Review?"这是退出前的安排。上线开日志后自动更新。":move.Check).Gap(top:8),
                    Btn(move.Topic switch{CoachTopic.Talent=>"查看加点位置",CoachTopic.Gear=>"查看换装步骤",CoachTopic.Skill=>"查看技能步骤",_=>"查看详细步骤"},()=>PlanMode(false)).Gap(top:12));
                return;
            }
            foreach(var tip in Guidance.For(data,report,prefs.Budget))guide.Put(T(tip.Title,14,Orange,true).Gap(bottom:4),WrapText(tip.Text,White).Gap(bottom:12));
            guide.Put(Title("刷图建议").Gap(bottom:7),WrapText(report.Advice(book)[0]));
        }
        refreshGuide=Fill;Fill();left.Put(Scrolling(guide,350));
        left.Put(Divider(),Header("随问题发送的资料",Btn("预览发送资料",PreviewQuestion,false,"",true)),
            included.Gap(top:4),available.Gap(top:4,bottom:8),
            WrapText("已读取的角色、面板、升级与装备对比，所选时段统计和最近 18 张地图，以及流派、词条和所选资料。"+(!sample&&prefs.ShareHistory&&Memory()!=null?"含同流派历史习惯摘要。":"")),
            T(useWallet?"平台只接收文字摘要，不上传日志文件。":"不上传日志文件。手动添加的截图会一起发送，请先遮住私人信息。",13,Muted).Gap(top:9));
        var ask=chatDraft=Input(question,76);
        bool ready=ServiceIssue()=="",busy=cancel!=null,manualSending=busy&&!autoInFlight;
        bool walletBilling=useWallet&&member.Current is {Metered:false};
        string bill=walletBilling?"（会员）":"（按量计费）";
        string source=ready?ActiveModel+"   ·   "+SendTerms():"尚未连接模型。先写好问题，再登录选用平台模型或设置自备 API。";
        var presets=new WrapPanel();
        var answer=WrapText(manualSending?"正在回答你的问题…":reply==""?"发送后，回答会出现在这里。":reply,reply==""?Muted:White);
        var usage=T(lastUsage,12,Muted);
        void Preset(string label,string text)
        {
            var b=Btn(label,()=>{
                questionArticle=0;reply=lastUsage="";ask.Text=text;ask.Focus();ask.CaretIndex=text.Length;
                answer.Text="问题已填好，点击发送后会在这里显示回答。";answer.Foreground=ColorOf(Muted);
                usage.Text="";UpdateIncluded();
            }).Describe(label,"填入问题，不会立即发送。");
            b.Padding=new(10,7,10,7);
            presets.Put(b.Gap(right:7,bottom:6));
        }
        Preset("下一点怎么加","我是新手。结合等级、技能连接、天赋和背包里的装备，只告诉我现在最值的一步，在哪点、怎么点、怎样确认有效。");
        Preset("去哪刷图","结合已记录的地图收益，直接告诉我下一张去哪里刷，为什么。");
        Preset("换哪件装备","结合这些词条、面板和预算，只定一件现在要换的装备，具体换下哪件、为什么。没有确定的提升就保留现装。");
        Preset("怎么少死","根据面板和死亡记录，替我决定第一步怎么提高生存。给一个可以直接照做的操作和原因，别列备选。");
        presets.IsEnabled=!manualSending;ask.IsReadOnly=manualSending;
        var right=V(Header("单独向 AI 提问",Btn(useWallet?"查看平台模型":"设置自备 API",()=>{if(useWallet)Page(8);else OpenSettings(3);},false,"",true)),
            T(source,13,Muted).Gap(top:4,bottom:5),
            T("点下方问题只会填入草稿，点击发送后才会提交。",13,Muted).Gap(top:10,bottom:6),
            presets,PromptBox(ask,"向 AI 提问","例如，冰锥术接下来先升哪个技能？").Gap(top:2));
        if(image!=null)
            right.Put(Cols([1,0],new Image{Source=image,Height=103,HorizontalAlignment=HorizontalAlignment.Left},
                Btn("移除截图",()=>{image=null;Draw();})).Gap(top:9));
        string label=manualSending?"取消本次提问":busy?"带练分析中…":
            !ready?(member.SignedIn?"查看平台模型":"登录后提问"):image==null?"发送问题"+bill:"发送问题和截图"+bill;
        var send=Btn(label,async ()=>{
            if(cancel!=null){if(!autoInFlight)cancel.Cancel();return;}
            if(!ready){Page(8);return;}
            await Submit();
        },!busy).Describe(label,manualSending?"取消前的用量以服务商实际结算为准。":busy?"带练完成后可以提问。":ready?
            "把输入框里的问题和上方资料发给当前模型。":"登录或查看平台模型，问题会保留，不会自动发送。","SendQuestion");
        void UpdateSend()=>send.IsEnabled=manualSending||!busy&&(!ready||!string.IsNullOrWhiteSpace(ask.Text));
        ask.TextChanged+=(_,_)=>{question=ask.Text;UpdateSend();};UpdateSend();
        var tools=new WrapPanel{IsEnabled=!manualSending};
        if(!useWallet)tools.Put(Btn("粘贴截图",Paste,false,"\uE77F").Gap(right:5));
        tools.Put(Btn("清空对话",()=>{reply=question=lastUsage="";questionArticle=0;image=null;Draw();},false,"",true)
            .Describe("清空对话","清除本次问题、截图和回答，不影响游戏记录。"));
        if(ready&&sample)right.Put(T("向 AI 发送示例问题也会消耗额度。",13,Orange).Gap(top:7));
        if(useWallet&&image!=null)right.Put(T("平台模型只接收文字，发送前请移除截图。",13,Orange).Gap(top:7));
        right.Put(Cols([1,0],tools,send).Gap(top:10),
            Divider(),Title("本次回答"),answer.Gap(top:8),usage.Gap(top:8));
        Body.Put(Cols([1,1.45],Panel(left).Gap(right:16),Panel(right)));
    }
    void Paste()
    {
        try
        {
            var bitmap=Clipboard.GetImage();
            if(bitmap==null){Tell("请先将装备区域截图复制到剪贴板。");return;}
            var scale=Math.Min(1,1500d/Math.Max(bitmap.PixelWidth,bitmap.PixelHeight));
            image=scale<1?new TransformedBitmap(bitmap,new ScaleTransform(scale,scale)):bitmap;
            image.Freeze();Draw();
        }
        catch(Exception e)when(e is System.Runtime.InteropServices.COMException or InvalidOperationException or NotSupportedException)
        {Tell("暂时无法读取剪贴板图片，请重新截图后再试。");}
    }
    static string? Encode(BitmapSource? bitmap)
    {
        if(bitmap==null)return null;
        var jpg=new JpegBitmapEncoder{QualityLevel=90};jpg.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=new MemoryStream();jpg.Save(stream);
        return "data:image/jpeg;base64,"+Convert.ToBase64String(stream.ToArray());
    }
    void ShowText(string text,string title="详情")
    {
        var box=Input(text,300);box.IsReadOnly=true;
        var win=new Window{Owner=this,Title="焰镜 · "+title,Content=box,Resources=Resources,Width=630,Height=353,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        win.ShowDialog();
    }
    internal async Task Submit(HttpClient? transport=null)
    {
        if(cancel!=null)return;
        void Problem(string message){reply=message;lastUsage="";Draw();}
        if(string.IsNullOrWhiteSpace(question)){Problem("请先输入想问的问题。");return;}
        if(ServiceIssue() is {Length:>0} issue){Problem(issue);return;}
        if(useWallet&&image!=null){Problem("平台教练只接收文字。请移除图片，或切换到支持图片的自备模型。");return;}
        if(useWallet&&Encoding.UTF8.GetByteCount(question)>8000){Problem("问题过长，请精简后再发送。");return;}
        string snapshot=Snapshot();
        if(useWallet&&Encoding.UTF8.GetByteCount(snapshot)>60000){Problem("摘要过长，请精简流派或装备补充后再发送。");return;}
        lastUsage="";
        await RunQuestion(snapshot,question,DecisionKey(),false,image,transport);
    }
}
