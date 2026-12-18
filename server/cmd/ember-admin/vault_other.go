//go:build !windows

package main

// On Unix installations the key lives in a private 0700 directory, mode 0600.
func protect(data []byte, read bool) ([]byte, error) { return data, nil }
