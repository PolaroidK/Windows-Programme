"""Der Release-Abgleich besteht nur, wenn GitHub genau die gebauten Dateien unverändert ausliefert."""
import hashlib
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest import mock

import release_assets

API = 'https://api.example'
REPO = 'solvex/beispiel'
TAG = 'beispiel/v1.0'
RELEASE_URL = f'{API}/repos/{REPO}/releases/tags/beispiel%2Fv1.0'


def assets_url(page, page_size=100):
    return f'{API}/repos/{REPO}/releases/7/assets?per_page={page_size}&page={page}'


def sha(data):
    return hashlib.sha256(data).hexdigest()


class FakeResponse(io.BytesIO):
    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.close()


class FakeGitHub:
    """Beantwortet die API-Adressen aus einer Tabelle und merkt sich die Anfragen."""

    def __init__(self, assets, downloads, page_size=100):
        self.requests = []
        pages = [assets[i:i + page_size] for i in range(0, len(assets), page_size)] or [[]]
        if len(pages[-1]) == page_size:
            pages.append([])
        self.routes = {RELEASE_URL: json.dumps({'id': 7, 'tag_name': TAG}).encode()}
        for number, page in enumerate(pages, start=1):
            self.routes[assets_url(number, page_size)] = json.dumps(page).encode()
        for asset in assets:
            self.routes[asset['url']] = downloads[asset['name']]

    def __call__(self, request, timeout):
        self.requests.append(request)
        return FakeResponse(self.routes[request.full_url])


def asset(name, data, **changes):
    entry = {'name': name, 'url': f'{API}/assets/{name}', 'state': 'uploaded', 'size': len(data),
             'digest': f'sha256:{sha(data)}'}
    entry.update(changes)
    return entry


APP, WATCH = b'app-inhalt', b'uhr-inhalt'

# (Fall, Assets im Release, heruntergeladene Inhalte, erwartete Befundteile)
CASES = [
    ('gleich', [asset('app.apk', APP), asset('watch.apk', WATCH)], {'app.apk': APP, 'watch.apk': WATCH}, []),
    ('ohne Digest', [asset('app.apk', APP, digest=None), asset('watch.apk', WATCH)],
     {'app.apk': APP, 'watch.apk': WATCH}, []),
    ('Download weicht ab', [asset('app.apk', APP), asset('watch.apk', WATCH)],
     {'app.apk': b'anders', 'watch.apk': WATCH}, ['app.apk: heruntergeladenes Asset']),
    ('Digest weicht ab', [asset('app.apk', APP, digest='sha256:' + '0' * 64), asset('watch.apk', WATCH)],
     {'app.apk': APP, 'watch.apk': WATCH}, ['app.apk: GitHub-Digest']),
    ('Größe weicht ab', [asset('app.apk', APP, size=1), asset('watch.apk', WATCH)],
     {'app.apk': APP, 'watch.apk': WATCH}, ['app.apk: Größe 1']),
    ('fehlend und zusätzlich', [asset('app.apk', APP), asset('alt.apk', WATCH)],
     {'app.apk': APP, 'alt.apk': WATCH}, ['alt.apk: zusätzliches Asset', 'watch.apk: gebaute Datei fehlt']),
    ('nicht hochgeladen', [asset('app.apk', APP, state='starter'), asset('watch.apk', WATCH)],
     {'app.apk': APP, 'watch.apk': WATCH}, ['app.apk: Asset nicht vollständig hochgeladen']),
]


class ReleaseAssetsTest(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        root = Path(self.directory.name)
        self.files = [root / 'app.apk', root / 'watch.apk']
        self.files[0].write_bytes(APP)
        self.files[1].write_bytes(WATCH)

    def run_case(self, fake):
        github = release_assets.GitHub('geheim', API, open_url=fake)
        return release_assets.verify(github, REPO, TAG, [str(path) for path in self.files])

    def test_abgleich_meldet_jede_abweichung(self):
        for name, assets, downloads, expected in CASES:
            with self.subTest(name):
                findings, _ = self.run_case(FakeGitHub(assets, downloads))
                self.assertEqual(len(findings), len(expected), findings)
                for part, finding in zip(expected, sorted(findings)):
                    self.assertIn(part, finding)

    def test_liest_alle_seiten_und_sendet_token_nicht_an_die_weiterleitung(self):
        fake = FakeGitHub([asset('app.apk', APP), asset('watch.apk', WATCH)], {'app.apk': APP, 'watch.apk': WATCH},
                          page_size=1)
        with mock.patch.object(release_assets, 'PAGE', 1):
            findings, checked = self.run_case(fake)
        self.assertEqual(findings, [])
        self.assertEqual(checked, [('app.apk', sha(APP)), ('watch.apk', sha(WATCH))])
        self.assertIn(assets_url(3, 1), [request.full_url for request in fake.requests])
        for request in fake.requests:
            self.assertEqual(request.unredirected_hdrs.get('Authorization'), 'Bearer geheim')
            self.assertNotIn('Authorization', request.headers)

    def test_ohne_token_oder_bei_befund_schlaegt_der_aufruf_fehl(self):
        arguments = ['--repo', REPO, '--tag', TAG] + [str(path) for path in self.files]
        with mock.patch.dict('os.environ', {}, clear=True), mock.patch('sys.stderr', io.StringIO()):
            self.assertEqual(release_assets.main(arguments), 1)
        fake = FakeGitHub([asset('app.apk', APP)], {'app.apk': APP})
        environment = {'GITHUB_TOKEN': 'geheim', 'GITHUB_API_URL': API}
        with mock.patch.dict('os.environ', environment, clear=True), \
                mock.patch('urllib.request.urlopen', fake), \
                mock.patch('sys.stderr', io.StringIO()) as errors, mock.patch('sys.stdout', io.StringIO()):
            self.assertEqual(release_assets.main(arguments), 1)
        self.assertIn('FEHLER: watch.apk: gebaute Datei fehlt im Release', errors.getvalue())


if __name__ == '__main__':
    unittest.main()
