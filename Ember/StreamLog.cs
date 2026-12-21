using System.Text;
namespace Ember;

public sealed class StreamLog(string file)
{
    public string PathName=>file;
    public LogReader Data {get;private set;}=new();
    public long Offset {get;private set;}
    public int Resets {get;private set;}
    public DateTime LastWrite {get;private set;}
    public bool Pending {get;private set;}
    byte[] signature=[];
    DateTime creation;
    readonly MemoryStream partial=new();
    bool oversized;
    ulong recoveryAttempt;
    public bool Poll(int budget=1<<20)
    {
        using var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.SequentialScan);
        var born=File.GetCreationTimeUtc(file);
        var limit=f.Length;
        var stamp=File.GetLastWriteTimeUtc(file);
        bool reset=Offset>limit||Offset>0&&creation!=born;
        if(!reset&&Offset>0)
        {
            f.Position=Offset-signature.Length;
            Span<byte> previous=stackalloc byte[128];
            int n=f.Read(previous[..signature.Length]);
            reset=!signature.AsSpan().SequenceEqual(previous[..n]);
        }
        if(reset)
        {
            Offset=0;partial.SetLength(0);oversized=false;Resets++;
            Data=new();recoveryAttempt=0;
        }
        creation=born;LastWrite=stamp;
        long until=Math.Min(limit,Offset+budget);
        Pending=limit>until;
        if(Offset==until)return reset;
        f.Position=Offset;
        byte[] bytes=new byte[65536];
        while(Offset<until)
        {
            int n=f.Read(bytes,0,(int)Math.Min(bytes.Length,until-Offset));
            if(n==0)break;
            int pos=0;
            while(pos<n)
            {
                int stop=Array.IndexOf(bytes,(byte)10,pos,n-pos);
                int count=(stop<0?n:stop)-pos;
                if(partial.Length+count>65536)oversized=true;
                if(!oversized)
                {
                    if(partial.Length==0&&stop>=0)Data.Read(Encoding.UTF8.GetString(bytes,pos,count).TrimEnd('\r').TrimStart('\ufeff'));
                    else
                    {
                        partial.Write(bytes,pos,count);
                        if(stop>=0)Data.Read(Encoding.UTF8.GetString(partial.GetBuffer(),0,(int)partial.Length).TrimEnd('\r').TrimStart('\ufeff'));
                    }
                }
                if(stop<0)break;
                partial.SetLength(0);oversized=false;pos=stop+1;
            }
            Offset+=n;
        }
        int size=(int)Math.Min(128,Offset);
        signature=new byte[size];f.Position=Offset-size;f.ReadExactly(signature);
        if(!Pending&&Data.Selected!=0&&Data.Selected!=recoveryAttempt&&Data.Logging==true&&!Data.Offline)
        {
            recoveryAttempt=Data.Selected;
            BuildRecovery.TryRead(file,Data);
        }
        return true;
    }

    public static string? Find(string? root=null)
    {
        IEnumerable<string> Roots()
        {
            if(!string.IsNullOrWhiteSpace(root)){yield return root;yield break;}
            foreach(string name in new[]{"UE_game","TorchLight","torchlight_infinite"})
                yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),name);
            foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed))
            foreach(var folder in new[]{"TapTap\\PC Games","TapTapPC\\PC Games","Program Files\\TapTap\\PC Games","PC Games","","Games","TapTap","TapTap\\games","TapTapGames","TapTapPC\\games","Program Files\\TapTap","Steam\\steamapps\\common","Program Files (x86)\\Steam\\steamapps\\common","XD","心动游戏"})
            {
                var dir=Path.Combine(drive.Name,folder);
                foreach(string name in new[]{"Torchlight Infinite","TorchlightInfinite","Torchlight","火炬之光无限","火炬之光：无限","172664"})
                    yield return Path.Combine(dir,name);
            }
        }
        var candidates=new List<string>();
        foreach(string dir in Roots())
        {
            if(!Directory.Exists(dir))continue;
            foreach(string rel in new[]{"","UE_game","UE_game\\TorchLight","TorchLight","Saved\\Logs","UE_game\\Saved\\Logs","TorchLight\\Saved\\Logs","UE_game\\TorchLight\\Saved\\Logs"})
            {
                var p=Path.Combine(dir,rel,"UE_game.log");
                if(File.Exists(p))candidates.Add(p);
            }
            if(root!=null&&candidates.Count==0)
                candidates.AddRange(Directory.EnumerateFiles(dir,"UE_game.log",new EnumerationOptions {RecurseSubdirectories=true,MaxRecursionDepth=7,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint}).Take(25));
        }
        return candidates.MaxBy(File.GetLastWriteTimeUtc);
    }
}

