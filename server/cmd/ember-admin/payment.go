package main

import (
	"crypto/md5"
	"crypto/subtle"
	"database/sql"
	"encoding/hex"
	"fmt"
	"net/http"
	"net/url"
	"regexp"
	"sort"
	"strconv"
	"strings"
)

var pidPattern = regexp.MustCompile("^[0-9]{1,24}$")
var orderPattern = regexp.MustCompile("^[a-f0-9]{32}$")
var tradePattern = regexp.MustCompile("^[-a-zA-Z0-9_.:]{1,120}$")
var moneyPattern = regexp.MustCompile("^[0-9]{1,8}([.][0-9]{1,2})?$")

func tierName(v string) string {
	return map[string]string{"standard": "普通会员", "premium": "高级会员", "free": "按量计费", "topup": "余额充值"}[v]
}
func (s *server) canCharge(p Pay) bool {
	return p.Enabled && strings.HasPrefix(s.origin, "https://") && p.Gateway != "" && p.Merchant != "" && p.Key != "" && (p.Alipay || p.Wxpay)
}
func (s *server) paySettings(w http.ResponseWriter, r *http.Request, u user) {
	p := pricing()
	rev, e := s.settings(s.db, "pay", &p)
	if e != nil {
		fault(w)
		return
	}
	if r.Method == "GET" {
		p.Enabled = s.canCharge(p)
		has := p.Key != ""
		p.Key = ""
		reply(w, 200, data{"Value": p, "Revision": rev, "HasKey": has, "Callback": s.origin + "/api/payment/epay/notify", "Public": strings.HasPrefix(s.origin, "https://")})
		return
	}
	var x struct {
		Value    Pay
		Revision int
		ClearKey bool
	}
	if !read(w, r, &x) {
		return
	}
	if x.Revision != rev {
		reject(w, 409, conflict.Error())
		return
	}
	v := x.Value
	v.Gateway = strings.TrimSuffix(strings.TrimRight(strings.TrimSpace(v.Gateway), "/"), "/submit.php")
	v.Merchant = strings.TrimSpace(v.Merchant)
	v.Days, v.StandardPrice, v.PremiumPrice = 0, 0, 0
	if v.Gateway != "" && !endpoint(v.Gateway) || v.Merchant != "" && !pidPattern.MatchString(v.Merchant) {
		reject(w, 400, "请使用 HTTPS 网关和数字商户号")
		return
	}
	if x.ClearKey {
		v.Key = ""
	} else if v.Key == "" {
		if p.Key != "" && (p.Gateway != v.Gateway || p.Merchant != v.Merchant) {
			reject(w, 400, "网关或商户号已改变，请重新填写支付密钥或清除旧值")
			return
		}
		v.Key = p.Key
	}
	if v.Key != "" && !validSecret(v.Key) {
		reject(w, 400, "支付密钥格式有误")
		return
	}
	if v.Enabled {
		if !strings.HasPrefix(s.origin, "https://") {
			reject(w, 400, "先为后台配置公网 HTTPS 回调地址")
			return
		}
		if v.Key == "" || v.Gateway == "" || v.Merchant == "" || (!v.Alipay && !v.Wxpay) {
			reject(w, 400, "开启收款需要商户信息和至少一个支付方式")
			return
		}
	}
	s.saveSetting(w, u, "pay", rev, v)
}

// The legacy EPay submit.php protocol signs unescaped, nonempty sorted fields.
func sign(v url.Values, key string) string {
	fields := []string{}
	for k := range v {
		if k != "sign" && k != "sign_type" && v.Get(k) != "" {
			fields = append(fields, k)
		}
	}
	sort.Strings(fields)
	for i, k := range fields {
		fields[i] = k + "=" + v.Get(k)
	}
	sum := md5.Sum([]byte(strings.Join(fields, "&") + key))
	return hex.EncodeToString(sum[:])
}
func money(cents int) string { return fmt.Sprintf("%d.%02d", cents/100, cents%100) }
func cents(s string) int {
	if !moneyPattern.MatchString(s) {
		return -1
	}
	yuan, fen, _ := strings.Cut(s, ".")
	unit, _ := strconv.Atoi(yuan)
	minor, _ := strconv.Atoi((fen + "00")[:2])
	return unit*100 + minor
}

type gateway struct{ URL, Secret string }
type order struct {
	id, tier, merchant, method string
	owner, paid                int64
	amount, days               int
	ref                        string
	enc                        []byte
}

const orderSelect = "SELECT id,tier,merchant,method,owner,paid,amount,days,COALESCE(reference,''),receipt_key FROM orders "

