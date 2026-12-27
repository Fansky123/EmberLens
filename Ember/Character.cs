using System.Text.RegularExpressions;
using System.Globalization;
namespace Ember;

public sealed record Trial(int Id,int Gold,decimal Attack,decimal NextAttack,decimal Defense,decimal NextDefense,DateTime At)
{
    public decimal Offense=>NextAttack-Attack;
    public decimal Survival=>NextDefense-Defense;
    public string Signature=>FormattableString.Invariant($"{Id}/{Gold}/{Attack}/{NextAttack}/{Defense}/{NextDefense}");
    public bool Upgrade=>Attack>0&&Defense>0&&Offense>=0&&Survival>=0&&(Offense>0||Survival>0);
    public string Decision=>Upgrade?"建议更换":(Attack<=0||Defense<=0)?"核对面板":
        Offense==0&&Survival==0?"面板持平":Offense<=0&&Survival<=0?"保留现装":"按需求取舍";
    public static string Delta(decimal value,decimal original)
    {
        string sign=value>0?"+":"";
        if(original>0&&original<.00000001m)return sign+Report.Num(value);
        return sign+Report.Num(value)+(original>0?$"（{sign}{Report.Num(value/original*100)}%）":"");
    }
    public string Summary=>$"DPS {Delta(Offense,Attack)}   防御 {Delta(Survival,Defense)}";
    public string Guidance(int deaths)=>Decision switch
    {
        "建议更换"=>"面板有提升且另一项不降。核对关键抗性、技能等级和触发词缀，确认无损失再换上。",
        "核对面板"=>"原装备的伤害或防御基数为零，先核对完整属性，暂不建议更换。",
        "面板持平"=>"核对技能等级、抗性、触发条件和移动速度。面板持平也可能有功能收益。",
        "保留现装"=>"先留现装。候选若无专属词缀、交易价值或其他流派用途，再考虑分解。",
        _=>deaths>0?(Survival>0?"近期有死亡，优先试防御提升，复测同图耗时。":"近期有死亡，暂缓牺牲防御，先补抗性或回复。"):
            Offense>0?"提速会损失防御，先确认生存余量，用同图比较通关时间。":"防御提升但会损失输出，生存吃紧时再试穿。"
    };
}
public record Socket(int Slot,int Id,int[] Links);
public sealed partial class Character
{
    public int Hero, Trait, Level;
    public readonly Dictionary<int,int> Skills=[], Careers=[],Talents=[],SkillLevels=[];
    public readonly HashSet<int> BoardNodes=[];
    public Trial? LastUpgrade {get;private set;}
    public Trial? CurrentTrial {get;private set;}
    public SwapList Swaps {get;}=new();
    public readonly List<Trial> Recent=[];
    public int Inspections {get;private set;}
    public int Revision {get;private set;}
    public Trial? Last=>Recent.FirstOrDefault();
    public string Title=>Trait==5001?"冰焰·吉玛  /  冰结之心":
        Hero>0?$"英雄 #{Hero}"+(Trait>0?$"  /  特性 #{Trait}":""):"等待读取英雄";
    public IEnumerable<Socket> Layout()=>Layout(Skills);
    static IEnumerable<Socket> Layout(Dictionary<int,int> slots)
    {
        var main=slots.Where(p=>p.Key is >0 and <100 || p.Key>=1000&&(p.Key-1001)%6==0).OrderBy(p=>p.Key);
        foreach(var (slot,id) in main)
        {
            int start=slot<100?slot*100+1:slot+1;
            yield return new(slot,id,Enumerable.Range(start,5).Where(slots.ContainsKey).Select(n=>slots[n]).ToArray());
        }
    }
    public string Direction(Book book)
    {
        int id=Layout().FirstOrDefault()?.Id??0;
        if(id==0)return "主技能尚未同步";
        string name=book.Name(id);
        if(id==7065)return "冰锥术 · 冰冷投射物";
        var tags=(Library.Index.GetValueOrDefault(id)?.Tags??"").Split('、');
        var relevant=tags.Where(t=>t is "法术" or "投射物" or "召唤" or "冰冷" or "火焰" or "闪电" or "腐蚀" or "物理" or "攻击" or "哨卫" or "近战" or "持续").Take(3);
        var direction=string.Join(" / ",relevant);
        return name+" · "+(direction==""?"主技能":direction);
    }
    public bool HasTag(int id,string phrase)=>(Library.Index.GetValueOrDefault(id)?.Tags??"").Split('、').Contains(phrase);
    public string Digest(Book b)=>string.Join("  /  ",Layout().Select(s=>b.Name(s.Id)+
        (s.Links.Length>0?" + "+string.Join(" + ",s.Links.Select(b.Name)):"")));
    public void Changed()
    {
        Revision++;
        Swaps.Invalidate();
        InvalidateTrial();
    }
    public void BagRevised(int oldId)
    {
        if(CurrentTrial?.Id==oldId)CurrentTrial=null;
        if(LastUpgrade?.Id==oldId)LastUpgrade=null;
        if(pending?.Id==oldId)pending=null;
        Revision++;
    }
    public void InvalidateTrial()
    {
        LastUpgrade=CurrentTrial=null;
        pending=null;
    }
    public void EndSession()
    {
        InvalidateTrial();Points.Clear();Swaps.Clear();Revision++;
    }
    public void Inspect(Trial trial)
    {
        Inspections++;
        Swaps.Compare(trial);
        if(LastUpgrade is {} last&&(last.Attack!=trial.Attack||last.Defense!=trial.Defense))LastUpgrade=null;
        CurrentTrial=trial;
        if(trial.Upgrade)LastUpgrade=trial;
        Recent.RemoveAll(r=>r.Signature==trial.Signature);
        Recent.Insert(0,trial);
        if(Recent.Count>30)Recent.RemoveAt(30);
        Revision++;
    }
    (int Id,int Gold,decimal Old,decimal New,DateTime At)? pending;
    static readonly Regex Pair=new(@"AttributeMgr:Log\(BaseId=(\d+),\s*GoldId=(\d+)\)\s+(DPS|DEF):\s*([\d.eE+-]+)\s*->\s*([\d.eE+-]+)",RegexOptions.NonBacktracking);
    static readonly Regex Lv=new(@"AttrUtils:(?:SetPlayerLv|_UpdateSceneLevel PlayerLv)\s*=\s*(\d+)");
    static readonly Regex Node=new(@"(?:GeniusMgr|TalentMgr)[@:].*?\b(?:GeniusId|TalentId|NodeId)\s*=\s*(\d{1,9})\b.{0,60}?\b(?:Level|Lv|Point)\s*=\s*(\d{1,3})\b",RegexOptions.NonBacktracking|RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex SkillUp=new(@"\bSkillMgr[@:].*?\bSkillId\s*=\s*(\d{1,8})(?:_[\w-]+)?\b.{0,60}?\b(?:Level|Lv)\s*=\s*(\d{1,3})\b",RegexOptions.NonBacktracking|RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public bool Feed(string s,DateTime at)
    {
        int before=Points.Skills;
        if(Points.Feed(s,at))
        {
            if(Points.Skills>before||Points.Skills==0)UpgradedThisRound.Clear();
            Revision++;return true;
        }
        if(ReadUpgrade(s))return true;
        Swaps.Observe(s,at);
        if(s.Contains("PlayerLv")&&Lv.Match(s) is {Success:true} lv)
        {
            int n=LogReader.Number(lv.Groups[1].Value);
            if(n<=0||n>200||n==Level)return false;
            Level=n;CheckEarlierRole();UpgradedThisRound.Clear();Changed();return true;
        }
        if((s.Contains("GeniusMgr")||s.Contains("TalentMgr"))&&Node.Match(s) is {Success:true} node)
        {
            int id=LogReader.Number(node.Groups[1].Value),n=LogReader.Number(node.Groups[2].Value);
            if(id<=0||n>200||Talents.GetValueOrDefault(id)==n)return false;
            if(n==0)Talents.Remove(id);else Talents[id]=n;
            Changed();return true;
        }
        if(s.Contains("SkillMgr")&&SkillUp.Match(s) is {Success:true} skill)
        {
            int id=LogReader.Number(skill.Groups[1].Value),n=LogReader.Number(skill.Groups[2].Value);
            if(n is <=0 or >200||!Skills.ContainsValue(id)||SkillLevels.GetValueOrDefault(id)==n)return false;
            if(SkillLevels.TryGetValue(id,out var oldLevel)&&n>oldLevel)UpgradedThisRound.Add(id);
            SkillLevels[id]=n;Changed();return true;
        }
        if(!s.Contains("AttributeMgr:Log")||Pair.Match(s) is not {Success:true} m)return false;
        var g=m.Groups;
        int item=LogReader.Number(g[1].Value),gold=LogReader.Number(g[2].Value);
        if(item<=0||!decimal.TryParse(g[4].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out decimal old)||
            !decimal.TryParse(g[5].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out decimal value)||
            old is <0 or >1000000000000000000m||value is <0 or >1000000000000000000m)return false;
        if(g[3].Value=="DPS"){pending=(item,gold,old,value,at);return false;}
        var pair=pending;pending=null;
        if(pair is not {} p||item!=p.Id||gold!=p.Gold||at<p.At||(at-p.At).TotalSeconds>2)return false;
        Inspect(new(item,gold,p.Old,p.New,old,value,at));
        return true;
    }
}

public sealed record Stock(int Page,int Slot,int Id,long Quantity);
