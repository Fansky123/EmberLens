using System.Text.RegularExpressions;
namespace Ember;

// A decision consists of one action from a bounded, locally checked set. No
// reply can create a slot, change a node's gate or carry an old build forward.
internal sealed record CoachMove(string Key,string Stage,string Title,string Instruction,string Why,string Check,
    int Skill=0,NodeOption? Talent=null,Swap? Gear=null,bool Historical=false)
{
    internal string Short=>Talent is {} n
        ?$"{n.Node.Name} · {n.Node.Location}「{n.Node.Effect}」加 1 点"+(Historical?"（上次进度）":"")
        :Gear is {} s?$"{s.Place} · {Title}，{s.Change}":Skill!=0?Title+(Historical?"（上次记录，核对箭头）":"（有箭头时升一级）"):Title;
    internal string ToModel(int main)=>Historical?(Skill!=0?
        Skill==main?"核对主输出并优先升级，名称由本机核对。":"核对并升级带箭头的其他技能，名称由本机核对。":
        "在已开的天赋板核对可点的匹配节点，位置由本机核对。"):
        Title+"。"+Instruction+(Gear is {} s?" 预览变化 "+s.Change:"");
}

internal sealed record CoachChoice(CoachMove Move,string Reason);
internal sealed class CoachRoute
{
    internal readonly List<CoachMove> Steps=[];
    internal CoachMove First=>Steps[0];
    internal string Key {get;}
    internal bool Active {get;}
    internal bool Review {get;}
    internal PointAlerts Points {get;}
    readonly int primary;
    internal CoachRoute(LogReader d,GrowthPlan g,IReadOnlyList<Swap> gear,Report report,decimal? budget,
        IReadOnlySet<string> skipped,bool review=false)
    {
        var c=d.Role;var book=d.Prices;
        primary=g.Main?.Id??0;
        Review=review&&d.Offline&&d.AtExit!=null;
        var p=Points=Review?d.AtExit!:c.Points;
        bool available=d.Logging!=false&&(!d.Offline||Review)&&!d.ReadingLogin;
        Active=available&&(d.Logging==true||d.HasSnapshot||book.Demo)&&(c.Level>0||c.Trait>0||p.Any||g.Main!=null||gear.Count>0);
        void Add(CoachMove item)
        {
            if(!skipped.Contains(item.Key)&&Steps.All(x=>x.Key!=item.Key))Steps.Add(item);
        }
        string main=g.Main==null?"主输出":g.MainName;
        void Talent(NodeOption n,bool previous)
        {
            var t=n.Node;
            string step=previous?"按上次路线，确认节点仍可点后加 1 点。":$"加 1 点，从 {n.Spent} 到 {n.Spent+1}，上限 {t.Max}。";
            string benefit=n.Reason switch{
                "匹配主技能与当前目标"=>$"这个节点强化「{t.Effect}」，适合当前的{main}。",
                "先提高生存容错" when report.Deaths>0=>$"本次记录里有 {report.Deaths} 次死亡。先补「{t.Effect}」，让你被击中时更容易活下来。",
                _=>n.Reason+"。"
            };
            Add(new("t"+t.Id+"-"+n.Spent,"投天赋",t.Effect+" +1",
                $"天赋 → {t.Name} → {t.Location}。"+step,benefit,
                "点完看节点数字是否增加。读到新进度后会自动给出下一步。",Talent:n,Historical:previous));
        }
        void Skill(GrowthStep s)
        {
            if(c.UpgradedThisRound.Contains(s.Id))return;
            bool current=c.Skills.ContainsValue(s.Id)||c.Leveled.Contains(s.Id);
            bool isMain=s.Id==g.Main?.Id;
            var group=c.Layout().FirstOrDefault(o=>o.Id==s.Id||o.Links.Contains(s.Id));
            string where=group==null?"技能":group.Id==s.Id?group.Slot<100?$"技能 → 第 {group.Slot} 栏":"技能 → 被动技能":$"技能 → {book.Name(group.Id)} → 辅助";
            int level=c.SkillLevels.GetValueOrDefault(s.Id);
            string next=level is >0 and <200?$"升到 Lv.{level+1}":"升 1 级";
            string reason=isMain?"主输出是你清怪时最常用的技能，先升它能直接加强这套打法。":s.Action;
            Add(new("s"+s.Id,"升技能","优先升级"+s.Name,
                $"{where} → {s.Name}。有升级箭头时，点一下把它{next}。",reason,
                "升级后检查技能等级。没有箭头就点「这步做不了」，教练会换一步。",s.Id,Historical:!current));
        }
        void Equipment()
        {
            foreach(var e in Investment.Rank(gear,book,budget,g.NeedsDefense).Where(x=>x.Choice.Cell!=null&&x.Affordable).Take(4))
            {
                var s=e.Choice;var t=s.Trial;
                string name=book.Name(t.Id);
                string location=s.Cell>0?$"第 {s.Cell} 格":"格号为 0";
                Add(new($"e{s.Cell}-{t.Signature}","换装备","试穿"+name,
                    $"按 B 打开背包 → 找到{location}的{name}（{s.Part}）。确认关键抗性和技能等级不掉后穿上。",
                    $"这件在背包里，不用花初火。游戏预览显示 {s.Change}。",
                    "穿上后看伤害和防御面板，保留原装备方便换回。",Gear:s));
            }
        }
        if(Active)
        {
            if(p.Talent&&g.Nodes.FirstOrDefault() is {} first)Talent(first,false);
            if(g.NeedsDefense)Equipment();
            if(p.Skills>0&&g.Upgrades.FirstOrDefault() is {} output)Skill(output);
            if(p.Talent)
            {
                foreach(var n in g.CoachNodes)Talent(n,false);
                if(g.Nodes.Count==0&&c.Talents.Count==0&&c.BoardNodes.Count==0&&
                    c.EarlierNode is {} last&&g.Main?.Id==c.EarlierNodeSkill)Talent(last,true);
            }
            Equipment();
            if(p.Skills>0)
            {
                foreach(var s in g.Upgrades.Skip(1).Take(9))Skill(s);
                // A skill may be useful even when the manual planner does not
                // include it in the main damage chain (e.g. a defensive buff).
                foreach(var slot in c.Layout())
                {
                    foreach(int id in slot.Links.Prepend(slot.Id))
                    {
                        if(Steps.Count(x=>x.Skill!=0)>=10)break;
                        if(!Library.Index.TryGetValue(id,out var entry)||!entry.Kind.Contains("技能")||g.Upgrades.Any(x=>x.Id==id))continue;
                        Skill(new(id,book.Name(id),"本次技能栏","这个技能已经装在技能栏里。升级前先确认消耗能否承受。"));
                    }
                }
                if(!Steps.Any(x=>x.Stage=="升技能"))
                    Add(new("marked","升技能","升级带箭头的输出技能","打开技能页，点主输出旁的升级箭头。主输出已升过时，点同一栏第一个带箭头的辅助。",
                        $"游戏提示有 {p.Skills} 个技能可升级，日志没列出它们的名字。","升级后检查等级有没有增加。"));
            }
            if(p.Talent&&!Steps.Any(x=>x.Stage=="投天赋"))
            {
                string target=g.NeedsDefense?"最大生命":g.Tags.Contains("召唤")?"召唤物伤害":
                    g.Tags.Contains("法术")||g.Main==null&&c.Trait==5001?"法术伤害":
                    g.Tags.Contains("攻击")?"攻击伤害":g.Tags.Contains("投射物")?"投射物伤害":"伤害";
                Add(new("direction","投天赋","优先点「"+target+"」",
                    "打开天赋页，在已经选好的板上找亮起的「"+target+"」小节点，加 1 点。",
                    g.NeedsDefense?"先提高容错，避免反复死亡。":"当前没有完整的节点进度，先沿用已开的板，不用洗点。",
                    "只点已经开放的节点。找不到就点「这步做不了」。",Historical:g.PriorOnly));
            }
            if(p.Bonus)
                Add(new("bonus","选天赋","查看闪光的额外天赋","打开天赋页，点亮起的额外天赋入口，优先找能强化"+main+"的效果。",
                    "这次是额外天赋机会，普通小节点不会消耗它。","选完后核对游戏的额外天赋提示是否消失。",Historical:g.PriorOnly));
            if(p.Slot&&p.Skills==0)
            {
                var helper=g.Reference||g.MissingLogin?null:g.Supports.FirstOrDefault();
                Add(new("socket","调技能槽",helper==null?"检查主输出的空槽":"给"+main+"试接"+helper.Name,
                    helper==null?"打开技能页，点击主输出旁亮起的「＋」，查看能装入的辅助。":
                    $"打开技能 → {main} → 辅助空槽。列表里有{helper.Name}且能量够时，装入这个辅助。",
                    helper?.Action??"游戏提示技能槽可以调整，日志没有写明哪一格已解锁。","装好后试放一次，确认消耗和施放正常。"));
            }
        }
        if(Steps.Count==0)
        {
            var a=LiveAdvice.For(d,report,g,[],false,budget);
            string action=d.Offline?"进入角色后开启游戏日志，教练就会继续。":d.ReadingLogin?"正在读取技能和天赋。":
                !Active?"进入角色后，在游戏设置里打开本地日志。":
                skipped.Count!=0?"先跟着地图里的主线任务走，拿到新点数或装备后继续。":
                d.LastMapGuide!=""?"跟随任务指引，"+d.LastMapGuide.TrimEnd('。')+"。":
                a.Stage=="刷图收益"||a.Stage=="先保命"?a.Action:"继续推进当前主线，优先完成地图上标记的任务。";
            Steps.Add(new("play",!Active?"连接游戏":a.Stage is "刷图收益" or "先保命"?a.Stage:"推主线",
                !Active?d.ReadingLogin?"正在同步角色":"开启游戏日志":a.Stage=="先保命"?"先补生存":a.Stage=="刷图收益"?"调整刷图路线":"继续当前主线",
                action,!Active?"选好角色再开日志就行，不用再次登录。":"暂时没有更明确的加点或换装操作。","获得技能升级、天赋点或有提升的装备后会自动更新。"));
        }
        // Ignore animation frames, time passing and unequippable hover previews.
        Key=string.Join("|",Review,Active,d.LoginGeneration,c.Level,c.Trait,d.Season,g.Main?.Id,g.Spent,p.Summary,p.Slot,report.Deaths,
            string.Join(',',c.Skills.OrderBy(x=>x.Key)),string.Join(',',c.SkillLevels.OrderBy(x=>x.Key)),
            string.Join(',',c.Talents.OrderBy(x=>x.Key)),string.Join(',',d.Gear.OrderBy(x=>x.Key).Select(x=>x.Key+"-"+x.Value.Base)),
            string.Join(',',Steps.Select(x=>x.Key)),First.Key=="play"?d.Current?.Map:"");
    }

