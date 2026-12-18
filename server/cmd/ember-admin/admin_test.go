package main

import (
	"bytes"
	"crypto/rand"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"net/http/httptest"
	"net/url"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"sync/atomic"
	"testing"
	"time"
)

type rig struct {
	*testing.T
	*server
	route      http.Handler
	cookie     *http.Cookie
	bearer     string
	clockValue int64
}

func fixture(t *testing.T) *rig {
	app, e := openStore(t.TempDir(), "https://ember.example.com")
	if e != nil {
		t.Fatal(e)
	}
	t.Cleanup(func() { app.db.Close() })
	f := &rig{T: t, server: app, clockValue: time.Now().Unix()}
	app.clock = func() time.Time { return time.Unix(f.clockValue, 0) }
	f.route = app.routes()
	login, e := os.ReadFile(filepath.Join(app.dir, "admin-login.txt"))
	if e != nil {
		t.Fatal(e)
	}
	auth := strings.Fields(string(login))
	f.call("POST", "admin/login", credentials{auth[0], auth[1]}, 200)
	f.bearer = f.call("POST", "register", credentials{"开荒测试员", "Test-Account-2026"}, 200)["Token"].(string)
	return f
}
func (f *rig) call(method, path string, body any, want int) data {
	f.Helper()
	b, _ := json.Marshal(body)
	r := httptest.NewRequest(method, f.origin+"/api/"+path, bytes.NewReader(b))
	r.Header.Set("Content-Type", "application/json")
	if strings.HasPrefix(path, "admin/") {
		r.Header.Set("X-Ember", "admin")
		if f.cookie != nil {
			r.AddCookie(f.cookie)
		}
	} else if f.bearer != "" {
		r.Header.Set("Authorization", "Bearer "+f.bearer)
	}
	w := httptest.NewRecorder()
	f.route.ServeHTTP(w, r)
	if path == "admin/login" && len(w.Result().Cookies()) > 0 {
		f.cookie = w.Result().Cookies()[0]
	}
	if w.Code != want {
		f.Fatalf("%s %s got %d want %d: %.180s", method, path, w.Code, want, w.Body.String())
	}
	var result data
	if json.Unmarshal(w.Body.Bytes(), &result) != nil {
		f.Fatal("bad JSON")
	}
	return result
}
func (f *rig) edit(action, tier string, days int) {
	f.Helper()
	u, e := f.find(f.db, 2)
	if e != nil {
		f.Fatal(e)
	}
	if action == "grant" {
		// Seed still-valid pre-0.4 memberships. The admin API no longer sells or grants them.
		tx, err := f.db.Begin()
		if err != nil {
			f.Fatal(err)
		}
		defer tx.Rollback()
		if err = f.grant(tx, u, tier, days); err != nil {
			f.Fatal(err)
		}
		if err = tx.Commit(); err != nil {
			f.Fatal(err)
		}
		return
	}
	f.call("PATCH", "admin/users/2", data{"Action": action, "Tier": tier, "Days": days, "Revision": u.Revision}, 200)
}

type mockAPI func(*http.Request) (*http.Response, error)

