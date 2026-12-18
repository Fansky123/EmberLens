package main

import (
	"database/sql"
	"fmt"
	"net/http"
	"strings"
)

// 1 yuan = 10^9 units. An integer price in thousandths of a yuan per
// million tokens is exactly the number of these units per token.
const (
	nanoPerFen  int64 = 10_000_000
	minRecharge       = 100
	maxRecharge       = 1_000_000
)

const walletSchema = `
CREATE TABLE IF NOT EXISTS wallets(
 owner INTEGER PRIMARY KEY REFERENCES users(id),
 balance INTEGER NOT NULL DEFAULT 0 CHECK(typeof(balance)='integer' AND balance BETWEEN 0 AND 9000000000000000),
 choice TEXT NOT NULL DEFAULT 'standard' CHECK(choice IN ('standard','premium'))
);
CREATE TABLE IF NOT EXISTS meter(
 usage_id INTEGER PRIMARY KEY REFERENCES usage(id),
 owner INTEGER NOT NULL REFERENCES users(id), request_id TEXT NOT NULL,
 reserved INTEGER NOT NULL CHECK(reserved>=0), expires INTEGER NOT NULL,
 rate_in INTEGER NOT NULL, rate_cache INTEGER NOT NULL, rate_out INTEGER NOT NULL,
 tokens_in INTEGER NOT NULL DEFAULT 0, cached INTEGER NOT NULL DEFAULT 0, tokens_out INTEGER NOT NULL DEFAULT 0,
 fee INTEGER NOT NULL DEFAULT 0 CHECK(fee>=0), UNIQUE(owner,request_id)
);
CREATE INDEX IF NOT EXISTS meter_pending ON meter(owner,expires) WHERE reserved>0;
CREATE TABLE IF NOT EXISTS ledger(
 id INTEGER PRIMARY KEY, owner INTEGER NOT NULL REFERENCES users(id),
 kind TEXT NOT NULL CHECK(kind IN ('recharge','gift','usage')),
 ref TEXT NOT NULL, usage_id INTEGER UNIQUE REFERENCES usage(id), note TEXT NOT NULL DEFAULT '',
 delta INTEGER NOT NULL CHECK((kind='usage' AND delta<0 AND usage_id IS NOT NULL) OR (kind!='usage' AND delta>0 AND usage_id IS NULL)),
 balance INTEGER NOT NULL CHECK(balance>=0), created INTEGER NOT NULL, UNIQUE(owner,kind,ref)
);
CREATE INDEX IF NOT EXISTS ledger_owner ON ledger(owner,id);
CREATE INDEX IF NOT EXISTS ledger_date ON ledger(created);
`

// SQLite can't extend the old CHECK in place. Keep the original receipts,
// merchant reference constraints and request IDs in a single transaction.
func migrateWallet(db *sql.DB) error {
	tx, err := db.Begin()
	if err != nil {
		return err
	}
	defer tx.Rollback()
	var ddl string
	if err = tx.QueryRow("SELECT sql FROM sqlite_master WHERE type='table' AND name='orders'").Scan(&ddl); err != nil {
		return err
	}
	if !strings.Contains(ddl, "'topup'") {
		current := schema[strings.Index(schema, "CREATE TABLE IF NOT EXISTS orders("):strings.Index(schema, "CREATE TABLE IF NOT EXISTS usage(")]
		if _, err = tx.Exec("ALTER TABLE orders RENAME TO orders_legacy; DROP INDEX IF EXISTS orders_by_owner;" + current + `
INSERT INTO orders(id,owner,tier,method,amount,days,created,paid,merchant,reference,receipt_key,request_id)
 SELECT id,owner,tier,method,amount,days,created,paid,merchant,reference,receipt_key,request_id FROM orders_legacy;
DROP TABLE orders_legacy;`); err != nil {
			return err
		}
	}
	if _, err = tx.Exec(walletSchema); err != nil {
		return err
	}
	return tx.Commit()
}

// All cash and promotional movements share this transaction with the event
// that caused them. Retrying a receipt or usage cannot append a second entry.
func (s *server) post(tx *sql.Tx, owner int64, kind, ref, note string, delta int64, usageID any) (int64, error) {
	if _, err := tx.Exec("INSERT INTO wallets(owner) VALUES(?) ON CONFLICT(owner) DO NOTHING", owner); err != nil {
		return 0, err
	}
	var balance int64
	if err := tx.QueryRow("UPDATE wallets SET balance=balance+? WHERE owner=? AND balance+?>=0 RETURNING balance", delta, owner, delta).Scan(&balance); err != nil {
		return 0, err
	}
	_, err := tx.Exec("INSERT INTO ledger(owner,kind,ref,usage_id,note,delta,balance,created) VALUES(?,?,?,?,?,?,?,?)", owner, kind, ref, usageID, note, delta, balance, s.now())
	return balance, err
}

type Rates struct{ Input, Cache, Output int64 }

func (v Rates) valid() bool {
	return v.Input >= 1 && v.Input <= 10_000_000 && v.Output >= 1 && v.Output <= 10_000_000 && v.Cache >= 1 && v.Cache <= v.Input
}
func (a AI) rate(tier string) Rates {
	if tier == "premium" {
		return a.PremiumRate
	}
	return a.StandardRate
}
func (a AI) quote(tier string) string {
	m, _ := a.model(tier)
	v := a.rate(tier)
	return digest(fmt.Sprintf("token-v1/%s/%s/%d/%d/%d", tier, m, v.Input, v.Cache, v.Output))
}

func (s *server) choose(w http.ResponseWriter, r *http.Request, u user) {
	var x struct{ Choice string }
	if !read(w, r, &x) {
		return
	}
	if x.Choice != "standard" && x.Choice != "premium" {
		reject(w, 400, "请选择可用模型")
		return
	}
	if u.Tier != "free" {
		reject(w, 409, "旧版会员有效期内使用原模型")
		return
	}
	if _, err := s.db.Exec("INSERT INTO wallets(owner,choice) VALUES(?,?) ON CONFLICT(owner) DO UPDATE SET choice=excluded.choice", u.ID, x.Choice); err != nil {
		fault(w)
		return
	}
	reply(w, 200, data{"OK": true})
}

func (s *server) ledger(w http.ResponseWriter, r *http.Request, u user) {
	owner := u.ID
	if u.Admin {
		owner = 0
	}
	s.rows(w, r, "ledger", owner)
}

func (s *server) publicRates(w http.ResponseWriter, _ *http.Request) {
	a := defaults()
	if _, e := s.settings(s.db, "ai", &a); e != nil {
		fault(w)
		return
	}
	p := pricing()
	if _, e := s.settings(s.db, "pay", &p); e != nil {
		fault(w)
		return
	}
	reply(w, 200, data{"StandardModel": a.StandardModel, "PremiumModel": a.PremiumModel,
		"StandardRate": a.StandardRate, "PremiumRate": a.PremiumRate, "MinRecharge": minRecharge, "Pay": s.canCharge(p), "Alipay": s.canCharge(p) && p.Alipay, "Wxpay": s.canCharge(p) && p.Wxpay})
}
