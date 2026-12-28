using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ember;

record Member(long ID,string Name,string Tier,long Until,long Standard,long Premium,long BalanceNano,string Choice);
record TokenRate(long Input,long Cache,long Output){
 public string Line=>$"输入 {Input/1000m:0.###}　缓存 {Cache/1000m:0.###}　输出 {Output/1000m:0.###}";
}
record Profile(Member User,string Model,bool AI,int Limit,int Used,bool Pay,bool Alipay,bool Wxpay,
               string StandardModel,string PremiumModel,bool Metered,string Quote,TokenRate? StandardRate,TokenRate? PremiumRate,long SpentNano,long Tokens,int MinRecharge,int MaxRecharge){
 public TokenRate? Rate=>User.Choice=="premium"?PremiumRate:StandardRate;
 public string PriceHint=>Metered?$"每百万 Token（元）　{Rate?.Line}":"旧版会员有效期内按原权益使用";
}
record WalletEntry(long ID,string Kind,string Ref,string Note,long Created,long DeltaNano,long BalanceNano,string? Model,
 long? InputTokens,long? CachedTokens,long? OutputTokens,long? InputRate,long? CacheRate,long? OutputRate);
record Ledger(WalletEntry[] Items,int Total);
record ClientOrder(string ID,string Tier,int Days,int Amount,string Method,long Created,long Paid);
record Orders(ClientOrder[] Items,int Total);
record Checkout(string ID,string URL,int Amount,int Days);
record LoginResponse(string Token);
record BackendAnswer(string Model,string Tier,string Answer,int Elapsed,long FeeNano,long BalanceNano,long InputTokens,long CachedTokens,long OutputTokens);
record Problem(string Error);
sealed class AccountError(string message,bool busy=false):Exception(message){
 public bool Busy {get;}=busy;
}