func (m mockAPI) RoundTrip(r *http.Request) (*http.Response, error) { return m(r) }
func TestTierRouting(t *testing.T) {
	f := fixture(t)
	if !f.cookie.HttpOnly || !f.cookie.Secure || f.cookie.SameSite != http.SameSiteStrictMode {
		t.Fatal("admin cookie")
	}
	key := token(28)
	if e := f.importAI(key); e != nil {
		t.Fatal(e)
	}
	got := f.call("GET", "admin/ai", nil, 200)
	raw, _ := json.Marshal(got)
	if strings.Contains(string(raw), key) || got["HasKey"] != true {
		t.Fatal("secret exposure")
	}
	q := data{"Snapshot": data{}, "Question": "如何购买？"}
	f.call("POST", "ember/coach", q, 403)
	f.call("POST", "ember/coach", data{"Snapshot": data{}, "Model": astra, "Question": "ask"}, 400)
	f.call("POST", "register", data{"Name": "玩家008", "Password": "test-123456", "Tier": "premium"}, 400)
	attempts := 0
	f.client.Transport = mockAPI(func(req *http.Request) (*http.Response, error) {
		attempts++
		if req.URL.String() != "https://ai.midcode.cc/v1/responses" || req.Header.Get("Authorization") != "Bearer "+key {
			t.Fatal("provider params")
		}
		var payload data
		if e := json.NewDecoder(req.Body).Decode(&payload); e != nil {
			t.Fatal(e)
		}
		if strings.Contains(payload["input"].(string), "开荒测试员") {
			t.Fatal("identity leakage")
		}
		return &http.Response{StatusCode: 200, Body: io.NopCloser(strings.NewReader(fmt.Sprintf("{\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"used %s\"}]}]}", payload["model"])))}, nil
	})
	f.edit("grant", "standard", 7)
	check := func(want string) {
		t.Helper()
		if a := f.call("POST", "ember/coach", q, 200); a["Answer"] != "used "+want || a["Model"] != want {
			t.Fatal(a)
		}
	}
	check(sol)
	f.edit("grant", "premium", 3)
	check(astra)
	f.clockValue += 3 * day
	check(sol)
	f.clockValue += 7 * day
	f.call("POST", "ember/coach", q, 403)
	f.call("GET", "admin/me", nil, 401)
	login, e := os.ReadFile(filepath.Join(f.dir, "admin-login.txt"))
	if e != nil {
		t.Fatal(e)
	}
	auth := strings.Fields(string(login))
	f.call("POST", "admin/login", credentials{auth[0], auth[1]}, 200)
	f.edit("grant", "premium", 1)
	f.edit("block", "", 0)
	f.call("GET", "me", nil, 401)
	f.call("POST", "ember/coach", q, 401)
	f.edit("unblock", "", 0)
	f.call("GET", "me", nil, 401)
	if attempts != 3 {
		t.Fatal("unexpected calls")
	}
	f.call("PATCH", "admin/users/2", data{"Revision": 1, "Action": "grant", "Tier": "premium", "Days": 25}, 409)
	cfg := defaults()
	cfg.Enabled = true
	cfg.Endpoint = "https://other.example.com/v1"
	f.call("PUT", "admin/ai", data{"Revision": 1, "Value": cfg}, 400)
	f.call("PUT", "admin/ai", data{"Revision": 0, "Value": defaults()}, 409)
	f.call("GET", "admin/usage", nil, 200)
}
func TestAccessAndLimits(t *testing.T) {
	f := fixture(t)
	a := defaults()
	a.Key = token(14)
	a.Enabled = true
	a.StandardLimit = 1
	f.call("PUT", "admin/ai", data{"Revision": 0, "Value": a}, 200)
	f.edit("grant", "standard", 7)
	q := data{"Snapshot": data{}, "Question": "test"}
	f.client.Transport = mockAPI(func(r *http.Request) (*http.Response, error) {
		return &http.Response{StatusCode: 200, Body: io.NopCloser(strings.NewReader("{\"output_text\":\"ok\"}"))}, nil
	})
	f.call("POST", "ember/coach", q, 200)
	f.call("POST", "ember/coach", q, 429)
	f.clockValue += day
	f.call("POST", "ember/coach", q, 200)
	f.call("POST", "password", data{"Old": "Test-Account-2026", "New": "new-secret11"}, 200)
	f.call("GET", "me", nil, 401)
	f.call("POST", "login", credentials{"开荒测试员", "Test-Account-2026"}, 401)
	f.call("POST", "login", credentials{"开荒测试员", "new-secret11"}, 200)
	f.cookie = nil
	f.call("GET", "admin/summary", nil, 401)
}
func TestEpay(t *testing.T) {
	f := fixture(t)
	p := pricing()
	if p.Enabled || p.StandardPrice != 0 || p.PremiumPrice != 0 {
		t.Fatal("payment defaults")
	}
	newRequest := func(method, tier string, amount int) data {
		return data{"RequestID": token(16), "Tier": tier, "Method": method, "ExpectedDays": 0, "ExpectedAmount": amount}
	}
	req := newRequest("alipay", "topup", 990)
	f.call("POST", "orders", req, 409)
	p.Enabled = true
	p.Merchant = "671001"
	p.Gateway = "https://pay.example.net"
	p.Key = token(32)
	p.Alipay = false
	p.Wxpay = false
	f.call("PUT", "admin/payment", data{"Revision": 0, "Value": p}, 400)
	p.Alipay = true
	p.Wxpay = true
	f.call("PUT", "admin/payment", data{"Revision": 0, "Value": p}, 200)
	f.call("POST", "orders", newRequest("alipay", "standard", 1), 409)
	for _, amount := range []int{-1, 0, 1, 99, 1000001} {
		f.call("POST", "orders", newRequest("wxpay", "topup", amount), 400)
	}
	first := f.call("POST", "orders", req, 200)
	if f.call("POST", "orders", req, 200)["ID"] != first["ID"] {
		t.Fatal("duplicate order")
	}
	req["ExpectedAmount"] = 100
	f.call("POST", "orders", req, 409)
	req["ExpectedAmount"] = 990
	original := f.origin
	f.origin = "http://127.0.0.1:17863"
	if f.canCharge(p) {
		t.Fatal("payment must be disabled when running locally")
	}
	f.origin = original
	second := f.call("POST", "orders", newRequest("wxpay", "topup", 2990), 200)
	checkoutURL, _ := url.Parse(first["URL"].(string))
	v := checkoutURL.Query()
	if v.Get("sign") != sign(v, p.Key) || v.Get("money") != "9.90" || checkoutURL.Path != "/submit.php" || v.Get("notify_url") != f.origin+"/api/payment/epay/notify" {
		t.Fatal("checkout")
	}
	callback := func(id any, method, money, trade string) url.Values {
		v := url.Values{"type": {method}, "money": {money}, "out_trade_no": {id.(string)}, "pid": {p.Merchant}, "trade_no": {trade}, "trade_status": {"TRADE_SUCCESS"}, "sign_type": {"MD5"}}
		v.Set("sign", sign(v, p.Key))
		return v
	}
	valid := callback(first["ID"], "alipay", "9.90", "R100")
	if f.applyReceipt(callback(first["ID"], "wxpay", "9.90", "R100")) || f.applyReceipt(callback(first["ID"], "alipay", "1", "R100")) {
		t.Fatal("invalid amount or channel")
	}
	invalid := callback(first["ID"], "alipay", "9.90", "R100")
	invalid.Set("sign", token(16))
	if f.applyReceipt(invalid) {
		t.Fatal("forgery")
	}
	valid.Add("money", "9.90")
	if f.applyReceipt(valid) {
		t.Fatal("duplicate fields")
	}
	valid.Set("money", "9.90")
	var wg sync.WaitGroup
	var failures atomic.Int32
	for i := 0; i < 16; i++ {
		wg.Add(1)
		go func() {
			defer wg.Done()
			if !f.applyReceipt(valid) {
				failures.Add(1)
			}
		}()
	}
	wg.Wait()
	u, _ := f.find(f.db, 2)
	if failures.Load() > 0 || u.BalanceNano != 990*nanoPerFen || u.Standard != 0 {
		t.Fatal("duplicate receipt")
	}
	if f.applyReceipt(callback(second["ID"], "wxpay", "29.90", "R100")) {
		t.Fatal("reused reference")
	}
	saved := p
	saved.Key = token(19)
	saved.Enabled = false
	f.call("PUT", "admin/payment", data{"Revision": 1, "Value": saved}, 200)
	req2 := callback(second["ID"], "wxpay", "29.90", "R101")
	r := httptest.NewRequest("POST", f.origin+"/api/payment/epay/notify", strings.NewReader(req2.Encode()))
	r.Header.Set("Content-Type", "application/x-www-form-urlencoded")
	w := httptest.NewRecorder()
	f.route.ServeHTTP(w, r)
	if w.Code != 200 || w.Body.String() != "success" {
		t.Fatal("callback after rotation", w.Code)
	}
	u, _ = f.find(f.db, 2)
	if u.BalanceNano != (990+2990)*nanoPerFen || u.Tier != "free" {
		t.Fatal("wallet amount")
	}
	f.call("POST", "orders", req, 409)
	if f.call("GET", "ledger", nil, 200)["Total"] != float64(2) {
		t.Fatal("wallet entries")
	}
	if f.call("GET", "orders", nil, 200)["Total"] != float64(2) {
		t.Fatal("order count")
	}
	f.bearer = f.call("POST", "register", credentials{"没有订单", "Password-78789"}, 200)["Token"].(string)
	if f.call("GET", "ledger", nil, 200)["Total"] != float64(0) {
		t.Fatal("other user's ledger")
	}
	if f.call("GET", "orders", nil, 200)["Total"] != float64(0) {
		t.Fatal("other user's orders")
	}
}
func TestEncryptedRestart(t *testing.T) {
	dir := t.TempDir()
	s, e := openStore(dir, "http://127.0.0.1:17863")
	if e != nil {
		t.Fatal(e)
	}
	x := make([]byte, 32)
	rand.Read(x)
	key := fmt.Sprintf("%x", x)
	if e = s.importAI(key); e != nil {
		t.Fatal(e)
	}
	s.db.Close()
	b, _ := os.ReadFile(filepath.Join(dir, "ember.db"))
	if bytes.Contains(b, []byte(key)) {
		t.Fatal("plaintext API key")
	}
	s, e = openStore(dir, "http://127.0.0.1:17863")
	if e != nil {
		t.Fatal(e)
	}
	defer s.db.Close()
	var a AI
	if _, e = s.settings(s.db, "ai", &a); e != nil || a.Key != key {
		t.Fatal("key restore")
	}
}
