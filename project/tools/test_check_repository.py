"""Tests der gemeinsamen Stammprüfung an künstlichen Repositories unter build/tools/test-temp/."""
import hashlib
import json
import shutil
import struct
import subprocess
import tempfile
import unittest
import zlib
from pathlib import Path

import check_repository as check

REPOSITORY = Path(__file__).resolve().parents[2]


def png(width, height):
    """Kleinste gültige PNG-Datei mit den angegebenen Maßen."""
    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    raw = b''.join(b'\0' + b'\0' * width for _ in range(height))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 0, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw)) + chunk(b'IEND', b''))


def root_readme(release_link, image='<img src="project/probe/docs/screenshots/start.png" alt="Start" width="240">'):
    return ('<p align="center"><img src="project/assets/header.png" alt="Probe" width="100%"></p>\n\n# Probe\n\nProbe für Tests.\n\n'
            '## Produkte\n\n| Produkt | Zweck | Version und Download |\n| --- | --- | --- |\n'
            f'| [Probe](project/probe/UEBERBLICK.md) | Prüfen | [1.0]({release_link}) |\n\n'
            f'### Probe\n\n<p align="center">{image}</p>\n\nProbe prüft.\n\n'
            '## Entwickeln und prüfen\n\n```\n# kein Titel\n```\n\n## Hilfe, Mitwirken und Lizenz\n\nIssues.\n')
PIN = 'actions/checkout@' + 'a' * 40 + ' # v1'
ENTRY = 'Lies vor jeder Änderung [agent-rules.json](agent-rules.json) und befolge den Standard.'
BASE = {
    '.gitattributes': ['* text=auto eol=lf', '*.png binary'],
    '.editorconfig': ['root = true', '', '[*]', 'charset = utf-8'],
}
CHECK = f"""name: Probe prüfen
on:
  push:
    branches: ['**']
    paths: ['project/probe/**', '.github/workflows/probe-check.yml']
  pull_request:
    paths: ['project/probe/**', '.github/workflows/probe-check.yml']
  workflow_call:
  workflow_dispatch:
permissions:
  contents: read
concurrency:
  group: probe-check-${{{{ github.workflow }}}}-${{{{ github.ref }}}}
  cancel-in-progress: true
jobs:
  test:
    runs-on: ubuntu-latest
    steps:
      - uses: {PIN}
        with:
          persist-credentials: false
"""
STEM = """name: Repository prüfen
on:
  push:
    branches: ['**']
  pull_request:
permissions:
  contents: read
concurrency:
  group: repository-check-${{ github.workflow }}-${{ github.ref }}
  cancel-in-progress: true
jobs:
  stamm:
    runs-on: ubuntu-latest
    steps:
      - run: python -B project/tools/check_repository.py
"""
RELEASE = """name: Probe veröffentlichen
on:
  workflow_dispatch:
    inputs:
      tag:
        required: true
      publish:
        type: boolean
permissions:
  contents: read
concurrency:
  group: release-${{ inputs.tag }}
  cancel-in-progress: false
jobs:
  release:
    runs-on: ubuntu-latest
    steps:
      - run: echo veröffentlichen
"""


def rules(profile, area_rules, deviations=()):
    standard = {'version': 1, 'prompt': {
        'agent_instructions': {'entry_file': {'path': 'AGENTS.md', 'content': ENTRY}},
        'project_directory_standard': {'file_catalog': {'base_contents': BASE}}}}
    sections = [{'title': 'Produkte und Bereiche', 'content': ['Probe.'], 'sections': []}]
    if deviations:
        sections.append({'title': 'Benannte Abweichungen', 'content': list(deviations), 'sections': []})
    return {
        'schema_version': 1,
        'standard_source': {'version': 1, 'common_standard_sha256': hashlib.sha256(check.canonical(standard)).hexdigest()},
        'common_standard': standard,
        'repository_rules': {'scope': '.', 'rules_file': 'agent-rules.json', 'profile': profile, 'includes_descendants': True, 'sections': sections},
        'area_rules': area_rules,
    }


