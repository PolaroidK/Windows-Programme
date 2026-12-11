"""Unabhängige Releases dürfen nur unveränderte Produktbereiche verwenden."""
import os
from pathlib import Path
import shutil
import stat
import subprocess
import tempfile
import unittest

import release_state as state

ROOT = Path(__file__).resolve().parents[2]
OVERVIEW = '# Überblick\n\n## Beschreibung\n\nStoretext\n\n## Installation\nAlt\n'
TAG = 'subsumcards/v1.0'

# Je Fall ein Zweig: (Zweig, Ausgangszweig, geänderte Dateien).
SCENARIOS = [
    ('anderer-bereich', 'release', {'project/weeklog/source.txt': 'anderer Bereich'}),
    ('produkt', 'anderer-bereich', {'project/subsumcards/source.txt': 'eigener Bereich'}),
    ('installation', 'release', {'project/subsumcards/UEBERBLICK.md': OVERVIEW.replace('Alt', 'Neu')}),
    ('storetext', 'release', {'project/subsumcards/UEBERBLICK.md': OVERVIEW.replace('Storetext', 'Anderer Text')}),
    ('ueberschrift', 'release', {'project/subsumcards/UEBERBLICK.md': OVERVIEW.replace('## Beschreibung', '## beschreibung')}),
    ('asset', 'release', {'project/subsumcards/app/asset.md': 'Auslieferungsinhalt'}),
    ('dokument', 'release', {'project/subsumcards/docs/ENTWICKLUNG.md': 'Neue Anleitung'}),
    ('storebild', 'release', {'project/subsumcards/docs/screenshots/01-start.png': 'Bild'}),
    ('notizen', 'release', {'project/subsumcards/gradle.properties': 'release.versionName=1.2\n',
                            'project/subsumcards/docs/RELEASE_NOTES.md': 'Falscher Titel 1.2\n'}),
    ('windows', 'release', {'project/winprog/UEBERBLICK.md': '# Winprog\n',
                            'project/winprog/Directory.Build.props': '<Project><PropertyGroup><Version>2.1</Version></PropertyGroup></Project>\n',
                            'project/winprog/docs/RELEASE_NOTES.md': 'Winprog 2.1\n',
                            'project/userapp/UEBERBLICK.md': '# Userapp\n',
                            'project/userapp/project/package.json': '{\n  "version": "9.9"\n}\n',
                            'project/userapp/project/config/app.config': 'appName = Userapp\nappVersion = 1.3\n',
                            'project/userapp/docs/RELEASE_NOTES.md': 'Userapp 1.3\n'}),
]


def remove_readonly(function, path, _error):
    # Git legt Objektdateien schreibgeschützt an; eigene Testausgaben trotzdem vollständig entfernen.
    os.chmod(path, stat.S_IWRITE)
    function(path)


def history():
    """Den gesamten synthetischen Verlauf als einen git-fast-import-Strom beschreiben."""
    def data(text):
        encoded = text.encode('utf-8')
        return f'data {len(encoded)}\n{text}\n'

    def commit(branch, mark, parent, files, message):
        result = (f'commit refs/heads/{branch}\nmark :{mark}\n'
                  'committer Synthetischer Test <test@example.invalid> 1700000000 +0000\n' + data(message))
        if parent:
            result += f'from :{parent}\n'
        for path, content in files.items():
            result += f'M 100644 inline {path}\n' + data(content)
        return result + '\n'

    marks = {'release': 1}
    stream = [commit('release', 1, None, {'project/subsumcards/source.txt': 'erste Fassung',
                                          'project/weeklog/source.txt': 'erste Fassung',
                                          'project/subsumcards/UEBERBLICK.md': OVERVIEW,
                                          'project/subsumcards/gradle.properties': 'release.versionName=1.0\n',
                                          'project/subsumcards/docs/RELEASE_NOTES.md': 'Überblick 1.0\n\nText\n'},
                     'Erster Stand'),
              f'reset refs/tags/{TAG}\nfrom :1\n\n',
              'reset refs/tags/subsumcards/v1.1\nfrom :1\n\n']
    for mark, (branch, parent, files) in enumerate(SCENARIOS, start=2):
        marks[branch] = mark
        stream.append(commit(branch, mark, marks[parent], files, 'Fall ' + branch))
    stream.append(f'reset refs/tags/subsumcards/v1.2\nfrom :{marks["notizen"]}\n\n')
    for tag in ('winprog/v2.1', 'winprog/v2.2', 'userapp/v1.3', 'userapp/v9.9'):
        stream.append(f'reset refs/tags/{tag}\nfrom :{marks["windows"]}\n\n')
    stream.append(commit('unabhaengig', 99, None, {'fremd.txt': 'Unabhängiger Verlauf'}, 'Unabhängiger Verlauf'))
    stream.append('reset refs/tags/subsumcards/v3.0\nfrom :99\n\n')
    return ''.join(stream).encode('utf-8')


