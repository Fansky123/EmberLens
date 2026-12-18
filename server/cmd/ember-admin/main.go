package main

import (
	"context"
	"embed"
	"encoding/json"
	"flag"
	"fmt"
	"io"
	"log"
	"mime"
	"net"
	"net/http"
	"net/url"
	"os"
	"os/signal"
	"path/filepath"
	"regexp"
	"strconv"
	"strings"
	"syscall"
	"time"

	"golang.org/x/crypto/bcrypt"
)

//go:embed web/*
var files embed.FS

type data = map[string]any

func reply(w http.ResponseWriter, code int, value any) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(code)
	_ = json.NewEncoder(w).Encode(value)
}
func reject(w http.ResponseWriter, code int, message string) { reply(w, code, data{"error": message}) }
func fault(w http.ResponseWriter)                            { reject(w, 500, "数据暂时不可用，请稍后重试") }
func read(w http.ResponseWriter, r *http.Request, v any) bool {
	mimeType, _, _ := mime.ParseMediaType(r.Header.Get("Content-Type"))
	if mimeType != "application/json" {
		reject(w, 415, "请求需要 JSON 格式")
		return false
	}
	d := json.NewDecoder(http.MaxBytesReader(w, r.Body, 96<<10))
	d.DisallowUnknownFields()
	if d.Decode(v) != nil || d.Decode(new(any)) != io.EOF {
		reject(w, 400, "请检查提交的字段和格式")
		return false
	}
	return true
}
func ip(r *http.Request) string {
	host, _, _ := net.SplitHostPort(r.RemoteAddr)
	if net.ParseIP(host).IsLoopback() {
		if v := net.ParseIP(r.Header.Get("X-Real-IP")); v != nil {
			return v.String()
		}
	}
	return host
}
func (s *server) allow(key string, limit int, period int64) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	now := s.now()
	if len(s.hits) > 4096 {
		for k, b := range s.hits {
			if b.start+3600 < now {
				delete(s.hits, k)
			}
		}
	}
	b := s.hits[key]
	if now-b.start >= period {
		b = bucket{start: now}
	}
	b.n++
	s.hits[key] = b
	return b.n <= limit
}

// The configured URL is the public base, including any product mount point.
// Browsers send just scheme and authority in Origin, even below a subpath.
var basePath = regexp.MustCompile(`^(/[a-zA-Z0-9_-]+)*$`)

func validOrigin(raw string) bool {
	u, err := url.Parse(raw)
	if err != nil || u.Hostname() == "" || u.User != nil || u.RawQuery != "" || u.ForceQuery ||
		u.Fragment != "" || strings.Contains(raw, "#") || u.RawPath != "" || !basePath.MatchString(u.Path) {
		return false
	}
	return u.Scheme == "https" || (u.Scheme == "http" && net.ParseIP(u.Hostname()).IsLoopback())
}

