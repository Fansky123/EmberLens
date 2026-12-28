using Ember;
using System.Text;
using System.Net;
using System.Text.Json;
if(args is ["--overlay-target"]){OverlayChecks.RunTarget();return;}
if(args is ["--verify-update",var location]){await UpdateChecks.VerifyPublished(location);return;}
if(args is ["--preview-log",var source,var destination])
{
    var input=new StreamLog(source);
    do{input.Poll();}while(input.Pending);
    var render=new Thread(()=>{
        var app=new System.Windows.Application();
        Directory.CreateDirectory(destination);
        new MainWindow(true).RenderPreview(destination,input);
        app.Shutdown();
    });
    render.SetApartmentState(ApartmentState.STA);render.Start();render.Join();return;
}
if(args is ["--wallet",var url,var tier]){await Coverage.Wallet(url,tier);return;}
if(args is ["--shared-wallet",var sharedUrl,var sharedTier]){await Coverage.Wallet(sharedUrl,sharedTier,true);return;}
int total=0;
void Check(bool ok,string title)
{
    if(!ok)throw new Exception(title);
    Console.WriteLine("PASS "+ title);total++;
}

LaunchChecks.Run(Check);
ExpeditionChecks.Run(Check);
var data=new LogReader();
data.Prices.Advance(new DateTime(2026,12,18,13,2,0,DateTimeKind.Utc));
void Log(params string[] msgs){foreach(var s in msgs)data.Read(s);}
void Start(string id="100"){Log("SwitchBattleAreaUtil:_JoinFightSuccess()", "+areaId ["+id+"_unique]", "+mapId ["+id+"]", "+maptype [S4Map]");}
void Stamp(int minutes)=>Log($"[2026.12.18-13.{minutes:00}.00:000][ 17]TLGame: Display: [Game]");
Stamp(0);
Log("ItemChange@ Reset PageId=102","ItemChange@ Add Id=100300 BagNum=500 in PageId=102 SlotId=1","ItemChange@ Add Id=222 BagNum=6 in PageId=103 SlotId=1",
    "ItemChange@ ProtoName=Spv3Open start","ItemChange@ Update Id=222 BagNum=5 in PageId=103 SlotId=1","ItemChange@ ProtoName=Spv3Open end");
Start();
Log("ItemChange@ ProtoName=PickItems start","ItemChange@ Update Id=100300 BagNum=543 in PageId=102 SlotId=1",
    "BagMgr@:Modfy BagItem PageId = 102 SlotId = 1 ConfigBaseId = 100300 Num = 543",
    "ItemChange@ Add Id=191 BagNum=9 in PageId=102 SlotId=3",
    "ItemChange@ ProtoName=PickItems end","ItemChange@ ProtoName=ResetItemsLayout start",
    "ItemChange@ Add Id=502 BagNum=5 in PageId=102 SlotId=4","ItemChange@ ProtoName=ResetItemsLayout end");
Stamp(2);
Log("SwitchBattleAreaUtil:_JoinFightSuccess()", "+areaId [110_hideout]", "+mapId [111000]", "+maptype [MainCity]");
var r=data.Runs.Single();
Check(r.Seconds==120&&r.Closed,"map timing and town");
Check(r.Gains[100300]==43&&r.Gains.Count==2,"stack delta, ignore inventory reset and duplicate protocol");
Check(r.Costs.Single().Value==1,"pre-map costs attributed");
Check(new Report(data.Runs,data.Prices).Missing.Length==2,"unknown prices flagged");
void Quote(string id,string syn,string currency="100300")
{
    Log("----Socket SendMessage STT----XchgSearchPrice----SynId = "+syn,"+refer ["+id+"]","----Socket SendMessage End----",
    "----Socket RecvMessage STT----XchgSearchPrice----SynId = "+syn,"+currency ["+currency+"]","+unitPrices+1 [2]","|     |     |     +2 [4]","|     |     |     +3 [999]","----Socket RecvMessage End----");
}
Quote("191","99");Quote("222","10","222");Quote("222_a","90");
Check(data.Prices.Price(191)==4&&data.Prices.Price(222)==null,"median, currency and affix filtering");
data.Prices.Observe(222,new(5,3,data.Clock));
var rep=new Report(data.Runs,data.Prices);
Check(rep.Net==74&&rep.Hourly==2220&&rep.Missing.Length==0,"net and hourly rate");

