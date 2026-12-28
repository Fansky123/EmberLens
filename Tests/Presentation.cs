using System.Net;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Text.Json;
using System.Windows.Threading;
using System.Text;
using Ember;

static partial class Presentation
{
    static IEnumerable<T> Find<T>(DependencyObject node) where T:DependencyObject
    {
        if(node is T hit)yield return hit;
        foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
            foreach(var item in Find<T>(child))yield return item;
    }
    static void CheckTalentPicks(Action<bool,string> check)
    {
        var view=new MainWindow(true){Width=940,Height=605,Opacity=0,ShowActivated=false,ShowInTaskbar=false};
        try
        {
            view.Show();view.Page(9);view.UpdateLayout();
            static string Text(DependencyObject parent)=>string.Join(" ",Find<TextBlock>(parent).Select(t=>t.Text));
            static string Id(DependencyObject e)=>AutomationProperties.GetAutomationId(e);
            T ById<T>(string id) where T:DependencyObject=>Find<T>(view.Body).Single(b=>Id(b)==id);
            Button Pick(int id)=>ById<Button>("TalentOption-"+id);
            StackPanel Preview()=>ById<StackPanel>("TalentPreview");
            void Tap(Button b)
            {
                b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                view.UpdateLayout();
            }
            void Click(string name)=>Tap(Find<Button>(view.Body).Single(b=>b.Content?.ToString()==name));
            Click("手动规划");
            var prior=view.Growth().Nodes.Select(n=>n.Node.Id).ToArray();
            var before=view.data.Role.Talents.ToArray();
            var decision=view.DecisionKey();
            var original=Pick(30030300);
            var states=new HashSet<string>();
            foreach(var option in view.Growth().Nodes)
            {
                var n=option.Node;
                var row=Pick(n.Id);
                row.BringIntoView();view.UpdateLayout();
                Tap(row);
                var preview=Preview();
                var contents=Text(preview);
                states.Add(contents);
                bool active=Find<Button>(view.Body).Count(b=>AutomationProperties.GetItemStatus(b)=="已选中")==1&&
                    AutomationProperties.GetItemStatus(row)=="已选中";
                check(active&&Pick(30030300)==original&&view.Scroll.IsEnabled&&view.QuickInfo.Visibility==Visibility.Collapsed&&
                    view.Growth().NextTalent==option&&contents.Contains(n.Effect)&&contents.Contains(n.Name)&&contents.Contains(n.Location)&&
                    contents.Contains($"{option.Spent} → {option.Spent+1} / {n.Max}")&&contents.Contains("加 1 点")&&
                    AutomationProperties.GetName(ById<Canvas>("TalentMap")).Contains(n.Location),
                    "selecting "+n.Id+" highlights only this row and shows the exact node on the current page");
                double y=preview.TranslatePoint(new Point(),view.Scroll).Y;
                check(y>=-1&&y+preview.ActualHeight<=view.Scroll.ViewportHeight+1,
                    "node and prerequisites stay visible at the minimum window size "+n.Id);
            }
            check(states.Count==4&&view.Growth().Nodes.Select(n=>n.Node.Id).SequenceEqual(prior)&&
                before.SequenceEqual(view.data.Role.Talents)&&decision==view.DecisionKey(),
                "four same-board previews are distinct and leave the player's build and online trigger unchanged");
            Tap(Pick(30020200));
            check(Text(Preview()).Contains("无指定前置节点")&&Text(Preview()).Contains("需要 3 点")&&
                Text(view.OverlayView()).Contains("施法速度、移动速度"),"no prerequisite and selected local hint");
            Tap(Pick(30040100));
            check(Text(Preview()).Contains("第 3 列 · 第 1 行")&&Text(Preview()).Contains("已满 3/3")&&Text(Preview()).Contains("需要 9 点")&&
                AutomationProperties.GetName(ById<System.Windows.Shapes.Ellipse>("TalentNode-30030100")).Contains("前置"),
                "critical strike alternative shows its actual completed prerequisite and board threshold");
            Click("查看天赋板详情");
            check(view.QuickInfo.Visibility==Visibility.Visible&&Text(view.InfoBody).Contains("知识之神"),"explicit board button still opens board details");
            Tap(view.CloseInfo);
            Click("技能加点助手");Click("天赋助手");
            check(view.Growth().NextTalent?.Node.Id==30040100&&Text(Preview()).Contains("法术暴击伤害"),"selection survives tab changes");
            Click("清图");
            check(view.Growth().PickedTalent==null&&view.Growth().NextTalent?.Node.Id==30020200,"switching goals restores the new top match");
            Click("均衡");
            Tap(Pick(30020200));
            view.data.Read("SkillMgr@: Update SkillId = 7065 Level = 13");view.Page(9);
            check(view.Growth().PickedTalent?.Node.Id==30020200,"an unrelated skill level update retains the valid preview");
            view.data.Read("GeniusMgr@: Update GeniusId = 30020200 Point = 1");view.Page(9);
            check(view.Growth().PickedTalent==null&&view.Growth().NextTalent==view.Growth().Nodes.First(),
                "an actual point allocation expires the one-point preview");
            Tap(Pick(30020200));
            check(Text(Preview()).Contains("1 → 2 / 3"),"partially invested node previews exactly one more point");
            view.data.Read("HomePointItem@ UpdateAddPanel SumPointNum == 0 Hide RootView");view.Page(9);
            check(Text(Preview()).Contains("暂未提示有普通天赋点")&&!Text(Preview()).Contains("再加 1 点"),"no available points is shown as a preview only");
            view.data.Read("GeniusMgr@: Update GeniusId = 30020200 Point = 3");view.Page(9);
            check(view.Growth().NextTalent?.Node.Id!=30020200&&view.Growth().Nodes.All(n=>n.Node.Id!=30020200),
                "a completed alternative disappears and cannot remain selected");
        }
        finally{view.Quit();}
    }
    static void CheckSkillSync(Action<bool,string> check)
    {
        string path=System.IO.Path.GetTempFileName();
        var view=new MainWindow(true);
        try
        {
            using var output=new System.IO.StreamWriter(path,false,new UTF8Encoding(false)){AutoFlush=true};
            string Body()=>string.Join(" ",Find<TextBlock>(view.Body).Select(t=>t.Text));
            void Append(params string[] records)
            {
                foreach(var record in records)output.WriteLine(record);
                view.Tick();
            }
            view.BindPreview(new StreamLog(path));
            view.Page(9);
            Find<Button>(view.Body).Single(b=>b.Content as string=="手动规划").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Find<Button>(view.Body).Single(b=>b.Content as string=="技能加点助手").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Append("Log@ SetAllLogsOff! USE_GAME_LOG = false",
                "PlayerIdTrace@SelectRoleNetMgr:_UserLoginStep3 buildLoginParm playerId=111",
                "AttrUtils:SetPlayerLv = 21","Log@ SetAllLogsOn! USE_GAME_LOG = true",
                "SkillStateDataMgr@Save  SkillUseSlotList   = [1] = 3, [2] = 1",
                "ItemChange@ Add Id=7065_catalog BagNum=1 in PageId=-96 SlotId=44",
                "ItemChange@ Add Id=7401_catalog BagNum=1 in PageId=-96 SlotId=144");
            check(Body().Contains("正常游玩即可")&&!Body().Contains("返回角色选择")&&
                !Body().Contains("冰锥术")&&!Body().Contains("散射")&&!Body().Contains("主技能连法")&&view.Growth().Main==null,
                "late logging explains recovery without treating catalog entries or slot counts as equipped");
            Append("ItemChange@ Add Id=7432_test BagNum=1 in PageId=-6 SlotId=103",
                "ItemChange@ Add Id=7087_test BagNum=1 in PageId=-6 SlotId=5");
            check(Body().Contains("第 1 栏 · 辅助 3 附加冰冷伤害")&&Body().Contains("第 5 栏 聚焦")&&
                Body().Contains("已读 2 个槽位")&&!Body().Contains("缺少技能栏记录")&&view.Growth().Main==null,
                "show confirmed support and utility slots while the output is unknown");
            Append("MsgMgr@:Show MsgValue = 技能【冰锥术】已升到6级",
                "MsgMgr@:Show MsgValue = 技能【散射】已升到6级","MsgMgr@:Show MsgValue = 技能【凛冽冰冻】已升到6级");
            check(view.Growth().Main is {Id:7065,Slot:0,Links.Length:0}&&Body().Contains("连接待核对")&&
                !Body().Contains("未连主输出")&&Body().Contains("正常游玩即可")&&!Body().Contains("返回角色选择")&&!view.Growth().SkillHint.Contains("可试散射"),
                "an upgrade enables the planner without claiming known supports are disconnected");
            Append("NetGame LogoutDone","PlayerIdTrace@SelectRoleNetMgr:_UserLoginStep3 buildLoginParm playerId=111",
                "----Socket RecvMessage STT----GetPlayerData----SynId = 12","+player+Level [25]");
            var loading=view.data.Role;
            check(!Body().Contains("冰锥术")&&!Body().Contains("选角时游戏日志未开启"),"an incoming login clears the previous build");
            Append("+skillLayout+slots+1+key [1]","+skillLayout+slots+1+value+skillId [7065_a]",
                "+skillLayout+slots+2+key [101]","+skillLayout+slots+2+value+skillId [7401_a]",
                "+skillLayout+slots+3+key [102]","+skillLayout+slots+3+value+skillId [7412_a]",
                "+skillLayout+slots+4+key [103]","+skillLayout+slots+4+value+skillId [7432_a]","----Socket RecvMessage End----");
            check(loading!=view.data.Role&&loading.Revision==view.data.Role.Revision&&Body().Contains("冰锥术")&&
                Body().Contains("3 个已连")&&!Body().Contains("返回角色选择")&&view.Growth().Main!.Links.SequenceEqual([7401,7412,7432]),
                "a split login redraws the open skill page even when the role revision number is unchanged");
        }
        finally{view.Quit();System.IO.File.Delete(path);}
    }
    static void CheckPendingAlerts(Action<bool,string> check)
    {
        var view=new MainWindow(true);
        try
        {
            var stream=new StreamLog("example.log");
            var d=stream.Data;
            var time=DateTime.UtcNow;
            void Read(string line)=>d.Read($"[{time:yyyy.MM.dd-HH.mm.ss:fff}][100] {line}");
            void Panel(params string[] values)
            {
                foreach(string value in values)Read("HomePointItem@ UpdateAddPanel "+value);
            }
            void Compare(int id,int attack,int defense)
            {
                Read($"AttributeMgr:Log(BaseId={id}, GoldId=0) DPS: 100 -> {attack}");
                Read($"AttributeMgr:Log(BaseId={id}, GoldId=0) DEF: 100 -> {defense}");
            }
            string[] Lines()=>Find<TextBlock>(view.OverlayView()).Select(b=>b.Text).ToArray();
            string Text()=>string.Join(" ",Lines());
            Read("Log@ SetAllLogsOn! USE_GAME_LOG = true");
            Read("ItemChange@ Add Id=7065_test BagNum=1 in PageId=-6 SlotId=1");
            Read("ItemChange@ Add Id=3101_test BagNum=1 in PageId=100 SlotId=8");
            Compare(3101,115,100);
            Compare(1405,88,100);
            const string talent="PlayerData:GetTalentPoint() ~= 0",contract="PlayerData:GetContractPoint() ~= 0",
                zero="SkillSlotList == 0",bonus="TalentMgr:CheckExsitBounsTalent() == true";
            Panel(talent,contract,"SkillSlotList == 3",zero);
            view.BindPreview(stream);
            time=time.AddMinutes(20);Read("idle");
            foreach(bool folded in new[]{false,true})
            {
                view.prefs.Folded=folded;
                var lines=Text();
                check(lines.Contains("建议更换 1 件")&&lines.Contains("格 8")&&lines.Contains("+15%")&&
                    lines.Contains("有天赋点可分配")&&lines.Contains("3 个技能可升级")&&lines.Contains("有契约点可分配")&&
                    !lines.Contains("保留现装")&&!lines.Contains("#1405")&&!lines.Contains("-12%"),
                    "only pending gains persist alongside independent point notices after idle in "+(folded?"compact":"full")+" mode");
            }
            view.prefs.Folded=false;
            Panel(talent,bonus,zero);
            check(Text().Contains("3 个技能可升级"),"one incomplete zero list cannot clear the skill notice");
            Panel(zero);
            check(Text().Contains("有额外天赋")&&Text().Contains("有天赋点")&&!Text().Contains("升技能")&&
                !Text().Contains("个技能可升级")&&!Text().Contains("契约点"),"finishing skills and contract leaves the talent alert intact");
            Panel("UpdateSlotPoint","SkillSlotList == 1",zero);
            check(!Text().Contains("有天赋点")&&!Text().Contains("额外天赋")&&Text().Contains("1 个技能可升级")&&
                Text().Contains("有技能槽可调整")&&Text().Contains("升技能"),"talent and skill notices follow their own panel flags");
            Panel("SumPointNum == 0 Hide RootView");
            check(!Lines().Contains("天赋")&&!Lines().Contains("技能")&&!Text().Contains("可调整")&&Text().Contains("建议更换"),
                "no passive growth hints after spending points, pending gear remains");
            Compare(3101,100,100);
            check(!Text().Contains("建议更换")&&!Text().Contains("面板持平")&&d.Role.CurrentTrial?.Decision=="面板持平",
                "a flat recheck removes just the swap and remains available for inspection");
            Compare(1405,115,100);
            check(Text().Contains("建议更换 1 件"),"a live unlocated upgrade is visible");
            Compare(1405,95,105);
            check(d.Role.Swaps.Items.Count==0&&!Text().Contains("建议更换")&&!Text().Contains("按需求取舍"),
                "a mixed new preview retires a prior unlocated improvement without showing the tradeoff");
            Compare(3101,105,105);
            Read("ItemChange@ Add Id=3101_test BagNum=1 in PageId=-1 SlotId=4");
            check(!Text().Contains("建议更换")&&!Text().Contains("历史对比"),"equipping clears the pending reminder");
            Compare(3501,100,110);Read("AttrUtils:SetPlayerLv = 28");
            check(d.Role.Swaps.Items.Any(x=>x.Recheck)&&!Text().Contains("待复核")&&!Text().Contains("建议更换"),
                "invalidated comparisons remain in the full list without claiming a current improvement");
            Read("NetGame LogoutDone");
            check(!Text().Contains("建议更换")&&!Text().Contains("可升级")&&!Text().Contains("可分配"),"logout clears live notices");
        }
        finally{view.Quit();}
    }
    public static Task Check(Action<bool,string> check)
    {
        TaskCompletionSource done=new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Run()
        {
            try
            {
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                app.Startup+=async (a,e)=>{
                    try
                    {
                        CheckProductFlows(check);
                        CheckTalentPicks(check);
                        CheckSkillSync(check);
                        CheckPendingAlerts(check);
                        await CheckGuidedSteps(check);
                        var view=new MainWindow(true);
                        var launchIds=Find<Button>(view).Select(System.Windows.Automation.AutomationProperties.GetAutomationId).ToArray();
                        check(launchIds.Count(x=>x=="LaunchButton")==1&&launchIds.Count(x=>x=="PlatformButton")==1,"game and platform on dashboard");
                        string Hints()=>string.Join(" ",Find<TextBlock>(view.OverlayView()).Select(t=>t.Text));
                        var hints=Hints();
                        check(hints.Contains("建议更换")&&hints.Contains("天赋")&&hints.Contains("技能")&&view.prefs.OverlayClickThrough,"passive overlay shows upgrades and both growth suggestions");
                        check(hints.Contains("建议更换 2 件")&&hints.Contains("斥候紧身衣")&&hints.Contains("抄写员护手")&&hints.Contains("2 个技能可升级"),
                            "more than one item and both kinds of upgrade notice remain in the overlay");
                        string PageText()=>string.Join(" ",Find<TextBlock>(view).Select(t=>t.Text));
                        view.Page(6);
                        var gearRow=Find<Button>(view.Body).First(b=>b.Content is Grid&&Find<TextBlock>(b).Any(t=>t.Text.StartsWith("物等 ")));
                        gearRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        check(view.QuickInfo.Visibility==Visibility.Visible&&!view.Scroll.IsEnabled&&Find<Button>(view.Body).Contains(gearRow)&&
                                Find<Button>(view.InfoBody).Any(b=>b.Content?.ToString()=="在游戏百科中查看"),"gear opens a detail drawer in the character page");
                        view.CloseInfo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        check(view.QuickInfo.Visibility==Visibility.Collapsed&&view.Scroll.IsEnabled&&Find<Button>(view.Body).Contains(gearRow),
                            "closing details retains the original page and controls");
                        view.Page(10);
                        check(PageText().Contains("从开荒到成型")&&PageText().Contains("换装性价比")&&PageText().Contains("死亡复盘")&&PageText().Contains("教练记忆"),"roadmap includes upgrades, death review and local habits");
                        var daily=Find<Button>(view).Single(b=>b.Content?.ToString()=="查看每日收益");
                        daily.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        check(PageText().Contains("每日收益")&&PageText().Contains("本次路线建议")&&PageText().Contains("去掉最高后"),"daily route and income report accessible from roadmap");
                        view.Page(4);
                        var liveSwitch=Find<System.Windows.Controls.Primitives.ToggleButton>(view).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="实时指导");
                        check(liveSwitch.IsChecked==true&&!Find<Button>(view).Any(b=>b.Content?.ToString() is "开启自动教练" or "开启自动鉴定"),"one enabled real-time switch replaces the two buttons");
                        liveSwitch.IsChecked=false;liveSwitch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        check(!view.prefs.LiveCoach&&!Hints().Contains("投天赋")&&Hints().Contains("建议更换 2 件"),"disabling coach preserves gear reminders");
                        liveSwitch=Find<System.Windows.Controls.Primitives.ToggleButton>(view).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="实时指导");
                        liveSwitch.IsChecked=true;liveSwitch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        check(view.prefs.LiveCoach&&Hints().Contains("投天赋"),"re-enable local coaching without a provider");
                        view.prefs.ShowGrowth=false;
                        check(!Hints().Contains("可试附加冰冷伤害"),"growth lines can be hidden");
                        view.prefs.ShowGrowth=true;view.prefs.Folded=true;
                        check(Hints().Contains("建议更换"),"upgrade visible in compact mode");
                        check(Hints().Contains("2 个技能可升级")&&Hints().Contains("斥候紧身衣")&&Hints().Contains("抄写员护手"),"compact overlay retains both items and growth alerts");
                        view.prefs.Folded=false;
                        view.Page(9);
                        check(view.Guided&&PageText().Contains("为什么先做这一步")&&!PageText().Contains("备选")&&
                            !Find<Button>(view.Body).Any(b=>b.Content?.ToString() is "清图" or "攻坚"),"one novice step before manual build selection");
                        Click("手动规划");
                        check(Find<TextBlock>(view).Any(t=>t.Text=="下一点怎么投"),"talent planner opens");
                        Click("清图");
                        check(view.Growth().Nodes[0].Node.Id==30020200,"goal changes regenerate talent suggestions");
                        Click("技能加点助手");
                        check(Find<TextBlock>(view).Any(t=>t.Text=="技能升级顺序"),"switch to equipped skill planner");
                        Click("均衡");Click("天赋助手");
                        var overlay=new MainWindow(true);
                        string temp=System.IO.Path.GetTempFileName();
                        try
                        {
                            var stream=new StreamLog(temp);
                            using var writer=new System.IO.StreamWriter(new System.IO.FileStream(temp,System.IO.FileMode.Create,System.IO.FileAccess.Write,System.IO.FileShare.ReadWrite),new UTF8Encoding(false)){AutoFlush=true};
                            void Stat(DateTime time,string stat)=>writer.WriteLine($"[{time:yyyy.MM.dd-HH.mm.ss:fff}] AttributeMgr:Log(BaseId=3101, GoldId=0) {stat}");
                            string ReadOverlay()
                            {
                                stream.Poll();overlay.BindPreview(stream);
                                return string.Join(" ",Find<TextBlock>(overlay.OverlayView()).Select(t=>t.Text));
                            }
                            var old=DateTime.UtcNow.AddMinutes(-5);
                            Stat(old,"DPS: 100 -> 105");Stat(old,"DEF: 90 -> 91");
                            check(!ReadOverlay().Contains("建议更换"),"do not replay old upgrades on log open");
                            Stat(DateTime.UtcNow,"DPS: 100 -> 110");
                            check(!ReadOverlay().Contains("建议更换"),"wait for the defense half even across reads");
                            Stat(DateTime.UtcNow,"DEF: 90 -> 90");
                            System.IO.File.SetLastWriteTimeUtc(temp,old);
                            check(ReadOverlay().Contains("建议更换"),"new preview on a log held open with an old modification time");
                            writer.WriteLine("ItemChange@ Add Id=3101_test BagNum=1 in PageId=-1 SlotId=2");
                            check(!ReadOverlay().Contains("建议更换"),"remove overlay alert when the gear is equipped");
                            writer.WriteLine("Log@ SetAllLogsOn! USE_GAME_LOG = true");
                            writer.WriteLine("AttrUtils:SetPlayerLv = 15");
                            writer.WriteLine("HomePointItem@ UpdateAddPanel PlayerData:GetTalentPoint() ~= 0");
                            writer.WriteLine("HomePointItem@ UpdateAddPanel SkillSlotList == 5");
                            writer.WriteLine("HomePointItem@ UpdateAddPanel SkillSlotList == 0");
                            string partialHints=ReadOverlay();
                            check(partialHints.Contains("有天赋点")&&partialHints.Contains("5 个技能可升级")&&!partialHints.Contains("登录角色"),"partial log displays both reminders without an output skill");
                            overlay.Page(9);
                            string panel=string.Join(" ",Find<TextBlock>(overlay).Select(t=>t.Text));
                            check(panel.Contains("5 个技能可升级")&&panel.Contains("有天赋点")&&panel.Contains("日志已连接"),"planner reflects active mid-game status instead of a login request");
                            for(int n=0;n<7;n++)
                            {
                                writer.WriteLine($"ItemChange@ Add Id=3101_test{n} BagNum=1 in PageId=100 SlotId={n}");
                                Stat(DateTime.UtcNow,"DPS: 100 -> "+(120+n));Stat(DateTime.UtcNow,"DEF: 90 -> 90");
                            }
                            string many=ReadOverlay();
                            check(many.Contains("建议更换 7 件")&&many.Contains("1 / ")&&many.Contains("格 6"),"overlay shows multiple items and page count when crowded");
                            overlay.Page(3);
                            check(Find<TextBlock>(overlay).Count(t=>t.Text.StartsWith("背包 #"))==7,"full equipment list preserves every bag cell");
                        }
                        finally{System.IO.File.Delete(temp);}
                        var log=new StreamLog("sample.log");
                        string Text()
                        {
                            overlay.BindPreview(log);
                            return string.Join(" ",Find<TextBlock>(overlay.OverlayView()).Select(b=>b.Text));
                        }
                        log.Data.Read("Log file closed");
                        log.Data.Read("[2026.11.10-03.01.00:000] Log@ SetAllLogsOn! USE_GAME_LOG = true");
                        var waiting=Text();
                        check(waiting.Contains("尚未识别当前地图")&&waiting.Contains("关闭背包")&&!waiting.Contains("上次游戏")&&!waiting.Contains("0 火"),"overlay explains how to refresh an unknown scene");
                        log.Data.Read("[2026.11.10-03.01.04:000] PageStack@ ScenePath = World'/Game/Art/Maps/01SD/SD_ShangGuZhanChang301/SD_ShangGuZhanChang301.SD_ShangGuZhanChang301'");
                        log.Data.Read("ItemChange@ ProtoName=PickItem start");
                        log.Data.Read("ItemChange@ Add Id=12345 BagNum=1 in PageId=102 SlotId=4");
                        log.Data.Read("ItemChange@ ProtoName=PickItem end");
                        var partial=Text();
                        check(partial.Contains("上古战场")&&partial.Contains("部分记录")&&partial.Contains("累计拾取")&&partial.Contains("拾取 1 次")&&partial.Contains("地图中"),"overlay shows partial map and pickups when prices are missing");
                        overlay.prefs.Folded=true;
                        check(Text().Contains("上古战场 · 部分记录")&&Text().Contains("拾取 1 次"),"folded overlay keeps live map and pickup text");
                        await OverlayChecks.Verify(overlay,check);
                        overlay.Quit();
                        view.prefs.Endpoint="http://127.0.0.1:3456/v1";
                        view.Page(4);
                        view.question="如何换装";
                        var key=view.DecisionKey();
                        var delayed=new Provider();
                        using var http=new HttpClient(delayed);
                        var response=view.RunQuestion("{}",view.question,key,false,null,http);
                        view.data.Role.Inspect(new(2000,0,50,70,9,9,DateTime.UtcNow));
                        delayed.Resume.TrySetResult();
                        await response;
                        check(view.reply.Contains("丢弃旧回复"),"WPF discards stale AI response after inspection changes");
                        var original=view.DecisionKey();
                        var second=new Provider();
                        using var secondClient=new HttpClient(second);
                        var current=view.RunQuestion("{}",view.question,original,false,null,secondClient);
                        view.data.Runs.Last().Last=view.data.Runs.Last().Last.AddSeconds(4);
                        second.Resume.TrySetResult();
                        await current;
                        check(view.reply=="已复核","WPF keeps a valid response when only elapsed time changes");
                        for(int i=0;i<9;i++)view.Page(i);
                        check(view.Content!=null,"all ten WPF sections initialize on STA");
                        check(!Find<TextBox>(view).Any(t=>t.Text.StartsWith("http"))&&
                            !Find<Button>(view).Any(b=>b.Content?.ToString()?.Contains("本机管理后台")==true),"account page has no editable platform or local server switch");
                        void Click(string title)=>Find<Button>(view).Single(b=>b.Content?.ToString()==title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Click("设置自备 API");
                        var url=Find<TextBox>(view).Single(t=>t.Text==view.prefs.Endpoint);
                        var secret=Find<PasswordBox>(view).Single();
                        secret.Password="only-for-local-test";
                        url.Text="https://provider.example.invalid/v1";
                        check(secret.Password.Length==0,"switching API origin clears the old secret");
                        secret.Password="byok-test-only";
                        Click("保存接口设置");
                        check(!JsonSerializer.Serialize(view.prefs).Contains("byok-test-only"),"personal API key is absent from saved settings");
                        view.Page(4);
                        var byok=new Provider();
                        using var personal=new HttpClient(byok);
                        byok.Resume.TrySetResult();
                        await view.RunQuestion("{}",view.question,view.DecisionKey(),false,null,personal);
                        check(byok.Direct&&view.reply=="已复核","personal API works without platform sign-in and sends its key directly");
                        view.Page(7);
                        Find<TextBox>(view).Single().Text="#4620";
                        check(PageText().Contains("灼烧炎戒")&&PageText().Contains("+3% 火焰抗性")&&PageText().Contains("同部位基底对比"),
                            "search by displayed number shows ring properties and peers");
                        Find<TextBox>(view).Single().Text="火焰抗性";
                        check(!PageText().Contains("暂未收录该条目"),"article properties are searchable");
                        Find<TextBox>(view).Single().Text="投射物分裂";
                        Click("带到 AI 教练提问");
                        check(view.question==CoachChecks.WikiQuestion&&Find<TextBlock>(view).Any(x=>x.Text.Contains("百科「投射物分裂」")),
                            "wiki action sets a visible question topic");
                        using(var preview=JsonDocument.Parse(view.Snapshot()))
                        using(var auto=JsonDocument.Parse(view.Snapshot(true)))
                        {
                            check(CoachChecks.Compatible(preview.RootElement)&&CoachChecks.Compatible(auto.RootElement)&&
                                preview.RootElement.GetProperty("百科")[0].GetString()!.StartsWith("投射物分裂")&&
                                !auto.RootElement.GetProperty("百科").EnumerateArray().Any(x=>x.GetString()!.StartsWith("投射物分裂"))&&
                                auto.RootElement.GetProperty("当前装备补充").GetString()=="",
                                "automatic context omits manual wiki selection and hand-entered gear");
                        }
                        var manual=new Provider();
                        using var manualClient=new HttpClient(manual);
                        var one=view.Submit(manualClient);
                        await view.Submit(manualClient);
                        manual.Resume.TrySetResult();
                        await one;
                        check(manual.Calls==1&&manual.Text.Contains(CoachChecks.WikiQuestion)&&manual.Text.Contains("Projectile_Split")&&
                            manual.Text.Contains("冰锥术")&&view.reply=="已复核","send without confirmation carries the selected article and rejects duplicate submits");
                        await view.Submit(manualClient);
                        check(manual.Calls==2&&view.reply=="已复核","repeat manual send is direct, independent of the auto cooldown");
                        Click("怎么少死");
                        check(!view.Snapshot().Contains("Projectile_Split"),"unrelated question preset clears the earlier wiki selection");
                        Click("清空对话");await view.Submit(manualClient);
                        check(manual.Calls==2&&view.reply.Contains("输入"),"invalid draft shows inline guidance without a model call");
                        view.Page(5);
                        var only=Find<CheckBox>(view).Single(x=>x.Content?.ToString()=="仅手动提问时使用在线模型");
                        only.IsChecked=true;only.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        view.Page(4);
                        check(view.prefs.ManualAIOnly&&view.prefs.LiveCoach&&Find<TextBlock>(view).Any(x=>x.Text=="本地 · 免费"),
                            "manual-only option retains the local real-time coach");
                        view.question="怎么选天赋？";await view.Submit(manualClient);
                        check(manual.Calls==3&&view.reply=="已复核","manual-only mode still sends directly on demand");
                        await UpdateChecks.UI(view,()=>Find<Button>(view),PageText,check);
                        view.ShowActivated=false;view.ShowInTaskbar=false;view.Opacity=0;
                        view.Show();view.SetupTray();
                        check(view.TrayAvailable,"system tray icon created");
                        view.WindowState=WindowState.Minimized;
                        check(!view.IsVisible&&view.TrayAvailable,"minimize hides into tray");
                        view.RestoreMain();check(view.IsVisible&&view.WindowState==WindowState.Normal,"tray restores main window");
                        view.prefs.MinimizeToTray=false;view.WindowState=WindowState.Minimized;
                        check(view.IsVisible,"minimize preference respected");view.RestoreMain();
                        view.prefs.CloseToTray=true;view.Close();
                        check(!view.IsVisible&&view.TrayAvailable,"optional close-to-tray");
                        view.OpenAt(5);check(view.IsVisible,"settings restores hidden window");
                        view.Quit();check(!view.TrayAvailable&&!view.IsVisible,"explicit exit releases notification icon");
                        done.TrySetResult();
                    }
                    catch(Exception ex){done.TrySetException(ex);}
                    finally{app.Shutdown();}
                };
                app.Run();
            }
            catch(Exception ex){done.TrySetException(ex);}
        }
        var thread=new Thread(Run){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
        return done.Task.WaitAsync(TimeSpan.FromSeconds(28));
    }
    sealed class Provider:HttpMessageHandler
    {
        public bool Direct {get;private set;}
        public int Calls {get;private set;}
        public string Text {get;private set;}="";
        public TaskCompletionSource Resume=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            Calls++;
            var payload=await req.Content!.ReadAsStringAsync(token);
            using var parsed=JsonDocument.Parse(payload);
            Text=parsed.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
            Direct=req.RequestUri?.AbsoluteUri=="https://provider.example.invalid/v1/chat/completions"&&
                req.Headers.Authorization?.ToString()=="Bearer byok-test-only"&&
                !payload.Contains("byok-test-only");
            await Resume.Task.WaitAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""{"choices":[{"message":{"content":"已复核"}}],"usage":{"prompt_tokens":100,"completion_tokens":20}}""",Encoding.UTF8,"application/json")};
        }
    }
}