sealed class Membership:IDisposable {
 readonly HttpClient http;
 readonly Settings settings;
 readonly bool persist;
 string token="";
 int generation;
 public Profile? Current {get;private set;}
 public bool SignedIn=>token!="";
 int walletVersion;
 public BackendAnswer? LastBill {get;private set;}
 public bool Available=>Current is {AI:true} p&&(p.Metered?p.User.BalanceNano>0&&p.Quote is {Length:64}&&p.Rate!=null:p.User.Until>DateTimeOffset.UtcNow.ToUnixTimeSeconds());
 // Change this constant and rebuild to point a source build at a compatible deployment.
 public const string Platform="https://tavern.fanapi.cc";
 const string AnalyzeRoute="ember/analyze",CoachRoute="ember/coach";
 public string Endpoint {get;}
 public Membership(Settings config,bool persist):this(config,persist,Platform){}
 internal Membership(Settings config,bool persist,string endpoint,HttpMessageHandler? handler=null){
  if(!Allowed(endpoint))throw new ArgumentException("平台地址需使用 HTTPS 或本机回环地址。");
  Endpoint=endpoint.TrimEnd('/');
  settings=config;this.persist=persist;
  http=new HttpClient(handler??new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false,UseProxy=false}){Timeout=TimeSpan.FromSeconds(54),MaxResponseContentBufferSize=2_000_000};
  if(persist&&settings.Session!=""){
   try{token=Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(settings.Session),Encoding.UTF8.GetBytes(Endpoint),DataProtectionScope.CurrentUser));}
   catch{token="";settings.Session="";}
  }
 }
 public static bool Allowed(string url){
  if(!Uri.TryCreate(url,UriKind.Absolute,out var u)||u.UserInfo!=""||u.Query!=""||u.Fragment!=""||u.Host==""||url.Contains('\\')||url.StartsWith("https:///",StringComparison.OrdinalIgnoreCase))return false;
  return u.Scheme=="https"||(u.Scheme=="http"&&u.IsLoopback);
 }
 void ClearProfile(){walletVersion++;Current=null;LastBill=null;}
 public void Forget(){
  generation++;token="";settings.Session="";ClearProfile();
  if(persist)settings.Save();
 }
 // A failed session lookup can also yield 401 when the account database is down.
 // Check the public endpoint without sending credentials or replaying the operation.
 async Task<bool> AccountOnline(CancellationToken ct){
  using var probe=CancellationTokenSource.CreateLinkedTokenSource(ct);
  probe.CancelAfter(TimeSpan.FromSeconds(4));
  try{
   using var req=new HttpRequestMessage(HttpMethod.Get,Endpoint+"/health");
   req.Headers.CacheControl=new(){NoCache=true,NoStore=true};
   using var res=await http.SendAsync(req,probe.Token);
   if(!res.IsSuccessStatusCode)return false;
   var health=await res.Content.ReadFromJsonAsync<JsonElement>(cancellationToken:probe.Token);
   return health.ValueKind==JsonValueKind.Object&&health.TryGetProperty("ok",out var ok)&&ok.ValueKind==JsonValueKind.True;
  }catch(Exception e)when(e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException){return false;}
 }
 async Task<T> Call<T>(string route,object? body=null,CancellationToken ct=default){
  int state=generation;
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
  if(route!=CoachRoute&&route!=AnalyzeRoute)timeout.CancelAfter(TimeSpan.FromSeconds(10));
  try{
   using var req=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,Endpoint+"/api/"+route);
   req.Headers.Add("X-Game-Assistant","ember");
   if(token!="")req.Headers.Authorization=new("Bearer",token);
   if(body!=null)req.Content=JsonContent.Create(body,options:new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
   using var resp=await http.SendAsync(req,timeout.Token);
   if(state!=generation)throw new AccountError("账号已切换，请重试。");
   if(!resp.IsSuccessStatusCode){
    if(resp.StatusCode==HttpStatusCode.Unauthorized&&token!=""&&route!="logout"){
     ClearProfile();
     var online=await AccountOnline(timeout.Token);
     if(state!=generation)throw new AccountError("账号已切换，请重试。");
     ct.ThrowIfCancellationRequested();
     if(!online)throw new AccountError("平台暂时无法连接，已保留登录。请稍后在「个人中心」点「重试连接」。");
     Forget();
     throw new AccountError("登录已过期或账号已停用，请重新登录。");
    }
    var problem=await resp.Content.ReadFromJsonAsync<Problem>(cancellationToken:timeout.Token);
    throw new AccountError(problem?.Error??"服务请求失败。",
       resp.StatusCode==HttpStatusCode.TooManyRequests&&problem?.Error=="请等待上一次分析完成");
   }
   var data=await resp.Content.ReadFromJsonAsync<T>(cancellationToken:timeout.Token);
   if(state!=generation||data==null)throw new AccountError("账号状态已更改，请重试。");
   return data;
  }catch(OperationCanceledException)when(!ct.IsCancellationRequested){throw new AccountError("平台响应超时，请稍后重试。");}
  catch(HttpRequestException){throw new AccountError("暂时无法连接焰镜平台，请检查网络后重试。自备 API 仍可独立使用。");}
  catch(JsonException){throw new AccountError("焰镜平台暂时无法响应，请稍后刷新。");}
 }
 public async Task Login(string name,string password,bool creating,bool remember){
  var result=await Call<LoginResponse>(creating?"register":"login",new{Name=name.Trim(),Password=password});
  if(result.Token==null||result.Token.Length!=64||!result.Token.All(char.IsAsciiHexDigit))throw new AccountError("登录凭证无效。");
  token=result.Token;generation++;ClearProfile();
  if(persist){
   settings.Session=remember?Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token),Encoding.UTF8.GetBytes(Endpoint),DataProtectionScope.CurrentUser)):"";
   settings.Save();
  }
  await Refresh();
 }
 public async Task Logout(){
  try{if(SignedIn)await Call<JsonElement>("logout",new{});}
  finally{Forget();}
 }
 public async Task Refresh(){
  if(!SignedIn)return;
  int n=++walletVersion;
  try{
   var profile=await Call<Profile>("me");
   if(n==walletVersion)Current=profile;
  }catch{
   if(n==walletVersion)ClearProfile();
   throw;
  }
 }
 public async Task SelectModel(string choice){
  await Call<JsonElement>("model",new{Choice=choice});
  LastBill=null;
  await Refresh();
 }
 public async Task ChangePassword(string old,string next){
  await Call<JsonElement>("password",new{Old=old,New=next});Forget();
 }
 public Task<Orders> History(int page)=>Call<Orders>("orders?page="+page);
 public Task<Ledger> Movements(int page)=>Call<Ledger>("ledger?page="+page);
 public Task<Checkout> TopUp(string method,int amount,string requestId)=>Call<Checkout>("orders",new{Tier="topup",Method=method,RequestID=requestId,ExpectedAmount=amount});
 public async Task<string> Ask(object request,CancellationToken ct,string? requestId=null){
  if(!Available||Current is not {} p)throw new AccountError("请先登录并检查余额。");
  LastBill=null;
  var result=p.Metered?
   await Call<BackendAnswer>(AnalyzeRoute,new{p.Quote,RequestID=requestId??Guid.NewGuid().ToString("N"),Turn=request},ct):
   await Call<BackendAnswer>(CoachRoute,request,ct);
  if(Current is {} me&&me.User.ID==p.User.ID){
   walletVersion++;
   if(p.Metered){
    LastBill=result;
    Current=me with{User=me.User with{BalanceNano=result.BalanceNano},Used=p.Used+1,
     SpentNano=p.SpentNano+result.FeeNano,Tokens=p.Tokens+result.InputTokens+result.OutputTokens};
   }else Current=me with{Used=me.Used+1,Model=result.Model};
  }
  return result.Answer;
 }
 public void Dispose(){generation++;http.Dispose();}
}
