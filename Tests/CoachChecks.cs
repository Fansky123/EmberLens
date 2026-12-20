using System.Text;
using System.Text.Json;
using Ember;

static class CoachChecks
{
    public const string WikiQuestion="请结合百科「投射物分裂」和当前角色给出具体用法、前提条件与一个验证方法。";

    // Strictly mirror the shared /api/ember/... contract. The standalone server
    // accepts arbitrary JSON objects, so its wallet test alone cannot catch drift.
    static readonly HashSet<string> Keys=[
        "示例","赛季","英雄","等级","流派与目标","初火预算","方向","技能连接","技能等级","加点提醒","本次已升级","背包提升",
        "天赋板","已知天赋节点","当前装备补充","候选装备补充","打造成本","最近一次游戏对比","路线","含整理时薪","预计手续费","图内时薪",
        "百科","行情","统计","最近地图","主要掉落","面板","当前穿戴"
    ];
    internal static bool Compatible(JsonElement root)=>Keys.SetEquals(root.EnumerateObject().Select(p=>p.Name))&&
        Encoding.UTF8.GetByteCount(root.GetRawText())<=60000;

    public static LogReader UpgradeOnly()
    {
        var d=new LogReader();
        d.Read("Log@ SetAllLogsOn! USE_GAME_LOG = true");
        d.Read("AttrUtils:SetPlayerLv = 19");
        foreach(string skill in new[]{"散射","寒冰传送","复合药水","冰锥术"})
            d.Read($"MsgMgr@:Show MsgValue = 技能【{skill}】已升到5级");
        d.Read("Log file closed");
        return d;
    }
    public static void Check(Action<bool,string> check)
    {
        var last=UpgradeOnly();
        using var doc=JsonDocument.Parse(Coach.Context(last,false,"","","",article:7406));
        var root=doc.RootElement;
        check(Compatible(root)&&root.GetProperty("统计").GetProperty("数据范围").GetString()=="上次游戏"&&
              root.GetProperty("等级").GetInt32()==19,"shared platform contract and last-session scope");
        check(root.GetProperty("方向").GetString()!.Contains("冰锥术 Lv.5")&&
              root.GetProperty("技能等级")[0].GetProperty("技能").GetString()=="冰锥术"&&
              root.GetProperty("技能连接").GetString()!.Contains("未同步")&&
              root.GetProperty("本次已升级").GetArrayLength()==4,
              "upgrade-only log supplies the named main skill, never an inferred support link");
        check(root.GetProperty("统计").GetProperty("面板状态").GetString()!.Contains("尚未读取")&&
              root.GetProperty("百科")[0].GetString()!.StartsWith("投射物分裂")&&
              root.GetProperty("百科")[1].GetString()!.StartsWith("冰锥术"),"wiki question and active skill have priority even without stats");
        var full=Preview.Build();
        var c=full.Role;
        c.Skills[1]=7065;c.Skills[2]=7052;
        int slot=201;
        foreach(int id in Library.Index.Values.Where(a=>a.Kind=="辅助技能"&&a.Id!=7406).Select(a=>a.Id).Take(14))
            c.Skills[slot++]=id;
        using var dump=JsonDocument.Parse(Coach.Context(full,true,"测试","","",article:7406,focusSkill:7052));
        var json=dump.RootElement;
        var articles=json.GetProperty("百科");
        check(Compatible(json)&&articles.GetArrayLength()==8&&articles[0].GetString()!.StartsWith("投射物分裂")&&
             articles[1].GetString()!.StartsWith(full.Prices.Name(7052))&&json.GetProperty("方向").GetString()!.StartsWith(full.Prices.Name(7052)),
              "eight-article cap keeps the explicit topic and the player's selected damage skill first");
        using var noDuplicate=JsonDocument.Parse(Coach.Context(full,true,"","","",article:7065,focusSkill:7065));
        check(noDuplicate.RootElement.GetProperty("百科").EnumerateArray().Count(x=>x.GetString()!.StartsWith("冰锥术"))==1,
            "same wiki topic and main skill occupy one slot");
        using var blank=JsonDocument.Parse(Coach.Context(new LogReader(),false,"","",""));
        check(Compatible(blank.RootElement)&&blank.RootElement.GetProperty("统计").GetProperty("数据范围").GetString()!.Contains("尚未读取")&&
              blank.RootElement.GetProperty("方向").GetString()!.Contains("待同步"),"no log still allows a clearly scoped general question");
    }
}
