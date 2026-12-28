using Ember;
using System.Net;
using System.Net.Http.Json;

static class LoginChecks
{
    sealed class AccountServer:HttpMessageHandler
    {
        public int Status=200,Analyses,Probes;
        public string Health="down";
        public bool Anonymous=true;
        public TaskCompletionSource? Hold;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct)
        {
            static HttpResponseMessage Reply(int code,object body)=>new((HttpStatusCode)code){Content=JsonContent.Create(body)};
            switch(r.RequestUri!.AbsolutePath)
            {
                case "/service/api/login":return Reply(200,new {token=new string('a',64)});
                case "/service/api/me":
                    if(Status!=200)return Reply(Status,new {error="账号已停用或登录已过期"});
                    return Reply(200,new {user=new {id=1,choice="standard",balanceNano=100},ai=true,metered=true,
                        quote=new string('b',64),standardRate=new {input=1,cache=1,output=2}});
                case "/service/api/ember/analyze":Analyses++;return Reply(401,new {error="账号已停用或登录已过期"});
                case "/service/api/logout":return Reply(500,new {error="暂时不可用"});
                case "/service/health":
                    Probes++;
                    Anonymous&=r.Method==HttpMethod.Get&&r.Headers.Authorization==null&&r.Content==null;
                    if(Hold!=null)await Hold.Task.WaitAsync(ct);
                    return Health switch{
                        "ok"=>Reply(200,new {ok=true}),
                        "invalid"=>Reply(200,new {ok="true"}),
                        "timeout"=>throw new TaskCanceledException(),
                        "network"=>throw new HttpRequestException(),
                        _=>Reply(500,new {error="暂时不可用"})
                    };
                default:throw new Exception("unexpected account route");
            }
        }
    }
    public static async Task Run(Action<bool,string> check)
    {
        static async Task<string> Error(Func<Task> op)
        {
            try{await op();}catch(AccountError e){return e.Message;}
            throw new Exception("expected account error");
        }
        var server=new AccountServer();
        var config=new Settings{Session="test-sentinel"};
        using var client=new Membership(config,false,"https://example.invalid/service",server);
        await client.Login("test","",false,false);
        check(client.Available,"mock platform sign-in");
        foreach(var outage in new[]{"down","invalid","timeout","network"})
        {
            server.Health=outage;server.Status=401;
            var reason=await Error(client.Refresh);
            check(client.SignedIn&&!client.Available&&client.Current==null&&config.Session=="test-sentinel"&&reason.Contains("重试连接"),"retain login, disable stale wallet on "+outage);
            server.Status=200;
            await client.Refresh();
            check(client.Available&&server.Analyses==0,"reconnect does not charge on "+outage);
        }
        server.Status=500;
        await Error(client.Refresh);
        check(client.SignedIn&&!client.Available&&server.Probes==4,"service error clears stale profile only");
        server.Status=200;await client.Refresh();
        await Error(()=>client.Ask(new{},default));
        await Error(()=>client.Ask(new{},default));
        await client.Refresh();
        check(server.Analyses==1&&server.Probes==5&&server.Anonymous&&client.Available,"no paid replay or credentials in health request");
        server.Status=401;server.Health="ok";
        await Error(client.Refresh);
        check(!client.SignedIn&&config.Session==""&&!client.Available,"healthy account service confirms expired sign-in");
        server.Status=200;await client.Login("test","",false,false);
        server.Hold=new(TaskCreationOptions.RunContinuationsAsynchronously);server.Status=401;
        var pending=Error(client.Refresh);
        server.Status=200;await client.Login("another","",false,false);
        server.Hold.SetResult();await pending;
        check(client.SignedIn&&client.Available,"delayed unauthorized response cannot clear another sign-in");
        await Error(client.Logout);
        check(!client.SignedIn,"explicit logout still clears local credentials when service is down");
    }
}
