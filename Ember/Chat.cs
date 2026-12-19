using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Ember.UI;
namespace Ember;
public partial class MainWindow
{
    string Snapshot(bool automatic=false)=>Coach.Context(data,sample,prefs.Build,automatic?"":before,automatic?"":after,prefs.Budget,
        automatic?report:new Report(SelectedRuns(),book),!automatic&&focusId>0?tape.Get(focusId,days,book):null,
        automatic?0:wikiId,!automatic&&materials.Any()?Guidance.Craft(materials,book,prefs.Budget,data.Role.CurrentTrial):"");
    void Chat()
    {
        Body.Put(Panel(AutoControls(),16).Gap(bottom:14));
        var left=V(Header("开荒与流派",Badge("离线免费",true)),Divider());
        var guide=V();
        void Fill()
        {
            guide.Children.Clear();
            if(prefs.LiveCoach)
            {
                var advice=LiveAdvice.For(data,report,Growth(),VisibleSwaps());
                guide.Put(T("现在 · "+advice.Stage,15,Mint,true),WrapText(advice.Action,White).Gap(top:5));
                if(advice.Farm!="")guide.Put(WrapText("刷图   "+advice.Farm,White).Gap(top:5));
                guide.Put(Divider());
            }
            foreach(var tip in Guidance.For(data,report,prefs.Budget))guide.Put(T(tip.Title,14,Orange,true).Gap(bottom:4),WrapText(tip.Text,White).Gap(bottom:12));
            guide.Put(Title("刷图建议").Gap(bottom:7),WrapText(report.Advice(book)[0]));
        }
        refreshGuide=Fill;Fill();left.Put(Scrolling(guide,390));
        left.Put(Divider(),Title("这次会发送什么？").Gap(bottom:10),
            WrapText($"所选时段统计、最多 18 张地图、角色与面板、近期装备比较、当前行情与百科选项、流派和词条。"),
            Btn("预览本次摘要",()=>ShowText(Snapshot())).Gap(top:12),
            WrapText("不会上传日志文件。截图仅在你添加并确认后发送，请事先裁掉账号等私人信息。").Gap(top:14));
        var ask=Input(question,105);
        ask.TextChanged+=(_,_)=>question=ask.Text;
        var right=V(Header(ActiveModel,Btn(useWallet?"平台钱包":"模型设置",()=>Page(useWallet?8:5),false,"\uE713",true)),
            new WrapPanel().With(Btn("开荒带路",()=>ask.Text="根据等级、技能连接和装备，告诉我下一步做什么，列出优先三项。"),Btn("优化收益",()=>ask.Text="哪些地图净收益更稳定？帮我制定下一组刷图对照方案。").Gap(8),
                Btn("分析换装",()=>ask.Text="结合这些词条、面板和预算，我应该怎么换装？").Gap(8),
                Btn("诊断生存",()=>ask.Text="根据面板和死亡记录，哪些生存属性应优先排查？").Gap(8)).Gap(top:14,bottom:11),
            ask);
        if(image!=null)
            right.Put(Cols([1,0],new Image{Source=image,Height=103,HorizontalAlignment=HorizontalAlignment.Left},
                Btn("移除截图",()=>{image=null;Draw();})).Gap(top:9));
        var send=Btn(cancel==null?
                "发送给 AI":"取消请求",()=>{if(cancel==null)Submit();else cancel.Cancel();},true);
        right.Put(Cols([1,0],Row(Btn("粘贴截图",Paste,false,"\uE77F"),Btn("清空",()=>{reply="";question="";image=null;Draw();},false,"",true)),send).Gap(top:12),
            Divider(),Title("教练回复"),WrapText(cancel!=null?"模型正在分析这次快照…":reply.Length==0?"可在个人中心启用平台模型，或在设置中填写自备密钥。在线分析可能按用量计费。":reply,reply.Length==0?Muted:White).Gap(top:10));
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
    async void Submit()
    {
        if(cancel!=null)return;
        if(string.IsNullOrWhiteSpace(question)){Tell("请先输入想问的问题。");return;}
        if(!CheckService())return;
        if(useWallet&&image!=null){Tell("平台教练只接收文字摘要。请移除图片，或在个人中心切换至支持图片的自备模型。");return;}
        string snapshot=Snapshot(),prompt=question,signature=DecisionKey();
        var attached=image;
        var current=data;string key=InputKey();
        string price=useWallet?member.Current!.PriceHint:"按所选服务的实际费率结算。";
        if(MessageBox.Show(this,$"向 {ServiceLabel} 发送问题、{(sample?"示例":"本次")}摘要{(image==null?"":"和 1 张截图")}？\n{price}","确认调用 AI",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        if(current!=data||signature!=DecisionKey()||question!=prompt||attached!=image||key!=InputKey()){Tell("角色或问题已变化，请重新确认。");return;}
        await RunQuestion(snapshot,prompt,signature,false,attached);
    }
}
