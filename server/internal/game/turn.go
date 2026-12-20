package game

import (
	"encoding/json"
	"strings"
	"unicode/utf8"
)

// Only a selected, structured client summary is accepted. Raw game logs are not requested.
type Turn struct {
	Snapshot json.RawMessage
	Question string
}

func (t Turn) Valid() bool {
	raw := strings.TrimSpace(string(t.Snapshot))
	return len(raw) > 1 && len(raw) <= 60000 && raw[0] == '{' && json.Valid(t.Snapshot) && utf8.ValidString(t.Question) && len(t.Question) <= 8000 && strings.TrimSpace(t.Question) != ""
}

const Instructions = "你是焰镜的火炬之光：无限中文教练。依据给定快照，先给一条行动建议，再列收益、代价和验证办法。区分当前穿戴和候选。升级记录与百科条目不代表已连接。先根据已知数据回答，缺少关键数据时给出核对步骤。关注技能标签、预算、死亡、已计价比例与样本量。报价不是成交价，缺少价格不算零。不得凭编号编造词缀、天赋、掉落、价格或精确伤害。只讨论正常游戏玩法和游戏内交易。示例数据要说明。使用简体中文，纯文本，控制在400字内。"
