package main

import (
	"crypto/aes"
	"crypto/cipher"
	"crypto/rand"
	"crypto/sha256"
	"database/sql"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"net/http"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"time"

	"golang.org/x/crypto/bcrypt"
	_ "modernc.org/sqlite"
)

const schema = `
CREATE TABLE IF NOT EXISTS users(
 id INTEGER PRIMARY KEY, name TEXT UNIQUE COLLATE NOCASE NOT NULL, password BLOB NOT NULL,
 admin INTEGER DEFAULT 0 NOT NULL, blocked INTEGER DEFAULT 0 NOT NULL,
 standard INTEGER DEFAULT 0 NOT NULL, premium INTEGER DEFAULT 0 NOT NULL,
 created INTEGER NOT NULL, last_login INTEGER DEFAULT 0 NOT NULL, revision INTEGER DEFAULT 1 NOT NULL
);
CREATE TABLE IF NOT EXISTS sessions(
 token TEXT PRIMARY KEY, user_id INTEGER NOT NULL REFERENCES users(id), expires INTEGER NOT NULL, admin INTEGER NOT NULL
);
CREATE INDEX IF NOT EXISTS sessions_owner ON sessions(user_id);
CREATE TABLE IF NOT EXISTS settings(section TEXT PRIMARY KEY, revision INTEGER NOT NULL, content BLOB NOT NULL);
CREATE TABLE IF NOT EXISTS activity(id INTEGER PRIMARY KEY, actor INTEGER NOT NULL, action TEXT NOT NULL, detail TEXT NOT NULL, created INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS orders(
 id TEXT PRIMARY KEY, owner INTEGER NOT NULL REFERENCES users(id),
 tier TEXT NOT NULL CHECK(tier IN ('standard','premium','topup')), method TEXT NOT NULL,
 amount INTEGER NOT NULL CHECK(amount>0), days INTEGER NOT NULL, created INTEGER NOT NULL,
 paid INTEGER DEFAULT 0 NOT NULL, merchant TEXT NOT NULL, reference TEXT,
 receipt_key BLOB NOT NULL, request_id TEXT NOT NULL, UNIQUE(owner,request_id), UNIQUE(merchant,reference)
);
CREATE INDEX IF NOT EXISTS orders_by_owner ON orders(owner,created);
CREATE TABLE IF NOT EXISTS usage(
 id INTEGER PRIMARY KEY, owner INTEGER NOT NULL REFERENCES users(id), tier TEXT NOT NULL,
 model TEXT NOT NULL, created INTEGER NOT NULL, status INTEGER NOT NULL DEFAULT 0, elapsed INTEGER DEFAULT 0 NOT NULL
);
CREATE INDEX IF NOT EXISTS usage_by_owner ON usage(owner,created);
`
const sol = "gpt-6.2-sol"
const astra = "gpt-6.3-astra"
const day int64 = 86400

type AI struct {
	Enabled                                              bool
	Endpoint, Protocol, StandardModel, PremiumModel, Key string
	StandardLimit, PremiumLimit                          int
	StandardRate, PremiumRate                            Rates
}
type Pay struct {
	Enabled, Alipay, Wxpay      bool
	Gateway, Merchant, Key      string
	StandardPrice, PremiumPrice int
	Days                        int
}

func defaults() AI {
	return AI{Endpoint: "https://ai.midcode.cc/v1", Protocol: "responses", StandardModel: sol, PremiumModel: astra, StandardRate: Rates{Input: 1000, Cache: 50, Output: 5000}, PremiumRate: Rates{Input: 2000, Cache: 100, Output: 10000}}
}
func pricing() Pay { return Pay{Days: 30, Alipay: true, Wxpay: true} }

type server struct {
	db          *sql.DB
	dir, origin string
	vault       cipher.AEAD
	client      *http.Client
	clock       func() time.Time
	mu          sync.Mutex
	hits        map[string]bucket
	active      map[int64]bool
}
type bucket struct {
	start int64
	n     int
}

