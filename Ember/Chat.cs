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
    internal string Snapshot(bool automatic=false)=>Coach.Context(data,sample,prefs.Build,automatic?"":before,automatic?"":after,prefs.Budget,
        automatic?report:new Report(SelectedRuns(),book),!automatic&&focusId>0?tape.Get(focusId,days,book):null,
        automatic?0:questionArticle,!automatic&&materials.Any()?Guidance.Craft(materials,book,prefs.Budget,data.Role.CurrentTrial):"",automatic?0:focusSkill,
        !sample&&!automatic&&prefs.UseHistory&&prefs.ShareHistory?Memory()?.Text:null);
    void PreviewQuestion()
    {
        using var doc=JsonDocument.Parse(Snapshot());
        ShowText(JsonSerializer.Serialize(doc.RootElement,new JsonSerializerOptions{
            WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}));
    }
    string SendTerms()
    {
        if(useWallet)return $"平台钱包  ·  {new Uri(member.Endpoint).Authority}  ·  {member.Current?.PriceHint??"等待费率"}";
        try
        {
            var dst=Coach.Destination(prefs.Endpoint);
            return $"自备 API  ·  {dst.Authority}  ·  按服务商费率结算";
        }
        catch(ArgumentException){return "请检查模型设置中的接口地址。";}
    }
    void Chat()
    {
        Body.Put(Panel(AutoControls(),16).Gap(bottom:14));
        var left=V(Header(prefs.LiveCoach?"现在做什么":"开荒与流派",Badge(OnlineReady?"AI 带练":"本地免费",true)),Divider());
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
                    WrapText(choice.Reason,Orange).Gap(top:10),WrapText(move.Check).Gap(top:8),
                    Btn("查看这一步",()=>PlanMode(false)).Gap(top:12));
                return;
            }
            foreach(var tip in Guidance.For(data,report,prefs.Budget))guide.Put(T(tip.Title,14,Orange,true).Gap(bottom:4),WrapText(tip.Text,White).Gap(bottom:12));
            guide.Put(Title("刷图建议").Gap(bottom:7),WrapText(report.Advice(book)[0]));
        }
        refreshGuide=Fill;Fill();left.Put(Scrolling(guide,350));
        left.Put(Divider(),Title("随问题一起发送").Gap(bottom:8),
            WrapText("已读取的角色、面板、升级与装备对比，所选时段统计和最近 18 张地图，以及流派、词条和所选资料。"+(!sample&&prefs.ShareHistory&&Memory()!=null?"含同流派历史习惯摘要。":"")),
            T(useWallet?"平台只接收文字摘要，不上传日志文件。":"不上传日志文件。手动添加的截图会一起发送，请先遮住私人信息。",13,Muted).Gap(top:9));
        var ask=Input(question,94);
        ask.TextChanged+=(_,_)=>question=ask.Text;
        Button Preset(string label,string text)=>Btn(label,()=>{questionArticle=0;ask.Text=text;UpdateIncluded();});
        var right=V(Header(ActiveModel,Btn(useWallet?"平台钱包":"模型设置",()=>Page(useWallet?8:5),false,"\uE713",true)),
            T(SendTerms(),13,Muted).Gap(top:4),
            Divider(),Cols([1,0],included,Btn("预览摘要",PreviewQuestion,false,"",true)),
            available.Gap(top:2),
            new WrapPanel().With(Preset("开荒带路","我是新手。结合等级、技能连接、天赋和背包里的装备，只告诉我现在最值的一步，在哪点、怎么点、怎样确认有效。"),Preset("优化收益","哪些地图净收益更稳定？帮我制定下一组刷图对照方案。").Gap(8),
                Preset("分析换装","结合这些词条、面板和预算，我应该怎么换装？").Gap(8),
                Preset("诊断生存","根据面板和死亡记录，哪些生存属性应优先排查？").Gap(8)).Gap(top:13,bottom:11),
            ask);
        if(image!=null)
            right.Put(Cols([1,0],new Image{Source=image,Height=103,HorizontalAlignment=HorizontalAlignment.Left},
                Btn("移除截图",()=>{image=null;Draw();})).Gap(top:9));
        var send=Btn(cancel==null?(image==null?"发送给 AI":"连同截图发送"):"取消请求",async ()=>{
            if(cancel==null)await Submit();
            else if(autoInFlight){StopAuto();coachNotice="已取消带练，请按实际账单核对用量。";}
            else cancel.Cancel();
        },true);
        var tools=Row();
        if(!useWallet)tools.Put(Btn("粘贴截图",Paste,false,"\uE77F"));
        tools.Put(Btn("清空",()=>{reply=question=lastUsage="";questionArticle=0;image=null;Draw();},false,"",true));
        if(sample)tools.Put(T("示例提问也可能计费",12,Orange).Gap(6));
        var help=ServiceIssue();
        if(help=="")help="点击发送后，AI 会根据上方资料回答。";
        right.Put(Cols([1,0],tools,send).Gap(top:12),
            Divider(),Title("教练回复"),WrapText(cancel!=null?(autoInFlight?"实时教练正在分析变化…":"正在分析本次提问…"):reply.Length==0?help:reply,reply.Length==0?Muted:White).Gap(top:9));
        right.Put(T(lastUsage,12,Muted).Gap(top:10));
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
    void ShowText(string text)
    {
        var box=Input(text,300);box.IsReadOnly=true;
        var win=new Window{Owner=this,Title="焰镜 · 详情",Content=box,Resources=Resources,Width=630,Height=353,WindowStartupLocation=WindowStartupLocation.CenterOwner};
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