class AreaStateTest(unittest.TestCase):
    """Ein gemeinsames synthetisches Repository, einmal per git fast-import aufgebaut; jeder Fall prüft seinen Zweig."""

    @classmethod
    def setUpClass(cls):
        output = ROOT / 'build' / 'tools'
        output.mkdir(parents=True, exist_ok=True)
        cls.root = Path(tempfile.mkdtemp(prefix='release-state-', dir=output))
        subprocess.run(['git', 'init', '-q', '-b', 'release', str(cls.root)], check=True)
        subprocess.run(['git', '-C', str(cls.root), 'fast-import', '--quiet'], input=history(), check=True)
        cls.expected = subprocess.check_output(['git', '-C', str(cls.root), 'rev-parse', TAG + '^{commit}'], text=True).strip()

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.root, onexc=remove_readonly)

    def area_commit(self, branch, tag=TAG):
        # area_commit liest nur Commits; deshalb genügt es, HEAD auf den Zweig des Falls zu setzen.
        (self.root / '.git' / 'HEAD').write_text(f'ref: refs/heads/{branch}\n', encoding='utf-8')
        return state.area_commit(self.root, 'subsumcards', tag)

    def test_unrelated_commit_is_allowed_but_product_change_is_rejected(self):
        """Änderungen anderer Bereiche sind erlaubt, Änderungen am eigenen Produkt nicht."""
        self.assertEqual(self.area_commit('release'), self.expected)
        self.assertEqual(self.area_commit('anderer-bereich'), self.expected)
        with self.assertRaisesRegex(RuntimeError, 'Produktbereich'):
            self.area_commit('produkt')

    def test_overview_outside_store_description_is_allowed(self):
        """Der Überblick darf außerhalb der Store-Beschreibung geändert werden."""
        self.assertEqual(self.area_commit('installation'), self.expected)

    def test_store_description_change_is_rejected(self):
        """Eine geänderte Store-Beschreibung verlangt eine neue Version."""
        with self.assertRaisesRegex(RuntimeError, 'Store-Beschreibung'):
            self.area_commit('storetext')

    def test_overview_without_store_description_counts_as_empty(self):
        """Produkte ohne Store-Text (etwa Windows-Programme) dürfen ihren Überblick ändern."""
        self.assertEqual(state.description(b'# Programm\n\n## Funktionen\nNeu\n'), b'')

    def test_description_heading_change_is_rejected(self):
        """Eine veränderte Beschreibungsüberschrift macht den Abschnitt uneindeutig."""
        with self.assertRaises(RuntimeError):
            self.area_commit('ueberschrift')

    def test_new_markdown_asset_is_rejected(self):
        """Neue Markdown-Dateien im Produkt gelten als Produktänderung."""
        with self.assertRaisesRegex(RuntimeError, 'Produktbereich'):
            self.area_commit('asset')

    def test_documents_are_allowed_but_store_images_are_rejected(self):
        """Dokumente gehen nicht ins Paket, Store-Bilder unter docs/screenshots/ schon."""
        self.assertEqual(self.area_commit('dokument'), self.expected)
        with self.assertRaisesRegex(RuntimeError, 'Produktbereich'):
            self.area_commit('storebild')

    def test_unrelated_tag_history_is_rejected(self):
        """Ein Tag aus fremdem Verlauf ist kein Vorfahre des Arbeitsstands."""
        with self.assertRaisesRegex(RuntimeError, 'Vorfahre'):
            self.area_commit('release', 'subsumcards/v3.0')

    def test_release_requires_version_and_release_notes_title(self):
        """Im Release-Weg passen Versionsstelle und erste Zeile der Release-Notes zum Tag."""
        (self.root / '.git' / 'HEAD').write_text('ref: refs/heads/release\n', encoding='utf-8')
        self.assertEqual(state.release_version(self.root, 'subsumcards', TAG), '1.0')
        with self.assertRaisesRegex(RuntimeError, 'Versionsstelle'):
            state.release_version(self.root, 'subsumcards', 'subsumcards/v1.1')
        (self.root / '.git' / 'HEAD').write_text('ref: refs/heads/notizen\n', encoding='utf-8')
        with self.assertRaisesRegex(RuntimeError, 'Überblick 1.2'):
            state.release_version(self.root, 'subsumcards', 'subsumcards/v1.2')

    def test_release_reads_the_version_source_of_each_technique(self):
        """.NET liest <Version> aus Directory.Build.props, eine UserApp appVersion aus ihrer app.config (auch mit Leerzeichen um =)."""
        (self.root / '.git' / 'HEAD').write_text('ref: refs/heads/windows\n', encoding='utf-8')
        self.assertEqual(state.release_version(self.root, 'winprog', 'winprog/v2.1'), '2.1')
        self.assertEqual(state.release_version(self.root, 'userapp', 'userapp/v1.3'), '1.3')
        for area, tag in (('winprog', 'winprog/v2.2'), ('userapp', 'userapp/v9.9')):
            with self.assertRaisesRegex(RuntimeError, 'Versionsstelle'):
                state.release_version(self.root, area, tag)

    def test_invalid_and_missing_tags_are_rejected(self):
        """Fremde und fehlende Bereichstags werden abgelehnt."""
        with self.assertRaises(RuntimeError):
            self.area_commit('release', 'weeklog/v1.0')
        with self.assertRaises(RuntimeError):
            self.area_commit('release', 'subsumcards/v2.0')


if __name__ == '__main__': unittest.main()