Check(rep.Export(data.Prices).Contains("74"),"CSV summary");
Log("----Socket RecvMessage STT----GetPlayerData----SynId = 37","+SeasonId [1401]","+Equipment+1+PageId [-1]","+Equipment+1+Index [2]","+Equipment+1+Item+Id [675_abcde]","+Equipment+1+Item+Level [86]","+Equipment+1+Item+Prefix+1+Id [77]","----Socket RecvMessage End----",
"RoleAttrMgr@Attri.Id  Attack DPS  10100","RoleAttrMgr@[1] = 442.1, [2] = 2");
Check(data.Gear[2].Mods["Prefix.1.Id"]=="77"&&data.Gear[2].Level==86&&data.Stats.Get(10100)?.First==442.1m,"gear and attribute panels");
Log("Log@ SetAllLogsOff! USE_GAME_LOG = false, LOG_WOLF_GAME = false");
Check(data.Logging==false,"recognize disabled CN log");
Log("Log@ SetAllLogsOn! USE_GAME_LOG = true, LOG_WOLF_GAME = true");
Check(data.Logging==true,"recognize enabled CN log");
Log("RoleAttrMgr@Attri.Id  法术伤害总和  11800","RoleAttrMgr@[1] = 6.2573, [2] = 8.7073",
    "RoleAttrMgr@Attri.Id  伤害加成  20212","RoleAttrMgr@[1] = 43.0",
    "RoleAttrMgr@Attri.Id  伤害加成  20213","RoleAttrMgr@[1] = 22.0",
    "RoleAttrMgr@Attri.Id  总生命  40900","RoleAttrMgr@[1] = 50.0, [2] = 0.0");
Check(data.Stats.Count==5&&data.Stats.Get(20212)?.First==43&&data.Stats.Get(20213)?.First==22,"distinct CN attributes sharing labels");
Check(data.Stats.Display(11800)=="6.26–8.71"&&data.Stats.Display(40900)=="50","range values only for damage");
Log("RoleAttrMgr@Attri.Id  伤害加成  20212","RoleAttrMgr@[1] = 46");
Check(data.Stats.Count==5&&data.Stats.Get(20212)?.First==46,"refresh attribute without duplicates");
Check(data.Stats.Summary().Values.Contains("50"),"include survival in AI summary");
Log("LevelMgr@:LevelPath, Model = /Game/Map/Level_4.umap","ItemChange@ ProtoName=PickItem start","BagMgr@:Modfy BagItem PageId = 102 SlotId = 4 ConfigBaseId = 100300 Num = 5","ItemChange@ ProtoName=PickItem end","LevelMgr@:LevelPath, Model = /Game/Map/Hideout_1.umap");
Check(data.Runs.Last().Gains[Book.Flame]==5&&data.Current==null,"level path fallback");
Check(Coach.Compare("生命 +45\n抗性 50%","生命 60\n抗性 30%").Contains("-20 个百分点"),"equipment compare");
string scratch=Path.Combine(Path.GetTempPath(),"EmberTest-"+Guid.NewGuid()+".log");
try
{
    var stream=new StreamLog(scratch);
    string s="LevelMgr@:LevelPath, Model = /Game/Map/雪域.umap\nItemChange@ ProtoName=PickItems start\nItemChange@ Add Id=100300 BagNum=6 in PageId=102 SlotId=3";
    File.WriteAllText(scratch,s);
    do{stream.Poll(4);}while(stream.Pending);
    Check(stream.Data.Current!.Map=="雪域"&&!stream.Data.Current!.Gains.Any(),"partial UTF8 and unfinished record");
    File.AppendAllText(scratch,"\n");stream.Poll();stream.Poll();
    Check(stream.Data.Current!.Gains[Book.Flame]==6,"append without duplicates");
    File.WriteAllText(scratch,new string('x',400)+"\n");stream.Poll();
    Check(stream.Resets==1&&stream.Data.Runs.Count==0,"replacement larger than original");
    File.WriteAllText(scratch,"");stream.Poll();
    Check(stream.Resets==2&&stream.Offset==0,"truncation");
}
finally{File.Delete(scratch);}

