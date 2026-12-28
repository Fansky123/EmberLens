using System.Text.RegularExpressions;
namespace Ember;

internal enum CoachTopic { Now, Talent, Skill, Gear, Play }

// A decision consists of one action from a bounded, locally checked set. No
// reply can create a slot, change a node's gate or carry an old build forward.
internal sealed record CoachMove(string Key,string Stage,string Title,string Instruction,string Why,string Check,
    int Skill=0,NodeOption? Talent=null,Swap? Gear=null,bool Historical=false,int Support=0)
{
    internal CoachTopic Topic=>Gear!=null?CoachTopic.Gear:Key=="play"?CoachTopic.Play:
        Talent!=null?CoachTopic.Talent:CoachTopic.Skill;
    internal string Short=>Talent is {} n
        ?$"{n.Node.Name} · {n.Node.Location}「{n.Node.Effect}」加 1 点"+(Historical?"（上次进度）":"")
        :Gear is {} s?$"{s.Place} · {Title}，{s.Change}":Title+(Historical?"（上次记录）":"");
    internal string ToModel(int main)=>Historical?(Skill!=0?
        Skill==main?"核对主输出并优先升级，名称由本机核对。":"核对并升级带箭头的其他技能，名称由本机核对。":
        "在已开的天赋板核对可点的匹配节点，位置由本机核对。"):
        Talent is {} n?$"{n.Node.Name} · {n.Node.Location} · {n.Node.Effect} {n.Spent}→{n.Spent+1}/{n.Node.Max}，前置已满足":
        Gear is {} s?$"{s.Place} {s.Part} {Title}，{s.Change}":Title;
}

