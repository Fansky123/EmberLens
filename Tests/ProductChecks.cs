using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Ember;

static partial class Presentation
{
    static void CheckProductFlows(Action<bool,string> check)
    {
        var view=new MainWindow(true){Width=940,Height=605,ShowActivated=false,ShowInTaskbar=false,Opacity=0};
        try
        {
            view.Show();view.UpdateLayout();
            string Text()=>string.Join(" ",Find<TextBlock>(view.Body).Select(x=>x.Text));
            T ById<T>(string id) where T:DependencyObject=>Find<T>(view).Single(b=>AutomationProperties.GetAutomationId(b)==id);
            Button Named(string title)=>Find<Button>(view.Body).Single(b=>b.Content as string==title);
            void Tap(Button b)
            {
                if(!b.IsEnabled)throw new InvalidOperationException("Disabled button "+b.Content);
                b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));view.UpdateLayout();
            }
            void Click(string s)=>Tap(Named(s));
            void Go(int i)=>Tap(ById<Button>("Nav"+i));
            void Back()=>Tap(ById<Button>("Back"));
            var labels=new[]{"首页","我的角色","加点助手","AI 教练","装备对比","刷图收益","交易行情","游戏百科"};
            var nav=Find<Button>(view.Navigation).ToArray();
            check(nav.Select(AutomationProperties.GetName).SequenceEqual(labels)&&
                nav.All(b=>b.ActualWidth>=98&&b.Content is FrameworkElement row&&row.ActualWidth+6<=b.ActualWidth+1&&
                    !string.IsNullOrWhiteSpace(AutomationProperties.GetHelpText(b)))&&
                !Find<System.Windows.Controls.Viewbox>(view.Navigation).Any(),"eight labelled destinations fit at 940 pixels without shrinking text");
            check(AutomationProperties.GetName(ById<Button>("ToggleOverlay"))=="打开悬浮窗"&&
                AutomationProperties.GetName(ById<Button>("AccountLink"))=="登录 / 注册"&&
                ById<Button>("Back").Visibility==Visibility.Collapsed,"title bar describes available actions without an empty back button");
            Tap(ById<Button>("Connection"));
            check(Text().Contains("先选角色，再开启本地日志")&&Text().Contains("打开背包")&&
                !Find<Button>(view.Body).Any(b=>b.Content as string is "试用教练" or "刷新")&&
                !ById<Button>("ExportRuns").IsEnabled,"first visit shows setup, no fake trial and no invalid export");
            Click("手动对比词条");
            var edits=Find<TextBox>(view.Body).ToArray();
            check(edits.Length==2&&Text().Contains("本地计算，免费"),"home shortcut opens the free form directly");
            edits[0].Text="最大生命 120";edits[1].Text="最大生命 155";
            Click("计算换装变化");
            check(Text().Contains("+35"),"typed equipment changes produce a visible result");
            Click("把对比带到 AI 教练");
            check(view.question.Contains("换不换")&&view.reply==""&&
                ById<Button>("SendQuestion").Content as string=="登录后提问","manual comparison prepares a question without a model request");
            Tap(ById<Button>("SendQuestion"));
            check(Text().Contains("登录焰镜账号")&&Find<PasswordBox>(view.Body).Count()==1,"unconfigured sender explains and opens login");
            Back();
            check(view.question.Contains("换不换")&&Find<TextBox>(view.Body).Single().Text==view.question,"back from login retains the unsent question");
            Back();
            check(Find<TextBox>(view.Body).First().Text=="最大生命 120"&&Text().Contains("+35"),"back restores the equipment subpage and current calculation");
            Click("计算打造成本");Click("添加材料");
            check(Named("更新用量")!=null&&Text().Contains("已添加的材料"),"adding an ingredient changes the action to updating its amount");
            Click("设置初火预算");
            check(Text().Contains("我的流派与预算")&&Find<TextBox>(view.Body).Count()==3&&!Find<PasswordBox>(view.Body).Any(),
                "crafting opens the budget form without API fields");
            var budget=Find<TextBox>(view.Body).Single(b=>AutomationProperties.GetName(b)=="初火预算");
            budget.Text="12.5";
            Click("悬浮窗与通知");
            var drop=ById<TextBox>("DropMinimum");
            decimal prior=view.prefs.DropMinimum;
            drop.Text="-1";Tap(ById<Button>("SaveDrop"));
            check(view.prefs.DropMinimum==prior&&Text().Contains("不小于 0"),"invalid alert values give an inline error and retain the last value");
            drop.Text="7.25";Tap(ById<Button>("SaveDrop"));
            check(view.prefs.DropMinimum==7.25m&&Text().Contains("已保存")&&!Find<PasswordBox>(view.Body).Any(),"overlay threshold saves without a model setup");
            Click("流派与收益");Tap(ById<Button>("SaveBuild"));
            check(view.prefs.Budget==12.5m&&view.prefs.DropMinimum==7.25m&&Text().Contains("已重新计算"),"switching setting groups preserves draft values and saves each group independently");
            Click("自备 API");
            check(ById<Button>("SaveApi").Content as string=="保存接口设置","an unconfigured endpoint is not described as an AI activation");
            var secret=ById<PasswordBox>("ApiKey");
            secret.Password="not-a-real-service";
            check(ById<Button>("SaveApi").Content as string=="保存并开启 AI 带练（按量计费）","explicit cost is visible before enabling automatic BYOK analysis");
            ById<TextBox>("ApiEndpoint").Text="https://different.example.invalid/v1";
            check(secret.Password==""&&ById<Button>("SaveApi").Content as string=="保存接口设置","changing the destination clears the key and the auto-start label");
            Click("连接游戏");
            check(Text().Contains("还没有找到游戏日志")&&Named("选择游戏目录")!=null,"connection settings show the next useful action");
            Go(0);Click("查看示例");
            check(Text().Contains("加 1 点")&&ById<Button>("HomeNext").Content as string=="查看加点位置"&&ById<Button>("ExportRuns").IsEnabled,"connected home highlights one next action and allows export");
            Tap(ById<Button>("HomeNext"));
            check(Find<Canvas>(view.Body).Any(x=>AutomationProperties.GetAutomationId(x)=="TalentMap")&&!Text().Contains("备选"),"home opens the exact talent map instead of the encyclopedia");
            Go(6);
            check(Find<Button>(view.Body).Count(b=>b.Content as string=="查看天赋加点")==1&&
                Find<Button>(view.Body).Count(b=>b.Content as string=="查看技能升级")==1,"no duplicate talent or skill links on the character screen");
            Click("设置流派与预算");Back();
            check(Text().Contains("当前穿戴"),"return from build settings restores the character");
            Go(3);Click("查看换装预算和排序");view.UpdateLayout();
            var investment=ById<Border>("InvestmentPanel");
            var pos=investment.TransformToAncestor(view.Scroll).Transform(new Point(0,0));
            check(pos.Y>=-2&&pos.Y+investment.ActualHeight<=view.Scroll.ViewportHeight+2,"equipment shortcut scrolls directly to the budget table");
            Back();
            Go(7);
            var search=Find<TextBox>(view.Body).Single();
            search.Text="#4620";Click("清除");
            check(search.Text==""&&Text().Contains("搜索百科"),"encyclopedia search has a working reset");
            Click("技能");Find<TextBox>(view.Body).Single().Text="#4620";Click("搜索所有分类");
            check(Text().Contains("灼烧炎戒")&&Find<TextBox>(view.Body).Single().Text=="#4620","wrong category offers a direct cross-category search without losing input");
            Go(2);
            var price=Find<TextBox>(view.Body).Single();
            price.Text="#6007";
            check(Text().Contains("6007")&&Text().Contains("共 1 项"),"market accepts the displayed number with a # prefix");
            Click("清除");
            check(price.Text==""&&Text().Contains("共 5 项"),"price search reset restores all sample prices");
            Go(4);Click("下一点怎么加");
            check(view.question.Contains("我是新手")&&view.reply==""&&Text().Contains("单独向 AI 提问"),"preset only fills the draft");
            string old=view.question;Click("怎么少死");
            check(view.question!=old&&view.question.Contains("生存")&&view.reply=="","changing presets does not submit a question");
            Click("清空对话");
            check(view.question==""&&view.reply=="","clear removes the current question and answer");
            for(int n=0;n<6;n++)
            {
                var start=DateTime.Today.AddDays(-2).AddMinutes(n*5);
                view.data.Runs.Insert(n,new(){Start=start,Last=start.AddMinutes(2),Closed=true,Map="较早地图"+n});
            }
            Go(1);Click("每日收益");
            check(view.ExportSelection().Length==12,"daily export ignores other days");
            Click("‹  上个有记录的日期");
            check(view.ExportSelection().Length==6&&view.ExportSelection().All(x=>x.Start.ToLocalTime().Date==DateTime.Today.AddDays(-2))&&
                ById<Button>("ExportRuns").ToolTip.ToString()!.Contains("6 张"),"export follows the current day including gaps in history");
            Click("每张图收支");
            check(!Named("较新的记录").IsEnabled&&Named("较早的记录").IsEnabled,"newest history page disables the newer action");
            Click("较早的记录");
            check(Named("较新的记录").IsEnabled&&!Named("较早的记录").IsEnabled&&Text().Contains("较早地图"),"history actions describe time direction and stop at boundaries");
            Click("较新的记录");
            check(view.ExportSelection().Length==18&&!Named("较新的记录").IsEnabled,"normal history export retains the entire selected range");
        }
        finally{view.Quit();}
    }
}
