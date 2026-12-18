package main

import (
	"database/sql"
	"encoding/json"
	"io"
	"net/http"
	"net/url"
	"path/filepath"
	"strings"
	"testing"
)

func (f *rig) gift(fen int) {
	f.Helper()
	u, _ := f.find(f.db, 2)
	x := data{"Action": "gift", "Revision": u.Revision, "RequestID": token(16), "Note": "测试余额", "Amount": fen}
	f.call("PATCH", "admin/users/2", x, 200)
	f.call("PATCH", "admin/users/2", x, 409)
	x["Revision"] = u.Revision + 1
	f.call("PATCH", "admin/users/2", x, 409)
}
func (f *rig) wallet() int64 {
	f.Helper()
	u, e := f.find(f.db, 2)
	if e != nil {
		f.Fatal(e)
	}
	return u.BalanceNano
}
func fakeAI(body string) *http.Response {
	return &http.Response{StatusCode: 200, Body: io.NopCloser(strings.NewReader(body))}
}
func input(quote any) data {
	return data{"Quote": quote, "RequestID": token(16), "Turn": data{"Snapshot": data{}, "Question": "怎么选择武器？"}}
}

func TestTokenBilling(t *testing.T) {
	f := fixture(t)
	if e := f.importAI(token(24)); e != nil {
		t.Fatal(e)
	}
	first := f.call("GET", "me", nil, 200)
	if first["MinRecharge"] != float64(100) || first["Metered"] != true || first["Model"] != sol {
		t.Fatal(first)
	}
	calls := 0
	f.client.Transport = mockAPI(func(req *http.Request) (*http.Response, error) {
		calls++
		var payload data
		if err := json.NewDecoder(req.Body).Decode(&payload); err != nil || payload["model"] != sol {
			t.Fatal("model mismatch")
		}
		if strings.Contains(payload["input"].(string), "Quote") {
			t.Fatal("private fields sent upstream")
		}
		return fakeAI(`{"output_text":"买下第一张","usage":{"input_tokens":1000,"input_tokens_details":{"cached_tokens":400},"output_tokens":50,"total_tokens":1050}}`), nil
	})
	x := input(first["Quote"])
	f.call("POST", "ember/analyze", x, 402)
	f.gift(100)
	f.call("POST", "ember/coach", x["Turn"], 403)
	f.call("POST", "ember/analyze", input("stale"), 409)
	if calls != 0 || f.wallet() != 1_000_000_000 {
		t.Fatal("billed a blocked request")
	}
	r := f.call("POST", "ember/analyze", x, 200)
	const solFee = 600*1000 + 400*50 + 50*5000
	if r["FeeNano"] != float64(solFee) || f.wallet() != 1_000_000_000-solFee || r["CachedTokens"] != float64(400) {
		t.Fatal(r)
	}
	f.call("POST", "ember/analyze", x, 409)
	if calls != 1 {
		t.Fatal("replayed provider call")
	}
	f.call("POST", "model", data{"Choice": "premium"}, 200)
	f.call("POST", "ember/analyze", input(first["Quote"]), 409)
	a := defaults()
	a.Enabled = true
	a.Protocol = "chat"
	f.call("PUT", "admin/ai", data{"Value": a, "Revision": 1}, 200)
	next := f.call("GET", "me", nil, 200)
	if next["Model"] != astra || next["Tokens"] != float64(1050) || next["SpentNano"] != float64(solFee) {
		t.Fatal(next)
	}
	f.client.Transport = mockAPI(func(req *http.Request) (*http.Response, error) {
		if req.URL.Path != "/v1/chat/completions" {
			t.Fatal("chat protocol")
		}
		// The saved price may change while one answer is in flight.
		a.PremiumRate.Input = 3000
		f.call("PUT", "admin/ai", data{"Value": a, "Revision": 2}, 200)
		f.call("POST", "ember/analyze", input(next["Quote"]), 429)
		return fakeAI(`{"choices":[{"message":{"content":"上本"},"finish_reason":"stop"}],"usage":{"prompt_tokens":1000,"prompt_tokens_details":{"cached_tokens":400},"completion_tokens":50}}`), nil
	})
	reply := f.call("POST", "ember/analyze", input(next["Quote"]), 200)
	if reply["FeeNano"] != float64(solFee*2) || reply["Model"] != astra || f.wallet() != 1_000_000_000-solFee*3 {
		t.Fatal(reply)
	}
	f.call("POST", "ember/analyze", input(next["Quote"]), 409)
	ledger := f.call("GET", "ledger", nil, 200)
	items := ledger["Items"].([]any)
	if len(items) != 3 || items[0].(data)["InputRate"] != float64(2000) || items[0].(data)["DeltaNano"] != float64(-solFee*2) {
		t.Fatal(items)
	}
	if f.call("GET", "admin/summary", nil, 200)["SpentNano"] != float64(3*solFee) {
		t.Fatal("summary mismatch")
	}
	f.call("GET", "admin/ledger?q=测试", nil, 200)
	f.call("GET", "admin/users?tier=funded", nil, 200)
	f.call("GET", "admin/usage", nil, 200)
	a.StandardRate.Cache = 0
	f.call("PUT", "admin/ai", data{"Value": a, "Revision": 3}, 400)
}
func TestBadUsageDoesNotBill(t *testing.T) {
	f := fixture(t)
	if e := f.importAI(token(24)); e != nil {
		t.Fatal(e)
	}
	f.gift(100)
	for _, b := range []string{
		`{"output_text":"no usage"}`,
		`{"status":"incomplete","output_text":"short","usage":{"input_tokens":1,"output_tokens":1}}`,
		`{"output_text":"invalid","usage":{"input_tokens":1,"output_tokens":1,"total_tokens":1}}`,
		`{"output_text":"invalid","usage":{"input_tokens":1,"output_tokens":1,"input_tokens_details":{"cached_tokens":2}}}`,
		`{"output_text":"invalid","usage":{"input_tokens":200,"output_tokens":-1}}`,
		`{"output_text":"invalid","usage":{"input_tokens":9999999999999,"output_tokens":1}}`,
		`{"output_text":"invalid","usage":{"input_tokens":12,"output_tokens":1001}}`,
		`{"output_text":"invalid","usage":{"input_tokens":12,"output_tokens":0}}`,
		`{"usage":{"input_tokens":60,"output_tokens":1}}`,
	} {
		f.client.Transport = mockAPI(func(*http.Request) (*http.Response, error) { return fakeAI(b), nil })
		f.call("POST", "ember/analyze", input(defaults().quote("standard")), 502)
	}
	var hold int64
	if err := f.db.QueryRow("SELECT sum(reserved) FROM meter").Scan(&hold); err != nil || hold != 0 || f.wallet() != 100*nanoPerFen {
		t.Fatal("reservation leak", err)
	}
	if f.call("GET", "ledger", nil, 200)["Total"] != float64(1) {
		t.Fatal("spurious fee")
	}
}

