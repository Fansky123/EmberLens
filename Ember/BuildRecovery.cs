using System.Text.RegularExpressions;
namespace Ember;

public sealed partial class Character
{
    public PointAlerts Points {get;}=new();
    // A named upgrade confirms the skill and its level. It does not say where
    // it is socketed. Old links are kept separate from the live slots and AI.
    public readonly HashSet<int> Leveled=[];
    public readonly Dictionary<int,int> EarlierSlots=[];
    public DateTime EarlierAt {get;private set;}
    public int[] EarlierBoards {get;private set;}=[];
    // These are local hints, never evidence of a live slot, level or allocation.
    internal int EarlierOutput {get;private set;}
    internal int EarlierLevel {get;private set;}
    internal NodeOption? EarlierNode {get;private set;}
    internal int EarlierNodeSkill {get;private set;}
    int previousLevel,previousTrait;
    internal void CheckEarlierRole()
    {
        if(EarlierAt==default||((Level==0||previousLevel<=Level)&&(Trait==0||previousTrait==0||Trait==previousTrait)))return;
        EarlierSlots.Clear();EarlierBoards=[];EarlierOutput=EarlierLevel=EarlierNodeSkill=0;
        EarlierNode=null;EarlierAt=default;Revision++;
    }
    internal readonly HashSet<int> UpgradedThisRound=[];
    readonly HashSet<int> removedSlots=[];
    internal bool SlotsReset {get;private set;}
    static readonly Regex UpgradeLine=new(@"MsgMgr@:Show\s+MsgValue\s*=\s*技能【([^】\r\n]{1,64})】已升到(\d{1,3})级\s*$",RegexOptions.NonBacktracking);
    static readonly Lazy<Dictionary<string,int>> SkillByName=new(()=>Library.Index.Values
        .Where(x=>x.Id>0&&x.Kind.Contains("技能")).GroupBy(x=>x.Name).Where(g=>g.Count()==1)
        .ToDictionary(g=>g.Key,g=>g.Single().Id));
    internal bool ReadUpgrade(string s)
    {
        if(!s.Contains("MsgMgr@:Show")||s.Length>512||UpgradeLine.Match(s) is not {Success:true} m||
            !SkillByName.Value.TryGetValue(m.Groups[1].Value,out var id))return false;
        int level=LogReader.Number(m.Groups[2].Value);
        if(level is <=0 or >200)return false;
        if(!Leveled.Add(id)&&SkillLevels.GetValueOrDefault(id)==level)return false;
        SkillLevels[id]=level;
        UpgradedThisRound.Add(id);
        Changed();return true;
    }
    internal void ChangeSlot(int slot,int id)
    {
        if(MainFor(slot)==slot)
        {
            if(id==0||GrowthPlan.IsOutput(id))EarlierOutput=EarlierLevel=0;
            EarlierNode=null;
        }
        if(EarlierSlots.TryGetValue(slot,out int old)&&old!=id)
        {
            Leveled.Remove(old);
            if(MainFor(slot)==slot)
                foreach(var dependent in EarlierSlots.Keys.Where(s=>MainFor(s)==slot).ToArray())EarlierSlots.Remove(dependent);
        }
        EarlierSlots.Remove(slot);
        if(id==0)
        {
            removedSlots.Add(slot);
            if(Skills.Remove(slot,out var prior)&&!Skills.ContainsValue(prior))Leveled.Remove(prior);
        }
        else {removedSlots.Remove(slot);Skills[slot]=id;}
    }
    internal static int MainFor(int slot)=>slot<100?slot:slot>=1001?slot-(slot-1001)%6:slot/100;
    internal void ResetSlots()
    {
        SlotsReset=true;Skills.Clear();EarlierSlots.Clear();Leveled.Clear();removedSlots.Clear();
        EarlierOutput=EarlierLevel=0;EarlierNode=null;UpgradedThisRound.Clear();
    }
    internal void ImportBuild(LogReader prior,GrowthPlan previous)
    {
        var old=prior.Role;
        if(SlotsReset||previous.Main is not {} main)return;
        if(prior.HasSnapshot)
        {
            foreach(var (slot,id) in old.Skills)
            {
                int root=MainFor(slot);
                if(removedSlots.Contains(slot)||removedSlots.Contains(root)||Skills.ContainsKey(slot)||Skills.ContainsValue(id))continue;
                if(Skills.TryGetValue(root,out int equipped)&&equipped!=old.Skills.GetValueOrDefault(root))continue;
                EarlierSlots[slot]=id;
            }
            EarlierBoards=old.Careers.Values.Distinct().ToArray();
            if(EarlierSlots.GetValueOrDefault(main.Slot)==main.Id)
            {
                EarlierNode=previous.NextTalent;
                EarlierNodeSkill=main.Id;
            }
        }
        else if(!removedSlots.Any(s=>MainFor(s)==s)&&!Skills.Values.Any(GrowthPlan.IsOutput))
        {
            // A single output upgraded in a previous partial session is enough
            // to suggest a direction, but cannot identify any links.
            EarlierOutput=main.Id;
            EarlierLevel=old.SkillLevels.GetValueOrDefault(main.Id);
        }
        EarlierAt=prior.Clock;previousLevel=old.Level;previousTrait=old.Trait;
        Revision++;
    }
    internal IEnumerable<Socket> PlanningLayout()
    {
        if(EarlierSlots.Count==0)return Layout();
        var slots=new Dictionary<int,int>(EarlierSlots);
        foreach(var (slot,id) in Skills)slots[slot]=id;
        return Layout(slots);
    }
}

