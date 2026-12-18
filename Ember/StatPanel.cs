using System.Globalization;
using System.Text.RegularExpressions;

namespace Ember;
public record Stat(int Id,string Name,decimal First,decimal? Second,DateTime When)
{
    public string Value
    {
        get
        {
            string number=Report.Num(First);
            if(Second is decimal upper&&Name.Contains("伤害")&&upper!=First&&upper>=First&&Id is >=10200 and <=12300)
                return number+"–"+Report.Num(upper);
            if(Name.EndsWith("抗性")||Name.EndsWith("暴击率")||Name.EndsWith("暴击伤害")||Name.EndsWith("格挡率"))return number+"%";
            return number;
        }
    }
}

public sealed class StatPanel
{
    static readonly Regex Key=new(@"RoleAttrMgr@Attri\.Id\s+(.{1,65}?)\s+(\d+)\s*$",RegexOptions.NonBacktracking);
    static readonly Regex Values=new(@"RoleAttrMgr@\[1\]\s*=\s*([\d.eE+-]+)(?:,\s*\[2\]\s*=\s*([\d.eE+-]+))?");
    static readonly int[] Priority=[10103,10100,40900,40910,40920,30100,30200,30300,30400,21000,21212,21400,11800,12100,12200,41100,41200,20506,10200];
    readonly Dictionary<int,Stat> entries=[];
    int pending;
    string label="";
    public int Count=>entries.Count;
    public DateTime Last {get;private set;}
    public void Clear(){pending=0;entries.Clear();Last=default;}
    public Stat? Get(int id)=>entries.GetValueOrDefault(id);
    public string Display(int id)=>Get(id)?.Value??"—";
    public IEnumerable<Stat> Ordered=>Priority.Where(entries.ContainsKey).Select(i=>entries[i])
        .Concat(entries.Values.Where(s=>!Priority.Contains(s.Id)).OrderByDescending(s=>s.First!=0).ThenBy(s=>s.Id));
    public Dictionary<string,string> Summary()=>Ordered.Where(v=>Priority.Contains(v.Id)||v.First!=0).Take(60)
        .ToDictionary(v=>$"{v.Name} #{v.Id}",v=>v.Value);
    public void Set(int id,string name,decimal n,decimal? other=null,DateTime time=default)
    {
        entries[id]=new(id,name,n,other,time);
        Last=time;
    }
    public bool Push(string s,DateTime time)
    {
        if(Key.Match(s) is {Success:true} k)
        {
            label=k.Groups[1].Value.Trim();
            pending=LogReader.Number(k.Groups[2].Value);
            return false;
        }
        int id=pending;pending=0;
        if(id<=0||entries.Count>=1200&&!entries.ContainsKey(id))return false;
        var v=Values.Match(s);
        if(!v.Success||!decimal.TryParse(v.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var first))return false;
        decimal? second=decimal.TryParse(v.Groups[2].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var alt)?alt:null;
        Set(id,label,first,second,time);
        return true;
    }
}
