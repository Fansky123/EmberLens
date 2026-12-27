namespace Ember;

// The board index stores IDs, gates and short stat categories. Never infer free
// points, learned skills, or specific affix values from the character's level.
public sealed record TalentNode(int Id,int Board,int Gate,int Max,int Parent,bool Simple,string Effect)
{
    public int Column=>Id/10000%10;
    public int Row=>Id/100%100;
    public string Location=>$"第 {Column} 列 · 第 {Row} 行";
    public string Name=>Library.Index[Board].Name;
    public static readonly IReadOnlyDictionary<int,TalentNode> All=Read();
    static Dictionary<int,TalentNode> Read()
    {
        using var input=new StreamReader(typeof(TalentNode).Assembly.GetManifestResourceStream("TalentNodes.tsv")!);
        var map=new Dictionary<int,TalentNode>();
        while(input.ReadLine() is {} line)
        {
            var v=line.Split('\t');
            if(v.Length!=7)continue;
            var n=new TalentNode(int.Parse(v[0]),int.Parse(v[1]),int.Parse(v[2]),int.Parse(v[3]),
                int.Parse(v[4]),v[5]=="1",v[6]);
            map.Add(n.Id,n);
        }
        return map;
    }
    public static int? BoardFor(int career)=>career switch{
        >=1 and <=6=>-199-career,
        >=11 and <=64 when career%10 is >=1 and <=4=>-206-(career/10-1)*4-(career%10-1),
        _=>null
    };
    public static string BoardName(int career)=>BoardFor(career) is {} id?Library.Index[id].Name:"#"+career;
    public static string Describe(int id,int points)=>All.TryGetValue(id,out var n)?
        $"{n.Name}  ·  {n.Effect}  {points}/{n.Max}":"节点 #"+id+"   "+points+" 点";
}

public enum GrowthGoal { Balanced, Clear, Damage, Survival }
public record NodeOption(TalentNode Node,int Spent,int Invested,string Reason);
public record GrowthStep(int Id,string Name,string Status,string Action);
public sealed class GrowthPlan
{
    public Socket? Main {get;}
    public Socket[] Choices {get;}
    public readonly List<GrowthStep> Upgrades=[],Supports=[];
    public readonly List<NodeOption> Nodes=[];
    internal readonly List<NodeOption> CoachNodes=[];
    public int[] Boards {get;}
    public int[] Preferred {get;}
    public string Strategy {get;}
    public string SkillHint {get;}
    // A pick is a one-point preview. It never reorders the recommendations or edits the character.
    internal NodeOption? PickedTalent {get;private set;}
    public NodeOption? NextTalent=>PickedTalent??Nodes.FirstOrDefault();
    public string TalentHint=>NextTalent is {} next?$"{next.Node.Name} · {next.Node.Effect} {next.Spent}→{next.Spent+1}":
        Main==null?"等待读取主技能与天赋板":
        Boards.Length==0?"先看"+Library.Index[Preferred[0]].Name+" · 节点待同步":"核对当前连线与点数，再选择节点";
    internal void PickTalent(NodeOption option)
    {
        PickedTalent=Nodes.FirstOrDefault(x=>x.Node.Id==option.Node.Id&&x.Spent==option.Spent&&x.Invested==option.Invested);
    }
    public int Spent {get;}
    public bool HasUnmapped {get;}
    public bool NeedsDefense {get;}
    public string MainName {get;}
    public bool Reference {get;}
    internal bool PriorUpgrade {get;}
    internal bool PriorOnly {get;}
    public string Source {get;}
    internal bool MissingLogin {get;}
    internal string SyncHint {get;}="";
    public string Direction {get;}
    public string[] Tags {get;}
    public static string Level(Character c,int id)=>c.SkillLevels.TryGetValue(id,out int n)?"Lv."+n:"等级待同步";