func (s *server) routes() http.Handler {
	originURL, _ := url.Parse(s.origin)
	webOrigin := originURL.Scheme + "://" + originURL.Host
	base := originURL.Path
	mux := http.NewServeMux()
	redirectAdmin := func(w http.ResponseWriter, r *http.Request) { http.Redirect(w, r, base+"/admin/", http.StatusFound) }
	mux.HandleFunc("GET /{$}", redirectAdmin)
	mux.HandleFunc("GET /admin", redirectAdmin)
	mux.HandleFunc("GET /health", func(w http.ResponseWriter, r *http.Request) {
		if s.db.Ping() != nil {
			fault(w)
			return
		}
		reply(w, 200, data{"ok": true})
	})
	mux.HandleFunc("GET /admin/", func(w http.ResponseWriter, r *http.Request) {
		file := strings.TrimPrefix(r.URL.Path, "/admin/")
		if file == "" {
			file = "index.html"
		}
		b, e := files.ReadFile("web/" + file)
		if e != nil {
			http.NotFound(w, r)
			return
		}
		w.Header().Set("Content-Type", mime.TypeByExtension(filepath.Ext(file)))
		_, _ = w.Write(b)
	})
	mux.HandleFunc("GET /payment/return", func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Content-Type", "text/html; charset=utf-8")
		fmt.Fprint(w, "<!doctype html><html lang=zh-CN><meta charset=utf-8><meta name=viewport content='width=device-width, initial-scale=1'><title>焰镜</title><h2>返回焰镜</h2><p>请回到客户端刷新余额和订单。实际结果以支付平台通知为准。</p></html>")
	})
	mux.HandleFunc("GET /api/payment/epay/notify", s.notify)
	mux.HandleFunc("POST /api/payment/epay/notify", s.notify)
	mux.HandleFunc("GET /api/pricing", s.publicRates)
	mux.HandleFunc("POST /api/register", s.login)
	mux.HandleFunc("POST /api/login", s.login)
	mux.HandleFunc("POST /api/admin/login", s.login)
	type endpoint func(http.ResponseWriter, *http.Request, user)
	private := func(pattern string, h endpoint) {
		admin := strings.Contains(pattern, " /api/admin/")
		mux.HandleFunc(pattern, func(w http.ResponseWriter, r *http.Request) {
			u, ok := s.signedIn(r, admin)
			if !ok {
				reject(w, 401, "账号已停用或登录已过期")
				return
			}
			h(w, r, u)
		})
	}
	private("GET /api/me", s.profile)
	private("POST /api/logout", s.logout)
	private("POST /api/password", s.password)
	private("POST /api/ember/coach", s.coach)
	private("POST /api/model", s.choose)
	private("POST /api/ember/analyze", s.analyze)
	private("GET /api/ledger", s.ledger)
	private("GET /api/admin/ledger", s.ledger)
	private("POST /api/orders", s.checkout)
	private("GET /api/orders", s.orders)
	mux.HandleFunc("GET /api/admin/session", func(w http.ResponseWriter, r *http.Request) {
		u, ok := s.signedIn(r, true)
		if !ok {
			reply(w, 200, data{"SignedIn": false})
			return
		}
		reply(w, 200, data{"SignedIn": true, "Name": u.Name})
	})
	private("GET /api/admin/me", func(w http.ResponseWriter, r *http.Request, u user) { reply(w, 200, u) })
	private("POST /api/admin/logout", s.logout)
	private("POST /api/admin/password", s.password)
	private("GET /api/admin/summary", s.summary)
	private("GET /api/admin/users", s.users)
	private("POST /api/admin/users", s.createUser)
	private("PATCH /api/admin/users/{id}", s.editUser)
	private("GET /api/admin/usage", s.usage)
	private("GET /api/admin/orders", s.orders)
	private("GET /api/admin/log", s.log)
	private("GET /api/admin/ai", s.aiSettings)
	private("PUT /api/admin/ai", s.aiSettings)
	private("POST /api/admin/ai/test", s.testAI)
	private("GET /api/admin/payment", s.paySettings)
	private("PUT /api/admin/payment", s.paySettings)
	handler := http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Cache-Control", "private, no-store")
		w.Header().Set("X-Content-Type-Options", "nosniff")
		w.Header().Set("X-Frame-Options", "DENY")
		w.Header().Set("Referrer-Policy", "no-referrer")
		w.Header().Set("Content-Security-Policy", "default-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'")
		if !strings.EqualFold(r.Host, originURL.Host) {
			reject(w, 400, "请使用后台配置的访问地址")
			return
		}
		if r.Method != "GET" && r.Method != "HEAD" && r.URL.Path != "/api/payment/epay/notify" {
			o := r.Header.Get("Origin")
			if o != "" && o != webOrigin || strings.HasPrefix(r.URL.Path, "/api/admin/") && r.Header.Get("X-Ember") != "admin" {
				reject(w, 403, "请从本后台提交")
				return
			}
		}
		mux.ServeHTTP(w, r)
	})
	if base != "" {
		return http.StripPrefix(base, handler)
	}
	return handler
}

const cookieName = "ember_ops"

func sessionToken(r *http.Request, admin bool) string {
	if admin {
		cookie, e := r.Cookie(cookieName)
		if e != nil {
			return ""
		}
		return cookie.Value
	}
	v := r.Header.Get("Authorization")
	if !strings.HasPrefix(v, "Bearer ") {
		return ""
	}
	return v[7:]
}
func (s *server) cookie(w http.ResponseWriter, value string, age int) {
	u, _ := url.Parse(s.origin)
	http.SetCookie(w, &http.Cookie{Name: cookieName, Value: value, Path: u.Path + "/api/admin/", MaxAge: age, HttpOnly: true, Secure: u.Scheme == "https", SameSite: http.SameSiteStrictMode})
}

var namePattern = regexp.MustCompile("^[a-zA-Z0-9\\p{Han}_.@+-]{3,60}$")

