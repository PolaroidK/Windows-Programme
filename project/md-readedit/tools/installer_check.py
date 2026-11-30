"""Installation nur auf einem wegwerfbaren GitHub-Windows-Runner prüfen."""
import ctypes
import argparse
from ctypes import wintypes
import os
from pathlib import Path
import subprocess
import time
import winreg
from build import ROOT, version


def require(condition, message):
    if not condition:
        raise RuntimeError(message)
    print('OK ' + message, flush=True)


def registry(path, name=''):
    try:
        with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, path, access=winreg.KEY_READ | winreg.KEY_WOW64_64KEY) as key:
            return winreg.QueryValueEx(key, name)[0]
    except FileNotFoundError:
        return None


def invoke(exe, log):
    subprocess.run([str(exe), '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', '/LOG=' + str(log)],
        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=True, timeout=240)


def start_and_close(exe, document):
    child = subprocess.Popen([str(exe), str(document)], stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        handle = []
        user = ctypes.windll.user32
        callback_type = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
        user.EnumWindows.argtypes = [callback_type, wintypes.LPARAM]
        user.EnumWindows.restype = wintypes.BOOL
        user.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
        user.GetWindowThreadProcessId.restype = wintypes.DWORD
        user.IsWindowVisible.argtypes = [wintypes.HWND]
        user.IsWindowVisible.restype = wintypes.BOOL
        def visit(hwnd, _):
            pid = wintypes.DWORD()
            user.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
            if pid.value == child.pid and user.IsWindowVisible(hwnd):
                handle.append(hwnd)
            return True
        callback = callback_type(visit)
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline and child.poll() is None:
            user.EnumWindows(callback, 0)
            if handle:
                break
            time.sleep(.2)
        require(bool(handle) and child.poll() is None, 'Installierte App startet mit sichtbarem Fenster')
        time.sleep(3)
        require(child.poll() is None, 'Installierte App bleibt nach dem Start aktiv')
        user.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
        user.PostMessageW(handle[0], 0x0010, 0, 0)
        child.wait(timeout=20)
        require(child.returncode == 0, 'Installierte App wird regulär geschlossen')
    finally:
        if child.poll() is None:
            subprocess.run(['taskkill', '/PID', str(child.pid), '/T', '/F'], capture_output=True, check=False)
            child.wait(timeout=15)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--installer', required=True, type=Path, help='Der im selben Lauf gebaute Installer')
    args = parser.parse_args()
    require(os.environ.get('GITHUB_ACTIONS') == 'true' and os.environ.get('RUNNER_ENVIRONMENT') == 'github-hosted',
        'Installation ist auf einen wegwerfbaren GitHub-Runner begrenzt')
    target = Path('C:/Program Files/MD ReadEdit')
    require(not target.exists(), 'Auf dem Runner ist keine vorhandene App-Installation betroffen')
    settings = Path(os.environ['LOCALAPPDATA']) / 'MD ReadEdit/settings.json'
    require(not settings.exists(), 'Auf dem Runner sind keine fremden Einstellungen betroffen')
    settings.parent.mkdir(parents=True, exist_ok=True)
    settings.write_text('{"theme":"light"}', encoding='utf-8')
    sentinel = settings.read_bytes()
    work = ROOT / 'build/md-readedit/installer-check'
    work.mkdir(parents=True, exist_ok=True)
    document = work / 'Beispiel.md'
    document.write_text('# Isolierte Installationsprüfung\n\nSynthetische Beispieldaten.\n', encoding='utf-8')
    baseline = {ext: registry('Software\\Classes\\' + ext) for ext in ['.md', '.markdown', '.json']}
    installer = args.installer.resolve()
    require(installer.name == f'MDReadEdit-{version()}-Setup.exe' and installer.is_file(),
        'Der ausdrücklich übergebene Installer passt zur Produktversion')
    invoke(installer, work / 'install.log')
    exe = target / 'MDReadEdit.exe'
    require(exe.is_file(), 'Erstinstallation erzeugt die Anwendung am vereinbarten Ort')
    for ext, progid in [('.md', 'MDReadEdit.Markdown'), ('.markdown', 'MDReadEdit.Markdown'), ('.json', 'MDReadEdit.Json')]:
        require(registry('Software\\Classes\\' + ext + '\\OpenWithProgids', progid) == '', 'Öffnen mit registriert: ' + ext)
    start_and_close(exe, document)
    invoke(installer, work / 'update.log')
    require(settings.read_bytes() == sentinel, 'Einstellungen bleiben bei erneuter Installation erhalten')
    start_and_close(exe, document)
    invoke(target / 'unins000.exe', work / 'uninstall.log')
    require(not exe.exists(), 'Deinstallation entfernt das Programm')
    require(settings.read_bytes() == sentinel and document.is_file(), 'Deinstallation erhält Einstellungen und Dokumente')
    for ext, previous in baseline.items():
        require(registry('Software\\Classes\\' + ext) == previous, 'Globale Standardzuordnung bleibt erhalten: ' + ext)


if __name__ == '__main__':
    main()
