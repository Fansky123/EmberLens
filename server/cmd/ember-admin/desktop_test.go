package main

import (
	"context"
	"encoding/json"
	"io"
	"net"
	"net/http"
	"os"
	"os/exec"
	"strings"
	"sync/atomic"
	"testing"
	"time"
)

// Optional Windows acceptance test. Each run creates a clean database and
// replaces the entire upstream transport so no real AI requests are possible.
func TestDesktopEndToEnd(t *testing.T) {
	exe := os.Getenv("EMBER_TEST_CLIENT")
	if exe == "" {
		t.Skip("set EMBER_TEST_CLIENT to the compiled Tests.exe path")
	}
	for _, tier := range []string{"standard", "premium"} {
		t.Run(tier, func(t *testing.T) {
			f := fixture(t)
			f.gift(1000)
			p := pricing()
			p.Enabled = true
			p.Alipay = true
			p.Gateway = "https://pay.example.invalid"
			p.Merchant = "9876"
			p.Key = token(26)
			if err := f.writeSetting(1, "pay", 0, p); err != nil {
				t.Fatal(err)
			}
			if e := f.importAI(token(24)); e != nil {
				t.Fatal(e)
			}
			model := sol
			if tier == "premium" {
				model = astra
			}
			response := "本地联调通过。已收到角色摘要，测试模型为 " + model + "。"
			var count atomic.Int32
			f.client.Transport = mockAPI(func(r *http.Request) (*http.Response, error) {
				var v struct{ Model, Input string }
				if e := json.NewDecoder(r.Body).Decode(&v); e != nil {
					return nil, e
				}
				count.Add(1)
				if v.Model != model || !strings.Contains(v.Input, "如何选择冰冷法术装备") || !strings.Contains(v.Input, "冰锥术") || strings.Contains(v.Input, "开荒测试员") || strings.Contains(v.Input, "Quote") {
					t.Error("unexpected model or account data")
				}
				b, _ := json.Marshal(data{"output_text": response, "usage": data{"input_tokens": 1000, "input_tokens_details": data{"cached_tokens": 200}, "output_tokens": 100, "total_tokens": 1100}})
				return &http.Response{StatusCode: 200, Body: io.NopCloser(strings.NewReader(string(b)))}, nil
			})
			// Simulate the TLS terminator while the WPF test connects via loopback.
			l, e := net.Listen("tcp", "127.0.0.1:0")
			if e != nil {
				t.Fatal(e)
			}
			f.origin = "https://" + l.Addr().String() + "/ember"
			srv := &http.Server{Handler: f.server.routes(), ReadHeaderTimeout: 5 * time.Second}
			go srv.Serve(l)
			defer srv.Close()
			ctx, cancel := context.WithTimeout(context.Background(), 45*time.Second)
			defer cancel()
			command := exec.CommandContext(ctx, exe, "--wallet", "http://"+l.Addr().String()+"/ember", tier)
			out, e := command.CombinedOutput()
			if e != nil {
				t.Fatalf("desktop %v %s", e, out)
			}
			if count.Load() != 1 || !strings.Contains(string(out), "wallet OK "+tier) {
				t.Fatalf("calls=%d output=%s", count.Load(), out)
			}
		})
	}
}
