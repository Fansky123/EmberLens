using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using static Ember.UI;

namespace Ember;

public partial class MainWindow
{
    internal DesktopUpdates Updates=DesktopUpdates.Official;
    internal bool Installed=DesktopUpdates.IsInstalled(AppContext.BaseDirectory);
    internal Task UpdateTask=Task.CompletedTask;
    Button updateShortcut=null!;
    StackPanel? updateView;
    ProgressBar? updateBar;
    TextBlock? updateMessage;
    CancellationTokenSource? updateWork;
    UpdateRelease? updateOffer;
    string updateStatus="",updateError="";
    string? readyPath;
    int updatePercent=-1;
    FileStream? pendingLaunch;
    bool HasUpgrade=>updateOffer?.NewerThan(DesktopUpdates.Current)==true;

    Button UpdateShortcut()
    {
        updateShortcut=Btn("检查更新",OpenUpdates,false,"",true);
        updateShortcut.ToolTip="焰镜 v"+DesktopUpdates.Current.ToString(3);
        AutomationProperties.SetAutomationId(updateShortcut,"UpdatesShortcut");
        return updateShortcut;
    }
    void OpenUpdates()
    {
        if(quitting||disposed)return;
        if(!capture)RestoreMain();
        HideInfo();
        if(tab!=5)Page(5);
        Scroll.ScrollToTop();
        if(updateWork==null&&!HasUpgrade)CheckUpdates();
    }
    Border UpdateCard()
    {
        updateView=V();
        RenderUpdate();
        return Panel(updateView,0,Dark);
    }
    void RenderUpdate()
    {
        if(disposed)return;
        updateShortcut.Content=updateWork!=null?"更新进度":readyPath!=null?"更新已就绪":HasUpgrade?"发现新版":"检查更新";
        updateShortcut.Foreground=ColorOf(HasUpgrade?Orange:Muted);
        updateMessage=null;
        updateBar=null;
        if(updateView==null)return;
        updateView.Children.Clear();
        var label=Row(T("设置",21,White,true),T("焰镜  v"+DesktopUpdates.Current.ToString(3),14,Muted,true).Gap(16),Badge(Installed?"安装版":"免安装版",true).Gap(10));
        var detail=V(label);
        if(updateError!="")detail.Put(WrapText(updateError,Orange).Gap(top:5));
        else if(updateStatus!="")
        {
            updateMessage=T(updateStatus,14,HasUpgrade?Mint:Muted);
            updateMessage.LineHeight=24;
            detail.Put(updateMessage.Gap(top:5));
        }
        if(HasUpgrade)detail.Put(WrapText(updateOffer!.Notes).Gap(top:4));
        var actions=Row();
        void Command(string id,string text,Action action,bool primary=false)
        {
            var button=Btn(text,action,primary);
            AutomationProperties.SetAutomationId(button,id);
            actions.Put(button.Gap(8));
        }
        if(updateWork!=null)
        {
            if(updatePercent>=0)
            {
                updateBar=new ProgressBar{Height=5,Minimum=0,Maximum=100,Value=updatePercent,Foreground=ColorOf(Mint),Background=ColorOf(Dark)};
                detail.Put(updateBar.Gap(top:9));
            }
            Command("CancelUpdate",updatePercent>=0?"取消下载":"取消检查",()=>updateWork?.Cancel());
        }
        else if(readyPath!=null)
        {
            detail.Put(WrapText(readyPath).Gap(top:4));
            Command("RevealUpdate","打开下载目录",()=>OpenUpdateLocation(Path.GetDirectoryName(readyPath!)!));
            Command("ApplyUpdate",Installed?"退出焰镜并安装":"退出焰镜并启动新版",()=>UpdateTask=ApplyUpdate(),true);
        }
        else
        {
            if(updateError!="")Command("UpdateHome","打开官网",()=>OpenUpdateLocation(DesktopUpdates.Home));
            if(HasUpgrade)
            {
                Command("CheckUpdates","重新检查",CheckUpdates);
                Command("DownloadUpdate",Installed?"下载安装包":"下载免安装版",DownloadUpdate,true);
            }
            else Command("CheckUpdates","检查更新",CheckUpdates,true);
        }
        updateView.Put(Cols([1,0],detail.Gap(right:16),actions));
    }
    void OpenUpdateLocation(string path)
    {
        try{Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
        catch(Exception ex)when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {Tell("无法打开，请手动访问 "+path);}
    }
    void CheckUpdates()
    {
        if(updateWork!=null||quitting||disposed)return;
        updateOffer=null;
        readyPath=null;
        updateStatus="正在检查官网发布的版本…";
        UpdateTask=RunUpdate(async token=>{
            var offer=await Updates.Check(token);
            token.ThrowIfCancellationRequested();
            updateOffer=offer;
            updateStatus=HasUpgrade?$"发现新版 v{offer.Version}    ·    {offer.Package(Installed).Bytes/1048576d:0.0} MB":
                offer.Version==DesktopUpdates.Current.ToString(3)?"已是最新版本。":
                $"官网最新版本为 v{offer.Version}，当前版本更高，无需更新。";
        },TimeSpan.FromSeconds(15));
    }
    void DownloadUpdate()
    {
        if(!HasUpgrade||updateWork!=null||quitting||disposed)return;
        string parent=Path.Combine(Settings.Home,"Updates");
        if(!Installed)
        {
            var release=updateOffer!;
            var pick=new OpenFolderDialog{Title=$"选择保存位置，将新建 EmberLens-{release.Version}-win-x64 文件夹"};
            if(pick.ShowDialog(this)!=true)return;
            parent=pick.FolderName;
            var destination=DesktopUpdates.Destination(parent,release,false);
            if(Directory.Exists(destination)||File.Exists(destination))
            {
                updateError="此位置已有同名文件夹，请选择其他位置。";
                RenderUpdate();return;
            }
        }
        StartDownload(parent);
    }
    internal void StartDownload(string parent)
    {
        if(!HasUpgrade||updateWork!=null||quitting||disposed)return;
        var release=updateOffer!;
        updateStatus="正在下载 v"+release.Version+"…";
        updatePercent=0;
        UpdateTask=RunUpdate(async token=>{
            var operation=updateWork;
            var progress=new Progress<int>(p=>{
                if(updateWork!=operation||token.IsCancellationRequested||disposed)return;
                updatePercent=p;
                updateStatus=p==100?(Installed?"正在校验安装包…":"正在校验并解压…"):$"正在下载 v{release.Version}    {p}%";
                if(updateBar!=null)updateBar.Value=p;
                if(updateMessage!=null)updateMessage.Text=updateStatus;
            });
            readyPath=await Updates.Prepare(release,Installed,parent,progress,token);
            updateStatus=Installed?$"v{release.Version} 已校验。安装向导将保留现有设置和记录。":
                $"v{release.Version} 已解压到新目录。原文件保留，以后请从新目录启动。";
        },TimeSpan.FromMinutes(15));
    }
    async Task RunUpdate(Func<CancellationToken,Task> work,TimeSpan timeout)
    {
        using var user=new CancellationTokenSource();
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(user.Token);
        limit.CancelAfter(timeout);
        updateWork=user;
        updateError="";
        RenderUpdate();
        try{await work(limit.Token);}
        catch(OperationCanceledException){updateError=user.IsCancellationRequested?"已取消。":"连接超时，请稍后重试。";}
        catch(Exception e)when(e is CryptographicException or JsonException or InvalidDataException)
        {updateError="更新签名或文件校验失败，已停止更新。请重新检查版本。";readyPath=null;updateOffer=null;}
        catch(HttpRequestException){updateError="无法获取官网更新，请检查网络后重试。";}
        catch(Exception e)when(e is UnauthorizedAccessException or IOException or NotSupportedException or System.Security.SecurityException)
        {updateError="无法读写更新文件，请检查文件夹权限和剩余空间。";readyPath=null;}
        finally
        {
            updateWork=null;
            updatePercent=-1;
            RenderUpdate();
        }
    }
    Task ApplyUpdate()
    {
        if(updateWork!=null||readyPath==null||!HasUpgrade||disposed||quitting)return Task.CompletedTask;
        if(cancel!=null||accountBusy){Tell("账号请求或教练分析正在进行，请完成后再更新。");return Task.CompletedTask;}
        string question=Installed?"退出焰镜并打开新版安装向导？请沿用原安装目录。":
            "退出焰镜并从以下目录启动新版？原目录会保留。\n"+Path.GetDirectoryName(readyPath);
        if(MessageBox.Show(this,question+"\n请先保存设置。本次填写的 API Key 和未保存内容会随退出清除。",
            "更新至 v"+updateOffer!.Version,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)
            return Task.CompletedTask;
        updateStatus="正在确认文件完整性…";
        return RunUpdate(async token=>{
            var file=await DesktopUpdates.LockVerified(readyPath,updateOffer.Executable(Installed),token);
            if(disposed||quitting||token.IsCancellationRequested||cancel!=null||accountBusy)
            {
                file.Dispose();
                updateError="更新已暂停，请在其他请求结束后重试。";return;
            }
            pendingLaunch=file;
            Quit();
        },TimeSpan.FromSeconds(30));
    }
    internal void LaunchConfirmedUpdate()
    {
        if(pendingLaunch==null)return;
        using var locked=pendingLaunch;
        try
        {
            using var child=Process.Start(new ProcessStartInfo(locked.Name){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(locked.Name)!});
        }
        catch(Exception e)when(e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {MessageBox.Show("未能启动更新。请手动打开已校验的文件：\n"+locked.Name,"焰镜");}
    }
}
