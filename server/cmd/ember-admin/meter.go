package main

import (
	"fmt"
	"net/http"
	"strconv"
	"strings"
	"time"

	"ember/coach/internal/game"
)

type usageDetail struct {
	Cached int64 `json:"cached_tokens"`
}
type providerUsage struct {
	Input         *int64       `json:"input_tokens"`
	Output        *int64       `json:"output_tokens"`
	InputDetails  *usageDetail `json:"input_tokens_details"`
	Prompt        *int64       `json:"prompt_tokens"`
	Completion    *int64       `json:"completion_tokens"`
	PromptDetails *usageDetail `json:"prompt_tokens_details"`
	Total         *int64       `json:"total_tokens"`
}
type tokens struct{ Input, Cache, Output int64 }

func (u *providerUsage) counts(protocol string, inputBound int64) (tokens, bool) {
	if u == nil {
		return tokens{}, false
	}
	in, out, details := u.Input, u.Output, u.InputDetails
	if protocol == "chat" {
		in, out, details = u.Prompt, u.Completion, u.PromptDetails
	}
	if in == nil || out == nil || *in < 1 || *in > inputBound || *out < 1 || *out > maxOutput {
		return tokens{}, false
	}
	t := tokens{Input: *in, Output: *out}
	if details != nil {
		t.Cache = details.Cached
	}
	if t.Cache < 0 || t.Cache > t.Input || u.Total != nil && *u.Total != t.Input+t.Output {
		return tokens{}, false
	}
	return t, true
}
func (v Rates) cost(t tokens) int64 {
	return (t.Input-t.Cache)*v.Input + t.Cache*v.Cache + t.Output*v.Output
}

type analysis struct {
	RequestID, Quote string
	Turn             game.Turn
}
type ticket struct {
	id, owner, bound, hold int64
	tier, model            string
	rates                  Rates
	config                 AI
}

func (s *server) reserve(w http.ResponseWriter, u user, x analysis) (ticket, bool) {
	var t ticket
	tx, e := s.db.Begin()
	if e != nil {
		fault(w)
		return t, false
	}
	defer tx.Rollback()
	current, e := s.find(tx, u.ID)
	if e != nil || current.Blocked || current.Admin || current.Tier != "free" {
		reject(w, 409, "账号状态已改变，请刷新余额")
		return t, false
	}
	a := defaults()
	if _, e = s.settings(tx, "ai", &a); e != nil {
		fault(w)
		return t, false
	}
	t.owner, t.tier, t.config = current.ID, current.Choice, a
	t.model, _ = a.model(t.tier)
	t.rates = a.rate(t.tier)
	if !a.Enabled || a.Key == "" || !t.rates.valid() || t.model == "" {
		reject(w, 503, "平台 AI 暂不可用，仍可使用离线教练")
		return t, false
	}
	if x.Quote != a.quote(t.tier) {
		reject(w, 409, "模型或单价已更新，请刷新并确认新价格")
		return t, false
	}
	var prior int
	var pending int64
	if e = tx.QueryRow("SELECT count(*) FROM meter WHERE owner=? AND request_id=?", u.ID, x.RequestID).Scan(&prior); e != nil {
		fault(w)
		return t, false
	}
	if prior != 0 {
		reject(w, 409, "该请求已处理，请查阅账单")
		return t, false
	}
	if e = tx.QueryRow("SELECT COALESCE(sum(reserved),0) FROM meter WHERE owner=? AND reserved>0 AND expires>?", u.ID, s.now()).Scan(&pending); e != nil {
		fault(w)
		return t, false
	}
	// Bound text tokens by UTF-8 bytes plus room for chat framing. This
	// reservation is never debited. The provider's actual counts settle it.
	text, sys := modelInput(x.Turn)
	t.bound = int64(len(text) + len(sys) + 512)
	t.hold = t.rates.cost(tokens{Input: t.bound, Output: maxOutput})
	if current.BalanceNano-pending < t.hold {
		reject(w, 402, fmt.Sprintf("余额不足，本轮需至少 ¥%d.%04d 可用余额，实际按 Token 扣费。请充值后重试。", (t.hold+99999)/1000000000, ((t.hold+99999)/100000)%10000))
		return t, false
	}
	now := s.now()
	e = tx.QueryRow("INSERT INTO usage(owner,tier,model,created) VALUES(?,?,?,?) RETURNING id", u.ID, t.tier, t.model, now).Scan(&t.id)
	if e == nil {
		_, e = tx.Exec("INSERT INTO meter(usage_id,owner,request_id,reserved,expires,rate_in,rate_cache,rate_out) VALUES(?,?,?,?,?,?,?,?)", t.id, u.ID, x.RequestID, t.hold, now+120, t.rates.Input, t.rates.Cache, t.rates.Output)
	}
	if e != nil || tx.Commit() != nil {
		fault(w)
		return t, false
	}
	return t, true
}

