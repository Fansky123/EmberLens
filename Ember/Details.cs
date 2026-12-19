using System.Globalization;
using System.Text.RegularExpressions;

namespace Ember;

// Link a player's own unfiltered look-up with its reply. Keep no account data or raw messages.
sealed class Exchange
{
    static readonly Regex Start=new(@"Socket (Send|Recv)Message STT----XchgSearchPrice----SynId\s*=\s*(\d+)");
    static readonly Regex Lookup=new(@"\+refer \[([^\]]+)\]");
    static readonly Regex Currency=new(@"\+currency \[(\d+)\]");
    static readonly Regex Quotes=new(@"\+(?:unitPrices\+)?\d+ \[([\d.eE+-]+)\]\s*$");
    readonly Dictionary<string,int> requested=[];
    readonly List<decimal> values=[];
    string key="";
    bool sending,ignore,inList;
    int id,lines;
    public void Clear(){key="";requested.Clear();}
    public bool Feed(string s,DateTime now,Book book)
    {
        if(s.Contains("Socket ")&&s.Contains(" STT----"))
        {
            key="";
            if(Start.Match(s) is {Success:true} match)
            {
                key=match.Groups[2].Value;
                sending=match.Groups[1].Value=="Send";
                values.Clear();id=lines=0;ignore=inList=false;
                if(sending)requested.Remove(key);
            }
        }
        if(key=="")return false;
        if(++lines>4096){key="";return false;}
        if(s.Contains("Message End----"))
        {
            if(!s.Contains(sending?"SendMessage End----":"RecvMessage End----")){key="";return false;}
            string syn=key;key="";
            if(sending)
            {
                if(!ignore&&id>0)
                {
                    if(requested.Count>300)requested.Clear();
                    requested[syn]=id;
                }
            }
            else if(requested.Remove(syn,out int item)&&!ignore&&values.Count>0&&item!=Book.Flame)
            {
                values.Sort();
                int half=values.Count/2;
                return book.Observe(item,new((values[half]+values[(values.Count-1)/2])/2,values.Count,now));
            }
            return false;
        }
        if(sending&&Lookup.Match(s) is {Success:true} a)
        {
            int value=LogReader.Number(a.Groups[1].Value);
            if(value<=0||(id!=0&&value!=id))ignore=true;
            id=value;
        }
        if(!sending)
        {
            if(Currency.Match(s) is {Success:true} c&&LogReader.Number(c.Groups[1].Value)!=Book.Flame)ignore=true;
            if(s.Contains("+unitPrices+"))inList=true;
            if(inList&&Quotes.Match(s) is {Success:true} v&&LogReader.Money(v.Groups[1].Value,out decimal p)&&p>0)values.Add(p);
            else inList=false;
        }
        return false;
    }
}

