using System.Text.RegularExpressions;
namespace Ember;

// A single UpdateAddPanel emits optional flags, then TWO SkillSlotList lines.
// In the CN client the first count drops after each skill upgrade. The second
// list can be empty in the very same frame. A read can end between these lines.
public sealed class PointAlerts
{
    public bool Known {get;private set;}
    public bool Talent {get;private set;}
    public bool Bonus {get;private set;}
    public bool Slot {get;private set;}
    public bool Contract {get;private set;}
    public int Skills {get;private set;}
    public bool Any=>Talent||Bonus||Slot||Skills>0;
    public string TalentLabel=>Talent?(Bonus?"有天赋点 · 有额外天赋":"有天赋点可分配"):Bonus?"有额外天赋可选":"";
    public string SkillLabel=>Skills>0?$"{Skills} 个技能可升级":Slot?"有技能槽可调整":"";
    public string Summary=>string.Join("   ·   ",new[]{TalentLabel,SkillLabel}.Where(x=>x.Length>0));
    internal PointAlerts Snapshot()=>(PointAlerts)MemberwiseClone();

    int lists,firstCount;
    bool talent,bonus,slot,contract,collecting;
    DateTime stamp;
    int frame=-1;
    static readonly Regex Line=new(@"HomePointItem@\s*UpdateAddPanel\s+(.+?)\s*$",RegexOptions.NonBacktracking);
    public bool Feed(string s,DateTime at)
    {
        if(!s.Contains("HomePointItem@")||s.Length>1024||Line.Match(s) is not {Success:true} match)return false;
        string part=match.Groups[1].Value;
        int index=s.Length>29&&s[25]=='['&&s[29]==']'&&int.TryParse(s.AsSpan(26,3),out int n)?n:-1;
        bool isList=part.StartsWith("SkillSlotList == ",StringComparison.Ordinal);
        if(!collecting||at<stamp||at-stamp>TimeSpan.FromMilliseconds(100)||frame!=index||lists>=2||!isList&&lists>0)
        {
            talent=bonus=slot=contract=false;lists=0;collecting=true;
        }
        frame=index;stamp=at;
        var old=(Known,Talent,Bonus,Slot,Skills,Contract);
        switch(part)
        {
            case "PlayerData:GetTalentPoint() ~= 0":Talent=talent=true;break;
            case "PlayerData:GetContractPoint() ~= 0":Contract=contract=true;break;
            case "TalentMgr:CheckExsitBounsTalent() == true":Bonus=bonus=true;break;
            case "UpdateSlotPoint":Slot=slot=true;break;
            case "SumPointNum == 0 Hide RootView":
                Clear();Known=true;break;
            default:
                if(!isList||!int.TryParse(part.AsSpan("SkillSlotList == ".Length),out var count)||count is <0 or >100)return false;
                if(++lists==1)
                {
                    // A poll may see just the first line. Keep an outstanding
                    // reminder until a complete panel confirms it has cleared.
                    firstCount=count;
                    if(count>0)Skills=count;
                }
                else
                {
                    Known=true;Talent=talent;Bonus=bonus;Slot=slot;Contract=contract;Skills=firstCount;
                    collecting=false;
                }
                break;
        }
        return old!=(Known,Talent,Bonus,Slot,Skills,Contract);
    }
    public void Clear()
    {
        Known=Talent=Bonus=Slot=Contract=talent=bonus=slot=contract=collecting=false;
        Skills=lists=firstCount=0;frame=-1;stamp=default;
    }
}