func (s *server) finish(t ticket, status int, elapsed int64, counts tokens) (int64, int64, error) {
	tx, e := s.db.Begin()
	if e != nil {
		return 0, 0, e
	}
	defer tx.Rollback()
	var charge, balance int64
	if status == 200 {
		charge = t.rates.cost(counts)
		if charge <= 0 || charge > t.hold {
			return 0, 0, conflict
		}
	} else {
		counts = tokens{}
	}
	res, e := tx.Exec("UPDATE meter SET reserved=0,tokens_in=?,cached=?,tokens_out=?,fee=? WHERE usage_id=? AND owner=? AND reserved=? AND expires>?", counts.Input, counts.Cache, counts.Output, charge, t.id, t.owner, t.hold, s.now())
	if e != nil {
		return 0, 0, e
	}
	if n, _ := res.RowsAffected(); n != 1 {
		return 0, 0, conflict
	}
	if _, e = tx.Exec("UPDATE usage SET status=?,elapsed=? WHERE id=?", status, elapsed, t.id); e != nil {
		return 0, 0, e
	}
	if charge > 0 {
		balance, e = s.post(tx, t.owner, "usage", strconv.FormatInt(t.id, 10), "焰镜", -charge, t.id)
		if e != nil {
			return 0, 0, e
		}
	}
	return charge, balance, tx.Commit()
}

// The metered API requires explicit acceptance of the selected model's
// current rates. Old clients can never turn a legacy auto-call into a debit.
func (s *server) analyze(w http.ResponseWriter, r *http.Request, u user) {
	var x analysis
	if !read(w, r, &x) {
		return
	}
	if !orderPattern.MatchString(x.RequestID) || !x.Turn.Valid() || strings.TrimSpace(x.Turn.Question) == "" {
		reject(w, 400, "未找到有效角色快照、问题或请求编号")
		return
	}
	if !s.startCall(w, u.ID) {
		return
	}
	defer s.endCall(u.ID)
	t, ok := s.reserve(w, u, x)
	if !ok {
		return
	}
	start := time.Now()
	answer, status, usage := s.generate(r.Context(), t.config, t.model, x.Turn)
	elapsed := time.Since(start).Milliseconds()
	msg := "模型未返回完整建议，本次未扣款"
	counts, valid := usage.counts(t.config.Protocol, t.bound)
	if status == 200 && !valid {
		status = 502
		msg = "上游未返回可核对的 Token 用量，本次未扣款"
	}
	if status == 200 {
		if current, ok := s.signedIn(r, false); !ok || current.ID != u.ID {
			status = 401
			msg = "登录状态已改变，本次未扣款"
		} else if r.Context().Err() != nil {
			status = 499
		}
	}
	charge, balance, e := s.finish(t, status, elapsed, counts)
	if e != nil {
		fault(w)
		return
	}
	if status != 200 {
		if status == 401 && valid {
			reject(w, 401, msg)
		} else {
			reject(w, 502, msg)
		}
		return
	}
	reply(w, 200, data{"Answer": answer, "Model": t.model, "Tier": t.tier, "Elapsed": elapsed, "FeeNano": charge, "BalanceNano": balance, "InputTokens": counts.Input, "CachedTokens": counts.Cache, "OutputTokens": counts.Output, "UsageID": t.id})
}