func TestOneYuanAndHighVolume(t *testing.T) {
	f := fixture(t)
	if err := f.importAI(token(32)); err != nil {
		t.Fatal(err)
	}
	p := pricing()
	p.Enabled = true
	p.Gateway = "https://pay.example.invalid"
	p.Merchant = "9876"
	p.Key = token(26)
	p.Wxpay = false
	if err := f.writeSetting(1, "pay", 0, p); err != nil {
		t.Fatal(err)
	}
	rate := f.call("GET", "pricing", nil, 200)
	if len(rate) != 8 || rate["Alipay"] != true || rate["Wxpay"] != false || rate["Pay"] != true || rate["MinRecharge"] != float64(100) {
		t.Fatal("public rates mismatch")
	}
	order := data{"Tier": "topup", "ExpectedAmount": 100, "Method": "wxpay", "RequestID": token(16)}
	f.call("POST", "orders", order, 400)
	order["Method"] = "alipay"
	result := f.call("POST", "orders", order, 200)
	checkout, e := url.Parse(result["URL"].(string))
	if e != nil || checkout.Query().Get("money") != "1.00" || f.wallet() != 0 {
		t.Fatal("checkout should be unpaid")
	}
	v := url.Values{"pid": {"9876"}, "out_trade_no": {result["ID"].(string)}, "type": {"alipay"}, "money": {"1.00"}, "trade_status": {"TRADE_SUCCESS"}, "trade_no": {"OK1"}}
	v.Set("sign", sign(v, p.Key))
	if !f.applyReceipt(v) || !f.applyReceipt(v) || f.wallet() != 1_000_000_000 {
		t.Fatal("one-yuan credit")
	}
	q := defaults().quote("standard")
	calls := 0
	f.client.Transport = mockAPI(func(*http.Request) (*http.Response, error) {
		calls++
		return fakeAI(`{"output_text":"OK","usage":{"input_tokens":999,"input_tokens_details":{"cached_tokens":201},"output_tokens":800}}`), nil
	})
	const per = 798*1000 + 201*50 + 800*5000
	for f.wallet() > 10_000_000 {
		f.clockValue += 5
		f.call("POST", "ember/analyze", input(q), 200)
		if f.wallet() != int64(1_000_000_000-calls*per) {
			t.Fatal("rounding or balance drift")
		}
		if calls > 220 {
			t.Fatal("billing stalled")
		}
	}
	for f.wallet() >= 7_000_000 {
		f.clockValue += 5
		f.call("POST", "ember/analyze", input(q), 200)
	}
	before := calls
	for i := 0; i < 5; i++ {
		f.clockValue += 5
		f.call("POST", "ember/analyze", input(q), 402)
	}
	var sum int64
	if e = f.db.QueryRow("SELECT sum(delta) FROM ledger WHERE owner=2").Scan(&sum); e != nil || sum != f.wallet() || sum < 0 || calls != before || calls < 200 {
		t.Fatal("wallet recheck failed", sum, calls)
	}
	if f.call("GET", "ledger?page=2", nil, 200)["Total"] != float64(calls+1) {
		t.Fatal("ledger pagination")
	}
}

