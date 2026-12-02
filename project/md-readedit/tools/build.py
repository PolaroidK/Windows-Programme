"""Installer bauen und geprüft ablegen; isolierte Prüfziele sind ausdrücklich wählbar."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import time
import uuid
import xml.etree.ElementTree as ET
from recycle import recycle

ROOT = Path(__file__).resolve().parents[3]
APP = ROOT / 'project/md-readedit/MDReadEdit/MDReadEdit.csproj'
CHECKS = ROOT / 'project/md-readedit/checks/MDReadEdit.Checks.csproj'


def run(*args):
    print('> ' + ' '.join(map(str, args)), flush=True)
    subprocess.run(list(map(str, args)), cwd=ROOT, check=True, timeout=600)


def version():
    return ET.parse(ROOT / 'project/md-readedit/Directory.Build.props').getroot().findtext('./PropertyGroup/Version')


def documents_directory():
    # Die Windows-Zuordnung berücksichtigt auch umgeleitete Dokumente-Ordner.
    environment = dict(os.environ)
    environment.pop('PSModulePath', None)
    result = subprocess.run([shutil.which('pwsh') or 'powershell.exe', '-NoProfile', '-NonInteractive', '-Command',
        "[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); "
        "$p=[Environment]::GetFolderPath([Environment+SpecialFolder]::MyDocuments); "
        "if ([string]::IsNullOrWhiteSpace($p)) { throw 'Windows-Dokumentablage fehlt.' }; [Console]::Write($p)"],
        capture_output=True, encoding='utf-8', env=environment, check=True, timeout=30)
    path = Path(result.stdout.strip())
    if not path.is_absolute():
        raise RuntimeError('Windows hat keinen absoluten Dokumente-Ordner geliefert.')
    return path


def release_directory():
    return documents_directory() / 'Releases/Windows/MD ReadEdit'


def place_installer(candidate, output):
    """Vollständige Kopie prüfen, dann im selben Dateisystem atomar bereitstellen."""
    output = Path(output).absolute()
    if output.is_symlink() or output.is_junction():
        raise ValueError('Das Auslieferungsziel darf keine Verknüpfung sein.')
    output = output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    target = output / candidate.name
    if target.is_symlink() or target.is_junction() or (target.exists() and not target.is_file()):
        raise ValueError('Die vorhandene Auslieferung ist keine gewöhnliche Datei.')
    staging = output.parent / ('.mdreadedit-' + uuid.uuid4().hex)
    staging.mkdir()
    staged = staging / candidate.name
    try:
        digest = hashlib.sha256(candidate.read_bytes()).hexdigest()
        shutil.copy2(candidate, staged)
        if hashlib.sha256(staged.read_bytes()).hexdigest() != digest:
            raise RuntimeError('Die Auslieferungskopie ist nicht bytegleich; bisherige Datei bleibt erhalten.')
        if target.exists():
            recycle(target, output)
        # rename überschreibt unter Windows keine zwischenzeitlich fremd angelegte Datei.
        staged.rename(target)
        if hashlib.sha256(target.read_bytes()).hexdigest() != digest:
            raise RuntimeError('Die bereitgestellte Auslieferung hat sich verändert.')
        return target, digest
    finally:
        recycle(staging, output.parent)


def remove_work(path):
    for attempt in range(10):
        try:
            recycle(path, ROOT)
            return
        except (subprocess.CalledProcessError, OSError):
            if attempt == 9:
                raise
            time.sleep(1)


def checks(preview):
    run('dotnet', 'restore', CHECKS, '--locked-mode', '-p:MDReadEditChecks=true')
    run('dotnet', 'build', CHECKS, '-c', 'Release', '--no-restore', '-p:MDReadEditChecks=true')
    work = ROOT / 'build/md-readedit' / ('check-' + uuid.uuid4().hex)
    work.mkdir(parents=True)
    try:
        exe = ROOT / 'build/md-readedit/bin/checks-MDReadEdit.Checks/Release/net10.0-windows/win-x64/MDReadEdit.Checks.exe'
        with (work / 'result.log').open('w', encoding='utf-8') as log:
            child = subprocess.Popen([str(exe), str(work / 'data'), str(work / 'preview.png')],
                stdin=subprocess.DEVNULL, stdout=log, stderr=log, cwd=ROOT)
            try:
                code = child.wait(timeout=90)
            except subprocess.TimeoutExpired:
                subprocess.run(['taskkill', '/PID', str(child.pid), '/T', '/F'], check=False, capture_output=True)
                child.wait(timeout=15)
                raise RuntimeError('Die isolierte App-Prüfung hat das Zeitlimit überschritten.')
        print((work / 'result.log').read_text(encoding='utf-8'), flush=True)
        if code:
            raise RuntimeError('App-Prüfung fehlgeschlagen.')
        preview.parent.mkdir(parents=True, exist_ok=True)
        if preview.exists():
            recycle(preview, ROOT)
        shutil.copy2(work / 'preview.png', preview)
        shutil.copy2(work / 'json-preview.png', ROOT / 'build/md-readedit/json-preview.png')
        shutil.copy2(work / 'json-editor-preview.png', ROOT / 'build/md-readedit/json-editor-preview.png')
    finally:
        remove_work(work)


def installer(compiler, output):
    run('dotnet', 'restore', APP, '--locked-mode')
    publish = ROOT / 'build/md-readedit/publish'
    recycle(publish, ROOT)
    run('dotnet', 'publish', APP, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '--no-restore', '-o', publish)
    licenses = publish / 'licenses'
    shutil.copytree(ROOT / 'project/md-readedit/installer/licenses', licenses)
    lock = json.loads((APP.parent / 'packages.lock.json').read_text(encoding='utf-8'))
    package = next(deps['Microsoft.Web.WebView2']['resolved'] for deps in lock['dependencies'].values()
        if 'Microsoft.Web.WebView2' in deps)
    cache = Path(os.environ.get('NUGET_PACKAGES', str(Path.home() / '.nuget/packages')))
    webview = cache / 'microsoft.web.webview2' / package
    for name in ['LICENSE.txt', 'NOTICE.txt']:
        shutil.copy2(webview / name, licenses / ('WebView2-' + name))
    # Die selbstenthaltende .NET-Laufzeit liefert ihre Originalhinweise im Runtime-Paket.
    runtime_config = json.loads((publish / 'MDReadEdit.runtimeconfig.json').read_text(encoding='utf-8'))
    for framework in runtime_config['runtimeOptions']['includedFrameworks']:
        runtime_path = cache / (framework['name'] + '.Runtime.win-x64').lower() / framework['version']
        texts = [p for p in runtime_path.iterdir() if p.name.lower() in ['license', 'license.txt', 'third-party-notices.txt']]
        if not any(p.name.lower().startswith('license') for p in texts):
            raise RuntimeError('Runtime-Lizenztext fehlt: ' + framework['name'])
        for source in texts:
            shutil.copy2(source, licenses / (framework['name'] + '-' + source.name))
    bootstrapper = ROOT / 'project/md-readedit/installer/prerequisites/MicrosoftEdgeWebView2Setup.exe'
    if hashlib.sha256(bootstrapper.read_bytes()).hexdigest() != 'cf2f2445fef0c5c14e372045f84998771eeb8bb01d59be4afd00692fa160082e':
        raise RuntimeError('Der WebView2-Bootstrapper weicht vom geprüften Stand ab.')
    environment = dict(os.environ, MDREADEDIT_BOOTSTRAPPER=str(bootstrapper), MDREADEDIT_ASSEMBLY=str(publish / 'MDReadEdit.dll'), MDREADEDIT_VERSION=version())
    environment.pop('PSModulePath', None)
    subprocess.run([shutil.which('pwsh') or 'powershell.exe', '-NoProfile', '-NonInteractive', '-Command',
        "$ErrorActionPreference='Stop'; $s=Get-AuthenticodeSignature -LiteralPath $env:MDREADEDIT_BOOTSTRAPPER; "
        "if ($s.Status -ne 'Valid' -or $s.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw 'Bootstrapper-Signatur ungültig' }; "
        "$v=[Diagnostics.FileVersionInfo]::GetVersionInfo($env:MDREADEDIT_ASSEMBLY); "
        "if ($v.ProductVersion -ne $env:MDREADEDIT_VERSION) { throw 'Produktversion weicht ab' }"],
        env=environment, check=True, timeout=30)
    staging = ROOT / 'build/md-readedit' / ('installer-' + uuid.uuid4().hex)
    staging.mkdir()
    try:
        run(compiler, '/Qp', '/DAppVersion=' + version(), '/O' + str(staging), ROOT / 'project/md-readedit/installer/MDReadEdit.iss')
        name = f'MDReadEdit-{version()}-Setup.exe'
        candidate = staging / name
        if not candidate.is_file() or candidate.stat().st_size < 1000000:
            raise RuntimeError('Der Installer wurde nicht vollständig erzeugt.')
        target, digest = place_installer(candidate, output)
        print('Installer: ' + str(target), flush=True)
        print('SHA-256: ' + digest, flush=True)
    finally:
        remove_work(staging)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('command', choices=['check', 'release'])
    parser.add_argument('--iscc', type=Path, help='Pfad zu ISCC.exe (sonst PATH oder lokale Inno-Setup-6-Installation)')
    parser.add_argument('--update-preview', action='store_true', help='Die echte README-Vorschau erneuern')
    parser.add_argument('--test-output-dir', type=Path,
        help='Temporäres isoliertes Prüfziel; ersetzt kein endgültiges Auslieferungsziel')
    args = parser.parse_args()
    if os.name != 'nt':
        parser.error('WPF und der Installer benötigen Windows x64.')
    if args.test_output_dir is not None and args.command != 'release':
        parser.error('--test-output-dir gehört zum Release-Bau.')
    output = None
    if args.command == 'release':
        output = args.test_output_dir.absolute() if args.test_output_dir is not None else ROOT / 'build/md-readedit/delivery'
        if output.resolve().is_relative_to((ROOT / 'dist').resolve()):
            parser.error('dist/ ist kein Auslieferungs- oder Prüfziel mehr. Verwende ein isoliertes Ziel unter build/.')
    preview = ROOT / ('project/md-readedit/docs/screenshots/md-readedit-leseansicht.png' if args.update_preview else 'build/md-readedit/preview.png')
    checks(preview)
    if args.command == 'release':
        candidates = [args.iscc, shutil.which('ISCC.exe'),
            Path(os.environ.get('LOCALAPPDATA', '')) / 'Programs/Inno Setup 6/ISCC.exe',
            Path(os.environ.get('ProgramFiles(x86)', 'C:/Program Files (x86)')) / 'Inno Setup 6/ISCC.exe']
        compiler = next((Path(p) for p in candidates if p and Path(p).is_file()), None)
        if compiler is None:
            parser.error('Inno Setup 6 fehlt. ISCC.exe mit --iscc übergeben oder zum PATH hinzufügen.')
        installer(compiler, output)


if __name__ == '__main__':
    main()
