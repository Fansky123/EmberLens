using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using static Ember.UI;
namespace Ember;
public partial class MainWindow
{
    readonly Membership member;
    bool useWallet,accountBusy,accountOK;
    string accountStatus="",nameText="",pendingOrder="",pendingPayment="";
    int walletView,walletPage=1;
    Ledger? ledger;
    Orders? orders;
    string ActiveModel=>useWallet?member.Current?.Model??"平台模型":prefs.Model;
    static string Yuan(long nano)=>"¥"+(nano/1000000000m).ToString("0.00#######",CultureInfo.InvariantCulture);
    static string Stamp(long seconds)=>seconds is >0 and <253402300799?DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime().ToString("MM-dd HH:mm"):"—";
    static PasswordBox Pass()=>new(){Background=ColorOf(Dark),Foreground=ColorOf(White),BorderBrush=ColorOf("#3A4359"),Padding=new(10,9,10,9),MaxLength=72};
    async void AccountAction(Func<Task> work,string success="")
    {
        if(accountBusy||disposed)return;
        accountBusy=true;accountOK=false;accountStatus="正在连接账号服务…";
        if(tab==8)Draw();
        try{await work();accountOK=true;accountStatus=success;}
        catch(AccountError e){accountStatus=e.Message;}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException){accountStatus="本机登录状态无法保存，请检查用户目录和系统凭据。";}
        catch(Exception){accountStatus="账号服务响应异常，请刷新后核对实际结果。";}
        finally
        {
            accountBusy=false;
            if(useWallet&&member.Current==null)StopAuto();
            if(!member.SignedIn)
            {
                useWallet=false;
                ledger=null;orders=null;pendingOrder=pendingPayment="";walletView=0;walletPage=1;
            }
            if(!disposed)UpdateWindowTools();
            if(!disposed&&tab is 8 or 4 or 9)Draw();
        }
    }
    void Account()
    {
        if(accountStatus!="")Body.Put(T(accountStatus,14,accountBusy?Muted:accountOK?Mint:Orange).Gap(bottom:12));
        var p=member.Current;
        if(p==null)
        {
            if(member.SignedIn)
            {
                var saved=V(Title(accountBusy?"正在连接平台":"登录已保留"),WrapText("连接后可查看余额和使用平台 AI。现在仍可使用免费本地指导。").Gap(top:10),
                    Row(Btn("重试连接",()=>AccountAction(member.Refresh),true),Btn("退出登录",()=>AccountAction(member.Logout)).Gap(8)).Gap(top:12));
                saved.IsEnabled=!accountBusy;
                Body.Put(Panel(saved));return;
            }
            var user=Input(nameText).Describe("账号");var pwd=Pass().Describe("密码","新账号至少 10 个字符。");
            var remember=new CheckBox{Content="在本机记住登录状态",Foreground=ColorOf(Muted),VerticalContentAlignment=VerticalAlignment.Center};
            void Login(bool create)
            {
                if(accountBusy)return;
                nameText=user.Text.Trim();
                if(nameText==""||pwd.Password==""){Tell("请先填写账号和密码。");return;}
                if(create&&MessageBox.Show(this,$"注册共用账号「{nameText}」？已有酒馆手记账号可直接登录。","确认注册",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                string secret=pwd.Password;bool save=remember.IsChecked==true;
                AccountAction(async()=>{
                    await member.Login(nameText,secret,create,save);
                    walletView=0;walletPage=1;
                },create?"注册成功，已登录。":"已登录。");
            }
            var login=V(Header("登录焰镜账号",Badge("可选")),WrapText("已有酒馆手记账号？直接登录即可，两款助手共用账号和余额。").Gap(top:11),T("账号",13,Muted).Gap(top:17,bottom:6),user,
                T("密码   ·   注册时至少 10 个字符",13,Muted).Gap(top:13,bottom:6),pwd,remember.Gap(top:14),
                Row(Btn("登录",()=>Login(false),true),Btn("注册账号",()=>Login(true)).Gap(9)).Gap(top:16),
                Divider(),WrapText("登录和查看余额不扣费。勾选记住登录后，凭证由当前 Windows 用户加密保管，不保存密码。"));
            var info=V(Header("自备 API",Badge("无需登录",true)),WrapText("已有模型接口和密钥？在设置中填写兼容 Chat Completions 的地址、模型和密钥，即可使用 AI 教练。").Gap(top:11),
                Btn("设置自备 API",()=>OpenSettings(3)).Gap(top:14),Divider(),
                Title("哪些功能要付费？"),WrapText("查百科、计算刷图收益、对比装备和本地加点建议都免费。平台 AI 带练和单次提问按账号费率结算。自备 API 由对应服务商计费。").Gap(top:10));
            login.IsEnabled=!accountBusy;Body.Put(Cols([1.1,1],Panel(login).Gap(right:14),Panel(info)));return;
        }
        var top=V(Cols([1,0],Row(Title(p.User.Name),Badge(OnlineReady?useWallet?"平台 AI 带练中":"自备 AI 带练中":useWallet?"已选择平台模型":"平台带练未开启",OnlineReady).Gap(12)),
            Row(Btn("刷新余额",()=>AccountAction(async()=>{await member.Refresh();await FetchLedger();})),Btn("退出登录",()=>{if(useWallet)StopAuto();AccountAction(member.Logout);},false,"",true).Gap(6))),
            Cols([1,1,1],Tile("共用余额",Yuan(p.User.BalanceNano),Orange).Gap(right:10),Tile("今日用量（Token）",p.Tokens.ToString("N0")).Gap(right:10),Tile("今日模型费用",Yuan(p.SpentNano))).Gap(top:13),
            T("与酒馆手记共用账号、余额和模型选择。今日用量为两款助手合计。",13,Muted).Gap(top:9));
        top.IsEnabled=!accountBusy;
        Body.Put(Panel(top),Switches([(0,"模型与充值"),(1,"收支明细"),(2,"充值订单"),(3,"修改密码")],walletView,i=>{
            if(accountBusy)return;walletView=i;walletPage=1;ledger=null;orders=null;
            if(i is 1 or 2)AccountAction(FetchLedger);else Draw();
        }).Gap(top:14,bottom:10));
        if(accountBusy)return;
        if(walletView==3)
        {
            var old=Pass();var fresh=Pass();var verify=Pass();
            Body.Put(Panel(V(Title("修改密码"),WrapText("修改后焰镜和酒馆手记都需要使用新密码重新登录。").Gap(top:10),T("当前密码",13,Muted).Gap(top:14,bottom:5),old,T("新密码",13,Muted).Gap(top:12,bottom:5),fresh,
                T("重复新密码",13,Muted).Gap(top:12,bottom:5),verify,
                Btn("修改密码并退出登录",()=>{
                    if(fresh.Password!=verify.Password||fresh.Password==""){Tell("新密码为空或两次输入不一致。");return;}
                    if(useWallet)StopAuto();AccountAction(()=>member.ChangePassword(old.Password,fresh.Password),"密码已更新，请重新登录。");
                },true).Gap(top:14))));return;
        }
        if(walletView!=0){LedgerPage();return;}
        bool active=useWallet&&OnlineReady;
        bool metered=p.Metered;
        string status=!p.AI?"平台模型未开放":!member.Available?
            metered&&p.User.BalanceNano<=0?"余额不足":metered?"请刷新费率":"会员已到期":
            active?"AI 带练中":useWallet?"已连接平台":"可使用";
        var models=V(Header("平台模型",Badge(status,member.Available)),Divider());
        foreach(var tier in new[]{"standard","premium"})
        {
            bool basic=tier=="standard",selected=p.User.Choice==tier;
            string title=basic?p.StandardModel:p.PremiumModel;
            var rate=basic?p.StandardRate:p.PremiumRate;
            var pick=Btn("选择此模型",()=>{
                if(p.User.Choice==tier)return;
                if(useWallet){StopAuto();useWallet=false;}
                AccountAction(()=>member.SelectModel(tier),"已切换模型。可开启带练或单独提问。");
            }).Describe("选择 "+title,"两款助手将共用此选择，当前平台带练会暂停。","Pick"+tier);
            models.Put(Header(title,selected?Badge("已选择",true):pick),
                T(metered?rate?.Line??"等待费率":"按会员权益使用",13,Muted).Gap(top:4,bottom:11));
        }
        if(metered)models.Put(WrapText("费率单位为元 / 百万 Token。切换模型会暂停当前平台带练。"));
        models.Put(ManualOnlyOption().Gap(top:10),Divider(),
            Row(Btn("设置自备 API",()=>OpenSettings(3)),T("密钥只在本次运行有效。",12,Muted).Gap(10)));
        bool automatic=!prefs.ManualAIOnly&&!sample;
        string bill=metered?"（按量计费）":"";
        string help=active?"角色变化时会自动分析。暂停后仍能手动提问。":
            !p.AI?"平台暂未开放模型，免费本地指导仍可使用。":
            !member.Available?metered&&p.User.BalanceNano<=0?"充值到账后就能使用平台模型。":"请刷新余额，检查模型费率或会员状态。":
            sample?"示例不会启动自动带练。手动向平台发送示例问题也会消耗额度。":
            !automatic?"仅发送问题时调用平台模型。取消勾选后，可手动开启自动带练。":
            (CanReview?"开启后先分析上次角色。":"开启后自动发送角色摘要。")+"升级、加点或换装时会再次分析"+(metered?"并计费。":"。");
        var actions=new WrapPanel();
        if(active)actions.Put(Btn("暂停 AI 带练",()=>{StopAuto();Draw();UpdateOverlay();}).Gap(right:8,bottom:5));
        else if(automatic&&member.Available)actions.Put(Btn("开启 AI 带练"+bill,()=>BeginCoaching(true),true)
            .Describe("开启平台 AI 带练"+bill,help,"StartWallet").Gap(right:8,bottom:5));
        if(member.Available)
            actions.Put(Btn(useWallet?"去提问":"用平台单次提问",()=>{
                if(!member.Available)return;
                if(!useWallet){StopAuto();useWallet=true;UpdateOverlay();}
                Page(4);
            },!automatic).Describe("用平台单次提问","进入提问页，手动点击发送后才会提交本次提问。","WalletChat").Gap(bottom:5));
        if(useWallet)actions.Put(Btn("停止使用平台模型",()=>{StopAuto();useWallet=false;Draw();UpdateOverlay();},false,"",true).Gap(bottom:5));
        string current=p.Model+"   ·   "+(member.Available?p.PriceHint:status);
        top.Put(Divider(),Cols([1,0],V(T(current,14,White,true),T(help,13,Muted).Gap(top:6)).Gap(right:16),actions));
        var topup=V(Title("钱包充值"),Divider());
        if(p.Pay&&(p.Alipay||p.Wxpay))
        {
            var amount=Input("10").Describe("充值金额（元）");
            topup.Put(T($"充值金额 / 元   ·   {p.MinRecharge/100m:0.##} 至 {p.MaxRecharge/100m:0.##}",13,Muted).Gap(bottom:7),amount);
            var methods=Row();
            void Checkout(string method)
            {
                if(!decimal.TryParse(amount.Text.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)||n<p.MinRecharge/100m||n>p.MaxRecharge/100m||decimal.Round(n,2)!=n)
                {Tell("请在允许范围内填写金额，最多两位小数。");return;}
                string system=method=="alipay"?"支付宝":"微信";
                if(MessageBox.Show(this,$"创建 {system} 充值订单 ¥{n:0.00}？支付由你在浏览器中完成。","创建订单",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                int cents=decimal.ToInt32(n*100);
                string key=method+"/"+cents;
                if(pendingOrder==""||pendingPayment!=key){pendingOrder=Guid.NewGuid().ToString("N");pendingPayment=key;}
                AccountAction(async()=>{
                    var result=await member.TopUp(method,cents,pendingOrder);
                    if(result.Amount!=cents||!Uri.TryCreate(result.URL,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo!="")
                        throw new AccountError("订单信息异常，未打开支付链接。请查看订单。");
                    if(MessageBox.Show(this,$"在浏览器打开 {uri.Host} 完成支付？\n订单 {result.ID}","前往支付",MessageBoxButton.OKCancel)==MessageBoxResult.OK)
                        Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});
                    pendingOrder=pendingPayment="";
                },"请在支付完成后刷新余额和充值订单。");
            }
            if(p.Alipay)methods.Put(Btn("支付宝充值",()=>Checkout("alipay"),true).Gap(right:8));
            if(p.Wxpay)methods.Put(Btn("微信充值",()=>Checkout("wxpay")));
            topup.Put(methods.Gap(top:12));
        }
        else topup.Put(WrapText("暂时无法充值。已付款的订单可在「充值订单」里查看。"));
        topup.Put(Divider(),WrapText("确认金额后在浏览器完成支付。支付后请点「刷新余额」，未到账可查看「充值订单」和「收支明细」。"));
        Body.Put(Cols([1.2,1],Panel(models).Gap(right:14),Panel(topup)));
    }
    async Task FetchLedger()
    {
        if(walletView==1)ledger=await member.Movements(walletPage);
        if(walletView==2)orders=await member.History(walletPage);
    }
    void LedgerPage()
    {
        bool bills=walletView==1;int total=bills?ledger?.Total??0:orders?.Total??0;
        var rows=V(Title(bills?"收支明细":"充值订单"),Divider());
        if(bills)
        {
            double[] w=[1.1,1.25,1.5,1,1];
            rows.Put(Table(w,["时间","项目","输入 / 缓存 / 输出","增减","结余"],true));
            foreach(var item in ledger?.Items??[])
            {
                string source=item.Kind=="usage"?(item.Note=="焰镜"?"焰镜":"酒馆手记"):item.Kind=="gift"?"赠送":"充值";
                var line=Table(w,[Stamp(item.Created),source,item.Kind=="usage"?$"{item.InputTokens} / {item.CachedTokens} / {item.OutputTokens}":"—",Yuan(item.DeltaNano),Yuan(item.BalanceNano)],false,Mint);
                line.ToolTip=item.Kind=="usage"?source+" · "+item.Model:item.Note;rows.Put(line);
            }
        }
        else
        {
            double[] w=[2.2,1,1,1,1];
            rows.Put(Table(w,["订单","时间","渠道","金额","状态"],true));
            foreach(var item in orders?.Items??[])rows.Put(Table(w,[item.ID,Stamp(item.Created),item.Method=="wxpay"?"微信":"支付宝",$"¥{item.Amount/100m:0.00}",item.Paid>0?"已入账":"待支付"],false,item.Paid>0?Mint:Muted));
        }
        if(total==0)rows.Put(T("暂无记录",14,Muted).Gap(top:10));
        void Go(int page){walletPage=page;AccountAction(FetchLedger);}
        var prev=Btn("上一页",()=>Go(walletPage-1));var next=Btn("下一页",()=>Go(walletPage+1));
        prev.IsEnabled=walletPage>1;next.IsEnabled=walletPage*20<total;
        rows.Put(Cols([1,0],T($"共 {total} 笔    第 {walletPage} 页",13,Muted),Row(prev,next.Gap(7))).Gap(top:12));
        Body.Put(Panel(rows));
    }
}
