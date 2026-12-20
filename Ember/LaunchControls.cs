using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static Ember.UI;

namespace Ember;

public partial class MainWindow
{
    readonly GameLauncher launcher=new(new LaunchHost());
    Button? playButton;
    TextBlock? playText;

    StackPanel LaunchActions()
    {
        var platform=Btn("打开 TapTap",OpenPlatform,false,"\uE8A7");
        platform.ToolTip="打开 TapTap PC，登录或更新游戏";
        AutomationProperties.SetName(platform,"打开 TapTap");
        AutomationProperties.SetAutomationId(platform,"PlatformButton");
        playButton=Btn("",OpenGame,true);
        playText=T("",13,Dark,true);
        playButton.Content=Row(Glyph("\uE768",15,Dark).Gap(right:7),playText);
        AutomationProperties.SetAutomationId(playButton,"LaunchButton");
        ToolTipService.SetShowOnDisabled(playButton,true);
        RefreshGame();
        var actions=Row(platform,playButton.Gap(9));
        actions.VerticalAlignment=VerticalAlignment.Bottom;
        return actions;
    }
    void RefreshGame(bool now=false)
    {
        if(!capture)launcher.Refresh(now);
        if(playText==null||playButton==null)return;
        string title=launcher.State switch{GameState.Running=>"切回游戏",GameState.Starting=>"启动中…",_=>"启动游戏"};
        if(playText.Text==title)return;
        playText.Text=title;
        AutomationProperties.SetName(playButton,title);
        playButton.IsEnabled=launcher.State!=GameState.Starting;
        playButton.ToolTip=launcher.State switch{
            GameState.Running=>"切回正在运行的火炬之光：无限",
            GameState.Starting=>"已请求启动，请在 TapTap 中完成登录或更新",
            _=>"通过 TapTap 启动火炬之光：无限（国服）"};
    }
    void OpenGame()
    {
        var error=launcher.OpenGame();
        RefreshGame();
        if(error!=null){RestoreMain();Tell(error);}
    }
    void OpenPlatform()
    {
        if(launcher.OpenPlatform() is {} error){RestoreMain();Tell(error);}
    }
}
