package main

import (
	"fmt"
	"golang.org/x/crypto/bcrypt"
	"net/http"
	"strconv"
	"strings"
	"time"
)

func (s *server) startOfDay() int64 {
	z := time.FixedZone("CST", 8*3600)
	t := s.clock().In(z)
	return time.Date(t.Year(), t.Month(), t.Day(), 0, 0, 0, 0, z).Unix()
}
func (s *server) summary(w http.ResponseWriter, r *http.Request, u user) {
	a := defaults()
	p := pricing()
	if _, e := s.settings(s.db, "ai", &a); e != nil {
		fault(w)
		return
	}
	if _, e := s.settings(s.db, "pay", &p); e != nil {
		fault(w)
		return
	}
	var users, standard, premium, blocked, requests, paid, gross, failed int64
	e := s.db.QueryRow("SELECT count(*),COALESCE(sum(blocked=0 AND standard>? AND premium<=?),0),COALESCE(sum(blocked=0 AND premium>?),0),COALESCE(sum(blocked),0) FROM users WHERE admin=0", s.now(), s.now(), s.now()).Scan(&users, &standard, &premium, &blocked)
	if e != nil {
		fault(w)
		return
	}
	start := s.startOfDay()
	if s.db.QueryRow("SELECT count(*),COALESCE(sum(status>=400),0) FROM usage WHERE created>=?", start).Scan(&requests, &failed) != nil || s.db.QueryRow("SELECT count(*),COALESCE(sum(amount),0) FROM orders WHERE paid>=? AND tier='topup'", start).Scan(&paid, &gross) != nil {
		fault(w)
		return
	}
	var balances, spent, tokens int64
	if s.db.QueryRow("SELECT COALESCE(sum(balance),0) FROM wallets").Scan(&balances) != nil || s.db.QueryRow("SELECT COALESCE(sum(m.fee),0),COALESCE(sum(m.tokens_in+m.tokens_out),0) FROM ledger l JOIN meter m ON m.usage_id=l.usage_id WHERE l.created>=?", start).Scan(&spent, &tokens) != nil {
		fault(w)
		return
	}
	reply(w, 200, data{"Users": users, "BalanceNano": balances, "SpentNano": spent, "Tokens": tokens, "Standard": standard, "Premium": premium, "Blocked": blocked, "Requests": requests, "Failed": failed, "Paid": paid, "Gross": gross, "AI": a.Enabled && a.Key != "", "Pay": s.canCharge(p), "StandardModel": a.StandardModel, "PremiumModel": a.PremiumModel, "StandardRate": a.StandardRate, "PremiumRate": a.PremiumRate})
}
func (s *server) users(w http.ResponseWriter, r *http.Request, _ user) {
	q := strings.TrimSpace(r.URL.Query().Get("q"))
	if len(q) > 240 {
		reject(w, 400, "搜索词太长")
		return
	}
	filter := " WHERE u.admin=0 AND (instr(lower(u.name),lower(?))>0 OR CAST(u.id AS TEXT)=?)"
	args := []any{q, q}
	switch r.URL.Query().Get("tier") {
	case "funded":
		filter += " AND EXISTS(SELECT 1 FROM wallets w WHERE w.owner=u.id AND w.balance>0)"
	case "blocked":
		filter += " AND u.blocked=1"
	case "premium":
		filter += " AND u.blocked=0 AND u.premium>?"
		args = append(args, s.now())
	case "standard":
		filter += " AND u.blocked=0 AND u.premium<=? AND u.standard>?"
		args = append(args, s.now(), s.now())
	case "free":
		filter += " AND u.blocked=0 AND u.premium<=? AND u.standard<=?"
		args = append(args, s.now(), s.now())
	}
	var count int
	if s.db.QueryRow("SELECT count(*) FROM users u"+filter, args...).Scan(&count) != nil {
		fault(w)
		return
	}
	size, offset := pages(r)
	rows, e := s.db.Query("SELECT "+fields+" FROM users u"+filter+" ORDER BY u.id DESC LIMIT ? OFFSET ?", append(args, size, offset)...)
	if e != nil {
		fault(w)
		return
	}
	defer rows.Close()
	users := []user{}
	for rows.Next() {
		u, err := readUser(rows, s.now())
		if err != nil {
			fault(w)
			return
		}
		users = append(users, u)
	}
	if rows.Err() != nil {
		fault(w)
		return
	}
	reply(w, 200, data{"Items": users, "Total": count})
}
func (s *server) createUser(w http.ResponseWriter, r *http.Request, a user) {
	var x credentials
	if !read(w, r, &x) {
		return
	}
	x.Name = strings.TrimSpace(x.Name)
	id, ok := s.register(w, x, a.ID)
	if !ok {
		return
	}
	reply(w, 201, data{"ID": id})
}
func (s *server) editUser(w http.ResponseWriter, r *http.Request, actor user) {
	var x struct {
		Action, Tier, Password string
		Days, Revision, Amount int
		RequestID, Note        string
	}
	if !read(w, r, &x) {
		return
	}
	id, e := strconv.ParseInt(r.PathValue("id"), 10, 64)
	if e != nil || id <= 0 {
		reject(w, 400, "用户编号错误")
		return
	}
	var hash []byte
	if x.Action == "reset" {
		if !validPassword(x.Password) {
			reject(w, 400, "新密码需 10–72 字节")
			return
		}
		hash, e = bcrypt.GenerateFromPassword([]byte(x.Password), bcrypt.DefaultCost)
		if e != nil {
			fault(w)
			return
		}
	}
	tx, e := s.db.Begin()
	if e != nil {
		fault(w)
		return
	}
	defer tx.Rollback()
	target, e := s.find(tx, id)
	if e != nil || target.Admin {
		reject(w, 404, "未找到该用户")
		return
	}
	if target.Revision != x.Revision {
		reject(w, 409, conflict.Error())
		return
	}
	action := ""
	info := fmt.Sprintf("%s (#%d)", target.Name, target.ID)
	switch x.Action {
	case "gift":
		x.Note = strings.TrimSpace(x.Note)
		if !orderPattern.MatchString(x.RequestID) || x.Amount < 1 || x.Amount > maxRecharge || x.Note == "" || len(x.Note) > 180 {
			reject(w, 400, "请填写 0.01 至 10000 元的赠送金额和用途")
			return
		}
		action = "赠送余额"
		info += " ¥" + money(x.Amount) + " " + x.Note
		if _, e = s.post(tx, id, "gift", x.RequestID, x.Note, int64(x.Amount)*nanoPerFen, nil); e != nil {
			reject(w, 409, "无法重复入账，请刷新后检查余额")
			return
		}
		_, e = tx.Exec("UPDATE users SET revision=revision+1 WHERE id=?", id)
	case "revoke":
		action = "撤销旧版会员时间"
		e = s.grant(tx, target, "free", 0)
	case "block", "unblock":
		action = "停用账号"
		if x.Action == "unblock" {
			action = "恢复账号"
		}
		_, e = tx.Exec("UPDATE users SET blocked=?,revision=revision+1 WHERE id=?", x.Action == "block", id)
	case "reset":
		action = "重置密码"
		_, e = tx.Exec("UPDATE users SET password=?,revision=revision+1 WHERE id=?", hash, id)
	case "logout":
		action = "撤销登录"
		_, e = tx.Exec("UPDATE users SET revision=revision+1 WHERE id=?", id)
	default:
		reject(w, 400, "请选择有效的操作")
		return
	}
	if e != nil {
		fault(w)
		return
	}
	if x.Action == "block" || x.Action == "reset" || x.Action == "logout" {
		if _, e = tx.Exec("DELETE FROM sessions WHERE user_id=?", id); e != nil {
			fault(w)
			return
		}
	}
	if s.audit(tx, actor.ID, action, info) != nil || tx.Commit() != nil {
		fault(w)
		return
	}
	reply(w, 200, data{"OK": true})
}
func (s *server) log(w http.ResponseWriter, r *http.Request, _ user)   { s.rows(w, r, "activity", 0) }
func (s *server) usage(w http.ResponseWriter, r *http.Request, _ user) { s.rows(w, r, "usage", 0) }
func (s *server) orders(w http.ResponseWriter, r *http.Request, u user) {
	owner := u.ID
	if u.Admin {
		owner = 0
	}
	s.rows(w, r, "orders", owner)
}
func (s *server) rows(w http.ResponseWriter, r *http.Request, kind string, owner int64) {
	selection := map[string]string{"usage": "t.id ID,u.name Name,t.model Model,t.tier Tier,t.created Created,t.elapsed Elapsed,t.status Status,m.tokens_in InputTokens,m.cached CachedTokens,m.tokens_out OutputTokens,m.fee FeeNano,m.rate_in InputRate,m.rate_cache CacheRate,m.rate_out OutputRate",
		"ledger":   "t.id ID,u.name Name,t.kind Kind,t.delta DeltaNano,t.balance BalanceNano,t.created Created,t.ref Ref,t.note Note,a.model Model,m.tokens_in InputTokens,m.cached CachedTokens,m.tokens_out OutputTokens,m.rate_in InputRate,m.rate_cache CacheRate,m.rate_out OutputRate",
		"activity": "t.id ID,COALESCE(u.name,'本机管理命令') Name,t.action Action,t.detail Detail,t.created Created",
		"orders":   "t.id ID,u.name Name,t.tier Tier,t.created Created,t.paid Paid,t.method Method,t.days Days,t.amount Amount,COALESCE(t.reference,'') Reference"}[kind]
	key := "owner"
	if kind == "activity" {
		key = "actor"
	}
	query := " FROM " + kind + " t LEFT JOIN users u ON u.id=t." + key
	if kind == "usage" {
		query += " LEFT JOIN meter m ON m.usage_id=t.id"
	}
	if kind == "ledger" {
		query += " LEFT JOIN meter m ON m.usage_id=t.usage_id LEFT JOIN usage a ON a.id=t.usage_id"
	}
	query += " WHERE 1=1"
	args := []any{}
	if owner != 0 {
		query += " AND t.owner=?"
		args = append(args, owner)
	}
	q := strings.TrimSpace(r.URL.Query().Get("q"))
	if q != "" {
		if len(q) > 250 {
			reject(w, 400, "搜索词太长")
			return
		}
		query += " AND (instr(lower(u.name),lower(?))>0 OR CAST(t.id AS TEXT)=?"
		args = append(args, q, q)
		if kind == "ledger" {
			query += " OR t.ref=?"
			args = append(args, q)
		}
		if kind == "orders" {
			query += " OR t.reference=?"
			args = append(args, q)
		}
		query += ")"
	}
	if kind == "orders" {
		switch r.URL.Query().Get("status") {
		case "paid":
			query += " AND t.paid>0"
		case "pending":
			query += " AND t.paid=0"
		}
	}
	var n int
	if s.db.QueryRow("SELECT count(*)"+query, args...).Scan(&n) != nil {
		fault(w)
		return
	}
	size, start := pages(r)
	rows, e := s.db.Query("SELECT "+selection+query+" ORDER BY t.created DESC,t.rowid DESC LIMIT ? OFFSET ?", append(args, size, start)...)
	if e != nil {
		fault(w)
		return
	}
	defer rows.Close()
	items := []data{}
	cols, e := rows.Columns()
	if e != nil {
		fault(w)
		return
	}
	for rows.Next() {
		pointers := make([]any, len(cols))
		values := make([]any, len(cols))
		for i := range pointers {
			pointers[i] = &values[i]
		}
		if rows.Scan(pointers...) != nil {
			fault(w)
			return
		}
		item := data{}
		for i, k := range cols {
			item[k] = values[i]
		}
		items = append(items, item)
	}
	if rows.Err() != nil {
		fault(w)
		return
	}
	reply(w, 200, data{"Items": items, "Total": n})
}
