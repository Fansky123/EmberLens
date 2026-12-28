using Forms=System.Windows.Forms;
namespace Ember;

// Notifications are per live session. The in-app comparison itself is never
// rate limited. Do not send notifications when replaying a user's history.
internal sealed class UpgradeGate
{
    readonly Dictionary<string,DateTime> sent=[];
    DateTime next;
    public bool Admit(Trial trial,DateTime now)
    {
        if(!trial.Upgrade||now<next)return false;
        foreach(var pair in sent.Where(p=>p.Value<=now).ToArray())sent.Remove(pair.Key);
        if(sent.ContainsKey(trial.Signature))return false;
        sent[trial.Signature]=now.AddSeconds(60);
        next=now.AddSeconds(6);
        return true;
    }
}

public partial class MainWindow
{
    UpgradeGate upgradeGate=new();
    bool gearBalloon;
    // A continuously open Windows log can retain an old last-write timestamp.
    // Compare the logged event with the newest event and UTC, not file metadata.
    bool LiveTrial(Trial t)=>sample||(!data.Offline&&data.Logging!=false&&
        (data.Clock-t.At).TotalSeconds is >=0 and <30&&
        file?.Pending!=true&&(DateTime.UtcNow-t.At).TotalSeconds is >=-3 and <35);
    void NotifyGear(Trial t)
    {
        if(disposed||capture||sample||loading||overlay!=null||!prefs.GearBubble||!TrayAvailable||
            notification==null||!upgradeGate.Admit(t,DateTime.UtcNow))return;
        gearBalloon=true;
        try
        {
            notification.ShowBalloonTip(6500,(OnlineReady?"焰镜 · 面板提升  ":"焰镜 · 建议更换  ")+book.Name(t.Id),
                t.Summary+(OnlineReady?"\n先留在背包，按教练排好的顺序换装。":"\n换前请核对关键抗性、技能等级和触发词缀。"),Forms.ToolTipIcon.Info);
        }
        catch(Exception ex)when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){}
    }
}
