package main

import (
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestProductMount(t *testing.T) {
	const site = "https://ember.example.com"
	for _, ok := range []string{site, site + "/ember", site + "/prod/web-app", "http://127.0.0.1:17863/ember"} {
		if !validOrigin(ok) {
			t.Fatalf("unexpected invalid base %s", ok)
		}
	}
	for _, bad := range []string{"http://ember.example.com", site + "/..", site + "/a//b", site + "/a%2fb", site + "/app?key=a", site + "/app#part", "https://u:p@test.com/ember"} {
		if validOrigin(bad) {
			t.Fatalf("unexpected valid base %s", bad)
		}
	}
	f := fixture(t)
	f.origin = site + "/ember"
	f.route = f.server.routes()
	f.cookie = nil
	b, err := os.ReadFile(filepath.Join(f.dir, "admin-login.txt"))
	if err != nil {
		t.Fatal(err)
	}
	admin := strings.Fields(string(b))
	f.call("POST", "admin/login", credentials{admin[0], admin[1]}, 200)
	if f.cookie == nil || f.cookie.Path != "/ember/api/admin/" || !f.cookie.Secure || !f.cookie.HttpOnly || f.cookie.Name != "ember_ops" {
		t.Fatal("wrong admin cookie scope")
	}
	if f.call("GET", "admin/session", nil, 200)["SignedIn"] != true {
		t.Fatal("session")
	}
	if f.call("GET", "admin/payment", nil, 200)["Callback"] != f.origin+"/api/payment/epay/notify" {
		t.Fatal("callback outside product")
	}
	f.call("GET", "me", nil, 200)
	for path, want := range map[string]int{"/api/pricing": 404, "/health": 404, "/tavern/api/pricing": 404, "/ember/health": 200, "/ember/api/pricing": 200, "/ember/admin": 302, "/ember/admin/": 200, "/ember/admin/admin.js": 200, "/ember/payment/return": 200} {
		r := httptest.NewRequest("GET", site+path, nil)
		w := httptest.NewRecorder()
		f.route.ServeHTTP(w, r)
		if w.Code != want || want == 302 && w.Header().Get("Location") != "/ember/admin/" {
			t.Fatalf("%s: %d", path, w.Code)
		}
	}
	for origin, want := range map[string]int{site: http.StatusOK, "https://other.example.com": http.StatusForbidden} {
		r := httptest.NewRequest("POST", f.origin+"/api/admin/logout", strings.NewReader("{}"))
		r.AddCookie(f.cookie)
		r.Header.Set("Origin", origin)
		r.Header.Set("X-Ember", "admin")
		w := httptest.NewRecorder()
		f.route.ServeHTTP(w, r)
		if w.Code != want {
			t.Fatalf("origin %s got %d", origin, w.Code)
		}
	}
}