func token(bytes int) string {
	b := make([]byte, bytes)
	if _, e := rand.Read(b); e != nil {
		panic(e)
	}
	return hex.EncodeToString(b)
}
func digest(v string) string { return fmt.Sprintf("%x", sha256.Sum256([]byte(v))) }
func (s *server) now() int64 { return s.clock().Unix() }
func privateFile(path string, data []byte) error {
	f, e := os.OpenFile(path, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0600)
	if e != nil {
		return e
	}
	if _, e = f.Write(data); e != nil {
		f.Close()
		return e
	}
	return f.Close()
}
func loadKey(dir string) ([]byte, error) {
	p := filepath.Join(dir, "vault.key")
	b, err := os.ReadFile(p)
	if errors.Is(err, os.ErrNotExist) {
		if _, exist := os.Stat(filepath.Join(dir, "ember.db")); !errors.Is(exist, os.ErrNotExist) {
			return nil, errors.New("缺少原数据库的加密密钥，请恢复 vault.key")
		}
		key := make([]byte, 32)
		if _, err = rand.Read(key); err != nil {
			return nil, err
		}
		sealed, err := protect(key, false)
		if err != nil {
			return nil, err
		}
		return key, privateFile(p, sealed)
	}
	if err != nil || len(b) < 16 {
		return nil, errors.New("无法读取后台加密密钥")
	}
	return protect(b, true)
}
func openStore(dir, origin string) (*server, error) {
	return openStoreWithVault(dir, origin, "")
}
func openStoreWithVault(dir, origin, vaultFile string) (*server, error) {
	if err := os.MkdirAll(dir, 0700); err != nil {
		return nil, err
	}
	var data []byte
	var e error
	if vaultFile != "" {
		data, e = os.ReadFile(vaultFile)
		if e != nil || len(data) != 32 {
			return nil, errors.New("无法加载指定的 32 字节后台加密凭据")
		}
	} else {
		data, e = loadKey(dir)
	}
	if e != nil {
		return nil, e
	}
	defer clear(data)
	block, e := aes.NewCipher(data)
	if e != nil {
		return nil, e
	}
	vault, e := cipher.NewGCM(block)
	if e != nil {
		return nil, e
	}
	db, e := sql.Open("sqlite", filepath.Join(dir, "ember.db"))
	if e != nil {
		return nil, e
	}
	db.SetMaxOpenConns(1)
	db.SetMaxIdleConns(1)
	if _, e = db.Exec("PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000; PRAGMA journal_mode=WAL;" + schema); e != nil {
		db.Close()
		return nil, e
	}
	s := &server{db: db, dir: dir, origin: origin, vault: vault, clock: time.Now, hits: map[string]bucket{}, active: map[int64]bool{},
		client: &http.Client{Timeout: 48 * time.Second, CheckRedirect: func(*http.Request, []*http.Request) error { return http.ErrUseLastResponse }}}
	for _, entry := range []struct {
		name  string
		value any
	}{{"ai", &AI{}}, {"pay", &Pay{}}} {
		if _, e = s.settings(db, entry.name, entry.value); e != nil {
			db.Close()
			return nil, errors.New("无法解密现有配置，请核对原始凭据")
		}
	}
	if e = migrateWallet(db); e != nil {
		db.Close()
		return nil, fmt.Errorf("钱包升级失败 %w", e)
	}
	var count int
	if e = db.QueryRow("SELECT count(*) FROM users WHERE admin=1").Scan(&count); e != nil {
		db.Close()
		return nil, e
	}
	if count == 0 {
		password := token(15)
		hash, err := bcrypt.GenerateFromPassword([]byte(password), bcrypt.DefaultCost)
		if err != nil {
			db.Close()
			return nil, err
		}
		if err = privateFile(filepath.Join(dir, "admin-login.txt"), []byte("admin\n"+password+"\n")); err != nil {
			db.Close()
			return nil, fmt.Errorf("无法创建管理员登录文件，请检查目录 %w", err)
		}
		if _, e = db.Exec("INSERT INTO users(name,password,admin,created) VALUES('admin',?,1,?)", hash, s.now()); e != nil {
			db.Close()
			return nil, e
		}
	}
	return s, nil
}
func (s *server) seal(name string, v any) ([]byte, error) {
	b, e := json.Marshal(v)
	if e != nil {
		return nil, e
	}
	nonce := make([]byte, s.vault.NonceSize())
	if _, e = rand.Read(nonce); e != nil {
		return nil, e
	}
	return s.vault.Seal(nonce, nonce, b, []byte(name)), nil
}
func (s *server) unseal(name string, b []byte, v any) error {
	n := s.vault.NonceSize()
	if len(b) < n {
		return errors.New("配置不完整")
	}
	data, e := s.vault.Open(nil, b[:n], b[n:], []byte(name))
	if e != nil {
		return e
	}
	return json.Unmarshal(data, v)
}

