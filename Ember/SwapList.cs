using System.Text.RegularExpressions;
namespace Ember;

// Wear is the destination equipment position, never the backpack cell.
// A comparison without a unique match remains a preview, not a bag position.
public sealed record Swap(Trial Trial,int? Cell,int Wear,bool Recheck=false)
{
    public string Place=>Cell is int n?"背包 #"+n:"预览";
    public string Part=>Wear>0?GearNames.Slot(Wear):GearNames.Data.GetValueOrDefault(Trial.Id).Type??"装备";
    public string Change
    {
        get
        {
            var t=Trial;
            string Percent(decimal gain,decimal basis)
            {
                if(basis<.00000001m)return "+"+Report.Num(gain);
                decimal p=gain/basis*100;
                return p<.01m?"<0.01%":"+"+Report.Num(p)+"%";
            }
            return string.Join("  ",new[]{t.Offense>0?"DPS "+Percent(t.Offense,t.Attack):"",
                t.Survival>0?"防 "+Percent(t.Survival,t.Defense):""}.Where(x=>x!=""));
        }
    }
}

public sealed class SwapList
{
    readonly Dictionary<int,(int Id,string Instance)> bag=[];
    readonly List<Swap> items=[];
    // The game reports moves as separate deletes and adds. Permit a short,
    // exact instance match without displaying or exporting instance tokens.
    readonly Dictionary<string,(Swap Item,DateTime Removed)> moves=[];
    (int Id,int Slot,DateTime At)? added;
    (int Id,int Gold,int Wear,DateTime At)? wear;
    static readonly Regex SlotLine=new(@"AttributeMgr:SetPlayerEquipment\(BaseId=(\d{1,9}),\s*GoldId=(\d{1,9}),\s*(\d{1,3})\)",RegexOptions.NonBacktracking);
    public IReadOnlyList<Swap> Items=>items;
    public int Revision {get;private set;}
    public void Clear()
    {
        bag.Clear();moves.Clear();items.Clear();added=null;wear=null;Revision++;
    }
    public void Invalidate()
    {
        for(int i=0;i<items.Count;i++)
            if(!items[i].Recheck){items[i]=items[i] with {Recheck=true};Revision++;}
        moves.Clear();wear=null;added=null;
    }
    public void Observe(string line,DateTime at)
    {
        if(line.Contains("Hover _UpdateEquipDetail"))added=null;
        if(!line.Contains("AttributeMgr:SetPlayerEquipment("))return;
        if(SlotLine.Match(line) is {Success:true} match)
        {
            var g=match.Groups;
            wear=(LogReader.Number(g[1].Value),LogReader.Number(g[2].Value),LogReader.Number(g[3].Value),at);
        }
        // A SetPlayerEquipment(nil,nil,nil) between the non-nil call and
        // the DPS/DEF pair is normal. Keep the destination until that pair.
    }
    public void Equip(int id,string instance)
    {
        if(id<=0)return;
        if(instance!="")
        {
            moves.Remove(instance);
            foreach(int slot in bag.Where(x=>x.Value.Instance==instance&&x.Value.Id==id).Select(x=>x.Key).ToArray())
                Remove(slot,false,default);
        }
        else
        {
            var matches=bag.Where(x=>x.Value.Id==id).Select(x=>x.Key).Take(2).ToArray();
            if(matches.Length==1)Remove(matches[0],false,default);
        }
        if(items.RemoveAll(x=>x.Cell==null&&x.Trial.Id==id)>0)Revision++;
    }
    void Remove(int slot,bool allowMove,DateTime at)
    {
        if(!bag.Remove(slot,out var old))return;
        if(added?.Slot==slot)added=null;
        if(allowMove&&old.Instance!=""&&items.Find(x=>x.Cell==slot) is {} saved)
        {
            if(moves.Count>=128)moves.Clear();
            moves[old.Instance]=(saved,at);
        }
        if(items.RemoveAll(x=>x.Cell==slot||x.Cell==null&&x.Trial.Id==old.Id)>0)Revision++;
    }
    public bool AcceptRemoval(int slot,int id,string instance)=>!bag.TryGetValue(slot,out var entry)||
        (id==0||entry.Id==id)&&(instance==""||entry.Instance==""||entry.Instance==instance);
    public void BagChange(int slot,int id,int count,bool init,bool addition,string instance,DateTime at)
    {
        if(slot is <0 or >8191)return;
        if(count==0){Remove(slot,true,at);return;}
        if(id<=0)return;
        if(bag.TryGetValue(slot,out var prior))
        {
            if(prior.Id==id&&(instance==""&&!addition||instance!=""&&instance==prior.Instance))
                return; // paired ItemChange@ and BagMgr@:Modfy refer to the same change
            Remove(slot,true,at);
        }
        if(instance!="")
        {
            int from=bag.FirstOrDefault(p=>p.Value.Instance==instance&&p.Value.Id==id, new(-1,default)).Key;
            if(from>=0)Remove(from,true,at);
            if(moves.Remove(instance,out var move)&&move.Item.Trial.Id==id&&(at-move.Removed).TotalSeconds is >=0 and <=2)
            {
                items.Add(move.Item with {Cell=slot});Revision++;
            }
        }
        bag[slot]=(id,instance);
        if(!init)added=(id,slot,at);
    }
    public void Compare(Trial trial)
    {
        int dest=wear is {} target&&target.Id==trial.Id&&target.Gold==trial.Gold&&
            (trial.At-target.At).TotalSeconds is >=0 and <=2?target.Wear:0;
        wear=null;
        for(int i=0;i<items.Count;i++)
        {
            var earlier=items[i];
            if(!earlier.Recheck&&(earlier.Trial.Attack!=trial.Attack||earlier.Trial.Defense!=trial.Defense))
            {
                items[i]=earlier with {Recheck=true};Revision++;
            }
        }
        int? slot=null;
        if(added is {} pickup&&pickup.Id==trial.Id&&(trial.At-pickup.At).TotalMilliseconds is >=0 and <=200)
            slot=pickup.Slot;
        added=null;
        if(slot==null)
        {
            var matches=bag.Where(x=>x.Value.Id==trial.Id).Select(x=>x.Key).Take(2).ToArray();
            if(matches.Length==1)slot=matches[0];
            else if(items.Find(x=>x.Trial.Signature==trial.Signature) is {Cell:not null} exact)
                slot=exact.Cell;
        }
        // A preview without a bag cell has no instance identity. A new result
        // for its base/unique and position supersedes the old preview only.
        if(items.RemoveAll(x=>slot!=null&&x.Cell==slot||x.Cell==null&&x.Trial.Id==trial.Id&&x.Trial.Gold==trial.Gold&&
            (dest==0||x.Wear==0||x.Wear==dest))>0)Revision++;
        if(!trial.Upgrade)return;
        items.Insert(0,new(trial,slot,dest));Revision++;
        if(items.Count(x=>x.Cell==null)>40)items.RemoveAt(items.FindLastIndex(x=>x.Cell==null));
    }
}
