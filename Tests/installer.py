"""Windows-only opt-in integration check. Only run on a clean per-user install.

    python Tests/installer.py work/release-X.Y.Z-XXXXXX

Touches Start menu, desktop and current-user Apps list during the test.
The portable client can stay open. Never touch an existing installation.
"""
from pathlib import Path
import ctypes as ct
from ctypes import wintypes
import hashlib
import os
import re
import subprocess
import sys
import tempfile
import time
import winreg


ROOT = Path(__file__).resolve().parents[1]
KEY = r"Software\Microsoft\Windows\CurrentVersion\Uninstall\EmberLens"
FILES = ("EmberLens.exe", "LICENSE", "NOTICE.txt", "README.md")


def check(ok, description):
    if not ok:
        raise RuntimeError(description)
    print("PASS", description, flush=True)


def folder(csidl):
    result = ct.create_unicode_buffer(260)
    status = ct.windll.shell32.SHGetFolderPathW(None, csidl, None, 0, result)
    if status != 0:
        raise OSError("could not find shell folder")
    return Path(result.value)


def entry():
    try:
        handle = winreg.OpenKey(winreg.HKEY_CURRENT_USER, KEY, 0,
                                winreg.KEY_READ | winreg.KEY_WOW64_64KEY)
    except FileNotFoundError:
        return None
    with handle:
        result = {}
        for i in range(winreg.QueryInfoKey(handle)[1]):
            name, value, _ = winreg.EnumValue(handle, i)
            result[name] = value
        return result


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def link_points_to(link, exe):
    # The Unicode LINKINFO stores a local target and working directory.
    if not link.is_file():
        return False
    blob = link.read_bytes()
    return (blob[:4] == b'L\x00\x00\x00' and str(exe).encode('utf-16-le') in blob)


def run(stage):
    proj = (ROOT / 'Ember/Ember.csproj').read_text(encoding="utf-8")
    version = re.search(r'<Version>([\d.]+)</Version>', proj).group(1)
    setup = stage / f"EmberLens-{version}-Setup-x64.exe"
    sums = dict(line.split('  ', 1)[::-1] for line in
                (stage / 'SHA256SUMS.txt').read_text(encoding="utf-8").splitlines())
    check(sha(setup) == sums.get(setup.name), "setup matches manifest")
    menu = folder(2) / "焰镜.lnk"
    desktop = folder(16) / "焰镜.lnk"
    check(entry() is None and not any(os.path.lexists(p) for p in [menu, desktop]),
          "no existing installer or shortcuts, safe to run")
    work = (ROOT / 'work').resolve()
    base = Path(tempfile.mkdtemp(prefix='installer-check-', dir=work))
    print("Test location", base, flush=True)
    target = base / '焰镜 Setup'
    exe, uninstaller = target / FILES[0], target / "Uninstall.exe"
    settings = Path(os.environ["LOCALAPPDATA"]) / "EmberLens/options.json"
    before = sha(settings) if settings.is_file() else None

    def install(dest=None, shortcut=False):
        cmd = f'"{setup}" /S'
        if shortcut:
            cmd += ' /DESKTOP'
        # NSIS requires the /D= parameter last and unquoted.
        if dest:
            cmd += f' /D={dest}'
        rc = subprocess.run(cmd, executable=str(setup), timeout=180,
                            creationflags=subprocess.CREATE_NO_WINDOW).returncode
        print("Setup", "specified folder" if dest else "registered folder", "exit", rc, flush=True)
        return rc

    def remove():
        if (entry() or {}).get("InstallLocation") != str(target):
            raise RuntimeError("refusing to uninstall another installation")
        if not uninstaller.is_file() or uninstaller.resolve() != uninstaller or target.parent != base:
            raise RuntimeError("untrusted uninstaller location")
        subprocess.run([uninstaller, "/S"], check=True, timeout=60,
                       creationflags=subprocess.CREATE_NO_WINDOW)
        # NSIS runs a temporary copy to allow the original uninstaller to be removed.
        until = time.monotonic() + 30
        while entry() is not None or uninstaller.exists():
            if time.monotonic() > until:
                raise RuntimeError("uninstall did not finish")
            time.sleep(.15)
        time.sleep(.25)

    def intact():
        return all(sha(target / f) == sums[f] for f in FILES)

    try:
        occupied = base / "existing"
        occupied.mkdir()
        note = occupied / "README.md"
        note.write_text("original", encoding="utf-8")
        check(install(occupied) == 183 and entry() is None and
              list(occupied.iterdir()) == [note] and note.read_bytes() == b"original",
              "unrelated folder is rejected without modifying it")
        target.mkdir()
        check(install(target) == 0 and intact(), "Unicode path with spaces, exact portable payload")
        record = entry() or {}
        check(record.get("DisplayVersion") == version and record.get("DisplayName") == '焰镜' and
              record.get("UninstallString") == f'"{uninstaller}"' and
              record.get("QuietUninstallString") == f'"{uninstaller}" /S' and
              record.get("InstallLocation") == str(target) and record.get("EstimatedSize", 0) > 50000,
              "Apps registration, version, size and quoted uninstall paths")
        check(link_points_to(menu, exe) and not desktop.exists(), "Start menu target and optional desktop")
        snapshot = base / "preview"
        subprocess.run([exe, "--preview", snapshot], check=True, timeout=90)
        check(all((snapshot / (n + ".png")).stat().st_size > 1500
                  for n in ("page-0", "growth", "overlay")), "installed executable renders offline demo")
        spare = target / '自建文件.txt'
        spare.write_bytes(b"keep")
        k = ct.WinDLL("kernel32", use_last_error=True)
        k.CreateFileW.restype = wintypes.HANDLE
        k.CloseHandle.argtypes = [wintypes.HANDLE]
        def while_locked(path):
            handle = k.CreateFileW(str(path), 0x80000000, 0, None, 3, 0, None)
            if not handle or handle == ct.c_void_p(-1).value:
                raise ct.WinError(ct.get_last_error())
            try:
                return install(target)
            finally:
                k.CloseHandle(handle)

        check(while_locked(exe) == 32 and intact(), "a locked client blocks an update without damage")
        original = (target / "LICENSE").read_bytes()
        (target / "LICENSE").write_bytes(b"before update")
        check(while_locked(target / "README.md") == 1603 and
              (target / "LICENSE").read_bytes() == b"before update" and
              sha(exe) == sums[FILES[0]] and uninstaller.is_file(),
              "a locked document rolls back files already replaced")
        (target / "LICENSE").write_bytes(original)
        check(install(base / "other") == 1638 and not (base / "other").exists() and intact(),
              "updates cannot leave an orphaned old install")
        (target / "README.md").write_bytes(b"test old version")
        again = install(shortcut=True)
        check(again == 0 and intact() and spare.read_bytes() == b'keep',
              "in-place update reuses registered folder and preserves unrelated files")
        check(link_points_to(desktop, exe), "desktop shortcut target")
        remove()
        check(not menu.exists() and not desktop.exists() and entry() is None,
              "shortcuts and uninstall registration removed")
        check(list(target.iterdir()) == [spare] and spare.read_bytes() == b"keep",
              "only installer-owned files removed")
        check((sha(settings) if settings.is_file() else None) == before,
              "user preferences left intact")
    finally:
        if (entry() or {}).get("InstallLocation") == str(target) and uninstaller.is_file():
            remove()


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("Pass a clean release directory as the only argument")
    run(Path(sys.argv[1]).resolve(strict=True))