// Only a matching playerId in a completed login snapshot can supply links.
// In a session without a login block we can still use an unambiguous named
// upgrade after a verified selection as a local-only output hint.
internal static class BuildRecovery
{
    static readonly Regex Backup=new(@"^UE_game-backup-\d{4}\.\d\d\.\d\d-\d\d\.\d\d\.\d\d\.log$",RegexOptions.NonBacktracking|RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public static void TryRead(string source,LogReader current)
    {
        if(!string.Equals(Path.GetFileName(source),"UE_game.log",StringComparison.OrdinalIgnoreCase)||
           current.Selected==0||current.HasSnapshot||current.Logging!=true||current.Offline||
           current.Role.SlotsReset||current.Clock==default)return;
        try
        {
            long left=128L<<20;
            var folder=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(source))!);
            foreach(var file in folder.EnumerateFiles("UE_game-backup-*.log")
                .Where(f=>Backup.IsMatch(f.Name)&&!f.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .OrderByDescending(f=>f.Name,StringComparer.Ordinal).Take(8))
            {
                if(file.Length>left||file.Length>64L<<20)continue;
                left-=file.Length;
                try
                {
                    var prior=new StreamLog(file.FullName);
                    do{prior.Poll(4<<20);}while(prior.Pending&&prior.Offset<=(64L<<20));
                    var d=prior.Data;
                    if(prior.Pending||d.Selected!=current.Selected||d.Clock==default||d.ReadingLogin||
                       d.Clock>current.Clock||current.Clock-d.Clock>TimeSpan.FromDays(7)||
                       current.Season>0&&d.Season>0&&current.Season!=d.Season||
                       current.Role.Level>0&&d.Role.Level>current.Role.Level||
                       current.Role.Trait>0&&d.Role.Trait>0&&d.Role.Trait!=current.Role.Trait)continue;
                    if(d.HasSnapshot&&d.SnapshotOwner!=current.Selected)continue;
                    if(!d.HasSnapshot&&(d.LoginGeneration!=0||d.Logging!=true||!d.SelectionBeforeLog||
                        d.Role.SlotsReset||d.Role.Leveled.Count==0))continue;
                    var plan=new GrowthPlan(d,0);
                    if(plan.Main==null)continue;
                    if(d.HasSnapshot)
                    {
                        if(plan.Main.Slot==0)continue;
                    }
                    else if(plan.Choices.Length!=1||!d.Role.Leveled.Contains(plan.Main.Id))continue;
                    current.RestoreBuild(d,plan);
                    return;
                }
                catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or RegexMatchTimeoutException){}
            }
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
}
