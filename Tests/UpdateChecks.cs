using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Ember;

static class UpdateChecks
{
    sealed class Fixture:HttpMessageHandler
    {
        readonly ECDsa key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        internal string Public=>Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        internal readonly Dictionary<string,byte[]> Files=new();
        internal int Requests;
        internal bool Hold;
        internal HttpStatusCode Status=HttpStatusCode.OK;
        internal UpdateRelease Publish(string version,string? extra=null)
        {
            var names=UpdateRelease.Names(version);
            foreach(var name in names)Files[name]=Encoding.UTF8.GetBytes(name+" "+version);
            using var data=new MemoryStream();
            using(var zip=new ZipArchive(data,ZipArchiveMode.Create,true))
            {
                foreach(var name in UpdateRelease.Contents)
                {
                    using var file=zip.CreateEntry(name).Open();
                    file.Write(Files[name]);
                }
                if(extra!=null)zip.CreateEntry(extra);
            }
            Files[names[5]]=data.ToArray();
            var files=names.Select(n=>new UpdateFile(n,Files[n].Length,Convert.ToHexStringLower(SHA256.HashData(Files[n])))).ToArray();
            var release=new UpdateRelease(UpdateRelease.Product,version,"补充装备和技能的详情。",files);
            Files[UpdateRelease.Feed]=Sign(release);
            return release;
        }
        internal byte[] Sign(UpdateRelease release)
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(release);
            return JsonSerializer.SerializeToUtf8Bytes(new UpdateEnvelope(bytes,key.SignData(bytes,HashAlgorithmName.SHA256)));
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Requests++;
            var name=request.RequestUri!.Segments.Last();
            if(request.RequestUri.AbsoluteUri!=DesktopUpdates.Downloads+name||request.Method!=HttpMethod.Get||
                request.Content!=null||request.Headers.Any(h=>h.Key!="Cache-Control"))
                throw new Exception("Unexpected URL, credentials or client data");
            if(Hold)await Task.Delay(Timeout.Infinite,ct);
            return new HttpResponseMessage(Status){Content=new ByteArrayContent(Files[name])};
        }
        protected override void Dispose(bool disposing){if(disposing)key.Dispose();base.Dispose(disposing);}
    }
    static async Task Rejected<T>(Func<Task> action,Action<bool,string> check,string description) where T:Exception
    {
        try{await action();}
        catch(T){check(true,description);return;}
        throw new Exception("Unexpected success: "+description);
    }
    public static async Task Run(Action<bool,string> check)
    {
        using var fixture=new Fixture();
        using var client=new HttpClient(fixture,false);
        var service=new DesktopUpdates(client,fixture.Public);
        var release=fixture.Publish("0.4.10");
        var offer=await service.Check(default);
        check(offer.NewerThan(new(0,4,9,0))&&!offer.NewerThan(new(0,4,10,0))&&!offer.NewerThan(new(0,5,0,0)),
            "signed update, numeric version order, no downgrade or same-version restart");
        await Rejected<CryptographicException>(()=>new DesktopUpdates(client).Check(default),check,"other signing identity rejected");
        var envelope=JsonSerializer.Deserialize<UpdateEnvelope>(fixture.Files[UpdateRelease.Feed])!;
        envelope.Payload[1]^=1;
        fixture.Files[UpdateRelease.Feed]=JsonSerializer.SerializeToUtf8Bytes(envelope);
        await Rejected<CryptographicException>(()=>service.Check(default),check,"modified signed payload rejected");
        fixture.Files[UpdateRelease.Feed]=new byte[UpdateRelease.MaxManifest+1];
        await Rejected<InvalidDataException>(()=>service.Check(default),check,"manifest size limit");
        fixture.Files[UpdateRelease.Feed]=[123];
        await Rejected<JsonException>(()=>service.Check(default),check,"malformed update JSON");
        fixture.Status=HttpStatusCode.Found;
        await Rejected<HttpRequestException>(()=>service.Check(default),check,"update redirect rejected");
        fixture.Status=HttpStatusCode.OK;
        async Task Invalid(UpdateRelease bad,string description)
        {
            fixture.Files[UpdateRelease.Feed]=fixture.Sign(bad);
            await Rejected<InvalidDataException>(()=>service.Check(default),check,description);
        }
        await Invalid(release with {Id="other"},"wrong update channel");
        await Invalid(release with {Version="0.04.10"},"non-canonical version");
        await Invalid(release with {Files=[..release.Files[..5],release.Files[0]]},"duplicate or missing package");
        await Invalid(release with {Files=[..release.Files[..5],release.Files[5] with {Name="../run.exe"}]},"unexpected package path");
        await Invalid(release with {Files=[..release.Files[..5],release.Files[5] with {Bytes=long.MaxValue}]},"excessive package size");
        var folder=Directory.CreateTempSubdirectory("EmberUpdates-");
        try
        {
            string parent=folder.FullName;
            File.WriteAllText(Path.Combine(parent,"EmberLens.install"),"[EmberLens]\r\nProduct=EmberLens.Desktop\r\n",Encoding.Unicode);
            check(!DesktopUpdates.IsInstalled(parent),"a marker alone is not an installation");
            File.WriteAllText(Path.Combine(parent,"Uninstall.exe"),"");
            check(DesktopUpdates.IsInstalled(parent),"NSIS marker and uninstaller recognized");
            var zip=release.Package(false).Name;
            Task<string> Prepare(bool installed=false,CancellationToken token=default)=>service.Prepare(offer,installed,parent,null,token);
            fixture.Files[zip][0]^=1;
            await Rejected<InvalidDataException>(()=>Prepare(),check,"same-sized damaged archive rejected");
            fixture.Files[zip]=fixture.Files[zip][..^1];
            await Rejected<InvalidDataException>(()=>Prepare(),check,"truncated archive rejected");
            fixture.Publish("0.4.10","../outside.txt");
            offer=await service.Check(default);
            await Rejected<InvalidDataException>(()=>Prepare(),check,"unexpected ZIP entry rejected");
            fixture.Publish("0.4.10");
            offer=await service.Check(default);
            var good=offer;
            offer=offer with {Files=[offer.Files[0] with {Sha256=new string('0',64)},..offer.Files[1..]]};
            await Rejected<InvalidDataException>(()=>Prepare(),check,"extracted executable hash required");
            offer=good;
            using var cts=new CancellationTokenSource();
            fixture.Hold=true;
            var pending=Prepare(false,cts.Token);
            cts.Cancel();
            await Rejected<OperationCanceledException>(()=>pending,check,"cancel active download");
            fixture.Hold=false;
            check(folder.GetDirectories().Length==0&&!File.Exists(Path.Combine(parent,"outside.txt")),"failed and cancelled stages cleaned up");
            var path=await Prepare();
            using(var file=await DesktopUpdates.LockVerified(path,offer.Executable(false),default))
                check(Directory.GetFiles(Path.GetDirectoryName(path)!).Length==4&&file.Position==0,"portable update contains exactly four verified files");
            await Rejected<IOException>(()=>Prepare(),check,"never overwrite existing portable data");
            File.AppendAllText(path,"tamper");
            await Rejected<InvalidDataException>(()=>DesktopUpdates.LockVerified(path,offer.Executable(false),default),check,"replaced file rejected at launch");
            var setup=await Prepare(true);
            int before=fixture.Requests;
            check(await Prepare(true)==setup&&fixture.Requests==before,"verified installer reused after restart");
            File.WriteAllText(setup,"bad");
            var fresh=await Prepare(true);
            check(fresh!=setup&&File.ReadAllText(setup)=="bad"&&fixture.Requests==before+1,"damaged installer cache safely bypassed");
        }
        finally{folder.Delete(true);}
    }
    internal static async Task UI(MainWindow view,Func<IEnumerable<Button>> buttons,Func<string> text,Action<bool,string> check)
    {
        using var fixture=new Fixture();
        using var client=new HttpClient(fixture,false);
        view.Updates=new(client,fixture.Public);
        view.Installed=false;
        Button? Find(string id)=>buttons().SingleOrDefault(b=>AutomationProperties.GetAutomationId(b)==id);
        void Click(string id)=>Find(id)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        view.Page(5);
        check(fixture.Requests==0&&Find("CheckUpdates")!=null,"settings shows a manual check without connecting");
        fixture.Publish(DesktopUpdates.Current.ToString(3));
        Click("CheckUpdates");await view.UpdateTask;
        check(text().Contains("已是最新版本")&&Find("DownloadUpdate")==null,"up-to-date client has no download action");
        fixture.Hold=true;
        Click("CheckUpdates");Click("CancelUpdate");await view.UpdateTask;
        check(text().Contains("已取消")&&Find("CheckUpdates")!=null,"check can be cancelled and retried");
        fixture.Hold=false;
        fixture.Status=HttpStatusCode.ServiceUnavailable;
        Click("CheckUpdates");await view.UpdateTask;
        check(Find("UpdateHome")!=null&&Find("DownloadUpdate")==null,"offline check offers manual recovery");
        fixture.Status=HttpStatusCode.OK;
        fixture.Publish("99.0.0");
        view.Page(0);
        Click("UpdatesShortcut");await view.UpdateTask;
        check(text().Contains("发现新版 v99.0.0")&&Find("DownloadUpdate")?.Content?.ToString()=="下载免安装版",
            "footer opens settings with verified portable offer");
        var folder=Directory.CreateTempSubdirectory("EmberUpdateUI-");
        try
        {
            fixture.Hold=true;
            view.StartDownload(folder.FullName);
            view.Page(0);Click("UpdatesShortcut");
            check(Find("CancelUpdate")?.Content?.ToString()=="取消下载"&&fixture.Requests==5,"switching pages keeps one in-flight download");
            Click("CancelUpdate");await view.UpdateTask;
            fixture.Hold=false;
            view.StartDownload(folder.FullName);await view.UpdateTask;
            check(Find("ApplyUpdate")?.Content?.ToString()=="退出焰镜并启动新版"&&Find("RevealUpdate")?.Content?.ToString()=="打开下载目录"&&Find("DownloadUpdate")==null,
                "ready update waits for explicit restart");
        }
        finally{folder.Delete(true);}
    }
    sealed class LocalFiles(string dir):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StreamContent(File.OpenRead(Path.Combine(dir,request.RequestUri!.Segments.Last())))});
    }
    internal static async Task VerifyPublished(string location)
    {
        using var client=new HttpClient(new LocalFiles(location));
        var service=location=="official"?DesktopUpdates.Official:new DesktopUpdates(client);
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(15));
        var release=await service.Check(timeout.Token);
        if(release.Version!=DesktopUpdates.Current.ToString(3)||release.NewerThan(DesktopUpdates.Current))
            throw new Exception("Unexpected public version: "+release.Version);
        Console.WriteLine("Verified signed release "+release.Version+" "+release.Notes);
        var folder=Directory.CreateTempSubdirectory("EmberReleaseCheck-");
        try
        {
            foreach(bool installed in new[]{true,false})
            {
                var path=await service.Prepare(release,installed,folder.FullName,null,timeout.Token);
                using var file=await DesktopUpdates.LockVerified(path,release.Executable(installed),timeout.Token);
                var info=System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
                if($"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}"!=release.Version)throw new Exception("Version mismatch");
                Console.WriteLine("Verified "+release.Package(installed).Name+" "+release.Package(installed).Sha256);
            }
        }
        finally{folder.Delete(true);}
    }
}