    static string[] SkillTags(int id)=>(Library.Index.GetValueOrDefault(id)?.Tags??"")
        .Split('、',StringSplitOptions.RemoveEmptyEntries);
    internal static bool IsOutput(int id)
    {
        var tags=SkillTags(id);
        if(tags.Any(t=>t is "辅助" or "光环" or "位移" or "回复" or "灵药" or "诅咒" or "防护" or "激发" or "触发"))return false;
        return tags.Any(t=>t is "法术" or "攻击" or "召唤" or "哨卫" or "持续" or "近战" or "投射物");
    }
    internal static Socket[] Outputs(Character c,Socket[] layout)
    {
        var equipped=c.Layout().Select(x=>x.Id).ToHashSet();
        return layout.Concat(c.Leveled.Where(id=>!c.SlotsReset&&!layout.Any(x=>x.Id==id)).Select(id=>new Socket(0,id,[])))
            .Where(s=>IsOutput(s.Id)).DistinctBy(s=>s.Id)
            .OrderByDescending(x=>equipped.Contains(x.Id)).ThenByDescending(x=>c.Leveled.Contains(x.Id)).ThenBy(x=>x.Slot==0).ToArray();
    }
    public GrowthPlan(LogReader d,int deaths,GrowthGoal goal=GrowthGoal.Balanced,int selected=0)
    {
        var c=d.Role;
        var layout=c.PlanningLayout().ToArray();
        Choices=Outputs(c,layout);
        if(Choices.Length==0&&c.EarlierOutput>0&&!c.SlotsReset)
        {
            Choices=[new(0,c.EarlierOutput,[])];
            PriorUpgrade=true;
        }
        Main=Choices.FirstOrDefault(s=>s.Id==selected)??Choices.FirstOrDefault();
        MainName=Main==null?"主技能尚未同步":d.Prices.Name(Main.Id);
        Reference=Main!=null&&(!c.Layout().Any(x=>x.Id==Main.Id)||Main.Links.Any(id=>!c.Skills.ContainsValue(id)));
        PriorOnly=Reference&&Main!=null&&!c.Leveled.Contains(Main.Id)&&!c.Layout().Any(x=>x.Id==Main.Id);
        MissingLogin=d.Logging==true&&!d.Offline&&!d.HasSnapshot&&!d.ReadingLogin&&(d.SelectedWhileOff||Main==null||Reference);
        Source=Main==null?(d.Logging==false?"游戏日志已关闭":d.Offline?"上次游戏已结束":d.ReadingLogin?"正在读取角色":
            c.Skills.Count>0?$"已读 {c.Skills.Count} 个槽位 · 主输出待确认":d.Logging==true?"日志已连接 · 未读到主输出":"尚未读到技能栏"):
            PriorUpgrade?"同角色上次升级 · 仅供参考":Main.Slot==0?"本次升级记录 · 技能槽待核对":
            Reference?(c.Leveled.Contains(Main.Id)?"本次升级记录 · 连接参考上次":"同角色上次技能栏 · 待核对"):
            MissingLogin?"本次技能栏 · 部分记录":"本次技能栏";
        if(MissingLogin)
            SyncHint=(PriorUpgrade?"同角色上次升过"+MainName+"，尚未确认本局装备。":
                Main==null?"已连接游戏，技能栏尚未完整写入。":"已按现有记录给出建议。")+
                "正常游玩即可，升级或换技能后会自动更新。";
        Tags=Main==null?[]:SkillTags(Main.Id);
        bool Has(string s)=>Tags.Contains(s);
        bool spell=Has("法术"),hit=Has("攻击"),pet=Has("召唤")||Has("哨卫"),dot=Has("持续")&&!Has("直射")&&!pet;
        bool missile=Has("投射物"),cold=Has("冰冷"),elements=cold||Has("火焰")||Has("闪电");
        NeedsDefense=goal==GrowthGoal.Survival||goal==GrowthGoal.Balanced&&deaths>0;
        Preferred=Main==null?[]:pet?[-205,Has("哨卫")?-229:Has("魔灵")?-228:-226]:
            dot||Has("腐蚀")?[-204,-223]:spell?[-202,cold?-217:elements?-216:-214]:
            missile?[-201,-210]:hit?[-200,Has("火焰")?-208:-209]:[-203];
        var all=TalentNode.All;
        var known=c.Talents.Where(x=>all.ContainsKey(x.Key)&&x.Value>0).ToArray();
        var listed=c.BoardNodes.Where(all.ContainsKey).GroupBy(id=>all[id].Board)
            .ToDictionary(g=>g.Key,g=>g.ToHashSet());
        var careers=c.Careers.OrderBy(x=>x.Key).Select(x=>TalentNode.BoardFor(x.Value)).OfType<int>();
        Boards=listed.Keys.Concat(known.Select(a=>all[a.Key].Board)).Concat(careers).Distinct().ToArray();
        Spent=known.Sum(a=>a.Value);
        HasUnmapped=known.Length<c.Talents.Count||c.BoardNodes.Any(id=>!all.ContainsKey(id));
        Direction=Main==null?"打开天赋页，先核对可用点数。":NeedsDefense?"优先核对最大生命、护盾和抗性，减少连续死亡。":
            cold&&missile?"优先看冰冷伤害、投射物伤害和施法速度。":pet?"优先看召唤物或哨卫专用的伤害与速度。":
            dot?"优先看持续伤害和对应元素的伤害。":spell?"优先看法术伤害、技能等级和施法速度。":
            hit?"优先看攻击伤害、攻击速度和主技能的伤害类型。":"按主技能标签核对可选节点。";
        Strategy=Main==null?(c.Skills.Count>0?"已读到技能槽位，暂时无法确定主输出和完整连法。":
            "天赋和技能提醒可单独读取。技能升级时能读到名称和等级，连接关系需要技能栏记录。"):
            NeedsDefense?(goal==GrowthGoal.Survival?"优先补足生存，保留位移和回复。":"近期有死亡，优先补生存，再对比同图耗时。"):
            goal==GrowthGoal.Clear?"清图优先。先比较覆盖与移动速度，再看清完一张图的用时。":
            goal==GrowthGoal.Damage?"攻坚优先。先看适用于主技能的增伤，再比较同一精英的击杀时间。":
            "先保证主输出稳定施放，再按伤害类型和实际消耗补强。";
        if(Main==null)
        {
            SkillHint="技能栏待同步，升级提醒单独显示";
            return;
        }
        string mainReason=pet?"只按召唤物或哨卫相关词条评估。":dot?"核对持续伤害、持续时间和资源消耗。":
            missile?"先升主输出，再比较清群和单体表现。":"先升主输出，升级前核对消耗和施放频率。";
        void Upgrade(int id,string role,string why)
        {
            if(Upgrades.Any(x=>x.Id==id))return;
            Upgrades.Add(new(id,d.Prices.Name(id),role+"  ·  "+Level(c,id),why));
        }
        Upgrade(Main.Id,"主输出",mainReason);
        foreach(var id in Main.Links)Upgrade(id,Reference?"参考辅助":"已连辅助",id switch{
            7401=>"散射适合扩大清群覆盖，不把投射物数量直接当成单体增伤。",
            7412=>"凛冽冰冻可先观察冰冻效果，再比较其他辅助。",
            _=>"先确认对主技能生效，再看升级后的能量与消耗。"
        });
        var utility=layout.Where(s=>s.Id!=Main.Id&&SkillTags(s.Id).Any(t=>t is "回复" or "位移" or "防护" or "灵药"))
            .OrderBy(s=>SkillTags(s.Id).Contains("回复")?0:1).ToArray();
        foreach(var item in utility)Upgrade(item.Id,SkillTags(item.Id).Contains("位移")?"位移":"生存",
            SkillTags(item.Id).Contains("位移")?"保留脱离手段，先核对冷却与资源。":"近期受伤多时优先核对回复能力和生存。");
        if(NeedsDefense&&utility.Length>0)
        {
            var temp=Upgrades.Skip(1).OrderBy(s=>utility.Any(u=>u.Id==s.Id)?0:1).ToArray();
            Upgrades.RemoveRange(1,Upgrades.Count-1);Upgrades.AddRange(temp);
        }
        void Link(int id,string why)
        {
            if(Main.Links.Contains(id)||Supports.Any(s=>s.Id==id)||!Library.Index.TryGetValue(id,out var entry))return;
            string status=!c.SkillLevels.ContainsKey(id)?"候选  ·  可用性待确认":
                Reference||MissingLogin?"已读技能  ·  连接待核对":"已读技能  ·  未连主输出";
            Supports.Add(new(id,entry.Name,status,why));
        }
        if(missile&&!pet&&!Has("射线")&&goal!=GrowthGoal.Damage)Link(7401,"清群试散射，留意能量消耗和实际命中。");
        if(!pet&&!dot)
        {
            if(cold){Link(7432,"对照冰冷点伤收益，比较精英耗时。");Link(7412,"偏重冰冻控制时再试，先核对敌人和技能条件。");}
            if(Has("火焰"))Link(7431,"测试火焰点伤对主输出的增益。");
            if(Has("闪电"))Link(7433,"测试闪电点伤对主输出的增益。");
            if(Has("腐蚀"))Link(7418,"测试腐蚀点伤，别与持续伤害混算。");
            if(missile&&Has("直射"))Link(7442,"清图需要穿透时再比较，留意弹射顺序。");
            if(Has("范围")&&goal!=GrowthGoal.Damage)Link(7407,"扩大覆盖，分别对比清群和首领。");
            if(hit&&Has("近战"))Link(7405,"核对是否支持连续攻击和攻击间隔。");
        }
        if(dot)Link(7416,"持续型技能先试延长效果，核对叠加条件。");
        if(Has("哨卫")&&spell)Link(7447,"核对法术哨卫可用数量和覆盖。");
        if(Has("智械")&&Has("召唤"))Link(7496,"先核对智械类型与召唤物增益。");
        if(!pet&&!dot&&!Has("引导")&&(hit||spell)&&Supports.Count<2)
            Link(7419,"仅在技能可以暴击、且走暴击路线时比较。");
        SkillHint=$"{MainName} {Level(c,Main.Id)}"+(MissingLogin?" · 先核对辅助连接":Supports.Count>0&&Main.Links.Length<5?" · 可试"+Supports[0].Name:
            Main.Links.Length>=5?" · 已连 5 个，先比替换收益":" · 优先核对主技能升级");

        int Fit(string tag)
        {
            if(tag is "最大生命" or "最大护盾" or "元素抗性" or "生命返还" or "护盾返还")return NeedsDefense?120:30;
            if(tag is "移动速度" or "技能范围" or "投射物速度")
            {
                if(tag=="投射物速度"&&!missile||tag=="技能范围"&&!Has("范围"))return 0;
                return goal==GrowthGoal.Clear?(tag=="移动速度"?114:107):35;
            }
            if(pet)return (tag=="哨卫"&&Has("哨卫")||tag=="召唤物"&&Has("召唤")||tag=="智械"&&Has("智械")||tag=="魔灵"&&Has("魔灵"))?92:0;
            if(tag=="持续伤害"&&dot)return 102;
            if(tag=="投射物伤害"&&missile)return 92;
            if(tag=="法术技能等级"&&spell||tag=="攻击技能等级"&&hit)return 104;
            if(tag=="施法速度"&&spell||tag=="攻击速度"&&hit)return goal==GrowthGoal.Damage?76:88;
            if(tag=="法术伤害"&&spell||tag=="攻击伤害"&&hit||tag=="近战伤害"&&Has("近战"))return 91;
            if(tag=="元素伤害"&&elements||tag.EndsWith("伤害")&&Has(tag[..^2]))return 95;
            if(tag=="伤害")return 82;
            if(tag is "最大魔力" or "技能消耗" or "魔力自然回复")return 25;
            if(!dot&&(tag=="法术暴击值"&&spell||tag=="攻击暴击值"&&hit||tag=="暴击值"))return goal==GrowthGoal.Damage?73:37;
            return 0;
        }
        var options=new List<(int Rank,NodeOption Option)>();
        foreach(int board in Boards)
        {
            int spent=known.Where(x=>all[x.Key].Board==board).Sum(a=>a.Value);
            if(known.Any(x=>all[x.Key].Board==board&&x.Value>all[x.Key].Max))continue;
            foreach(var n in all.Values.Where(x=>x.Board==board&&x.Simple&&spent>=x.Gate))
            {
                if(listed.TryGetValue(board,out var roster)&&!roster.Contains(n.Id))continue;
                int current=c.Talents.GetValueOrDefault(n.Id);
                if(current>=n.Max||n.Parent>0&&(!all.TryGetValue(n.Parent,out var pre)||c.Talents.GetValueOrDefault(n.Parent)<pre.Max))continue;
                var tags=n.Effect.Split('、');
                string best=tags.OrderByDescending(Fit).First();
                int score=Fit(best);
                if(score==0)continue;
                string reason=score>=120?"先提高生存容错":best=="移动速度"?"缩短跑图时间":
                    best.Contains("暴击")?"确认可暴击后再投入":best=="伤害"?"先走通用增伤路线":
                    score<35?"核对生存或资源缺口":"匹配主技能与当前目标";
                int rank=score+Math.Min(4,n.Gate/3)+(current>0?3:0)+(n.Parent>0?1:0);
                options.Add((rank,new(n,current,spent,reason)));
            }
        }
        CoachNodes.AddRange(options.OrderByDescending(x=>x.Rank).ThenBy(x=>x.Option.Node.Id).Select(x=>x.Option)
            .DistinctBy(x=>x.Node.Effect).Take(12));
        Nodes.AddRange(CoachNodes.Take(4));
    }
}
