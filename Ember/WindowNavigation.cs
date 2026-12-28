using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using static Ember.UI;

namespace Ember;

public partial class MainWindow
{
    readonly record struct PageVisit(int Page,double Offset,int Settings,int Equipment,CoachTopic Topic,bool Manual);
    readonly List<PageVisit> history=[];
    bool rememberPage;
    Button back=null!,connection=null!,accountLink=null!,exportLink=null!,settingsLink=null!;
    TextBlock pinLabel=null!;
    static readonly (int Page,string Glyph,string Tip)[] Destinations=[
        (0,"\uE80F","连接游戏，查看角色下一步和本次收益"),
        (6,"\uE77B","查看角色穿戴、技能连接、天赋和属性"),
        (9,"\uE8FD","看教练指定的技能、天赋位置和换装步骤"),
        (4,"\uE8BD","管理 AI 带练，向教练单独提问"),
        (3,"\uE7C1","查看换装提升、手动对比词条或计算打造成本"),
        (1,"\uE9D9","查看每张地图的掉落、支出和收益"),
        (2,"\uE8C7","查物品价格、看走势、设置到价提醒"),
        (7,"\uE82D","查技能效果、装备属性、材料和攻略")
    ];

    void BuildWindowTools()
    {
        Button Tool(string title,string glyph,Action action)
        {
            var b=Btn("",action,false,glyph,true).Describe(title,title);
            b.Width=37;b.Height=34;return b;
        }
        back=Btn("返回",Back,false,"\uE72B",true).Describe("返回上一页","","Back");
        connection=Btn("",()=>{if(sample)EndDemo();else OpenSettings(0);},false,"",true);
        AutomationProperties.SetAutomationId(connection,"Connection");
        Location.Put(back.Gap(right:8),connection);
        accountLink=Btn("",()=>Page(8),false,"",true);
        AutomationProperties.SetAutomationId(accountLink,"AccountLink");
        pin=Btn("",ToggleOverlay);
        pin.Padding=new(11,6,11,6);
        pinLabel=T("",13,White,true);
        pin.Content=Row(Glyph("\uE8A7",14,White).Gap(right:7),pinLabel);
        settingsLink=Btn("设置",()=>OpenSettings(0),false,"\uE713",true)
            .Describe("设置","连接游戏、悬浮窗、通知、流派预算和自备 API","OpenSettings");
        minimizeButton=Tool("最小化","\uE921",()=>WindowState=WindowState.Minimized);
        closeButton=Tool("退出焰镜","\uE8BB",Close);
        Controls.Put(accountLink.Gap(right:7),pin.Gap(right:5),settingsLink.Gap(right:8),
            minimizeButton,Tool("最大化 / 还原","\uE922",Maximize),closeButton);
        exportLink=Btn("导出刷图记录",Export,false,"\uE896",true)
            .Describe("导出刷图记录","保存为 CSV 文件，可用 Excel 打开。","ExportRuns");
        Bottom.Put(Btn("选择日志文件",SelectLog,false,"\uE8E5",true)
            .Describe("选择日志文件","选择游戏生成的 UE_game.log","ChooseLog"),exportLink,UpdateShortcut());
        PreviewKeyDown+=(_,e)=>{
            if(e.SystemKey!=Key.Left||Keyboard.Modifiers!=ModifierKeys.Alt)return;
            e.Handled=true;Back();
        };
        UpdateWindowTools();
    }
    void UpdateWindowTools()
    {
        if(pinLabel==null)return;
        string pinText=overlay==null?"打开悬浮窗":"关闭悬浮窗";
        if(pinLabel.Text!=pinText)
        {
            pinLabel.Text=pinText;
            pin.Describe(pinText,overlay==null?"在游戏上方显示加点、换装提醒和刷图收益。":"隐藏悬浮窗，仍会继续记录游戏。","ToggleOverlay");
        }
        string person=member.SignedIn?"个人中心":"登录 / 注册";
        if(!Equals(accountLink.Content,person))
        {
            accountLink.Content=person;
            accountLink.Describe(person,member.SignedIn?"查看余额、消费记录与模型设置":"免费功能无需登录。登录后可使用平台 AI。");
        }
        accountLink.Foreground=ColorOf(tab==8?Orange:White);
        accountLink.Background=ColorOf(tab==8?"#453229":"#161B2A");
        settingsLink.Background=ColorOf(tab==5?"#453229":"#161B2A");
        string status=sample?"退出示例":file==null&&!loading?"连接游戏":Label;
        if(!Equals(connection.Content,status))
        {
            connection.Content=status;
            bool live=!sample&&file!=null&&!data.Offline&&data.Logging!=false&&!loading;
            connection.Background=ColorOf(live?"#183836":"#3F2D27");
            connection.Foreground=ColorOf(live?Mint:Orange);
            connection.Describe(status,sample?"退出示例，重新连接本机游戏日志。":"查看游戏连接状态，自动查找或更换日志文件。");
        }
        if(tab!=1||statsView==3)UpdateExport(report.Maps.Length,"本次游戏");
    }
    void UpdateExport(int count,string scope)
    {
        exportLink.IsEnabled=count>0;
        exportLink.Describe("导出刷图记录",count>0?$"将{scope}的 {count} 张地图保存为 CSV 文件，可用 Excel 打开。":"这个范围内还没有刷图记录可以导出。");
    }
    void OpenDetails(int page)
    {
        Page(page);
        // Character attributes and the budget table close their pages.
        // Go directly to the requested section instead of making the user hunt for it.
        Scroll.ScrollToEnd();
    }
    void Back()
    {
        if(QuickInfo.Visibility==Visibility.Visible){HideInfo();return;}
        if(history.Count==0)return;
        var previous=history[^1];history.RemoveAt(history.Count-1);
        if(previous.Page==5)settingsPanel=previous.Settings;
        if(previous.Page==3)equipmentView=previous.Equipment;
        if(previous.Page==9)
        {
            coachTopic=previous.Topic;
            manualPlan=previous.Manual&&!OnlineReady;
        }
        rememberPage=false;Page(previous.Page);
        Scroll.ScrollToVerticalOffset(previous.Offset);
    }
    void Visit(int next)
    {
        if(rememberPage&&tab!=next)
        {
            history.Add(new(tab,Scroll.VerticalOffset,settingsPanel,equipmentView,coachTopic,manualPlan));
            if(history.Count>24)history.RemoveAt(0);
        }
        rememberPage=true;
        back.Visibility=history.Count==0?Visibility.Collapsed:Visibility.Visible;
        if(history.Count>0)back.Describe("返回"+sections[history[^1].Page],"返回「"+sections[history[^1].Page]+"」  Alt + ←");
        tab=next;
        Navigation.Children.Clear();
        foreach(var (index,glyph,tip) in Destinations)
        {
            bool selected=tab==index||index==9&&tab==10;
            string color=selected?Orange:"#D1DAF1";
            var button=Btn("",()=>{
                if(index==9&&prefs.LiveCoach)PlanMode(false);
                else if(index==3)OpenEquipment(0);
                else Page(index);
            },false,"",true).Describe(sections[index],tip,"Nav"+index);
            button.Padding=new(3,7,3,7);
            button.VerticalAlignment=VerticalAlignment.Stretch;
            button.Content=Row(Glyph(glyph,15,color).Gap(right:7),T(sections[index],14,color,true));
            AutomationProperties.SetItemStatus(button,selected?"当前页":"");
            var cell=new Grid();cell.Put(button);
            if(selected)
            {
                button.Background=ColorOf("#32282A");
                cell.Put(new Border{Background=ColorOf(Orange),Height=3,VerticalAlignment=VerticalAlignment.Bottom,IsHitTestVisible=false});
            }
            Navigation.Put(cell.Gap(2,2,2,0));
        }
    }
    void SectionHeading()
    {
        if(tab is 0 or 5)return;
        string hint=tab switch{
            1=>"收益按初火源质折算，1 火代表 1 个初火源质。",
            2=>"搜索物品看单价。读到角色赛季后还可以看走势、设置提醒。",
            3=>equipmentView switch{1=>"输入两件装备的属性，计算换装前后的增减。",2=>"按材料用量和物价估算成本。",_=>"在游戏背包里查看装备，焰镜会读取伤害和防御变化。"},
            4=>OnlineReady?"带练已开启，角色变化后会自动分析。":"开启带练跟着做，也可以只问一个问题。",
            6=>"点装备或技能看详情，关闭详情就能继续查看角色。",
            7=>"查技能效果、天赋位置、装备属性和材料用途。",
            8=>"管理账号、AI 模型和钱包。免费功能无需登录。",
            9=>Guided?data.Offline?"这里是上次角色的记录，本次上线后会自动更新。":"照着当前步骤在游戏里操作，完成后自动更新。":"手动选择目标，查看不同加点方案。",
            10=>OnlineReady?"按教练给出的先后顺序操作。":"查看成长步骤、死亡记录和装备预算。",
            _=>""
        };
        var row=Cols([0,1,0],T(sections[tab],21,White,true),T(hint,13,Muted).Gap(16),
            tab==2&&!sample&&book.Online?PriceSyncButton():new Border());
        Body.Put(row.Gap(bottom:12));
    }
}
