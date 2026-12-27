using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Ember;

static partial class Presentation
{
    static async Task CheckGuidedSteps(Action<bool,string> check)
    {
        var view=new MainWindow(true);
        try
        {
            var stream=new StreamLog("not-opened.log");var d=stream.Data;
            const string on="Log@ SetAllLogsOn! USE_GAME_LOG = true";
            const string off="Log@ SetAllLogsOff! USE_GAME_LOG = false";
            const string talent="HomePointItem@ UpdateAddPanel PlayerData:GetTalentPoint() ~= 0";
            const string skills="HomePointItem@ UpdateAddPanel SkillSlotList == ";
            var now=DateTime.UtcNow;
            void Read(params string[] rows){foreach(var row in rows)d.Read($"[{now:yyyy.MM.dd-HH.mm.ss:fff}][123] "+row);}
            string Text(DependencyObject target)=>string.Join(" ",Find<TextBlock>(target).Select(t=>t.Text));
            void Tap(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            void Click(string caption)=>Tap(Find<Button>(view.Body).Single(x=>x.Content as string==caption));
            void ClickId(string id)=>Tap(Find<Button>(view.Body).Single(x=>AutomationProperties.GetAutomationId(x)==id));
            string Page()=>Text(view.Body);
            string Overlay()=>Text(view.OverlayView());
            var provider=new StepProvider();using var http=new HttpClient(provider);
            Task Pump(int ms=850)=>view.ProcessCoach(now=now.AddMilliseconds(ms),http);
            Task Respond(string answer){provider.Answer=answer;return Pump();}
            CoachRoute Route()=>view.RouteForCoach();
            CoachChoice Pick()=>view.CurrentStep(Route());
            view.prefs.Endpoint="http://127.0.0.1:2345/v1";view.prefs.Model="fake";
            Read(on,"AttrUtils:SetPlayerLv = 28","ItemChange@ Add Id=7065_test BagNum=1 in PageId=-6 SlotId=1",
                "ItemChange@ Add Id=7401_test BagNum=1 in PageId=-6 SlotId=101",
                "SkillMgr@: Update SkillId = 7065 Level = 6","SkillMgr@: Update SkillId = 7401 Level = 6",talent,skills+"9",skills+"0");
            d.Role.Careers[1]=3;
            d.Role.BoardNodes.UnionWith(TalentNode.All.Values.Where(n=>n.Board==-202).Select(n=>n.Id));
            view.BindPreview(stream);view.Page(9);
            var initial=Route();
            check(initial.Active&&initial.First.Talent!=null&&initial.Steps[1].Skill==7065&&initial.Steps[1].Instruction.Contains("Lv.7")&&
                initial.First.Instruction.Contains(initial.First.Talent.Node.Location)&&initial.First.Talent.Node.Parent==0&&
                !Page().Contains("备选")&&Encoding.UTF8.GetByteCount(initial.Prompt())<=8000,
                "concrete legal talent step and current skill rank in a bounded single-action menu");
            check(initial.Choose("A99|越界")==null&&initial.Choose("A1|返回重登")==null&&initial.Choose("A1|选择技能\nA2|选择天赋")==null&&
                initial.Choose("任意换装")==null&&initial.Choose("行动建议：A2｜更稳定。\n收益：清怪更快。")?.Move.Skill==7065,
                "an invalid or conflicting model response cannot manufacture a step");
            await Pump();await Pump();
            check(provider.Calls==0,"opening the planner or restoring an endpoint never activates billing");
            ClickId("StartCoach");await Pump();await Pump(100);
            check(provider.Calls==0&&Page().Contains("正在选择下一步")&&!Page().Contains("已完成")&&!Overlay().Contains("投天赋"),"wait for adjacent records without giving a competing step");
            await Respond("A2|冰锥术负责持续清怪，先加强主输出。");
            check(provider.Calls==1&&provider.Request.Contains("A2 升技能")&&provider.Request.Contains("冰锥术")&&
                Pick().Move.Skill==7065&&Page().Contains("AI 已选")&&Page().Contains("持续清怪")&&
                Overlay().Contains(Pick().Move.Short)&&Overlay().Contains("持续清怪")&&!Overlay().Contains("投天赋"),
                "activation immediately picks the provider's second action across the page and overlay");
            view.Page(4);
            check(Page().Contains("持续清怪")&&Page().Contains(Pick().Move.Title),"chat shows the same selected step");
            view.Page(9);Click("手动规划");Click("清图");await Pump();await Pump();
            Click("返回带练");view.Page(9);await Pump(120000);
            check(provider.Calls==1&&Page().Contains("持续清怪"),"idle, manual preview and navigation do not retrigger the automatic coach");
            Read("MsgMgr@:Show MsgValue = 技能【冰锥术】已升到7级",talent,skills+"8",skills+"0");
            await Pump();
            check(!Page().Contains("持续清怪")&&!Overlay().Contains("持续清怪")&&Route().Steps.All(x=>x.Skill!=7065),
                "a real skill upgrade retires the step before another reply arrives");
            await Respond("A1|这个天赋可以提高冰冷法术输出。");
            var picked=Pick().Move;
            check(provider.Calls==2&&picked.Talent!=null&&Page().Contains(picked.Talent.Node.Location)&&Overlay().Contains(picked.Short),
                "next action arrives without a minute cooldown with exact board location");
            int id=picked.Talent!.Node.Id;
            Read($"GeniusMgr@: Update GeniusId = {id} Point = 1");
            await Pump();await Respond("A1|继续补强法术。");
            check(provider.Calls==3&&Pick().Move.Key!=picked.Key&&!Overlay().Contains("提高冰冷法术输出"),
                "confirmed node rank invalidates the old action even when more points remain");
            var skipped=Pick().Move;
            Click("这步做不了");await Pump();await Respond("A1|换一步提升。");
            check(provider.Calls==4&&Pick().Move.Key!=skipped.Key&&d.Role.Talents[id]==1&&Page().Contains("已跳过"),
                "cannot perform picks another step without inventing spent points");
            var done=Pick().Move;
            Click("已完成，下一步");await Pump();await Respond("A99|乱填的装备");
            check(provider.Calls==5&&Pick().Move.Key!=done.Key&&d.Role.Talents[id]==1&&Page().Contains("已标记完成")&&
                !Page().Contains("乱填的装备")&&!Page().Contains("AI 已选")&&Page().Contains("本地建议"),
                "manual completion advances locally and a bad model answer falls back visibly");
            Click("重看建议");await Pump();
            var delayed=new Provider();using var staleHttp=new HttpClient(delayed);
            var stale=view.ProcessCoach(now=now.AddSeconds(1),staleHttp);
            Read("HomePointItem@ UpdateAddPanel SumPointNum == 0 Hide RootView",
                "ItemChange@ Add Id=3101_test BagNum=1 in PageId=100 SlotId=8",
                "AttributeMgr:Log(BaseId=3101, GoldId=0) DPS: 100 -> 125",
                "AttributeMgr:Log(BaseId=3101, GoldId=0) DEF: 100 -> 100");
            await Pump();delayed.Resume.TrySetResult();await stale;
            check(delayed.Calls==1&&!Page().Contains("已复核")&&!Page().Contains("AI 已选"),"stale answer cannot replace the latest gear state");
            await Respond("A1|背包内已有，换上可以提高输出。");
            check(Pick().Move.Gear?.Cell==8&&Page().Contains("第 8 格")&&Page().Contains("+25%")&&Overlay().Contains("背包 #8"),
                "the coach locates the exact confirmed bag item and shows its real preview");
            Read("ItemChange@ Add Id=3101_test BagNum=1 in PageId=-1 SlotId=4");
            await Pump();await Respond("A1|跟着主线拿等级。");
            check(Pick().Move.Gear==null&&!Overlay().Contains("背包 #8")&&!Overlay().Contains("升技能")&&
                !Overlay().Contains("可分配")&&Pick().Move.Key=="play","equipping the item ends the prompt and never revives spent points");
            int before=provider.Calls;
            Read(off);await Pump();await Pump();
            check(provider.Calls==before&&!Overlay().Contains("AI 带练"),"no requests or stale guidance when logs close");
            ClickId("PauseCoach");Read(on,talent,skills+"1",skills+"0");await Pump();await Pump();
            check(provider.Calls==before,"pause persists through new log events");
            view.Page(9);ClickId("StartCoach");await Pump();provider.Fail=true;await Pump();await Pump();await Pump();
            check(provider.Calls==before+1&&Page().Contains("已暂停")&&Page().Contains("本地建议"),"a provider failure pauses billing and leaves one usable step");
            provider.Fail=false;view.BindPreview(new StreamLog("different-role.log"));
            var other=view.data;
            void Event(string row)=>other.Read(row.StartsWith('+')||row.StartsWith("Log file closed")?row:
                $"[{DateTime.UtcNow:yyyy.MM.dd-HH.mm.ss:fff}][121] "+row);
            Event(on);Event("----Socket RecvMessage STT----GetPlayerData----SynId = 12");Event("+player+PlayerId [123457891]");
            Event("+player+Level [28]");Event("+skillLayout+slots+1+value+skillId [7065_main]");Event("+skillLayout+slots+1+key [1]");
            Event("----Socket RecvMessage End----");Event(skills+"9");Event(skills+"0");Event("NetGame LogoutDone");Event("Log file closed");
            view.Page(9);await Pump();await Pump();before=provider.Calls;
            check(!Route().Active&&other.AtExit?.Skills==9&&!other.Role.Points.Any&&!Overlay().Contains("可升级")&&
                Page().Contains("上次角色"),"an exit snapshot is separate from live reminders");
            ClickId("StartCoach");await Pump();await Respond("A1|先提高常用技能。");await Pump(30000);
            check(provider.Calls==before+1&&provider.Request.Contains("退出前")&&!provider.Request.Contains("123457891")&&
                Route().Review&&Page().Contains("预习")&&Page().Contains("上次角色")&&!Overlay().Contains("先提高"),
                "only an explicit review analyzes the last session once, without leaking identity or replaying HUD alerts");
            Event(on);Event("AttrUtils:SetPlayerLv = 29");Event(talent);Event(skills+"0");Event(skills+"0");
            await Pump();await Respond("A1|这次按新进度加点。");
            check(!Route().Review&&!provider.Request.Contains("退出前")&&Pick().Move.Stage=="投天赋"&&
                provider.Calls==before+2&&!Page().Contains("先提高常用技能"),"new live data replaces the one-off review");
        }
        finally{view.Quit();}
    }
    sealed class StepProvider:HttpMessageHandler
    {
        public int Calls;
        public bool Fail;
        public string Answer="",Request="";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            Calls++;
            using var parsed=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(token));
            Request=parsed.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
            if(Fail)throw new HttpRequestException();
            var response=new{choices=new[]{new{message=new{content=Answer}}}};
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(response),Encoding.UTF8,"application/json")};
        }
    }
}
