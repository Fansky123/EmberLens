package main

import (
	"crypto/rand"
	"os"
	"path/filepath"
	"testing"
)

func TestExternalVault(t *testing.T) {
	dir := t.TempDir()
	cred := filepath.Join(t.TempDir(), "ember-vault")
	const origin = "https://ember.example.com"
	if _, e := openStoreWithVault(dir, origin, cred); e == nil {
		t.Fatal("missing credential accepted")
	}
	key := make([]byte, 32)
	rand.Read(key)
	if e := os.WriteFile(cred, key, 0600); e != nil {
		t.Fatal(e)
	}
	app, e := openStoreWithVault(dir, origin, cred)
	if e != nil {
		t.Fatal(e)
	}
	if _, e = os.Stat(filepath.Join(dir, "vault.key")); !os.IsNotExist(e) {
		t.Fatal("master key should live outside data")
	}
	secret := token(25)
	if e = app.importAI(secret); e != nil {
		t.Fatal(e)
	}
	app.db.Close()
	if e = os.WriteFile(cred, make([]byte, 32), 0600); e != nil {
		t.Fatal(e)
	}
	if _, e = openStoreWithVault(dir, origin, cred); e == nil {
		t.Fatal("key mismatch did not prevent startup")
	}
	if e = os.WriteFile(cred, key, 0600); e != nil {
		t.Fatal(e)
	}
	app, e = openStoreWithVault(dir, origin, cred)
	if e != nil {
		t.Fatal(e)
	}
	defer app.db.Close()
	var a AI
	if _, e = app.settings(app.db, "ai", &a); e != nil || a.Key != secret {
		t.Fatal("restored configuration mismatch")
	}
}