func validPassword(v string) bool { return len(v) >= 10 && len(v) <= 72 && strings.TrimSpace(v) != "" }

type credentials struct{ Name, Password string }

func (s *server) register(w http.ResponseWriter, input credentials, admin int64) (int64, bool) {
	if !namePattern.MatchString(input.Name) || !validPassword(input.Password) {
		reject(w, 400, "账号需 3–60 个字符，密码需 10–72 字节")
		return 0, false
	}
	hash, err := bcrypt.GenerateFromPassword([]byte(input.Password), bcrypt.DefaultCost)
	if err != nil {
		fault(w)
		return 0, false
	}
	tx, err := s.db.Begin()
	if err != nil {
		fault(w)
		return 0, false
	}
	defer tx.Rollback()
	result, err := tx.Exec("INSERT OR IGNORE INTO users(name,password,created) VALUES(?,?,?)", input.Name, hash, s.now())
	if err != nil {
		fault(w)
		return 0, false
	}
	if n, _ := result.RowsAffected(); n != 1 {
		reject(w, 409, "此账号已被使用")
		return 0, false
	}
	id, _ := result.LastInsertId()
	if admin != 0 {
		if err = s.audit(tx, admin, "创建用户", input.Name); err != nil {
			fault(w)
			return 0, false
		}
	}
	if err = tx.Commit(); err != nil {
		fault(w)
		return 0, false
	}
	return id, true
}
func (s *server) login(w http.ResponseWriter, r *http.Request) {
	admin := r.URL.Path == "/api/admin/login"
	create := r.URL.Path == "/api/register"
	if !s.allow("auth:"+ip(r), 30, 60) || create && !s.allow("signup:"+ip(r), 10, 3600) {
		reject(w, 429, "操作频繁，请稍后再试")
		return
	}
	var x credentials
	if !read(w, r, &x) {
		return
	}
	x.Name = strings.TrimSpace(x.Name)
	var id int64
	if create {
		match, ok := s.register(w, x, 0)
		if !ok {
			return
		}
		id = match
	} else {
		var hash []byte
		e := s.db.QueryRow("SELECT id,password FROM users WHERE name=? AND admin=? AND blocked=0", x.Name, admin).Scan(&id, &hash)
		if e != nil || bcrypt.CompareHashAndPassword(hash, []byte(x.Password)) != nil {
			reject(w, 401, "账号或密码错误，或该账号已停用")
			return
		}
	}
	t := token(32)
	age := int64(30 * day)
	if admin {
		age = 8 * 3600
	}
	tx, e := s.db.Begin()
	if e != nil {
		fault(w)
		return
	}
	defer tx.Rollback()
	if _, e = tx.Exec("DELETE FROM sessions WHERE expires<=?", s.now()); e != nil {
		fault(w)
		return
	}
	if _, e = tx.Exec("INSERT INTO sessions(token,user_id,expires,admin) VALUES(?,?,?,?)", digest(t), id, s.now()+age, admin); e != nil {
		fault(w)
		return
	}
	if _, e = tx.Exec("UPDATE users SET last_login=? WHERE id=?", s.now(), id); e != nil {
		fault(w)
		return
	}
	if admin {
		if e = s.audit(tx, id, "登录后台", ""); e != nil {
			fault(w)
			return
		}
	}
	if e = tx.Commit(); e != nil {
		fault(w)
		return
	}
	if admin {
		s.cookie(w, t, int(age))
		reply(w, 200, data{"OK": true})
	} else {
		reply(w, 200, data{"Token": t})
	}
}
func (s *server) signedIn(r *http.Request, admin bool) (user, bool) {
	t := sessionToken(r, admin)
	if len(t) != 64 {
		return user{}, false
	}
	now := s.now()
	u, e := readUser(s.db.QueryRow("SELECT "+fields+" FROM users u JOIN sessions s ON s.user_id=u.id WHERE s.token=? AND s.expires>? AND s.admin=?", digest(t), now, admin), now)
	if e != nil || u.Blocked || u.Admin != admin {
		return user{}, false
	}
	return u, true
}
func (s *server) logout(w http.ResponseWriter, r *http.Request, u user) {
	if _, e := s.db.Exec("DELETE FROM sessions WHERE token=?", digest(sessionToken(r, u.Admin))); e != nil {
		fault(w)
		return
	}
	if u.Admin {
		s.cookie(w, "", -1)
	}
	reply(w, 200, data{"OK": true})
}
func (s *server) password(w http.ResponseWriter, r *http.Request, u user) {
	var x struct{ Old, New string }
	if !read(w, r, &x) {
		return
	}
	if !s.allow(fmt.Sprintf("password:%d", u.ID), 8, 300) {
		reject(w, 429, "请稍后再试")
		return
	}
	if !validPassword(x.New) || x.New == x.Old {
		reject(w, 400, "请使用不同的 10–72 字节密码")
		return
	}
	var hash []byte
	if s.db.QueryRow("SELECT password FROM users WHERE id=?", u.ID).Scan(&hash) != nil || bcrypt.CompareHashAndPassword(hash, []byte(x.Old)) != nil {
		reject(w, 400, "原密码错误")
		return
	}
	next, e := bcrypt.GenerateFromPassword([]byte(x.New), bcrypt.DefaultCost)
	if e != nil {
		fault(w)
		return
	}
	tx, e := s.db.Begin()
	if e != nil {
		fault(w)
		return
	}
	defer tx.Rollback()
	res, e := tx.Exec("UPDATE users SET password=?,revision=revision+1 WHERE id=? AND password=?", next, u.ID, hash)
	if e != nil {
		fault(w)
		return
	}
	if n, _ := res.RowsAffected(); n != 1 {
		reject(w, 409, conflict.Error())
		return
	}
	if _, e = tx.Exec("DELETE FROM sessions WHERE user_id=?", u.ID); e != nil {
		fault(w)
		return
	}
	if u.Admin {
		if e = s.audit(tx, u.ID, "修改管理员密码", "所有会话已失效"); e != nil {
			fault(w)
			return
		}
	}
	if tx.Commit() != nil {
		fault(w)
		return
	}
	if u.Admin {
		_ = os.Remove(filepath.Join(s.dir, "admin-login.txt"))
		s.cookie(w, "", -1)
	}
	reply(w, 200, data{"OK": true})
}
func pages(r *http.Request) (int, int) {
	p, _ := strconv.Atoi(r.URL.Query().Get("page"))
	p = max(1, min(1000000, p))
	return 20, (p - 1) * 20
}
func main() {
	root := os.Getenv("LOCALAPPDATA")
	if root == "" {
		root, _ = os.UserConfigDir()
	}
	listen := flag.String("listen", "127.0.0.1:17863", "监听地址")
	origin := flag.String("origin", "", "外部 HTTPS 地址")
	dir := flag.String("data", filepath.Join(root, "EmberLensOps"), "管理端私有数据目录")
	vaultFile := flag.String("vault-file", "", "外部提供的 32 字节主密钥文件，可使用 systemd 凭据")
	importKey := flag.Bool("import-midcode", false, "从标准输入导入 MIDCODE 密钥，仅本机执行")
	flag.Parse()
	if *origin == "" {
		*origin = "http://" + *listen
	}
	*origin = strings.TrimRight(*origin, "/")
	if !validOrigin(*origin) {
		log.Fatal("非回环访问需要明确指定 HTTPS 的 -origin")
	}
	app, e := openStoreWithVault(*dir, *origin, *vaultFile)
	if e != nil {
		log.Fatal(e)
	}
	defer app.db.Close()
	if *importKey {
		b, e := io.ReadAll(io.LimitReader(os.Stdin, 4097))
		if e != nil || len(b) > 4096 {
			log.Fatal("导入数据无效")
		}
		if e = app.importAI(string(b)); e != nil {
			log.Fatal(e)
		}
		fmt.Println("已加密保存 MIDCODE 密钥")
		return
	}
	srv := &http.Server{Addr: *listen, Handler: app.routes(), ReadHeaderTimeout: 6 * time.Second, ReadTimeout: 12 * time.Second, WriteTimeout: 60 * time.Second, IdleTimeout: 60 * time.Second, MaxHeaderBytes: 16384}
	ctx, cancel := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer cancel()
	stopped := make(chan struct{})
	go func() {
		defer close(stopped)
		<-ctx.Done()
		shutdown, stop := context.WithTimeout(context.Background(), 55*time.Second)
		defer stop()
		_ = srv.Shutdown(shutdown)
	}()
	listener, err := net.Listen("tcp", *listen)
	if err != nil {
		log.Fatal(err)
	}
	fmt.Println("焰镜后台", *origin+"/admin/", "数据目录", *dir)
	if e = srv.Serve(listener); e != nil && e != http.ErrServerClosed {
		log.Fatal(e)
	}
	cancel()
	<-stopped
}