public static class Preview
{
    public static LogReader Build()
    {
        var l=new LogReader();
        l.Role.Hero=900;l.Role.Trait=5001;l.Role.Level=42;
        l.Role.Skills[1]=7065;l.Role.Skills[2]=7169;l.Role.Skills[3]=7074;l.Role.Skills[101]=7401;l.Role.Skills[102]=7412;
        foreach(int id in l.Role.Skills.Values)l.Role.SkillLevels[id]=12;
        l.Role.Careers[1]=3;l.Role.Talents[30010300]=3;l.Role.Talents[30020300]=3;
        l.Role.Talents[30020400]=2;l.Role.Talents[30030100]=3;
        l.Role.BoardNodes.UnionWith(TalentNode.All.Values.Where(n=>n.Board==-202).Select(n=>n.Id));
        foreach(var (slot,id) in new[]{(1,3800),(3,2000),(4,3201),(9,3501),(10,4101)})
            l.Gear[slot]=new(slot,id,30+slot,0,[]);
        var at=DateTime.UtcNow;
        l.Role.Points.Feed("HomePointItem@ UpdateAddPanel PlayerData:GetTalentPoint() ~= 0",at);
        l.Role.Points.Feed("HomePointItem@ UpdateAddPanel SkillSlotList == 2",at);
        l.Role.Points.Feed("HomePointItem@ UpdateAddPanel SkillSlotList == 0",at);
        l.Role.Swaps.BagChange(7,3501,1,false,true,"demo-a",at);
        l.Role.Inspect(new(3501,0,406300,406300,1460,1520,at));
        l.Role.Swaps.BagChange(12,3101,1,false,true,"demo-b",at);
        l.Role.Inspect(new(3101,0,406300,421650,1460,1499,at));
        l.Prices.Demo=true;
        foreach(var (id,price) in new (int,decimal)[]{(6007,.18m),(8310,1.6m),(410102,.75m),(400015,1.5m),(10250,1m)})
            l.Prices.Observe(id,new(price,4,DateTime.UtcNow,"示例报价"));
        string[] names=["沸涌炎海","冰封寒渊","幽夜暗域"];
        int[] drops=[5,7,4,13,5,10,3,7,14,9,6,11];
        var t=DateTime.Today.AddHours(20);
        for(int i=0;i<drops.Length;i++)
        {
            int m=i%3;
            var run=new Run {Map=names[m],Start=t,Last=t.AddSeconds(110+m*25+i*2),Closed=true,
                Pickups=4,Session=DateTime.Today,Gains=new(){[Book.Flame]=drops[i],[6007]=6+i%4,[8310]=i%3+1,[410102]=1+i%2},
                Costs=new(){[400015]=1,[10250]=2},Deaths=i==8?1:0};
            run.Hero=l.Role.Hero;run.Trait=l.Role.Trait;run.MainSkill=7065;
            if(i==8)run.Falls.Add(new(t.AddSeconds(102),t.AddSeconds(57),1290,320,30200,45));
            l.Runs.Add(run);t=run.Last.AddSeconds(12);
        }
        l.Stats.Set(10100,"每秒攻击伤害",406300);
        l.Stats.Set(30200,"冰冷抗性",45);
        l.Stats.Set(30300,"闪电抗性",71);
        return l;
    }
}
