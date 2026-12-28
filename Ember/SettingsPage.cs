using System.Windows;
using System.Windows.Controls;
using static Ember.UI;

namespace Ember;

public partial class MainWindow
{
    int settingsPanel;
    void OpenSettings(int section)
    {
        settingsPanel=section;
        Page(5);
    }
    void Options()
    {
        // Retain edits while switching between sections. Sensitive input only
        // lives in the current page, never in the navigation history.
        var nav=V();var body=V();
        var pages=new FrameworkElement?[4];
        void Show(int index)
        {
            settingsPanel=index;
            nav.Children.Clear();
            nav.Put(Switches([(0,"连接游戏"),(1,"悬浮窗与通知"),(2,"流派与收益"),(3,"自备 API")],index,Show));
            body.Children.Clear();
            body.Put(pages[index]??=index switch{
                1=>Cols([1,1],OverlayOptions().Gap(right:14),V(ValuableSettings(),TrayOptions().Gap(top:12))),
                2=>BuildSettings(),
                3=>ApiSettings(),
                _=>ConnectionSettings()
            });
        }
        Show(settingsPanel);
        Body.Put(UpdateCard().Gap(bottom:10),nav.Gap(bottom:9),body);
    }
    Action? refreshConnection;
    FrameworkElement ConnectionSettings()
    {
        var status=V();
        var search=Btn("自动查找日志",()=>Search(true),true);
        var counts=T("",14,White);
        var progress=T("",12,Muted);
        void Refresh()
        {
            status.Children.Clear();
            status.Put(Header("游戏日志",Badge(sample?"仅使用示例":searching?"正在查找":Label,file!=null&&!data.Offline&&data.Logging!=false)));
            search.IsEnabled=!searching&&!loading;
            search.Content=searching?"正在查找…":"自动查找日志";
            if(file==null)return;
            counts.Text=$"已读 {data.Records:N0} 条记录，识别到 {report.Maps.Length} 张地图和 {data.Gear.Count} 件穿戴。";
            progress.Text=$"已读 {file.Offset:N0} 字节，{data.Incomplete:N0} 条记录缺少上下文。";
        }
        refreshConnection=Refresh;Refresh();
        var log=V(status,Divider());
        if(sample)
        {
            log.Put(T("正在体验示例角色",15,White,true),
                WrapText("示例不会写入你的记录。退出后会自动查找这台电脑上的游戏日志。").Gap(top:6),
                Btn("退出示例并连接游戏",EndDemo,true).Gap(top:14));
        }
        else
        {
            log.Put(T(file==null?"还没有找到游戏日志":"当前文件",15,White,true),
                WrapText(file?.PathName??"进入角色后开启本地日志，焰镜会自动查找。").Gap(top:6),
                new WrapPanel().With(search.Gap(right:8,bottom:5),Btn("选择游戏目录",Folder).Gap(right:8,bottom:5),
                    Btn("选择日志文件",SelectLog).Gap(bottom:5)).Gap(top:15));
            if(file!=null)
            {
                var feedback=T("",13,Muted);
                log.Put(Divider(),counts,progress.Gap(top:6),
                    Btn("读取最新日志",()=>{
                        if(file==null||loading)return;
                        long offset=file.Offset;
                        Tick();
                        Feedback(feedback,warning!=""?warning:file.Offset==offset?"已检查，游戏还没有写入新记录。":"已读取最新的游戏记录。",warning=="");
                    }).Gap(top:10),feedback.Gap(top:5));
            }
        }
        var steps=V(Title("没有读到角色时"),Divider(),
            T("1    先选角色，再开日志",15,White,true),
            WrapText("在游戏设置里开启本地日志，正常游玩即可，无需退出重登。").Gap(top:4),
            T("2    让焰镜找到文件",15,White,true).Gap(top:15),
            WrapText("点击「自动查找日志」。找不到时选择游戏安装目录，或从 TorchLight\\Saved\\Logs 里选择 UE_game.log。").Gap(top:4),
            T("3    在游戏中打开角色信息",15,White,true).Gap(top:15),
            WrapText("按 B 打开背包，点「信息」，依次查看伤害、生存和其他。游戏写出属性后会自动显示。").Gap(top:4));
        log.Put(Divider(),WrapText("游戏日志保留在这台电脑上。在线提问和 AI 带练只发送摘要及主动附加的内容。"));
        return Cols([1.06,1],Panel(log).Gap(right:14),Panel(steps));
    }
    static void Feedback(TextBlock message,string text,bool ok)
    {
        message.Text=text;
        message.Foreground=ColorOf(ok?Mint:Orange);
    }
    FrameworkElement ValuableSettings()
    {
        var threshold=Input(prefs.DropMinimum.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Describe("单次掉落提醒金额","按初火源质计价，填 0 关闭。","DropMinimum");
        var status=T("",13,Muted);
        var apply=Btn("保存掉落提醒",()=>{
            if(!LogReader.Money(threshold.Text.Trim(),out var minimum))
            {
                Feedback(status,"请输入不小于 0 的金额。",false);return;
            }
            prefs.DropMinimum=minimum;
            if(!Save())return;
            UpdateOverlay();
            Feedback(status,minimum==0?"已关闭高价值掉落提醒。":$"已保存。单次掉落达到 {minimum} 火时提醒。",true);
        }).Describe("保存掉落提醒","","SaveDrop");
        threshold.TextChanged+=(_,_)=>Feedback(status,"金额已修改，点击保存后生效。",false);
        return Panel(V(Title("高价值掉落提醒"),WrapText("单次拾取达到以下金额时，悬浮窗提醒 30 秒。填 0 关闭。").Gap(top:5),
            Cols([1,0,0],threshold,T("火",14,Muted).Gap(8,0,12),apply).Gap(top:10),status.Gap(top:6)),16);
    }
    FrameworkElement BuildSettings()
    {
        var build=Input(prefs.Build,78);var budget=Input(prefs.Budget?.ToString()??"");
        var fee=Input(prefs.FeePercent.ToString());var status=T("",13,Muted);
        var form=V(Title("我的流派与预算"),Divider(),T("目标（选填，提问和带练时发给 AI）",13,Muted).Gap(bottom:7),
            PromptBox(build,"流派与目标","例如，冰锥术开荒，先提高生存，再加快清图。"),
            Cols([1,1],V(T("初火预算（火）",13,Muted).Gap(bottom:6),PromptBox(budget,"初火预算","留空表示不限预算")).Gap(right:10),
                V(T("卖出手续费（%）",13,Muted).Gap(bottom:6),PromptBox(fee,"卖出手续费","填 0 到 100"))).Gap(top:14));
        var apply=Btn("保存流派与收益设置",()=>{
            if(budget.Text.Trim()!=""&&!LogReader.Money(budget.Text.Trim(),out _))
            {Feedback(status,"预算请填不小于 0 的数字，或留空。",false);return;}
            if(!LogReader.Money(fee.Text.Trim(),out decimal tax)||tax>100)
            {Feedback(status,"手续费请填 0 到 100 的数字，不要加百分号。",false);return;}
            prefs.Budget=LogReader.Money(budget.Text.Trim(),out var value)?value:null;
            prefs.FeePercent=tax;prefs.Build=build.Text.Trim();
            if(!Save())return;
            RefreshReport();Feedback(status,"设置已保存，刷图收益已重新计算。",true);
        },true).Describe("保存流派与收益设置","","SaveBuild");
        foreach(var box in new[]{build,budget,fee})box.TextChanged+=(_,_)=>Feedback(status,"有未保存的修改。",false);
        form.Put(apply.Gap(top:16),status.Gap(top:8));
        var help=V(Title("收益怎么算"),Divider(),
            T("净收益 = 掉落估值 − 开图消耗 − 手续费",15,Mint,true),
            WrapText("1 火代表 1 个初火源质。仅对非初火源质掉落估算卖出手续费。没有报价的物品先记数量。").Gap(top:8),
            WrapText("地图用时不足 30 秒时不估算时薪。已结束且有赛季编号的地图保存在本机，按最新有效报价重新估值。").Gap(top:9),
            Btn("查看刷图收益",()=>Page(1)).Gap(top:14));
        return Cols([1.1,1],Panel(form).Gap(right:14),Panel(help));
    }
    FrameworkElement ApiSettings()
    {
        var url=Input(prefs.Endpoint).Describe("接口地址","","ApiEndpoint");
        var model=Input(prefs.Model).Describe("模型名称","","ApiModel");
        var password=new PasswordBox{Password=sessionKey,Background=ColorOf(Dark),Foreground=ColorOf(White),BorderBrush=ColorOf("#3A4359"),Padding=new(11,9,11,9),MaxLength=1024};
        password.Describe("API 密钥","只在本次运行中使用，退出焰镜后清除。","ApiKey");
        var status=T("",13,Muted);
        bool Changed()=>prefs.Endpoint!=url.Text.Trim()||prefs.Model!=model.Text.Trim()||sessionKey!=password.Password.Trim();
        void Apply()
        {
            try
            {
                var dst=Coach.Destination(url.Text.Trim());
                if(string.IsNullOrWhiteSpace(model.Text))throw new ArgumentException("请填写模型名称。");
                bool changed=Changed();
                if(changed)
                {
                    StopAuto();
                    if(password.Password.Trim()!=""||dst.IsLoopback)useWallet=false;
                }
                prefs.Endpoint=url.Text.Trim();prefs.Model=model.Text.Trim();sessionKey=password.Password.Trim();
                if(!Save())return;
                if(changed&&!useWallet)EnableOnlineCoach();
                UpdateOverlay();
                Feedback(status,useWallet?"已保存。当前仍选择平台模型。":OnlineReady?"已保存并开启带练，按服务商费率计费。":
                    ServiceIssue()!=""?"已保存地址和模型。填写密钥后才能调用。":"已保存。可在 AI 教练页提问。",true);
            }catch(ArgumentException e){Feedback(status,e.Message,false);}
        }
        var save=Btn("保存接口设置",Apply,true);
        var manual=ManualOnlyOption();
        void RefreshButton()
        {
            bool local=Uri.TryCreate(url.Text.Trim(),UriKind.Absolute,out var address)&&address.IsLoopback;
            bool starts=Changed()&&!sample&&prefs.LiveCoach&&!prefs.ManualAIOnly&&(local||password.Password.Trim()!="");
            string label=starts?"保存并开启 AI 带练（按量计费）":"保存接口设置";
            save.Content=label;save.Describe(label,starts?"立即发送角色摘要，服务商可能计费。":"密钥不写入磁盘。","SaveApi");
        }
        save.Click+=(_,_)=>RefreshButton();
        void ChangedInput(){Feedback(status,"修改后请保存接口设置。",false);RefreshButton();}
        model.TextChanged+=(_,_)=>ChangedInput();
        password.PasswordChanged+=(_,_)=>ChangedInput();
        url.TextChanged+=(_,_)=>{password.Clear();Feedback(status,"接口地址已更改，请重新填写对应的密钥。",false);RefreshButton();};
        manual.Click+=(_,_)=>RefreshButton();RefreshButton();
        var form=V(Header("使用自己的模型",Badge("无需登录",true)),Divider(),
            T("接口地址",13,Muted).Gap(bottom:6),url,
            T("模型名称",13,Muted).Gap(top:11,bottom:6),model,
            T("API 密钥（只在本次运行有效）",13,Muted).Gap(top:11,bottom:6),password,
            save.Gap(top:14),status.Gap(top:7));
        var info=V(Title("何时会产生费用"),Divider(),manual,
            WrapText("勾选后，只有发送问题才调用模型。取消勾选不会自动扣费。按钮显示「保存并开启 AI 带练」时，保存就会启用自动分析。").Gap(top:9),
            WrapText("自动带练会在角色升级、加点或换装时发送摘要。用量由你的服务商计费。").Gap(top:7),Divider(),
            T("没有 API 密钥？",15,White,true),
            WrapText("可以用平台余额开启 AI 带练，也可以继续使用免费本地指导。").Gap(top:5),
            Btn(member.SignedIn?"查看平台模型":"登录平台账号",()=>Page(8)).Gap(top:10),
            T("自备接口需兼容 Chat Completions。",12,Muted).Gap(top:11));
        return Cols([1.1,1],Panel(form).Gap(right:14),Panel(info));
    }
}
