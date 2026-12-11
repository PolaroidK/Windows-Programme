"""Ordnet einen veröffentlichten Bereichstag dem unveränderten lokalen Produkt zu (Baustein release-stand).

Ein Bereich ist jeder Ordner project/<bereich>/ im aktuellen Stand. Der Tag <bereich>/v<Major>.<Minor>
muss ein Vorfahre von HEAD sein, und seit dem Tag darf sich im Bereich nichts geändert haben, was in
das Paket eingeht. Unkritisch sind Dokumente unter docs/ (außer docs/screenshots/, aus denen die
Store-Bilder stammen) sowie UEBERBLICK.md, solange ihr Abschnitt „## Beschreibung“ gleich bleibt.

Mit --release prüft es für den Release-Weg zusätzlich am Tag: Die Versionsstelle der Technik
(release_and_delivery.version_sources, siehe VERSION_SOURCES) gleicht der Tag-Version, und die erste
Zeile von docs/RELEASE_NOTES.md lautet „<Produktname> <Version>“ (Produktname aus der ersten
#-Überschrift von UEBERBLICK.md). Die Versionsstelle liegt in der Produktwurzel oder in ihrer inneren
project/-Ebene.

Aufruf: python -B project/tools/release_state.py --root <repository> --area <bereich> --tag <tag> [--release]
Ausgabe: der Commit des Tags.
"""
import argparse
import fnmatch
from pathlib import Path
import re
import subprocess
import sys

AREA_NAME = re.compile(r'[a-z0-9]+(?:-[a-z0-9]+)*')
UNPACKAGED = ('docs/*',)
PACKAGED_DOCS = ('docs/screenshots/*',)
# Versionsstellen je Technik in Vorrangfolge: Eine Vorgabe der Zielplattform geht vor.
VERSION_SOURCES = (
    ('config/app.config', r'^appVersion[ \t]*=[ \t]*(.*)$'),
    ('gradle.properties', r'^release\.versionName=(.*)$'),
    ('Directory.Build.props', r'<Version>([^<]*)</Version>'),
    ('package.json', r'^  "version": "([^"]*)"'),
    ('pyproject.toml', r'^version\s*=\s*"([^"]*)"'),
)


def description(content):
    # Wie der Store-Baustein: erste passende Überschrift bis zur nächsten
    # Überschrift auf derselben Ebene. Bytes unverändert vergleichen.
    lines = content.splitlines(keepends=True)
    matches = [i for i, line in enumerate(lines) if line.strip().lower() == b'## beschreibung']
    if not matches:
        return b''  # Produkte ohne Store-Text (etwa Windows-Programme) haben keinen Abschnitt.
    if len(matches) != 1 or lines[matches[0]].strip() != b'## Beschreibung':
        raise RuntimeError('Der Store-Beschreibungsabschnitt ist nicht eindeutig.')
    start = matches[0]
    end = next((i for i in range(start + 1, len(lines)) if lines[i].startswith(b'## ')), len(lines))
    return b''.join(lines[start:end])


def unpackaged(relative):
    """Dokumente, die nicht ins Paket eingehen."""
    return (any(fnmatch.fnmatchcase(relative, pattern) for pattern in UNPACKAGED)
            and not any(fnmatch.fnmatchcase(relative, pattern) for pattern in PACKAGED_DOCS))


