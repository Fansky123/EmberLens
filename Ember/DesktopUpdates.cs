using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

namespace Ember;

// The release can specify file sizes and hashes, never URLs, command lines or paths.
internal sealed class DesktopUpdates(HttpClient http,string publicKey=UpdateRelease.PublicKey)
{
    internal const string Home="https://tavern.fanapi.cc/ember/";
    internal const string Downloads=Home+"downloads/";
    internal static readonly Version Current=typeof(DesktopUpdates).Assembly.GetName().Version!;
    internal static readonly DesktopUpdates Official=new(new HttpClient(new HttpClientHandler {
        AllowAutoRedirect=false, UseCookies=false, UseProxy=false
    }){Timeout=Timeout.InfiniteTimeSpan});
    internal static bool IsInstalled(string folder)
    {
        try
        {
            var marker=Path.Combine(folder,"EmberLens.install");
            return File.Exists(Path.Combine(folder,"Uninstall.exe"))&&File.Exists(marker)&&
                new FileInfo(marker).Length<4096&&File.ReadLines(marker).Any(line=>line.Trim()=="Product=EmberLens.Desktop");
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
    }

    async Task Read(string name,long? expected,Stream target,IProgress<int>? progress,CancellationToken ct)
    {
        using var req=new HttpRequestMessage(HttpMethod.Get,Downloads+name);
        req.Headers.CacheControl=new(){NoCache=true};
        using var response=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        if(response.StatusCode!=HttpStatusCode.OK)throw new HttpRequestException("HTTP "+(int)response.StatusCode,null,response.StatusCode);
        var limit=expected??UpdateRelease.MaxManifest;
        if(response.Content.Headers.ContentLength is long length&&(length>limit||expected!=null&&length!=expected))
            throw new InvalidDataException();
        await using var input=await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        byte[] buffer=new byte[81920];
        long total=0;
        int last=-1;
        while(true)
        {
            int count=await input.ReadAsync(buffer,ct).ConfigureAwait(false);
            if(count==0)break;
            total+=count;
            if(total>limit)throw new InvalidDataException();
            await target.WriteAsync(buffer.AsMemory(0,count),ct).ConfigureAwait(false);
            int percent=(int)(100*total/limit);
            if(percent!=last){progress?.Report(percent);last=percent;}
        }
        if(total==0||expected!=null&&total!=expected)throw new InvalidDataException();
    }
    internal async Task<UpdateRelease> Check(CancellationToken ct)
    {
        using var data=new MemoryStream();
        await Read(UpdateRelease.Feed,null,data,null,ct).ConfigureAwait(false);
        return UpdateRelease.Verify(data.ToArray(),publicKey);
    }
    static void Verify(UpdateFile file,long length,byte[] hash)
    {
        if(length!=file.Bytes||!Convert.ToHexString(hash).Equals(file.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("文件校验失败");
    }
    // Keep the executable locked against writes and replacement through the launch.
    internal static async Task<FileStream> LockVerified(string path,UpdateFile file,CancellationToken ct)
    {
        if(!string.Equals(Path.GetFileName(path),file.Name,StringComparison.Ordinal))throw new InvalidDataException();
        var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,81920,true);
        try
        {
            Verify(file,input.Length,await SHA256.HashDataAsync(input,ct).ConfigureAwait(false));
            input.Position=0;
            return input;
        }
        catch{input.Dispose();throw;}
    }
    static async Task Unpack(Stream package,UpdateRelease release,string folder,CancellationToken ct)
    {
        using var zip=new ZipArchive(package,ZipArchiveMode.Read,true);
        if(zip.Entries.Count!=UpdateRelease.Contents.Length)throw new InvalidDataException();
        foreach(string name in UpdateRelease.Contents)
        {
            var file=release.Files.Single(x=>x.Name==name);
            var entry=zip.GetEntry(name);
            if(entry==null||entry.Length!=file.Bytes)throw new InvalidDataException();
            var path=Path.Combine(folder,name);
            using(var input=entry.Open())
            await using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
                await input.CopyToAsync(output,ct).ConfigureAwait(false);
            using var verified=await LockVerified(path,file,ct).ConfigureAwait(false);
        }
    }
    internal static string Destination(string parent,UpdateRelease release,bool installed)=>
        Path.Combine(parent,Path.GetFileNameWithoutExtension(release.Package(installed).Name));

    internal async Task<string> Prepare(UpdateRelease release,bool installed,string parent,IProgress<int>? progress,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var file=release.Package(installed);
        var destination=Destination(parent,release,installed);
        var executable=release.Executable(installed);
        var path=Path.Combine(destination,executable.Name);
        if(Directory.Exists(destination)||File.Exists(destination))
        {
            // An interrupted restart may have left a valid installer here.
            if(!installed)throw new IOException("免安装目录已存在");
            try
            {
                using var saved=await LockVerified(path,executable,ct).ConfigureAwait(false);
                return path;
            }
            catch(Exception e)when(e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                // Never overwrite a damaged cache or files placed here by the user.
                destination+="-"+Guid.NewGuid().ToString("N");
                path=Path.Combine(destination,executable.Name);
            }
        }
        Directory.CreateDirectory(parent);
        string stage=Path.Combine(parent,".ember-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        var download=Path.Combine(stage,file.Name);
        try
        {
            await using(var output=new FileStream(download,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
                await Read(file.Name,file.Bytes,output,progress,ct).ConfigureAwait(false);
            using(var verified=await LockVerified(download,file,ct).ConfigureAwait(false))
                if(!installed)await Unpack(verified,release,stage,ct).ConfigureAwait(false);
            if(!installed)File.Delete(download);
            ct.ThrowIfCancellationRequested();
            Directory.Move(stage,destination);
            return path;
        }
        catch
        {
            // Never remove the chosen parent directory, or any pre-existing files.
            try
            {
                File.Delete(download);
                foreach(var name in UpdateRelease.Contents)File.Delete(Path.Combine(stage,name));
                Directory.Delete(stage);
            }
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
            throw;
        }
    }
}