func loadOrder(r row) (o order, e error) {
	e = r.Scan(&o.id, &o.tier, &o.merchant, &o.method, &o.owner, &o.paid, &o.amount, &o.days, &o.ref, &o.enc)
	return
}
func (s *server) checkout(w http.ResponseWriter, r *http.Request, u user) {
	var req struct {
		Tier, Method, RequestID      string
		ExpectedAmount, ExpectedDays int
	}
	if !read(w, r, &req) {
		return
	}
	if !s.allow("order:"+strconv.FormatInt(u.ID, 10), 18, 60) {
		reject(w, 429, "下单频繁，请稍后再试")
		return
	}
	if req.Tier != "topup" || req.ExpectedDays != 0 {
		reject(w, 409, "会员套餐已停售，请升级客户端后按金额充值")
		return
	}
	if !orderPattern.MatchString(req.RequestID) || req.ExpectedAmount < minRecharge || req.ExpectedAmount > maxRecharge {
		reject(w, 400, "请输入 1 至 10000 元的充值金额，最多两位小数")
		return
	}
	tx, e := s.db.Begin()
	if e != nil {
		fault(w)
		return
	}
	defer tx.Rollback()
	p := pricing()
	if _, e = s.settings(tx, "pay", &p); e != nil {
		fault(w)
		return
	}
	if !s.canCharge(p) {
		reject(w, 409, "平台尚未开启收款，请联系管理员")
		return
	}
	if !(req.Method == "alipay" && p.Alipay || req.Method == "wxpay" && p.Wxpay) {
		reject(w, 400, "该支付方式暂未开放")
		return
	}
	o, e := loadOrder(tx.QueryRow(orderSelect+"WHERE owner=? AND request_id=?", u.ID, req.RequestID))
	g := gateway{p.Gateway, p.Key}
	if e == sql.ErrNoRows {
		o = order{id: token(16), owner: u.ID, method: req.Method, tier: "topup", merchant: p.Merchant, amount: req.ExpectedAmount}
		o.enc, e = s.seal("receipt:"+o.id, g)
		if e != nil {
			fault(w)
			return
		}
		_, e = tx.Exec("INSERT INTO orders(id,owner,tier,method,amount,days,created,merchant,receipt_key,request_id) VALUES(?,?,?,?,?,?,?,?,?,?)",
			o.id, o.owner, o.tier, o.method, o.amount, o.days, s.now(), o.merchant, o.enc, req.RequestID)
		if e != nil {
			fault(w)
			return
		}
	} else if e != nil {
		fault(w)
		return
	} else {
		if o.paid > 0 || o.tier != req.Tier || o.method != req.Method || o.merchant != p.Merchant || o.amount != req.ExpectedAmount || o.days != req.ExpectedDays {
			reject(w, 409, "请刷新订单后重试")
			return
		}
		if s.unseal("receipt:"+o.id, o.enc, &g) != nil {
			fault(w)
			return
		}
	}
	if tx.Commit() != nil {
		fault(w)
		return
	}
	values := url.Values{"pid": {o.merchant}, "type": {o.method}, "out_trade_no": {o.id}, "money": {money(o.amount)},
		"notify_url": {s.origin + "/api/payment/epay/notify"}, "return_url": {s.origin + "/payment/return"}, "name": {"焰镜" + tierName(o.tier)}}
	values.Set("sign", sign(values, g.Secret))
	values.Set("sign_type", "MD5")
	reply(w, 200, data{"ID": o.id, "Amount": o.amount, "Days": o.days, "URL": g.URL + "/submit.php?" + values.Encode()})
}

var paramPattern = regexp.MustCompile("^[a-zA-Z0-9_]+$")

func (s *server) notify(w http.ResponseWriter, r *http.Request) {
	w.Header().Set("Content-Type", "text/plain; charset=utf-8")
	r.Body = http.MaxBytesReader(w, r.Body, 16384)
	if r.ParseForm() != nil || !s.applyReceipt(r.Form) {
		w.WriteHeader(400)
		fmt.Fprint(w, "fail")
		return
	}
	fmt.Fprint(w, "success")
}
func (s *server) applyReceipt(v url.Values) bool {
	for k, values := range v {
		if len(values) != 1 || !paramPattern.MatchString(k) || strings.ContainsAny(values[0], "&\r\n\x00") {
			return false
		}
	}
	id := v.Get("out_trade_no")
	ref := v.Get("trade_no")
	if !orderPattern.MatchString(id) || !tradePattern.MatchString(ref) || v.Get("trade_status") != "TRADE_SUCCESS" || len(v.Get("sign")) != 32 || (v.Get("sign_type") != "" && v.Get("sign_type") != "MD5") {
		return false
	}
	tx, e := s.db.Begin()
	if e != nil {
		return false
	}
	defer tx.Rollback()
	o, e := loadOrder(tx.QueryRow(orderSelect+"WHERE id=?", id))
	if e != nil || o.merchant != v.Get("pid") || o.method != v.Get("type") || o.amount != cents(v.Get("money")) {
		return false
	}
	var g gateway
	if s.unseal("receipt:"+o.id, o.enc, &g) != nil || g.Secret == "" || subtle.ConstantTimeCompare([]byte(sign(v, g.Secret)), []byte(strings.ToLower(v.Get("sign")))) != 1 {
		return false
	}
	if o.paid > 0 {
		return o.ref == ref
	}
	res, e := tx.Exec("UPDATE orders SET reference=?,paid=? WHERE id=? AND paid=0", ref, s.now(), id)
	if e != nil {
		return false
	}
	if n, _ := res.RowsAffected(); n != 1 {
		return false
	}
	account, e := s.find(tx, o.owner)
	if e != nil || account.Admin {
		return false
	}
	action := "旧订单开通"
	if o.tier == "topup" {
		if o.amount < minRecharge || o.amount > maxRecharge || o.days != 0 {
			return false
		}
		if _, e = s.post(tx, account.ID, "recharge", o.id, o.method, int64(o.amount)*nanoPerFen, nil); e != nil {
			return false
		}
		action = "充值到账"
	} else if s.grant(tx, account, o.tier, o.days) != nil {
		return false
	}
	if s.audit(tx, account.ID, action, tierName(o.tier)+" ¥"+money(o.amount)+" "+o.id) != nil {
		return false
	}
	return tx.Commit() == nil
}