func TestPreWalletUpgrade(t *testing.T) {
	dir := t.TempDir()
	if _, err := loadKey(dir); err != nil {
		t.Fatal(err)
	}
	db, e := sql.Open("sqlite", filepath.Join(dir, "ember.db"))
	if e != nil {
		t.Fatal(e)
	}
	if _, e = db.Exec(strings.Replace(schema, ",'topup'", "", 1) + `INSERT INTO users(id,name,password,admin,created) VALUES(1,'admin',X'00',1,1),(2,'member',X'00',0,1); INSERT INTO orders(id,owner,tier,method,amount,days,created,merchant,receipt_key,request_id) VALUES('pending',2,'premium','wxpay',990,3,1,'78',X'0102','keep-me');`); e != nil {
		t.Fatal(e)
	}
	db.Close()
	s, e := openStore(dir, "https://ember.example.com")
	if e != nil {
		t.Fatal(e)
	}
	defer s.db.Close()
	var count int
	if err := s.db.QueryRow("SELECT count(*) FROM orders WHERE id='pending' AND request_id='keep-me' AND receipt_key=X'0102'").Scan(&count); err != nil || count != 1 {
		t.Fatal("old order lost", err)
	}
	id, key := token(16), token(24)
	cipher, e := s.seal("receipt:"+id, gateway{"https://example.com", key})
	if e != nil {
		t.Fatal(e)
	}
	if _, e = s.db.Exec("INSERT INTO orders(id,owner,tier,method,amount,days,created,merchant,receipt_key,request_id) VALUES(?,2,'premium','wxpay',990,3,1,'78',?,?)", id, cipher, token(16)); e != nil {
		t.Fatal(e)
	}
	if e = migrateWallet(s.db); e != nil {
		t.Fatal(e)
	}
	v := url.Values{"pid": {"78"}, "out_trade_no": {id}, "type": {"wxpay"}, "money": {"9.90"}, "trade_status": {"TRADE_SUCCESS"}, "trade_no": {"R1"}}
	v.Set("sign", sign(v, key))
	if !s.applyReceipt(v) || !s.applyReceipt(v) {
		t.Fatal("legacy receipt failed")
	}
	u, _ := s.find(s.db, 2)
	if u.Tier != "premium" || u.BalanceNano != 0 || u.Premium > s.now()+3*day {
		t.Fatal(u)
	}
}