    // Keep the platform's existing summary schema and data scope. The menu
    // goes in the question. No previous character names, links or IDs leave the PC.
    internal string Prompt()
    {
        var options=Steps.Select((s,i)=>$"A{i+1} {s.Stage} · {s.ToModel(primary)}");
        return (Review?"我刚离线，根据上次角色给下一次上线的第一步。退出前的提醒是"+Points.Summary+"。":"")+
            "我刚开始玩，请当我的逐步教练。结合当前技能、实际连接、天赋门槛、死亡、背包提升和预算，选现在收益最大、最容易执行的一步。"+
            "优先直接提升主输出，连续死亡先保命。顺序不代表优先级。只从下列动作中选一个，不列路线，不要求重新登录。技能是否能升以游戏箭头为准。"+
            "首行必须是 动作代号|这一步的收益、代价和验证方法。竖线后用新手能懂的中文解释为什么适合我，限65字，不重复操作，不给第二个动作，不编造数值。只需这一行纯文本。\n"+
            string.Join("\n",options);
    }
    static readonly Regex Answer=new(@"^[\s*]*(?:行动建议|首选|选择|建议|动作)?[：:\s]*[【\[\*]*[Aa]([1-9][0-9]?)[】\]\*]*(?:\s*[|｜:：]\s*(.+?))?\s*$",RegexOptions.NonBacktracking);
    static readonly Regex Codes=new(@"[Aa][1-9][0-9]?",RegexOptions.NonBacktracking);
    internal CoachChoice? Choose(string answer)
    {
        if(answer.Length>1024||Codes.Matches(answer).Count!=1||answer.Contains("备选")||answer.Contains("重登")||
            answer.Contains("http",StringComparison.OrdinalIgnoreCase)||answer.Contains("重新登录")||
            answer.Contains("重新选角")||answer.Contains("退出登录")||answer.Contains("返回角色选择"))return null;
        var lines=answer.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        if(lines.Length==0||Answer.Match(lines[0]) is not {Success:true} m||
            !int.TryParse(m.Groups[1].Value,out int number)||number>Steps.Count)return null;
        string why=m.Groups[2].Value.Trim(' ','*');
        if(why=="")why=lines.Skip(1).FirstOrDefault(line=>line.StartsWith("收益：")||line.StartsWith("原因："))?[3..]??Steps[number-1].Why;
        if(why.Length is <2 or >120||why.Contains('|')||why.Contains("｜"))return null;
        return new(Steps[number-1],why);
    }
}
