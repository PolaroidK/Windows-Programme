"""Gleicht die Assets eines veröffentlichten GitHub-Release mit der gebauten Auslieferung ab (Baustein release-abgleich).

Der Release-Weg ruft das Werkzeug nach dem Anlegen des Release auf. Es liest den Release zum Tag über die
GitHub-API, verlangt genau die erwarteten Dateinamen als Assets, lädt jedes Asset erneut herunter und
vergleicht Größe, SHA-256 und – falls GitHub ihn meldet – den Digest mit der lokalen Datei. Fehlende,
zusätzliche, unvollständig hochgeladene oder abweichende Assets lassen den Lauf fehlschlagen.

Aufruf: python -B project/tools/release_assets.py --repo <besitzer/name> --tag <tag> <datei> [<datei> …]
Token aus GITHUB_TOKEN (ersatzweise GH_TOKEN), API-Adresse aus GITHUB_API_URL (Standard https://api.github.com).
Ausgabe: je Asset „geprüft: <name> <sha256>“, je Befund „FEHLER: <Meldung>“; Exitcode 1 bei Befunden.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import sys
import urllib.parse
import urllib.request

CHUNK = 1024 * 1024
PAGE = 100


def sha256_stream(stream):
    digest = hashlib.sha256()
    for block in iter(lambda: stream.read(CHUNK), b''):
        digest.update(block)
    return digest.hexdigest()


def sha256_file(path):
    with open(path, 'rb') as stream:
        return sha256_stream(stream)


class GitHub:
    """Minimaler Zugriff auf die REST-API; open_url ist im Test ersetzbar."""

    def __init__(self, token, api_url='https://api.github.com', open_url=None):
        self.token = token
        self.api_url = api_url.rstrip('/')
        self.open_url = open_url or (lambda request, timeout: urllib.request.urlopen(request, timeout=timeout))

    def open(self, url, accept):
        request = urllib.request.Request(url, headers={'Accept': accept, 'X-GitHub-Api-Version': '2022-11-28'})
        # Nicht an die Weiterleitung zum Dateispeicher mitsenden: Die signierte Adresse lehnt ihn ab.
        request.add_unredirected_header('Authorization', f'Bearer {self.token}')
        return self.open_url(request, timeout=120)

    def json(self, path):
        with self.open(self.api_url + path, 'application/vnd.github+json') as response:
            return json.load(response)

    def release(self, repo, tag):
        return self.json(f'/repos/{repo}/releases/tags/{urllib.parse.quote(tag, safe="")}')

    def assets(self, repo, release_id):
        result, page = [], 1
        while True:
            batch = self.json(f'/repos/{repo}/releases/{release_id}/assets?per_page={PAGE}&page={page}')
            result += batch
            if len(batch) < PAGE:
                return result
            page += 1

    def asset_sha256(self, asset):
        with self.open(asset['url'], 'application/octet-stream') as response:
            return sha256_stream(response)


def verify(github, repo, tag, files):
    """Gibt (Befunde, geprüfte Assets) zurück."""
    findings, checked = [], []
    expected = {}
    for path in map(Path, files):
        if not path.is_file():
            findings.append(f'{path}: erwartete Datei fehlt lokal')
        elif path.name in expected:
            findings.append(f'{path.name}: Dateiname mehrfach erwartet')
        else:
            expected[path.name] = path
    if not files:
        findings.append('keine erwarteten Dateien angegeben')
    if findings:
        return findings, checked

    release = github.release(repo, tag)
    if release.get('tag_name') != tag:
        return [f'Release gehört zu Tag {release.get("tag_name")}, erwartet {tag}'], checked
    assets = {}
    for asset in github.assets(repo, release['id']):
        if asset['name'] in assets:
            findings.append(f'{asset["name"]}: Asset mehrfach im Release')
        assets[asset['name']] = asset
    for name in sorted(set(assets) - set(expected)):
        findings.append(f'{name}: zusätzliches Asset im Release, das nicht gebaut wurde')
    for name in sorted(set(expected) - set(assets)):
        findings.append(f'{name}: gebaute Datei fehlt im Release')

    for name in sorted(set(expected) & set(assets)):
        path, asset = expected[name], assets[name]
        local = sha256_file(path)
        if asset.get('state') != 'uploaded':
            findings.append(f'{name}: Asset nicht vollständig hochgeladen (state {asset.get("state")})')
            continue
        if asset.get('size') != path.stat().st_size:
            findings.append(f'{name}: Größe {asset.get("size")} weicht von der gebauten Datei ({path.stat().st_size}) ab')
        digest = asset.get('digest')
        if digest and digest != f'sha256:{local}':
            findings.append(f'{name}: GitHub-Digest {digest} weicht von sha256:{local} ab')
        remote = github.asset_sha256(asset)
        if remote != local:
            findings.append(f'{name}: heruntergeladenes Asset (SHA-256 {remote}) weicht von der gebauten Datei ({local}) ab')
        else:
            checked.append((name, local))
    return findings, checked


def main(argv=None):
    parser = argparse.ArgumentParser(description='Veröffentlichte Release-Assets mit der gebauten Auslieferung abgleichen.')
    parser.add_argument('--repo', required=True, help='Repository als <besitzer>/<name>')
    parser.add_argument('--tag', required=True, help='Tag des Release')
    parser.add_argument('files', nargs='*', help='gebaute Dateien, die genau die Assets des Release sein müssen')
    args = parser.parse_args(argv)
    token = os.environ.get('GITHUB_TOKEN') or os.environ.get('GH_TOKEN')
    if not token:
        print('FEHLER: GITHUB_TOKEN fehlt', file=sys.stderr)
        return 1
    github = GitHub(token, os.environ.get('GITHUB_API_URL') or 'https://api.github.com')
    try:
        findings, checked = verify(github, args.repo, args.tag, args.files)
    except OSError as error:  # urllib.error.URLError und HTTPError sind OSError.
        findings, checked = [f'GitHub-Abfrage fehlgeschlagen: {error}'], []
    for name, digest in checked:
        print(f'geprüft: {name} {digest}')
    for finding in findings:
        print(f'FEHLER: {finding}', file=sys.stderr)
    return 1 if findings else 0


if __name__ == '__main__':
    sys.exit(main())