def area_commit(root, area, tag):
    root = Path(root).resolve()
    if not AREA_NAME.fullmatch(area) or not re.fullmatch(re.escape(area) + r'/v[0-9]+\.[0-9]+', tag):
        raise RuntimeError('Ungültiger Bereich oder Versionstag.')

    def git(*args):
        return subprocess.run(['git', '-C', str(root), *args], capture_output=True, text=True, timeout=30)

    if git('cat-file', '-e', f'HEAD:project/{area}').returncode:
        raise RuntimeError('Ungültiger Bereich oder Versionstag.')
    result = git('rev-parse', '--verify', 'refs/tags/' + tag + '^{commit}')
    if result.returncode:
        raise RuntimeError('Der lokale Bereichstag ist nicht vorhanden.')
    commit = result.stdout.strip()
    if not re.fullmatch(r'[0-9a-fA-F]{40,64}', commit):
        raise RuntimeError('Der Bereichstag ist kein eindeutiger Commit.')
    if git('merge-base', '--is-ancestor', commit, 'HEAD').returncode:
        raise RuntimeError('Der Produktstand ist kein Vorfahre des aktuellen Arbeitsstands.')
    result = git('diff', '--name-only', '--no-renames', '-z', commit, 'HEAD', '--', 'project/' + area)
    if result.returncode:
        raise RuntimeError('Produktänderungen konnten nicht geprüft werden.')
    prefix = f'project/{area}/'
    changed = {path[len(prefix):] for path in result.stdout.split('\0') if path}
    if {path for path in changed if path != 'UEBERBLICK.md' and not unpackaged(path)}:
        raise RuntimeError('Der Produktbereich wurde seit dem Release geändert.')
    if 'UEBERBLICK.md' in changed:
        def blob(revision):
            value = subprocess.run(['git', '-C', str(root), 'show', f'{revision}:{prefix}UEBERBLICK.md'],
                                   capture_output=True, timeout=30)
            if value.returncode:
                raise RuntimeError('Der Produktüberblick konnte nicht geprüft werden.')
            return value.stdout
        if description(blob(commit)) != description(blob('HEAD')):
            raise RuntimeError('Die Store-Beschreibung wurde seit dem Release geändert.')
    return commit


def release_version(root, area, tag):
    """Release-Weg: Versionsstelle und erste Zeile der Release-Notes am Tag passen zum Tag."""
    commit = area_commit(root, area, tag)
    version = tag.rsplit('/v', 1)[1]

    def text(path):
        value = subprocess.run(['git', '-C', str(Path(root).resolve()), 'show', f'{commit}:project/{area}/{path}'],
                               capture_output=True, timeout=30)
        if value.returncode:
            raise RuntimeError(f'{path} fehlt am Bereichstag.')
        return value.stdout.decode('utf-8-sig')

    listed = subprocess.run(['git', '-C', str(Path(root).resolve()), 'ls-tree', '-r', '--name-only', commit, f'project/{area}/'],
                            capture_output=True, text=True, timeout=30).stdout.splitlines()
    source = next(((base + name, pattern) for name, pattern in VERSION_SOURCES for base in ('', 'project/')
                   if f'project/{area}/{base}{name}' in listed), None)
    if not source:
        raise RuntimeError('Die Versionsstelle fehlt am Bereichstag.')
    found = [value.strip() for value in re.findall(source[1], text(source[0]), re.M)]
    if found != [version]:
        raise RuntimeError(f'Der Tag passt nicht zur Versionsstelle in {source[0]}.')
    product = next((line[2:].strip() for line in text('UEBERBLICK.md').splitlines() if line.startswith('# ')), '')
    lines = text('docs/RELEASE_NOTES.md').splitlines()
    first = lines[0].strip() if lines else ''
    title = f'{product} {version}'
    if not product or not (first == title or first.startswith(title + ' – ')):
        raise RuntimeError(f'Die erste Zeile von docs/RELEASE_NOTES.md muss „{title}“ lauten.')
    return version


if __name__ == '__main__':
    try:
        parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
        parser.add_argument('--root', required=True, type=Path)
        parser.add_argument('--area', required=True)
        parser.add_argument('--tag', required=True)
        parser.add_argument('--release', action='store_true',
                            help='zusätzlich Versionsstelle und erste Zeile der Release-Notes am Tag prüfen')
        args = parser.parse_args()
        if args.release:
            release_version(args.root, args.area, args.tag)
        print(area_commit(args.root, args.area, args.tag))
    except Exception as error:
        print(str(error) if isinstance(error, RuntimeError) else type(error).__name__, file=sys.stderr)
        raise SystemExit(1) from None
