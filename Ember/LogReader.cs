using System.Text.RegularExpressions;
using System.Globalization;
namespace Ember;

// Read the on-disk text only. Quantities are snapshots of a slot, not incremental payouts.
public sealed class LogReader
{
    public readonly List<Run> Runs=[];
    public readonly Book Prices=new();
    public Dictionary<int,Piece> Gear {get;private set;}=[];
    public StatPanel Stats {get;private set;}=new();
    public StatPanel? PreviousStats {get;private set;}
    public Character Role {get;private set;}=new();
    public int LoginGeneration {get;private set;}
    public bool Offline {get;private set;}
    public bool InTown {get;private set;}
    public string LastMapGuide {get;private set;}="";
    public IEnumerable<Stock> Stock=>slots.Select(x=>new Stock(x.Key.page,x.Key.slot,x.Value.id,x.Value.count));
    Dictionary<int,Piece> snapshotGear=[];
    public int Pickups {get;private set;}
    public int Rewards {get;private set;}
    public bool Busy=>gear!=null||proto!="";
    static string MapName(string name)=>name switch {
        "XZ_YuJinZhiXi200"=>"余烬之息","SD_YuanGuTongDao201"=>"远古通道","SD_ShangGuZhanChang301"=>"上古战场",
        "SD_DuiLongJuQiang211"=>"对龙巨墙","SD_ShouGuSiDi000"=>"龙骨山脊",
        "SD_ShouGuTaiDi000"=>"龙骨平原",_=>name};
    public bool? Logging {get;private set;}
    public int Records {get;private set;}
    public int Incomplete {get;private set;}
    public DateTime Clock {get;private set;}
    public Run? Current=>Runs.LastOrDefault() is {Closed:false} live?live:null;
    public int Revision {get;private set;}
    public int Season {get;private set;}
    readonly Dictionary<(int page,int slot),(int id,int count)> slots=[];
    readonly Dictionary<int,long> nextCost=[];
    string proto="",map="",area="",prevArea="",level="";
    bool joining,typedMap;
    DateTime opened,session;
    int joinLines,blockLines;
    readonly Exchange exchange=new();
    GearReader? gear;
    static Regex Pattern(string pattern)=>new(pattern, RegexOptions.Compiled|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(200));
    static readonly Regex Proto=Pattern(@"ItemChange@\s+ProtoName=(\w+)\s+(start|end)");
    static readonly Regex Slot=Pattern(@"ItemChange@\s+(Update|Add|Delete) Id=(\d+)(?:_[\w-]+)?(?: BagNum=(\d+))?\s+in PageId=(-?\d+)\s+SlotId=(\d+)");
    static readonly Regex Bag=Pattern(@"BagMgr@:\s*(InitBagData|Modfy BagItem|Modify BagItem|RemoveBagItem|AddEquipItem|RemoveEquipItem) PageId\s*=\s*(-?\d+) SlotId\s*=\s*(\d+)(?: ConfigBaseId\s*=\s*(\d+) Num\s*=\s*(\d+))?");
    static readonly Regex Reset=Pattern(@"ItemChange@\s+Reset PageId=(-?\d+)");
    static readonly Regex Join=Pattern(@"\+(areaId|mapId|maptype|checkType)\s+\[([\w.-]{1,100})\]");
    static readonly Regex PathLine=Pattern(@"LevelMgr@:LevelPath,\s*Model\s*=\s*(\S+?)\.umap");
    // The game may already be in a map when a player enables detailed logs.
    // PageStack repeats on menu changes. It describes the current scene, not a new entry.
    static readonly Regex Scene=Pattern(@"PageStack@\s+ScenePath\s*=\s*World'/Game/Art/Maps/(?:[\w-]+/){1,10}([\w-]{1,120})\.\1'");
    static readonly Regex TaskTitle=Pattern(@"TaskMiniMapMgr:UpdateMiniMapGuide:RegisterCirclePos TaskId, CircleId, CombId, Title\s*=\s*\d+\s+\d+\s+[\d_]+\s+([\p{L}\p{N}·，、：！？（） \-]{1,55})\s*$");
    static bool IsTown(string name)=>name.Contains("Hideout",StringComparison.OrdinalIgnoreCase)||name.Contains("MainCity",StringComparison.OrdinalIgnoreCase);
    public static int Number(string s)=>int.TryParse(s,out int i)?i:0;
    public static bool Money(string raw,out decimal amount)=>decimal.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out amount)&&amount>=0&&amount<=100000000;
    public static void Add(Dictionary<int,long> bag,int id,long count)=>bag[id]=bag.GetValueOrDefault(id)+count;
    void Change(int page,int slot,int id,int num,bool init,bool addition)
    {
        if(page is -1 or -6)
        {
            if(page==-1)
            {
                if(num<=0)
                {
                    if(id>0&&Gear.GetValueOrDefault(slot)?.Base!=id)return;
                    if(!Gear.Remove(slot))return;
                }
                else if(id>0)
                {
                    if(Gear.GetValueOrDefault(slot)?.Base==id&&init)return;
                    Prices.EquipmentIds.Add(id);
                    Gear[slot]=snapshotGear.Remove(slot,out var detail)&&detail.Base==id?detail:new(slot,id,0,0,[]);
                }
            }
            else
            {
                if(num<=0)
                {
                    if(id>0&&Role.Skills.GetValueOrDefault(slot)!=id)return;
                    if(!Role.Skills.Remove(slot))return;
                }
                else if(id>0){if(Role.Skills.GetValueOrDefault(slot)==id)return;Role.Skills[slot]=id;}
            }
            Role.Changed();Records++;Revision++;return;
        }
        if(page<0||page>=10000||num<0)return;
        Records++;
        if(page==100&&id>0)Prices.EquipmentIds.Add(id);
        var key=(page,slot);
        bool found=slots.TryGetValue(key,out var old);
        if(num==0)
        {
            if(id>0&&old.id!=id)return;
            id=old.id;
            slots.Remove(key);
        }
        else if(id>0)slots[key]=(id,num);
        if(old.id!=id||old.count!=num)Revision++;
        if(page>=200)return;
        if(init||id==0||proto=="")return;
        if(!found&&!addition){if(proto is "PickItem" or "PickItems" or "Spv3Open" or "Spv4Open" or "OpenRewardBox" or "Push2")Incomplete++;return;}
        int delta=num-(old.id==id?old.count:0);
        if(delta<0&&proto is "Spv3Open" or "Spv4Open")
        {
            Add(nextCost,id,-(long)delta);
            opened=Clock;
            Revision++;
        }
        else if(delta>0&&proto is "PickItem" or "PickItems" or "Push2" or "OpenRewardBox")
        {
            if(Current is {} run)
            {
                bool pickup=proto is "PickItem" or "PickItems";
                if(pickup){Pickups++;run.Pickups++;}else Rewards++;
                Add(run.Gains,id,delta);Revision++;
            }
            else Incomplete++;
        }
    }
    void End()
    {
        LastMapGuide="";
        if(Current is not {} r)return;
        // A menu can stay open for hours with no gameplay. Do not archive a
        // speculative, empty scene as a farm run when the player leaves it.
        if(r.Partial&&r.Gains.Count==0&&r.Costs.Count==0&&r.Deaths==0)Runs.RemoveAt(Runs.Count-1);
        else r.Closed=true;
        Revision++;
    }
    public void Split()
    {
        End();Runs.Clear();nextCost.Clear();prevArea="";Revision++;
    }
    void Zone(string name,bool town,string zone,bool partial=false)
    {
        Records++;Offline=false;InTown=town;Revision++;
        if(town){End();level="";prevArea="";return;}
        if(Current!=null&&zone!=""&&prevArea==zone&&nextCost.Count==0)return;
        End();
        prevArea=zone;
        if(Clock-opened>TimeSpan.FromMinutes(5)){if(nextCost.Count>0)Incomplete++;nextCost.Clear();}
        if(session==default)session=Clock;
        Runs.Add(new(){Map=MapName(name),Session=session,Start=Clock,Last=Clock,Costs=new(nextCost),Partial=partial});
        nextCost.Clear();
    }
    void NewLogin()
    {
        // CN loads the first scene immediately BEFORE the login snapshot.
        bool initial=Current is {} first&&first.Start!=default&&first.Gains.Count==0&&first.Costs.Count==0&&
            first.Map==MapName(level)&&(Clock-first.Start).TotalSeconds is >=0 and <10;
        if(!initial){End();prevArea="";level="";session=Clock;InTown=false;}
        typedMap=false;joining=false;proto="";Offline=false;LoginGeneration++;
        if(Stats.Count>0)PreviousStats=Stats;
        Stats=new();Role=new();snapshotGear.Clear();
        slots.Clear();Gear.Clear();nextCost.Clear();exchange.Clear();
        gear=new();Revision++;
    }

    public void Read(string s)
    {
        if(s.Length>65536||s.Length==0)return;
        if(s[0]=='['&&s.Length>=25&&s[24]==']'&&
           DateTime.TryParseExact(s.AsSpan(1,23),"yyyy.MM.dd-HH.mm.ss:fff",CultureInfo.InvariantCulture,DateTimeStyles.None,out var time))
        {
            if(Clock!=default&&(Clock-time>TimeSpan.FromMinutes(1)||time-Clock>TimeSpan.FromHours(2))){Role.InvalidateTrial();End();session=default;prevArea=level=proto="";}
            Clock=DateTime.SpecifyKind(time,DateTimeKind.Utc);

            if(Current is {} r&&time>r.Last)r.Last=time;
        }
        if(s.Contains("::RequestExit(")||s.Contains("exit requested",StringComparison.OrdinalIgnoreCase)||s.StartsWith("Log file closed")||s.Contains("NetGame LogoutDone"))
        {Role.InvalidateTrial();End();session=default;Offline=true;InTown=false;prevArea=level=proto="";typedMap=joining=false;gear=null;Revision++;return;}
        // On CN clients the startup logger closes before the gameplay logger starts
        // writing to the same file. A later switch supersedes that close marker.
        if(s.Contains("Log@ SetAllLogsOn! USE_GAME_LOG = true"))
        {
            Logging=true;Offline=false;Revision++;return;
        }
        if(s.Contains("Log@ SetAllLogsOff! USE_GAME_LOG = false"))
        {
            if(Current is {} interrupted){interrupted.Partial=true;End();}
            Role.InvalidateTrial();Logging=false;Offline=false;InTown=false;typedMap=joining=false;gear=null;
            session=default;prevArea=level=proto="";nextCost.Clear();slots.Clear();exchange.Clear();
            Revision++;return;
        }
        if(s.Contains("----GetPlayerData----")&&s.Contains("RecvMessage")){NewLogin();return;}
        if(LoginGeneration==0&&Role.Trait==0&&s.TrimEnd().EndsWith("Loading@ PreLoadHeroId = 5001",StringComparison.Ordinal))
        {
            // The CN loading screen uses the purchase/trait ID, not the base HeroId.
            Role.Trait=5001;Role.Changed();Revision++;return;
        }
        if(gear!=null)
        {
            if(s.Contains("RecvMessage End")||++gear.Lines>160000)
            {
                Gear=gear.Finish();Role=gear.Role;
                foreach(var piece in Gear.Values)Prices.EquipmentIds.Add(piece.Base);
                foreach(var st in gear.Stock)Change(st.Page,st.Slot,st.Id,(int)st.Quantity,true,false);
                if(gear.Season!=0&&Season!=gear.Season)
                {
                    if(Season!=0)Split();
                    Season=gear.Season;Prices.UseSeason(Season);
                }
                gear=null;Records++;Revision++;return;
            }
            if(!s.Contains("ItemChange@")&&!s.Contains("JoinFightSuccess")){gear.Feed(s);return;}
            gear=null;
        }
        if(Role.Feed(s,Clock)){Records++;Revision++;if(Role.Last!=null)Prices.EquipmentIds.Add(Role.Last.Id);}
        if(exchange.Feed(s,Clock,Prices)){Records++;Revision++;}
        if(Current!=null&&s.Contains("TaskMiniMapMgr:")&&TaskTitle.Match(s) is {Success:true} guide)
        {
            string title=guide.Groups[1].Value.Trim();
            if(title!=LastMapGuide){LastMapGuide=title;Revision++;}
            return;
        }
        if(s.Contains("_JoinFightSuccess"))
        {
            joining=true;joinLines=0;area=map="";return;
        }
        if(joining)
        {
            if(++joinLines>180)joining=false;
            else if(Join.Match(s) is {Success:true} part)
            {
                string v=part.Groups[2].Value;
                switch(part.Groups[1].Value)
                {
                    case "areaId":area=v;break;
                    case "mapId":
                        map=v;
                        // Keep the stable level key for deduplication. A nearby join message
                        // provides a shorter label for a scene not yet in the name table.
                        if(Current is {MapId:0} run&&run.Map==level&&Number(v) is >0 and <100000000&&
                           (Clock-run.Start).TotalSeconds is >=0 and <15)
                        {run.MapId=Number(v);Revision++;}
                        break;
                    case "checkType" when v!="MainCity":break;
                    default:
                        joining=false;typedMap=true;
                        bool hub=v=="MainCity"||area.Contains("hideout",StringComparison.OrdinalIgnoreCase);
                        Zone("地图 "+(map==""?v:map),hub,area);
                        break;
                }
                return;
            }
        }
        if(!typedMap&&s.Contains("LevelMgr@:LevelPath")&&PathLine.Match(s) is {Success:true} path)
        {
            string name=Path.GetFileName(path.Groups[1].Value);
            if(name!=level||nextCost.Count>0)
                Zone(name,IsTown(name),name);
            level=name;
        }
        if(!Offline&&Logging!=false&&!typedMap&&!joining&&!InTown&&Current==null&&level==""&&Clock!=default&&
           s.Contains("PageStack@")&&Scene.Match(s) is {Success:true} scene)
        {
            string name=scene.Groups[1].Value;
            if(name is "InitScene" or "LoginScene")return;
            Zone(name,IsTown(name),name,partial:true);
            level=name;
            return;
        }
        if(s.Contains("ItemChange@"))
        {
            if(Proto.Match(s) is {Success:true} p)
            {
                string name=p.Groups[1].Value;
                // PutOn can be followed by a second "start" without an end marker.
                // Only track bounded operations that actually change the farm ledger.
                proto=p.Groups[2].Value=="start"&&name is "PickItem" or "PickItems" or "Push2" or "OpenRewardBox" or "Spv3Open" or "Spv4Open"?name:"";
                blockLines=0;return;
            }
            if(Reset.Match(s) is {Success:true} reset)
            {
                int page=Number(reset.Groups[1].Value);
                if(page==-1){snapshotGear=Gear;Gear=[];Role.Changed();}
                if(page==-6){Role.Skills.Clear();Role.Changed();}
                Revision++;
                foreach(var k in slots.Keys.Where(k=>k.page==page).ToList())slots.Remove(k);
                proto="";return;
            }
            if(Slot.Match(s) is {Success:true} m)
            {
                var v=m.Groups;
                Change(Number(v[4].Value),Number(v[5].Value),Number(v[2].Value),v[1].Value=="Delete"?0:v[3].Success?Number(v[3].Value):1,false,v[1].Value=="Add");
            }
        }
        else if(s.Contains("BagMgr@:")&&Bag.Match(s) is {Success:true} b)
        {
            var v=b.Groups;
            if(v[4].Success||v[1].Value is "RemoveBagItem" or "RemoveEquipItem")
                Change(Number(v[2].Value),Number(v[3].Value),Number(v[4].Value),v[1].Value.StartsWith("Remove")?0:Number(v[5].Value),v[1].Value is "InitBagData" or "AddEquipItem",true);
        }
        if(proto!=""&&++blockLines>5000){proto="";Incomplete++;}
        if(s.Contains("GetDeathDesc")&&s.Contains("KilledSkill:")&&Current is {} live){live.Deaths++;Revision++;}
        if(s.Contains("RoleAttrMgr@")&&Stats.Push(s,Clock)){Records++;Revision++;}
    }
}
