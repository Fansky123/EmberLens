using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Text.Json;
using System.Windows.Threading;
using System.Text;
using Ember;

static class Presentation
{
    static IEnumerable<T> Find<T>(DependencyObject node) where T:DependencyObject
    {
        if(node is T hit)yield return hit;
        foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
            foreach(var item in Find<T>(child))yield return item;
    }
    public static Task Check(Action<bool,string> check)
    {
        TaskCompletionSource done=new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Run()
        {
            try
            {
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                app.Startup+=async (a,e)=>{
                    try
                    {
                        var view=new MainWindow(true);
                        var overlay=new MainWindow(true);
                        var log=new StreamLog("sample.log");
                        string Text()
                        {
                            overlay.BindPreview(log);
                            return string.Join(" ",Find<TextBlock>(overlay.OverlayView()).Select(b=>b.Text));
                        }
                        log.Data.Read("Log file closed");
                        log.Data.Read("[2026.11.10-03.01.00:000] Log@ SetAllLogsOn! USE_GAME_LOG = true");
                        var waiting=Text();
                        check(waiting.Contains("尚未识别当前地图")&&waiting.Contains("关闭背包")&&!waiting.Contains("上次游戏")&&!waiting.Contains("0 火"),"overlay explains how to refresh an unknown scene");
                        log.Data.Read("[2026.11.10-03.01.04:000] PageStack@ ScenePath = World'/Game/Art/Maps/01SD/SD_ShangGuZhanChang301/SD_ShangGuZhanChang301.SD_ShangGuZhanChang301'");
                        log.Data.Read("ItemChange@ ProtoName=PickItem start");
                        log.Data.Read("ItemChange@ Add Id=12345 BagNum=1 in PageId=102 SlotId=4");
                        log.Data.Read("ItemChange@ ProtoName=PickItem end");
                        var partial=Text();
                        check(partial.Contains("上古战场")&&partial.Contains("部分记录")&&partial.Contains("累计拾取")&&partial.Contains("拾取 1 次")&&partial.Contains("地图中"),"overlay shows partial map and pickups when prices are missing");
                        overlay.prefs.Folded=true;
                        check(Text().Contains("上古战场 · 部分记录")&&Text().Contains("拾取 1 次"),"folded overlay keeps live map and pickup text");
                        await OverlayChecks.Verify(overlay,check);
                        overlay.Quit();
                        view.prefs.Endpoint="http://127.0.0.1:3456/v1";
                        view.Page(4);
                        view.question="如何换装";
                        var key=view.DecisionKey();
                        var delayed=new Provider();
                        using var http=new HttpClient(delayed);
                        var response=view.RunQuestion("{}",view.question,key,false,null,http);
                        view.data.Role.Inspect(new(2000,0,50,70,9,9,DateTime.UtcNow));
                        delayed.Resume.TrySetResult();
                        await response;
                        check(view.reply.Contains("丢弃旧回复"),"WPF discards stale AI response after inspection changes");
                        var original=view.DecisionKey();
                        var second=new Provider();
                        using var secondClient=new HttpClient(second);
                        var current=view.RunQuestion("{}",view.question,original,false,null,secondClient);
                        view.data.Runs.Last().Last=view.data.Runs.Last().Last.AddSeconds(4);
                        second.Resume.TrySetResult();
                        await current;
                        check(view.reply=="已复核","WPF keeps a valid response when only elapsed time changes");
                        for(int i=0;i<9;i++)view.Page(i);
                        check(view.Content!=null,"all nine WPF sections initialize on STA");
                        check(!Find<TextBox>(view).Any(t=>t.Text.StartsWith("http"))&&
                            !Find<Button>(view).Any(b=>b.Content?.ToString()?.Contains("本机管理后台")==true),"account page has no editable platform or local server switch");
                        void Click(string title)=>Find<Button>(view).Single(b=>b.Content?.ToString()==title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Click("设置自备 API");
                        var url=Find<TextBox>(view).Single(t=>t.Text==view.prefs.Endpoint);
                        var secret=Find<PasswordBox>(view).Single();
                        secret.Password="only-for-local-test";
                        url.Text="https://provider.example.invalid/v1";
                        check(secret.Password.Length==0,"switching API origin clears the old secret");
                        secret.Password="byok-test-only";
                        Click("保存设置");
                        check(!JsonSerializer.Serialize(view.prefs).Contains("byok-test-only"),"personal API key is absent from saved settings");
                        view.Page(4);
                        var byok=new Provider();
                        using var personal=new HttpClient(byok);
                        byok.Resume.TrySetResult();
                        await view.RunQuestion("{}",view.question,view.DecisionKey(),false,null,personal);
                        check(byok.Direct&&view.reply=="已复核","personal API works without platform sign-in and sends its key directly");
                        view.ShowActivated=false;view.ShowInTaskbar=false;view.Opacity=0;
                        view.Show();view.SetupTray();
                        check(view.TrayAvailable,"system tray icon created");
                        view.WindowState=WindowState.Minimized;
                        check(!view.IsVisible&&view.TrayAvailable,"minimize hides into tray");
                        view.RestoreMain();check(view.IsVisible&&view.WindowState==WindowState.Normal,"tray restores main window");
                        view.prefs.MinimizeToTray=false;view.WindowState=WindowState.Minimized;
                        check(view.IsVisible,"minimize preference respected");view.RestoreMain();
                        view.prefs.CloseToTray=true;view.Close();
                        check(!view.IsVisible&&view.TrayAvailable,"optional close-to-tray");
                        view.OpenAt(5);check(view.IsVisible,"settings restores hidden window");
                        view.Quit();check(!view.TrayAvailable&&!view.IsVisible,"explicit exit releases notification icon");
                        done.TrySetResult();
                    }
                    catch(Exception ex){done.TrySetException(ex);}
                    finally{app.Shutdown();}
                };
                app.Run();
            }
            catch(Exception ex){done.TrySetException(ex);}
        }
        var thread=new Thread(Run){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
        return done.Task.WaitAsync(TimeSpan.FromSeconds(28));
    }
    sealed class Provider:HttpMessageHandler
    {
        public bool Direct {get;private set;}
        public TaskCompletionSource Resume=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            Direct=req.RequestUri?.AbsoluteUri=="https://provider.example.invalid/v1/chat/completions"&&
                req.Headers.Authorization?.ToString()=="Bearer byok-test-only"&&
                !(await req.Content!.ReadAsStringAsync(token)).Contains("byok-test-only");
            await Resume.Task.WaitAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""{"choices":[{"message":{"content":"已复核"}}],"usage":{"prompt_tokens":100,"completion_tokens":20}}""",Encoding.UTF8,"application/json")};
        }
    }
}