internal sealed record CoachChoice(CoachMove Move,string Reason,bool FromModel=false);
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
            string step=previous?$"上次是 {n.Spent}/{t.Max}。这个节点仍亮着就点 1 次，没亮就留着这点。":
                $"点 1 次，{n.Spent}/{t.Max} → {n.Spent+1}/{t.Max}。";
            string benefit=n.Reason switch{
                "匹配主技能与当前目标"=>$"这个节点强化「{t.Effect}」，适合当前的{main}。",
                "先提高生存容错" when report.Deaths>0=>$"本次记录里有 {report.Deaths} 次死亡。先补「{t.Effect}」，让你被击中时更容易活下来。",
                "确认可暴击后再投入"=>$"这点提高「{t.Effect}」，加强暴击带来的伤害。",
                "核对生存或资源缺口"=>$"这点增加「{t.Effect}」，先稳住生存和技能消耗。",
                _=>n.Reason+"。"
            };
            Add(new("t"+t.Id+"-"+n.Spent,"投天赋","点「"+t.Effect+"」1 次",
                $"打开天赋 → {t.Name} → {t.Location}。"+step,benefit,
                previous?"只点标出的位置，不重置已投的点数。":$"点到 {n.Spent+1}/{t.Max} 就停。其他节点先不点。",Talent:n,Historical:previous));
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
            string reason=!current?"按同一角色上次用过的技能安排。本次读到技能栏后自动更新。":
                isMain?"这是这套打法的主输出。先把它升一级，直接提高主技能强度。":
                group!=null&&group.Links.Contains(s.Id)?$"这个辅助已经连在「{book.Name(group.Id)}」上，升级它无需改动技能栏。":
                group!=null?$"「{s.Name}」已经装在技能栏里，直接升级即可。":"这次有该技能的升级记录，保留现有连法。";
            Add(new("s"+s.Id,"升技能",s.Name+" "+next,
                $"打开{where} → {s.Name}。点技能旁的升级箭头 1 次。",reason,
                "没有升级箭头就点「这步做不了」，教练会直接换一步。",s.Id,Historical:!current));
        }
        void Equipment()
        {
            foreach(var e in Investment.Rank(gear,book,budget,g.NeedsDefense).Where(x=>x.Choice.Cell!=null&&x.Affordable).Take(4))
            {
                var s=e.Choice;var t=s.Trial;
                string name=book.Name(t.Id);
                Add(new($"e{s.Cell}-{t.Signature}","换装备","换上"+name,
                    $"按 B 打开背包 → {name}（{s.Part}，背包 #{s.Cell}）。换下当前{s.Part}，旧件先留着。",
                    $"这件在背包里，不用花初火。游戏预览显示 {s.Change}。",
                    "如果主技能等级或关键抗性下降，就换回旧件。",Gear:s));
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
            if(!g.NeedsDefense)Equipment();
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
            }
            // A point count alone does not identify an eligible skill or
            // talent. Do not send the player hunting for an arbitrary match.
            if(p.Slot&&!g.Reference&&!g.MissingLogin&&g.Main is {Slot:>0,Links.Length:<5})
            {
                foreach(var helper in g.Supports.Where(h=>c.SkillLevels.ContainsKey(h.Id)&&!c.Skills.ContainsValue(h.Id)).Take(3))
                    Add(new("link"+helper.Id,"接辅助","给"+main+"接上"+helper.Name,
                        $"打开技能 → {main} → 点空槽的「＋」→ {helper.Name}。原来的辅助全部保留。",
                        "这颗辅助与主技能的标签匹配，不用拆下现有辅助。",
                        "游戏没有亮起空槽或能量不够时，保留原有连法，点「这步做不了」。",Support:helper.Id));
            }
        }
        if(Steps.Count==0)
        {
            var a=LiveAdvice.For(d,report,g,[],false,budget);
            var (stage,title,action)=a.Stage switch{
                _ when d.ReadingLogin=>("连接游戏","正在同步角色","正在读取技能和天赋。"),
                _ when !Active&&d.Offline=>("上次角色","下次进游戏后继续","选好角色后打开本地日志，正常游玩即可。"),
                _ when !Active&&d.Logging==true=>("连接游戏","打开背包中的角色信息","按 B 打开背包，点「信息」，依次查看伤害、生存和其他。"),
                _ when !Active=>("连接游戏","开启游戏日志","进入角色后，在游戏设置里打开本地日志。"),
                _ when !Review&&d.LastMapGuide!=""=>("推主线","跟随任务标记",d.LastMapGuide.TrimEnd('。')+"。"),
                "先保命" when d.Stats.Count==0=>("先保命","打开生存面板","按 B 打开背包 → 信息 → 生存。让焰镜读到面板，当前装备先留着。"),
                "刷图收益"=>("刷图收益","调整刷图路线",a.Action),
                _=>("推主线","继续当前主线","打开任务追踪，先完成主线标记的任务。拿到新点数或装备后继续。")
            };
            Steps.Add(new("play",stage,title,
                action,!Active?d.Offline?"上次游戏已经结束。读到本次进度后会重新安排步骤。":"游戏会陆续写出角色记录，不需要退出重登。":
                    p.Any?"先留着点数。现有记录还不能定位到可执行的加点或换装。":"暂时没有能确认的加点或换装提升。",
                "读到新的技能、节点或有提升的装备后会自动更新。"));
        }
        // Ignore animation frames, time passing and unequippable hover previews.
        Key=string.Join("|",Review,Active,d.LoginGeneration,c.Level,c.Trait,d.Season,g.Main?.Id,g.Spent,p.Summary,p.Slot,report.Deaths,
            string.Join(',',c.Skills.OrderBy(x=>x.Key)),string.Join(',',c.SkillLevels.OrderBy(x=>x.Key)),
            string.Join(',',c.Talents.OrderBy(x=>x.Key)),string.Join(',',d.Gear.OrderBy(x=>x.Key).Select(x=>$"{x.Key}-{x.Value.Base}-{x.Value.Unique}")),
            string.Join(',',Steps.Select(x=>x.Key)),First.Key=="play"?d.Current?.Map:"");
    }

    // The local plan is explicitly labelled. A partial AI reply must never be
    // padded with local choices or reordered when the player switches tabs.
    internal CoachChoice[] Order()=>Steps.DistinctBy(m=>m.Topic).Select(m=>new CoachChoice(m,m.Why)).ToArray();

    internal string Prompt()
    {
        string Section(CoachMove s)=>s.Topic switch{
            CoachTopic.Skill=>"技能",CoachTopic.Gear=>"换装",CoachTopic.Talent=>"天赋",_=>"推进"};
        var required=Steps.Select(Section).Distinct().ToArray();
        var options=Steps.Select((s,i)=>$"A{i+1} {Section(s)} · {s.ToModel(primary)}");
        return (Review?"用上次退出前的记录安排下次上线。退出前提示为"+Points.Summary+"。":"")+
            "我是新手，请你直接替我决定加点和换装顺序。根据主输出和辅助、已投入天赋、死亡和背包提升，"+
            "从下面每类各定一个动作，按执行顺序排列，第一行就是现在执行的一步。连续死亡先保命，其余优先主输出。"+
            "天赋只投一点。技能只做一次升级或连接，未选中的现有辅助都保留，不拆不换。只有已列出的装备可以换。"+
            "次数提示不能证明哪一个技能有升级箭头。只选对当前角色最有价值的一项，实际操作由客户端显示。"+
            "不要给备选、不要求玩家做比较或决定、不编造属性或收益、不要求重新登录。"+
            $"本次有{string.Join("、",required)}，请回{required.Length}行纯文本。每类恰好一行，不能漏项。"+
            "每行严格写 动作代号|具体好处和代价。代号用下方的A加数字，竖线后用一句新手能懂的话说明为什么适合这个角色，限45字。"+
            "不要标题、序号、额外操作或其他内容。\n"+string.Join("\n",options);
    }

    static readonly Regex Answer=new(@"^[\s*•\-]*(?:\d+[.、)）]\s*)?(?:行动建议|首选|选择|建议|动作|技能|天赋|换装|推进)?[：:\s]*[【\[\*]*[Aa]([1-9][0-9]?)[】\]\*]*(?:\s*[|｜:：]\s*(.+?))?\s*$",RegexOptions.NonBacktracking);
    static readonly Regex Codes=new(@"[Aa][1-9][0-9]?",RegexOptions.NonBacktracking);
    static readonly string[] Vague=["备选","二选一","自行选择","自行判断","视情况","看情况","看需求","按需","取舍","可选","可考虑","可以考虑","可尝试","可试","核对后","确认后再","视个人","取决于","你决定","你来选","自己选","你选择","任选","看你","建议考虑","自行比较","再比较","如果你","按你的","按个人","因人而异","根据喜好","根据偏好","按喜好","或者","也可以","再决定","酌情","重登","重新登录","重新选角","退出登录","返回角色选择","重置天赋","洗点","拆下","分解","出售","充值","http"];
    internal CoachChoice[] Decide(string answer)
    {
        if(string.IsNullOrWhiteSpace(answer)||answer.Length>1400)return [];
        var picks=new List<CoachChoice>();var seen=new HashSet<CoachTopic>();
        foreach(string line in answer.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            int codes=Codes.Matches(line).Count;
            if(codes==0)continue;
            if(codes!=1||Answer.Match(line) is not {Success:true} m||
                !int.TryParse(m.Groups[1].Value,out int number)||number>Steps.Count)return [];
            var move=Steps[number-1];
            // Two candidates in a single category are not a decision.
            if(!seen.Add(move.Topic))return [];
            string why=m.Groups[2].Value.Trim(' ','*');
            if(why.Length is <2 or >110||why.Contains('|')||why.Contains("｜")||
                Vague.Any(s=>why.Contains(s,StringComparison.OrdinalIgnoreCase)))why=move.Why;
            picks.Add(new(move,why,true));
        }
        return picks.ToArray();
    }
}
