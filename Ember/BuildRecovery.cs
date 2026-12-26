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
        Changed();return true;
    }
    internal void ChangeSlot(int slot,int id)
    {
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
    }
    internal void ImportBuild(Character old,DateTime at)
    {
        if(!SlotsReset)
            foreach(var (slot,id) in old.Skills)
            {
                int root=MainFor(slot);
                if(removedSlots.Contains(slot)||removedSlots.Contains(root)||Skills.ContainsKey(slot)||Skills.ContainsValue(id))continue;
                if(Skills.TryGetValue(root,out int equipped)&&equipped!=old.Skills.GetValueOrDefault(root))continue;
                EarlierSlots[slot]=id;
            }
        EarlierAt=at;
        EarlierBoards=old.Careers.Values.Distinct().ToArray();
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

// Only a matching playerId in a *completed* login snapshot can supply earlier
// links. Never copy inventory, currency, levels, spent points or other sessions.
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
                    if(prior.Pending||d.SnapshotOwner!=current.Selected||d.Selected!=current.Selected||d.Role.Skills.Count==0||d.Clock==default||
                       d.Clock>current.Clock||current.Clock-d.Clock>TimeSpan.FromDays(7)||
                       current.Role.Level>0&&d.Role.Level>current.Role.Level||
                       current.Role.Trait>0&&d.Role.Trait>0&&d.Role.Trait!=current.Role.Trait)continue;
                    current.RestoreBuild(d);
                    return;
                }
                catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or RegexMatchTimeoutException){}
            }
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
}