// Decode indentation in the login snapshot, retaining numeric equipment fields only.
sealed class GearReader
{
    class Draft
    {
        public int Page=999,Slot=-1,Base,Level,Unique,Quantity;
        public Dictionary<string,string> Mods=[];
    }
    public int Lines,Season;
    public ulong Owner;
    public readonly Character Role=new();
    readonly Dictionary<string,(int id,int level)> nodes=[];
    readonly Dictionary<string,(int slot,int id)> layout=[];
    public IEnumerable<Stock> Stock=>gear.Values.Where(g=>g.Page is >=0 and <10000&&g.Slot>=0&&g.Base>0&&g.Quantity>0)
        .Select(g=>new Stock(g.Page,g.Slot,g.Base,g.Quantity));
    readonly SortedDictionary<int,string> indent=[];
    readonly Dictionary<string,Draft> gear=[];
    static readonly Regex Branch=new(@"^([\s|]*)((?:\+\w+)+)(?:\s+\[([\w.,-]+)\])?\s*$", RegexOptions.NonBacktracking);
    public void Feed(string s)
    {
        if(s.Length>2048||!s.Contains('+'))return;
        var match=Branch.Match(s);
        if(!match.Success)return;
        int col=match.Groups[1].Length;
        foreach(int x in indent.Keys.Where(k=>k>=col).ToArray())indent.Remove(x);
        foreach(var tag in match.Groups[2].Value[1..].Split('+'))
        {
            indent[col]=tag;col+=tag.Length+1;
        }
        var path=indent.Values.ToArray();
        string raw=match.Groups[3].Value;
        if(raw==""||path.Length==0)return;
        int n=LogReader.Number(raw);
        if(path[^1]=="SeasonId"&&(path.Length==1||path[0].Equals("player",StringComparison.OrdinalIgnoreCase))){Season=n;return;}
        if(path[0].Equals("player",StringComparison.OrdinalIgnoreCase)||path.Length==1)
        {
            if(path[^1]=="PlayerId")ulong.TryParse(raw,out Owner);
            if(path[^1]=="HeroId")Role.Hero=n;
            if(path[^1]=="HeroPurchaseId")Role.Trait=n;
            if(path[^1]=="Level"&&n is >0 and <=200)Role.Level=n;
            if(path.Length>=3&&path[^2]=="GeniusCareerId"&&n>0)Role.Careers[LogReader.Number(path[^1])]=n;
        }
        if(path.Length>=4&&path[0] is "geniusInfos" or "skills")
        {
            bool skill=path[0]=="skills";
            if(!skill&&path[^1]=="geniusCareerId"&&n>0&&int.TryParse(path[^2],out int index))
                Role.Careers[index]=n;
            string key=string.Join(".",path[..^1]);
            var node=nodes.GetValueOrDefault(key);
            if(path[^1] is "Id" or "GeniusId" or "geniusId" or "BaseId" or "id")node.id=LogReader.Number(raw.Split('_')[0]);
            else if(path[^1] is "Level" or "Lv" or "level"||(!skill&&path[^1]=="point"))node.level=n;
            else return;
            if(nodes.Count>=4096&&!nodes.ContainsKey(key))return;
            nodes[key]=node;
            // The CN login snapshot includes every node. Unallocated entries omit +point.
            if(!skill&&node.id>0&&path.Contains("geniusList"))Role.BoardNodes.Add(node.id);
            if(node.id>0&&node.level is >0 and <=200)
                (skill?Role.SkillLevels:Role.Talents)[node.id]=node.level;
        }
        if(path.Length>=4&&path[0]=="skillLayout"&&path[1]=="slots")
        {
            var link=layout.GetValueOrDefault(path[2]);
            if(path[^1]=="key")link.slot=n;
            if(path[^1]=="skillId")link.id=LogReader.Number(raw.Split('_')[0]);
            if(layout.Count<512)layout[path[2]]=link;
            if(link.slot>0&&link.id>0)Role.Skills[link.slot]=link.id;
        }
        int pos=Array.IndexOf(path,"Item");
        if(pos==-1&&path[^1] is "PageId" or "Index")pos=path.Length-1;
        if(pos<1||!int.TryParse(path[pos-1],out _))return;
        string row=string.Join(".",path[..pos]);
        if(!gear.TryGetValue(row,out var d))
        {
            if(gear.Count>8000)return;
            gear[row]=d=new();
        }
        if(path[pos]=="Index")d.Slot=n;
        else if(path[pos]=="PageId")d.Page=n;
        else if(path.Length==pos+2)
        {
            if(path[^1]=="Id")d.Base=LogReader.Number(raw.Split('_')[0]);
            if(path[^1]=="Level")d.Level=n;
            if(path[^1]=="Num")d.Quantity=n;
            if(path[^1]=="BaseId")d.Base=n;
            if(path[^1]=="UniqueItmId")d.Unique=n;
        }
        else if(path.Length>=pos+4&&path[pos+1] is "Prefix" or "Suffix" or "BaseAttrAffix" or "FixedBaseAffix" or "ChipAffix" or "EnchantAffixs" or "extAffix" or "BaseAffix")
        {
            if((path[^1]=="Id"||path[^2]=="DynArgs")&&decimal.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out _))
                d.Mods[string.Join(".",path[(pos+1)..])]=raw;
        }
    }
    public Dictionary<int,Piece> Finish()=>gear.Values.Where(g=>g.Page==-1&&g.Slot>=0&&g.Base>0).GroupBy(g=>g.Slot)
        .Select(g=>g.Last()).ToDictionary(g=>g.Slot,g=>new Piece(g.Slot,g.Base,g.Level,g.Unique,g.Mods));
}
