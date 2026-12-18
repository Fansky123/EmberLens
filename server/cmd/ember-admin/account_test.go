package main

import (
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestAdminAndPlayerSessions(t *testing.T) {
	f := fixture(t)
	if f.call("GET", "admin/session", nil, 200)["SignedIn"] != true {
		t.Fatal("missing admin cookie")
	}
	path := filepath.Join(f.dir, "admin-login.txt")
	b, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	admin := strings.Fields(string(b))
	next := token(12)
	f.call("POST", "admin/password", data{"Old": "wrong", "New": next}, 400)
	f.call("POST", "admin/password", data{"Old": admin[1], "New": next}, 200)
	if _, err = os.Stat(path); !os.IsNotExist(err) {
		t.Fatal("bootstrap password file remains")
	}
	if f.call("GET", "admin/session", nil, 200)["SignedIn"] != false {
		t.Fatal("old cookie retained")
	}
	f.call("GET", "admin/users", nil, 401)
	f.call("POST", "login", credentials{admin[0], next}, 401)
	f.call("POST", "admin/login", credentials{"开荒测试员", "Test-Account-2026"}, 401)
	f.call("POST", "admin/login", credentials{admin[0], next}, 200)
	f.call("GET", "me", nil, 200)
	f.call("PATCH", "admin/users/1", data{"Revision": 2, "Action": "block"}, 404)
	f.edit("logout", "", 0)
	f.call("GET", "me", nil, 401)
	f.bearer = f.call("POST", "login", credentials{"开荒测试员", "Test-Account-2026"}, 200)["Token"].(string)
	u, err := f.find(f.db, 2)
	if err != nil {
		t.Fatal(err)
	}
	pwd := token(20)
	f.call("PATCH", "admin/users/2", data{"Revision": u.Revision, "Action": "reset", "Password": pwd}, 200)
	f.call("GET", "me", nil, 401)
	f.call("POST", "login", credentials{"开荒测试员", "Test-Account-2026"}, 401)
	f.bearer = f.call("POST", "login", credentials{"开荒测试员", pwd}, 200)["Token"].(string)
	f.edit("grant", "premium", 10)
	if f.call("GET", "me", nil, 200)["Model"] != astra {
		t.Fatal("grant")
	}
	f.edit("revoke", "", 0)
	if result := f.call("GET", "me", nil, 200); result["Metered"] != true || result["Model"] != sol {
		t.Fatal("revoke")
	}
	for _, route := range []string{"admin/log", "admin/summary", "admin/usage", "admin/ledger", "admin/orders", "admin/users?q=测试", "admin/users?tier=free"} {
		result, _ := json.Marshal(f.call("GET", route, nil, 200))
		for _, secret := range []string{pwd, next, admin[1], f.bearer, f.cookie.Value} {
			if strings.Contains(string(result), secret) {
				t.Fatalf("sensitive data returned by %s", route)
			}
		}
	}
	f.call("POST", "admin/logout", data{}, 200)
	f.call("GET", "admin/summary", nil, 401)
	f.call("GET", "me", nil, 200)
	f.call("POST", "logout", data{}, 200)
	f.call("GET", "me", nil, 401)
}

func TestAdminTestAndMidRequestRevocation(t *testing.T) {
	f := fixture(t)
	a := defaults()
	a.Enabled = true
	a.Key = token(22)
	a.Protocol = "chat"
	f.call("PUT", "admin/ai", data{"Revision": 0, "Value": a}, 200)
	f.call("PUT", "admin/ai", data{"Revision": 0, "Value": a}, 409)
	f.client.Transport = mockAPI(func(req *http.Request) (*http.Response, error) {
		var v struct {
			Model    string
			Messages []struct{ Content string }
		}
		if e := json.NewDecoder(req.Body).Decode(&v); e != nil {
			return nil, e
		}
		if req.URL.Path != "/v1/chat/completions" || len(v.Messages) != 2 || !strings.Contains(v.Messages[1].Content, "虚构测试") {
			t.Fatal("chat protocol")
		}
		return &http.Response{StatusCode: 200, Body: io.NopCloser(strings.NewReader(fmt.Sprintf("{\"choices\":[{\"message\":{\"content\":\"%s\"}}]}", v.Model)))}, nil
	})
	for tier, m := range map[string]string{"standard": sol, "premium": astra} {
		answer := f.call("POST", "admin/ai/test", data{"Tier": tier}, 200)
		if answer["Answer"] != m {
			t.Fatalf("wrong test route %s", tier)
		}
	}
	f.edit("grant", "premium", 2)
	f.client.Transport = mockAPI(func(r *http.Request) (*http.Response, error) {
		f.edit("logout", "", 0)
		return &http.Response{StatusCode: 200, Body: io.NopCloser(strings.NewReader("{\"output_text\":\"must not reach revoked player\"}"))}, nil
	})
	f.call("POST", "ember/coach", data{"Snapshot": data{}, "Question": "如何选择技能？"}, 401)
}