class StammpruefungTest(unittest.TestCase):
    def repository(self, profile='monorepo', files=None, deviations=(), tag='probe/v1.0'):
        build = REPOSITORY / 'build' / 'tools' / 'test-temp'
        build.mkdir(parents=True, exist_ok=True)
        root = Path(tempfile.mkdtemp(prefix='stamm-', dir=build))
        self.addCleanup(shutil.rmtree, root, ignore_errors=True)
        unit = 'project/probe' if profile == 'monorepo' else 'project'
        prefix = 'project/probe/' if profile == 'monorepo' else ''
        area_rules = [{'scope': 'project/probe', 'includes_descendants': True, 'sections': [
            {'title': 'Bereich und Auslieferung', 'content': ['Probe.'], 'sections': []}]}] if profile == 'monorepo' else []
        release_link = f'https://github.com/x/y/releases/tag/{tag}'
        content = {
            'AGENTS.md': ENTRY + '\n',
            'agent-rules.json': json.dumps(rules(profile, area_rules, deviations), ensure_ascii=False, indent=2) + '\n',
            '.gitignore': 'build/\n',
            **{name: '\n'.join(lines) + '\n' for name, lines in BASE.items()},
            'project/tools/werkzeug.py': 'print(1)\n',
            f'{prefix}CHANGELOG.md': '# Änderungen\n\n## Version 1.0 – 1. Dezember 2026\n',
            f'{unit}/docs/ENTWICKLUNG.md': '# Entwicklung\n\n## Voraussetzungen\n\n## Prüfen\n',
            f'{unit}/docs/RELEASE_NOTES.md': 'Probe 1.0\n',
            f'{unit}/package.json': '{"version": "1.0"}\n',
            f'{unit}/src/index.js': 'export {};\n',
            '.github/workflows/repository-check.yml': STEM,
        }
        if profile == 'monorepo':
            content |= {
                'README.md': root_readme(release_link),
                'project/probe/UEBERBLICK.md': '# Probe\n\n![CI](https://github.com/x/y/actions/workflows/probe-check.yml/badge.svg)\n\n'
                                               'Siehe [README](../../README.md).\n\n## Funktionen\n',
                '.github/workflows/probe-check.yml': CHECK,
                '.github/workflows/probe-release.yml': RELEASE,
            }
        else:
            content |= {
                'README.md': f'# Probe\n\n![CI](https://github.com/x/y/actions/workflows/check.yml/badge.svg) [Release 1.0]({release_link})\n',
                '.github/workflows/check.yml': CHECK.replace('probe-check', 'check').replace('project/probe/**', 'project/**'),
                '.github/workflows/release.yml': RELEASE,
            }
        content |= files or {}
        for name, text in content.items():
            if text is None:
                continue
            (root / name).parent.mkdir(parents=True, exist_ok=True)
            (root / name).write_text(text, encoding='utf-8', newline='\n')
        if profile == 'monorepo':
            for name, size in {'project/assets/header.png': (8, 2), 'project/probe/docs/screenshots/start.png': (4, 8),
                               'project/probe/docs/screenshots/web.png': (8, 4)}.items():
                (root / name).parent.mkdir(parents=True, exist_ok=True)
                (root / name).write_bytes(png(*size))
        blocks = {'building_blocks': [{'name': 'werkzeug', 'leading': 'Apps-Normal', 'files': [
            {'path': 'project/tools/werkzeug.py', 'sha256': check.file_digest(root / 'project/tools/werkzeug.py')}]}]}
        (root / check.BUILDING_BLOCKS).write_text(json.dumps(blocks), encoding='utf-8', newline='\n')
        git = ['git', '-C', str(root), '-c', 'user.name=Test', '-c', 'user.email=test@example.invalid', '-c', 'core.autocrlf=false']
        subprocess.run([*git, 'init', '-q'], check=True)
        subprocess.run([*git, 'add', '-A'], check=True)
        subprocess.run([*git, 'commit', '-q', '-m', 'Basis'], check=True)
        subprocess.run([*git, 'tag', tag], check=True)
        return root

    def messages(self, root):
        return [finding.message for finding in check.collect(root)]

    def test_standardgerechtes_monorepo_ist_ohne_befund(self):
        self.assertEqual(self.messages(self.repository()), [])

    def test_verstoesse_werden_gemeldet_und_benannte_abweichungen_nehmen_genau_ihren_befund_aus(self):
        broken = {
            'NOTIZ.txt': 'x\n',
            'project/probe/start.ps1': 'Write-Host 1\n',
            'project/probe/docs/USAGE.md': '# Nutzung\n',
            'project/probe/backup/alt.js': 'export {};\n',
            'project/probe/docs/RELEASE_NOTES.md': '# Probe 1.0\n',
            '.github/workflows/probe-ci.yml': CHECK.replace(PIN, 'actions/checkout@v4'),
            '.github/workflows/probe-check.yml': CHECK.replace("    paths: ['project/probe/**', '.github/workflows/probe-check.yml']\n  workflow_call",
                                                               "    paths: ['project/probe/**']\n  workflow_call"),
        }
        root = self.repository(files=broken)
        (root / 'project/tools/werkzeug.py').write_text('print(2)\n', encoding='utf-8')
        found = '\n'.join(self.messages(root))
        for expected in ['NOTIZ.txt: im Repository-Stamm nicht vorgesehen', 'start.ps1: Skript in der Wurzel', 'USAGE.md: synonymer Dokumentname',
                         'RELEASE_NOTES.md: erste Zeile muss „Probe 1.0“', 'probe-ci.yml: Name nicht nach workflow_catalog.names',
                         'nicht an Commit-SHA gebunden', 'push und pull_request verwenden unterschiedliche Pfade', 'werkzeug.py weicht vom eingetragenen Stand ab',
                         'backup/alt.js: nicht zulässig']:
            self.assertIn(expected, found)
        deviation = 'project_directory_standard.file_catalog.not_allowed: project/probe/start.ps1 liegt in der Bereichswurzel. Grund: Test. Abbau: auf Auftrag.'
        root = self.repository(files=broken, deviations=[deviation])
        found = '\n'.join(self.messages(root))
        self.assertNotIn('start.ps1', found)
        self.assertIn('NOTIZ.txt', found)
        root = self.repository(deviations=['Freitext ohne Schlüsselpfad: Stand.'])
        self.assertIn('nicht im Format', '\n'.join(self.messages(root)))

    def test_rohbytes_mit_text_ausnahme_sind_ohne_abweichung_zulaessig(self):
        extra = {'.gitattributes': '\n'.join(BASE['.gitattributes']) + '\n# Rohbytes\n"Roh Datei.md" -text\nroh.js -text\n'}
        self.assertEqual(self.messages(self.repository(files=extra)), [])

    def test_abweichung_fuer_eine_punktdatei_nimmt_ihren_befund_aus(self):
        extra = {'.gitattributes': '\n'.join(BASE['.gitattributes']) + '\n*.txt eol=crlf\n'}
        self.assertIn('.gitattributes: Grundinhalt aus base_contents weicht ab', '\n'.join(self.messages(self.repository(files=extra))))
        deviation = ('project_directory_standard.file_catalog.base_contents (.gitattributes): *.txt bleibt CRLF. '
                     'Grund: Test. Dauerhaft.')
        self.assertEqual(self.messages(self.repository(files=extra, deviations=[deviation])), [])

    def test_pruefweg_ohne_dateinamen_in_der_gruppe_wird_gemeldet(self):
        """Per workflow_call nennt github.workflow den Aufrufer; nur der Dateiname hält die Gruppe eindeutig."""
        ambiguous = CHECK.replace('group: probe-check-', 'group: ')
        found = '\n'.join(self.messages(self.repository(files={'.github/workflows/probe-check.yml': ambiguous})))
        self.assertIn('probe-check.yml: Prüfweg löst überholte Läufe nicht eindeutig ab', found)

    def test_code_pakete_mit_sammelordnernamen_sind_erlaubt(self):
        root = self.repository(files={'project/probe/src/data/backup/Sicherung.kt': 'package data.backup\n',
                                      'project/probe/src/ui/archive/Woche.kt': 'package ui.archive\n'})
        self.assertEqual(self.messages(root), [])

    def test_quellarchive_sind_erlaubt_aber_benannte_zip_sicherungen_nicht(self):
        root = self.repository(files={
            'project/probe/licenses/sources/Audio-Quellcode.zip': 'Quellbeigabe',
            'project/probe/licenses/sources/backup-client-source.zip': 'Quellbeigabe',
            'project/probe/assets/Projekt-backup.zip': 'Sicherung',
            'project/probe/assets/Datensicherung_2026.zip': 'Sicherung',
        })
        found = '\n'.join(self.messages(root))
        self.assertNotIn('Audio-Quellcode.zip', found)
        self.assertNotIn('backup-client-source.zip', found)
        self.assertIn('Projekt-backup.zip: nicht zulässig', found)
        self.assertIn('Datensicherung_2026.zip: nicht zulässig', found)

    def test_stamm_readme_braucht_festen_aufbau_und_kleine_bilder(self):
        link = 'https://github.com/x/y/releases/tag/probe/v1.0'
        text = root_readme(link, image='![Start](project/probe/docs/screenshots/start.png)').replace('## Hilfe, Mitwirken und Lizenz', '## Lizenz')
        overview = ('# Probe\n\n![CI](https://github.com/x/y/actions/workflows/probe-check.yml/badge.svg)\n\nSiehe [README](../../README.md).\n\n'
                    '## Vorschau\n\n<img src="docs/screenshots/start.png" alt="Start" width="300">\n'
                    '<img src="docs/screenshots/web.png" alt="Web" width="900">\n')
        found = '\n'.join(self.messages(self.repository(files={'README.md': text, 'project/probe/UEBERBLICK.md': overview})))
        for expected in ['Hauptabschnitte und Reihenfolge weichen', 'Unterabschnitt „Probe“ braucht genau ein Vorschaubild',
                         'start.png als <img> mit width einbinden', 'start.png mit Breite 300, höchstens 260', 'web.png mit Breite 900, höchstens 640']:
            self.assertIn(expected, found)

    def test_einzelrepo_nutzt_v_tags_und_die_readme_als_einstieg(self):
        self.assertEqual(self.messages(self.repository(profile='einzelrepo', tag='v1.0')), [])