DateTime now=DateTime.UtcNow;
var market=new Book();
market.Advance(now);market.UseSeason(1601);
var live=PriceFeed.Parse(1601,JsonSerializer.SerializeToUtf8Bytes(new {success=true,priceMode="full",data=new object[]{
    new{id="6007",price=2.19,updatedAt=now.AddHours(-2)},
    new{id="6007",price=2.02,updatedAt=now.AddHours(-3)},
    new{id="1234",price=1,updatedAt=now.AddHours(-25)},
    new{id="1235",price=0,updatedAt=now},
    new{id="400015",price=1.5,updatedAt=now.AddHours(-1)},
    new{id="3001",price=75,updatedAt=now.AddDays(1)},
    new{id="100300",price=100,updatedAt=now}
}}),now);
market.Merge(live);
Check(market.Name(6007)=="遗落的秘藏"&&market.Price(6007)==2.19m&&market.Price(100300)==1,"item names, duplicate price updates and numeraire");
Check(market.Price(1234)==null&&market.Quote(1234)!=null&&market.Price(1235)==null&&market.Price(3001)==null,"stale, zero and future quotes");
var stage=new Run{Gains=new(){[6007]=3,[3001]=1},Costs=new(){[400015]=1}};
Check(stage.Net(market)==5.07m&&stage.Unknown(market).Single()==3001,"revalue loot and costs");
market.Observe(6007,new(9,3,now.AddHours(-4)));
Check(market.Price(6007)==2.19m,"newer market beats stale log");
market.Observe(6007,new(6,2,now.AddMinutes(-5)));
Check(stage.Net(market)==16.5m,"local observation updates net");
market.Online=false;
Check(market.Price(400015)==null&&market.Price(6007)==6,"local-only mode");
market.Online=true;
var tmp=Directory.CreateTempSubdirectory("ember-quote-test");
try
{
    var cache=new PriceCache(tmp.FullName);
    Check(cache.Store(market)&&cache.Restore(1631)==null,"season-scoped cache");
    var cached=new Book();cached.Advance(now);cached.UseSeason(1601);cached.Merge(cache.Restore(1601)!);
    Check(cached.Price(400015)==1.5m&&cached.Price(6007)==6,"offline restore");
    Check(cached.Advance(now.AddDays(1))&&cached.Price(400015)==null&&cached.Price(6007)==null,"expire estimates without a new event");
    cached.UseSeason(1631);cached.Merge(live);
    Check(!cached.PublicQuotes.Any()&&!cached.Market.Any(),"isolate seasons");
    var demo=Preview.Build();
    Check(!cache.Store(demo.Prices)&&demo.Prices.Quote(6007)?.Source=="示例报价","no demo cache");
}finally{foreach(var f in tmp.GetFiles())f.Delete();tmp.Delete();}
Check(new Report([new Run{Gains=new(){[999999]=10}}],market).EstimatedNet==null,"unknown loot is not zero revenue");
Check(new Report([new Run{Gains=new(){[Book.Flame]=1},Costs=new(){[999999]=1}}],market).EstimatedNet==null,"unknown cost is not free");
bool malformed=false;
try{PriceFeed.Parse(1601,"""{"success":true,"priceTotalCount":8,"data":[]}"""u8.ToArray(),now);}catch(InvalidDataException){malformed=true;}
Check(malformed,"reject truncated snapshot");
bool rejected=false;
try {Coach.Destination("http://example.org/v1");}catch(ArgumentException){rejected=true;}
Check(rejected,"reject plaintext remote calls");
using var fake=new HttpClient(new TestProvider());
string result=await Coach.Ask(Coach.Destination("http://127.0.0.1:2345/v1"),"model","",Coach.Context(data,false,"","",""),"如何换装",null,default,fake);
Check(result=="建议示例","manual AI request and reply");
ProgressionChecks.CheckAll(Check);
LiveChecks.CheckAll(Check);
CoachChecks.Check(Check);
Coverage.CheckAll(Check);
await UpdateChecks.Run(Check);
await LoginChecks.Run(Check);
await Presentation.Check(Check);
Console.WriteLine($"{total} checks passed");
class TestProvider:HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
    {
        var body=await req.Content!.ReadAsStringAsync(token);
        using var doc=JsonDocument.Parse(body);
        if(req.RequestUri!.AbsolutePath!="/v1/chat/completions"||!doc.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!.Contains("如何换装")||body.Contains("abcde"))throw new Exception("request body");
        return new(HttpStatusCode.OK){Content=new StringContent("""{"choices":[{"message":{"content":"建议示例"}}]}""",Encoding.UTF8,"application/json")};
    }
}
