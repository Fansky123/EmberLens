namespace Ember;

public record Tip(string Title,string Text);
public static class Guidance
{
    public static IEnumerable<Tip> For(LogReader d,Report r,decimal? budget)
    {
        var c=d.Role;
        var attack=c.Layout().FirstOrDefault();
        bool cold=attack?.Id==7065;
        if(c.Level==0&&attack==null&&d.Gear.Count==0)
            yield return new("先读取角色",d.Logging==true?
                "日志已开启。按 B 打开背包，查看信息页的伤害、生存和其他属性。":
                "选择角色进入游戏，再开启本地日志，打开背包信息页。");
        if(c.Level is >0 and <30)
            yield return new($"Lv.{c.Level}  ·  先推进主线",cold?
                "以冰锥术清群，寒冰传送留作脱离。遇到精英先走位再施法，别在过渡装备上反复投入。":
                "固定一项主输出，优先保证它的等级和匹配的辅助。保留一个位移和一个回复手段，过渡装备以拾取替换为主。");
        if(r.Deaths>0)
            yield return new("先处理死亡",$"已记录 {r.Deaths} 次死亡。检查最后一张死亡地图「{r.Maps.Last(m=>m.Deaths>0).MapLabel}」的抗性、回复和位移，再试同等投入。");
        if(cold)
            yield return new("输出  ·  冰冷法术",attack!.Links.Contains(7401)?
                "已连接散射，优先测试清群覆盖。投射物增加不等于单体等倍提升，换装先对照法术、冰冷、施法与生存变化。":
                "检查冰锥术能否连接散射。优先比较法术和冰冷相关词条，单次武器攻击面板不足以判断冰锥伤害。");
        else if(attack!=null)
        {
            string route=c.HasTag(attack.Id,"召唤")||c.HasTag(attack.Id,"哨卫")?
                "先看机械之神。核对加成是否作用于召唤物或哨卫，单看角色自身 DPS 可能误判。":
                c.HasTag(attack.Id,"法术")?"先核对知识之神的法术节点，比较施法频率、法术伤害与耗蓝。武器攻击提升未必适用。":
                c.HasTag(attack.Id,"攻击")?"从巨力之神的攻击节点入手，对照武器需求、攻击速度和伤害类型，复测精英耗时。":
                c.HasTag(attack.Id,"持续")||c.HasTag(attack.Id,"腐蚀")?"先核对欺诈之神中的相关节点，分开观察持续伤害和直接命中。":"";
            if(route!="")yield return new("天赋方向  ·  "+c.Direction(d.Prices),route);
            yield return new("输出  ·  "+d.Prices.Name(attack.Id),attack.Links.Length==0?
                "还没读到辅助连接。先在技能页核对可用能量与辅助标签，再比较清图时间。":
                "核对每个辅助是否匹配主技能标签，并用同一张图对照换辅助前后的耗时和资源消耗。");
        }
        var resist=new[]{30100,30200,30300,30400}.Select(i=>d.Stats.Get(i)).OfType<Stat>().OrderBy(x=>x.First).ToArray();
        if(resist.Length>1)
            yield return new("生存  ·  "+resist[0].Name+" "+resist[0].Value,
                $"已读抗性中最低，比最高的{resist[^1].Name}低 {Report.Num(resist[^1].First-resist[0].First)} 个百分点。结合当前区域的伤害类型补短板，换装后重读面板。");
        else yield return new("生存  ·  等待属性","按 B → 信息 → 生存，读取本次角色的生命、护盾和抗性。未读取前不要根据防御总分推断抗性是否足够。");
        if(c.Trait==5001)
            yield return new("特性  ·  冰结之心","留意冰冷技能积攒的冰能量和满能量时的冰霜脉冲。天赋先核对知识之神、元素师中符合当前技能标签的节点，兼顾施法续航。");
        if(d.Gear.Count>0)
        {
            var piece=d.Gear.Values.Where(x=>x.Level>0).MinBy(x=>x.Level);
            yield return new("升级顺序",piece!=null?
                $"先检查物等较低的{GearNames.Slot(piece.Slot)}「{d.Prices.Name(piece.Base)}」。物等只用来筛选，逐项比较核心词条再决定。":
                cold?"优先试法术相关武器，再补抗性和回复，最后考虑清图速度。只记录了基底的槽位需要展开装备确认词条。":
                "先比较主技能相关的武器，再检查生存部位，最后比较移动效率。只有基底时不推断词缀。");
        }
        yield return new("投入  ·  "+(budget==null?"未设预算":Report.Num(budget)+" 火"),
            budget is null?"先利用已有掉落和技能连接。设置可用初火预算后再测算打造成本。":
            budget==0?"本轮只考虑已有装备和零购买成本调整，保留制作材料。":
            $"可用上限 {Report.Num(budget)} 火。预留开图消耗，先在装备鉴定核算材料总价。未知价材料会阻止得出完整成本。");
    }
    public static string Value(LogReader data,Trial t)
    {
        var b=data.Prices;
        if(t.Gold>0&&b.Kind(t.Gold)=="传奇装备"&&b.Price(t.Gold) is decimal quote)
            return $"{b.Name(t.Gold)} 同名参考 {Report.Num(quote)} 火。词缀差异会影响成交，先留存核价。";
        return "成品价未知。先核实稀有度、关键词缀和交易限制。可交易且有同款报价再考虑出售。";
    }
    public static string Craft(IReadOnlyDictionary<int,int> materials,Book b,decimal? budget,Trial? t)
    {
        var rows=materials.Where(x=>x.Value>0).ToArray();
        if(rows.Length==0)return "按游戏打造界面填材料数量，单价随行情更新。";
        decimal known=rows.Sum(p=>p.Value*(b.Price(p.Key)??0));
        var missing=rows.Where(x=>b.Price(x.Key)==null).ToArray();
        if(missing.Length>0)return $"已计 {Report.Num(known)} 火。{string.Join("、",missing.Select(x=>b.Name(x.Key)))} 缺价，暂不能判断总成本。";
        string text=$"每次材料约 {Report.Num(known)} 火。";
        if(budget!=null&&known>0)
            text+=known>budget?"超过预算，暂缓打造。":$"按预算最多 {decimal.Floor(budget.Value/known)} 次，未预留开图费用。";
        if(t!=null)text+=t.Offense<=0&&t.Survival<=0?"面板没有提升，先核对特殊词缀再投入。":"先试穿验证收益。";
        return text+"不含未列费用，随机结果无法保证。";
    }
}
public sealed class TriggerGate
{
    readonly Queue<string> seen=[];
    DateTime next;
    public int Sent {get;private set;}
    public bool Allow(string key,DateTime now,bool enabled)
    {
        if(!enabled||key.Length==0||now<next||seen.Contains(key))return false;
        if(seen.Count>=64)seen.Dequeue();
        seen.Enqueue(key);
        Sent++;next=now.AddSeconds(60);return true;
    }
}