type queryer interface{ QueryRow(string, ...any) *sql.Row }

func (s *server) settings(q queryer, section string, out any) (int, error) {
	var rev int
	var enc []byte
	err := q.QueryRow("SELECT revision,content FROM settings WHERE section=?", section).Scan(&rev, &enc)
	if err == sql.ErrNoRows {
		return 0, nil
	}
	if err != nil {
		return 0, err
	}
	return rev, s.unseal(section, enc, out)
}

var conflict = errors.New("数据已更新，请刷新后再保存")

func (s *server) audit(tx *sql.Tx, actor int64, action, detail string) error {
	_, err := tx.Exec("INSERT INTO activity(actor,action,detail,created) VALUES(?,?,?,?)", actor, action, detail, s.now())
	return err
}
func (s *server) writeSetting(actor int64, section string, rev int, v any) error {
	cipherText, e := s.seal(section, v)
	if e != nil {
		return e
	}
	tx, e := s.db.Begin()
	if e != nil {
		return e
	}
	defer tx.Rollback()
	var result sql.Result
	if rev == 0 {
		result, e = tx.Exec("INSERT OR IGNORE INTO settings(section,revision,content) VALUES(?,1,?)", section, cipherText)
	} else {
		result, e = tx.Exec("UPDATE settings SET content=?,revision=revision+1 WHERE section=? AND revision=?", cipherText, section, rev)
	}
	if e != nil {
		return e
	}
	if n, _ := result.RowsAffected(); n != 1 {
		return conflict
	}
	if e = s.audit(tx, actor, "更新设置", map[string]string{"ai": "AI 服务", "pay": "支付设置"}[section]); e != nil {
		return e
	}
	return tx.Commit()
}
func (s *server) importAI(v string) error {
	a := defaults()
	rev, e := s.settings(s.db, "ai", &a)
	if e != nil {
		return e
	}
	if a.Endpoint != defaults().Endpoint {
		return errors.New("当前接口与 MIDCODE 不同，停止导入")
	}
	a.Key = strings.TrimSpace(v)
	a.Enabled = true
	if !validSecret(a.Key) {
		return errors.New("密钥格式不正确")
	}
	return s.writeSetting(0, "ai", rev, a)
}

type user struct {
	ID                                    int64
	Name                                  string
	Admin, Blocked                        bool
	Standard, Premium, Created, LastLogin int64
	Revision                              int
	Tier                                  string
	Until                                 int64
	BalanceNano                           int64
	Choice                                string
}

const fields = "u.id,u.name,u.admin,u.blocked,u.standard,u.premium,u.created,u.last_login,u.revision,COALESCE((SELECT balance FROM wallets WHERE owner=u.id),0),COALESCE((SELECT choice FROM wallets WHERE owner=u.id),'standard')"

type row interface{ Scan(...any) error }

func readUser(r row, now int64) (u user, err error) {
	err = r.Scan(&u.ID, &u.Name, &u.Admin, &u.Blocked, &u.Standard, &u.Premium, &u.Created, &u.LastLogin, &u.Revision, &u.BalanceNano, &u.Choice)
	switch {
	case u.Premium > now:
		u.Tier = "premium"
		u.Until = u.Premium
	case u.Standard > now:
		u.Tier = "standard"
		u.Until = u.Standard
	default:
		u.Tier = "free"
	}
	return
}
func (s *server) find(q queryer, id int64) (user, error) {
	return readUser(q.QueryRow("SELECT "+fields+" FROM users u WHERE u.id=?", id), s.now())
}

// Extending premium pauses, rather than consumes, any remaining standard time.
func (s *server) grant(tx *sql.Tx, u user, tier string, days int) error {
	now := s.now()
	duration := int64(days) * day
	switch tier {
	case "free":
		u.Standard = 0
		u.Premium = 0
	case "standard":
		u.Standard = max(now, u.Standard, u.Premium) + duration
	case "premium":
		if u.Standard > max(now, u.Premium) {
			u.Standard += duration
		}
		u.Premium = max(now, u.Premium) + duration
	default:
		return errors.New("无效会员类型")
	}
	result, e := tx.Exec("UPDATE users SET standard=?,premium=?,revision=revision+1 WHERE id=? AND revision=?", u.Standard, u.Premium, u.ID, u.Revision)
	if e != nil {
		return e
	}
	if n, _ := result.RowsAffected(); n != 1 {
		return conflict
	}
	return nil
}