class TriggerPathsTest(unittest.TestCase):
    def test_listenform_und_inlineform_lesen_nur_ihre_pfade(self):
        listen = ("on:\n  push:\n    branches: ['**']\n    paths:\n      - 'project/a/**'\n      - '.github/workflows/a-check.yml'\n"
                  "  pull_request:\n    paths:\n      - 'project/a/**'\n      - '.github/workflows/a-check.yml'\n  workflow_call:\njobs:\n")
        erwartet = ['project/a/**', '.github/workflows/a-check.yml']
        self.assertEqual(check.trigger_paths(listen, 'push'), erwartet)
        self.assertEqual(check.trigger_paths(listen, 'pull_request'), erwartet)
        inline = "on:\n  push:\n    paths: ['project/a/**', '.github/workflows/a-check.yml']\n  pull_request:\n    paths: ['project/a/**']\n"
        self.assertEqual(check.trigger_paths(inline, 'push'), erwartet)
        self.assertEqual(check.trigger_paths(inline, 'pull_request'), ['project/a/**'])


class SharedSourceTest(unittest.TestCase):
    def test_pfadfilter_auf_benannte_gemeinsame_quelle_ist_erlaubt(self):
        from types import SimpleNamespace
        repo = SimpleNamespace(rules={'repository_rules': {'sections': [{'title': 'Gemeinsame Quellen', 'content': [
            'Laufzeit: project/emulator/Emulator/ (server.js), genutzt von app.', 'Vorgabe project/radio/assets/x.json, genutzt von app.']}]}})
        self.assertTrue(check.shared_source(repo, 'project/emulator/Emulator/**'))
        self.assertTrue(check.shared_source(repo, 'project/radio/assets/x.json'))
        self.assertFalse(check.shared_source(repo, 'project/emulator/**'))
        self.assertFalse(check.shared_source(repo, 'project/radio/**'))


if __name__ == '__main__':
    unittest.main()
