//go:build windows

package main

import (
	"golang.org/x/sys/windows"
	"unsafe"
)

func protect(key []byte, read bool) ([]byte, error) {
	src := windows.DataBlob{Size: uint32(len(key)), Data: &key[0]}
	var dst windows.DataBlob
	var err error
	if read {
		err = windows.CryptUnprotectData(&src, nil, nil, 0, nil, windows.CRYPTPROTECT_UI_FORBIDDEN, &dst)
	} else {
		err = windows.CryptProtectData(&src, nil, nil, 0, nil, windows.CRYPTPROTECT_UI_FORBIDDEN, &dst)
	}
	if err != nil {
		return nil, err
	}
	defer windows.LocalFree(windows.Handle(unsafe.Pointer(dst.Data)))
	return append([]byte(nil), unsafe.Slice(dst.Data, dst.Size)...), nil
}
