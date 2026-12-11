"""Gemeinsame Stammprüfung (Baustein stammpruefung) für alle Profile des Standards.

Prüft nach common_standard: Einstieg und Regeldatei samt Gliederung und benannten
Abweichungen, Bereiche, Dateikatalog, Dokumentnamen, Bereichsüberblicke, Versionen und
Tags, Aufbau und Bilder der README, Markdown-Verweise, Workflow-Katalog und Bausteingleichheit. Alle
Projektangaben stammen aus agent-rules.json und dem versionierten Bestand.

Ein Befund entfällt, wenn eine benannte Abweichung (repositoryweit oder im area_rules-
Eintrag des Bereichs) seine Regel mit Schlüsselpfad und seinen Pfad nennt. Repository-
eigene Zusatzprüfungen für in repository_rules benannte Verträge liefert
project/tools/check_repository_local.py mit einer Funktion local_findings(repo); die Klasse
Finding steht ihr beim Laden als globaler Name bereit.

Aufruf aus dem Repository-Stamm:

    python -B project/tools/check_repository.py
"""
import argparse
import hashlib
import importlib.util
import json
import re
import struct
import subprocess
import sys
from dataclasses import dataclass
from pathlib import Path, PurePosixPath
from urllib.parse import unquote

TOOLS = Path(__file__).resolve().parent
RULES_FILE = 'agent-rules.json'
BUILDING_BLOCKS = 'project/tools/bausteine.json'
DEVIATIONS = 'Benannte Abweichungen'
REPOSITORY_SECTIONS = ['Produkte und Bereiche', 'Gemeinsame Quellen', 'Secrets', 'Bestätigte Entscheidungen', DEVIATIONS]
AREA_FIRST_SECTION = 'Bereich und Auslieferung'
DEVIATION_FORMAT = re.compile(r'^[a-z][a-z_]*(?:\.[A-Za-z0-9_\[\]]+)*\b.*?: .+ Grund: .+\. (?:Abbau: auf Auftrag|Dauerhaft)\.$')
KEBAB = re.compile(r'^[a-z0-9]+(?:-[a-z0-9]+)*$')
DOC_NAME = re.compile(r'^[A-Z0-9]+(?:-[A-Z0-9]+)*\.md$')
FIXED_DOCS = {'ENTWICKLUNG.md', 'BEDIENUNG.md', 'ARCHITEKTUR.md', 'VORSCHAU.md', 'RELEASE_NOTES.md', 'UPDATES.md'}
SYNONYM_DOCS = {'BUILD.md', 'DEVELOPMENT.md', 'USAGE.md', 'VERWENDUNG.md', 'PREVIEW.md', 'ARCHITECTURE.md', 'RELEASE.md'}
DEVELOPMENT_ORDER = ['Voraussetzungen', 'Einrichtung', 'Aufbau', 'Bauen', 'Prüfen', 'Vorschau', 'Version und Release', 'CI']
OVERVIEW_ORDER = ['Vorschau', 'Funktionen', 'Voraussetzungen und Installation', 'Erste Schritte',
                  'Konfiguration und Daten', 'Entwicklung', 'Hilfe und Mitwirken', 'Lizenz und Verantwortliche']
README_SECTIONS = ['Produkte', 'Zusammenspiel', 'Entwickeln und prüfen', 'Hilfe, Mitwirken und Lizenz']
README_HEADER = re.compile(r'^<p align="center"><img src="project/assets/header\.png" alt="[^"]+" width="100%"></p>$')
README_TABLE = ['Produkt', 'Zweck', 'Version und Download']
PORTRAIT_MAX, LANDSCAPE_MAX = 260, 640
MONTHS = 'Januar|Februar|März|April|Mai|Juni|Juli|August|September|Oktober|November|Dezember'
CHANGELOG_HEADING = re.compile(
    r'^## (?:Noch nicht veröffentlicht|Version [0-9][0-9A-Za-z.\-+]* – [1-9][0-9]?\. (?:' + MONTHS + r') [0-9]{4})(?: – .+)?$')
# Dateikatalog (project_directory_standard.file_catalog).
ROOT_FILES = {'README.md', 'AGENTS.md', RULES_FILE, 'SECURITY.md', '.gitignore', '.gitattributes', '.editorconfig', '.gitmodules'}
PRODUCT_DOCS = {'UEBERBLICK.md', 'CHANGELOG.md', 'LICENSE', 'THIRD_PARTY_NOTICES.md'}
PRODUCT_DIRS = {'docs', 'licenses', 'assets', 'contracts', 'signing', 'tools', 'dist', 'gradle'}
TECHNIQUE_FILES = re.compile(
    r'^(?:settings\.gradle\.kts|build\.gradle\.kts|gradle\.properties|gradlew|gradlew\.bat|[A-Za-z0-9.\-]+\.slnx|Directory\.Build\.props'
    r'|Directory\.Packages\.props|global\.json|NuGet\.Config|package\.json|package-lock\.json|firebase\.json|\.firebaserc'
    r'|pyproject\.toml|testplan\.json|\.gitignore|tsconfig(?:\.[a-z]+)?\.json|[a-z]+\.config\.(?:js|mjs|cjs|ts|mts|json)'
    r'|\.npmrc|\.nvmrc|[^/]+\.example)$')
PROJECT_DIRS = {'tools', 'docs', 'assets', 'contracts', 'gradle', 'extern'}
SCRIPT = re.compile(r'\.(?:ps1|py|mjs|cjs|js|sh|cmd|bat)$', re.I)
# Sammelordner für Abgelegtes; Quellbäume (src/) mit gleichnamigen Code-Paketen sind fachlicher Code.
FORBIDDEN_DIRS = {'archive', 'old', 'backup', 'decisions', 'adr'}
FORBIDDEN_FILE = re.compile(r'^(?:TODO|ROADMAP)(?:\.[A-Za-z]+)?$', re.I)
# Nur erkennbar benannte Sicherungskopien: Ein ZIP kann auch benötigter Quellcode sein.
BACKUP_ZIP = re.compile(r'(?:^|[-_. ])(?:backup|sicherung|datensicherung|sicherheitskopie)(?:[-_. ][0-9][0-9._ -]*)?\.zip$', re.I)
SHA_PIN = re.compile(r'@[0-9a-f]{40}(?:\s|$)')


@dataclass(frozen=True)
class Finding:
    """Befund mit Regel (Wörter des Schlüsselpfads), betroffenem Pfad und Meldung."""
    rule: tuple
    subject: str
    message: str


@dataclass
class Repository:
    root: Path
    files: list
    rules: dict
    profile: str
    areas: dict          # Bereichsname -> area_rules-Eintrag (nur Profil monorepo)
    units: dict          # Produkteinheit -> Wurzel relativ zum Stamm (monorepo: project/<bereich>, einzelrepo: project)

    def text(self, relative):
        return (self.root / relative).read_text(encoding='utf-8', errors='replace').replace('\r\n', '\n')

    def exists(self, relative):
        return relative in self.file_set or any(name.startswith(relative.rstrip('/') + '/') for name in self.files)

    @property
    def file_set(self):
        if not hasattr(self, '_file_set'):
            self._file_set = set(self.files)
        return self._file_set


def git(root, *args):
    result = subprocess.run(['git', '-C', str(root), *args], capture_output=True, check=False)
    return result.stdout.decode('utf-8', errors='replace') if result.returncode == 0 else ''


def tracked_files(root):
    return sorted(name for name in git(root, 'ls-files', '-z', '--cached').split('\0') if name and (root / name).exists())


def canonical(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode('utf-8')


def file_digest(path):
    """SHA-256 des versionierten Stands: Textdateien mit LF, wie Git sie ablegt."""
    data = path.read_bytes()
    if b'\0' not in data:
        data = data.replace(b'\r\n', b'\n')
    return hashlib.sha256(data).hexdigest()


# ---------------------------------------------------------------------------
# Benannte Abweichungen


def words(text):
    return set(re.split(r'[^A-Za-z0-9_]+', text)) - {''}


def path_patterns(text):
    """Pfadangaben einer Abweichung als reguläre Ausdrücke; <platzhalter> und * stehen für einen Pfadteil."""
    patterns = []
    for token in re.findall(r'[A-Za-z0-9_.<>*\-]+(?:/[A-Za-z0-9_.<>*\-]*)+|[A-Za-z0-9_<>*\-]*[A-Za-z0-9_>*]\.[A-Za-z0-9]+'
                            r'|(?<![A-Za-z0-9_.])\.[A-Za-z][A-Za-z0-9_\-]*', text):
        # Punktdateien wie .gitattributes behalten ihren führenden Punkt.
        token = token.rstrip('.').strip() if re.match(r'\.[A-Za-z]', token) else token.strip('.').strip()
        if not token or token.startswith('..'):
            continue
        body = re.escape(token.rstrip('/'))
        body = re.sub(r'\\<[^>]*\\>|<[^>]*>', '[^/]+', body).replace(r'\*', '[^/]*')
        patterns.append((re.compile(body), '/' in token))
    return patterns


def deviation_matches(line, finding):
    head, _, body = line.partition(': ')
    if not set(finding.rule) <= words(head):
        return False
    if not finding.subject:
        return True
    subject = finding.subject.rstrip('/')
    name = PurePosixPath(subject).name
    for pattern, has_slash in path_patterns(body + ' ' + head):
        if has_slash:
            if pattern.fullmatch(subject) or any(pattern.fullmatch(str(parent)) for parent in PurePosixPath(subject).parents):
                return True
        elif pattern.fullmatch(name):
            return True
    return False


def deviation_lines(entry):
    return [line for section in entry.get('sections', []) if section.get('title') == DEVIATIONS for line in section.get('content', [])]


def suppressed(repo, finding):
    lines = deviation_lines(repo.rules.get('repository_rules', {}))
    for scope_entry in repo.rules.get('area_rules', []):
        scope = scope_entry.get('scope', '')
        if finding.subject == scope or finding.subject.startswith(scope + '/'):
            lines += deviation_lines(scope_entry)
    return any(deviation_matches(line, finding) for line in lines)


# ---------------------------------------------------------------------------
# Regeldatei und Einstieg


def load_rules(root, findings):
    def unique(pairs):
        keys = [key for key, _ in pairs]
        duplicates = sorted({key for key in keys if keys.count(key) > 1})
        if duplicates:
            findings.append(Finding(('agent_instructions', 'rules_file'), RULES_FILE, f'{RULES_FILE}: doppelte Schlüssel {duplicates}'))
        return dict(pairs)
    try:
        return json.loads((root / RULES_FILE).read_text(encoding='utf-8'), object_pairs_hook=unique)
    except (OSError, ValueError) as error:
        findings.append(Finding(('agent_instructions', 'rules_file'), RULES_FILE, f'{RULES_FILE} ist nicht lesbar: {error}'))
        return None


def check_sections(sections, where):
    if not isinstance(sections, list):
        return [f'{where}: sections ist keine Liste']
    problems = []
    for index, section in enumerate(sections):
        place = f'{where}[{index}]'
        if not isinstance(section, dict) or set(section) != {'title', 'content', 'sections'}:
            problems.append(f'{place}: Abschnitt braucht genau title, content und sections')
            continue
        if not isinstance(section['title'], str) or not isinstance(section['content'], list) \
                or not all(isinstance(line, str) for line in section['content']):
            problems.append(f'{place}: title ist kein Text oder content keine Textliste')
        problems += check_sections(section['sections'], place + '.sections')
    return problems


def rules_findings(repo):
    rules, out = repo.rules, []
    rule = ('agent_instructions', 'rules_file')
    standard = rules.get('common_standard', {})
    source = rules.get('standard_source', {})
    if hashlib.sha256(canonical(standard)).hexdigest() != source.get('common_standard_sha256'):
        out.append(Finding(rule, RULES_FILE, f'{RULES_FILE}: common_standard passt nicht zum Herkunftshash in standard_source'))
    if source.get('version') != standard.get('version'):
        out.append(Finding(rule, RULES_FILE, f'{RULES_FILE}: Standardversion in standard_source und common_standard weicht ab'))
    # Einheitliche Form nach .editorconfig (JSON mit zwei Leerzeichen), damit Übernahmen nur Inhalte ändern.
    if (repo.root / RULES_FILE).read_bytes() != (json.dumps(rules, ensure_ascii=False, indent=2) + '\n').encode('utf-8'):
        out.append(Finding(rule, RULES_FILE, f'{RULES_FILE}: nicht im einheitlichen JSON-Format (zwei Leerzeichen Einrückung, Umlaute unverändert, LF)'))
    entry = standard.get('prompt', {}).get('agent_instructions', {}).get('entry_file', {}).get('content')
    if not (repo.root / 'AGENTS.md').is_file() or repo.text('AGENTS.md').strip() != entry:
        out.append(Finding(('agent_instructions', 'entry_file'), 'AGENTS.md', 'AGENTS.md: Leseanweisung entspricht nicht dem Einstieg des Standards'))
    repository = rules.get('repository_rules', {})
    if repository.get('scope') != '.' or repository.get('includes_descendants') is not True or repository.get('rules_file') != RULES_FILE:
        out.append(Finding(rule, RULES_FILE, 'repository_rules: scope ., includes_descendants true und rules_file agent-rules.json erwartet'))
    if repository.get('profile') not in ('monorepo', 'einzelrepo', 'inhalte'):
        out.append(Finding(('profiles', 'selection'), RULES_FILE, 'repository_rules.profile muss monorepo, einzelrepo oder inhalte sein'))
    structure = ('uniformity', 'rules_structure')
    for problem in check_sections(repository.get('sections'), 'repository_rules.sections'):
        out.append(Finding(structure, RULES_FILE, problem))
    titles = [section.get('title') for section in repository.get('sections', []) if isinstance(section, dict)]
    if [title for title in REPOSITORY_SECTIONS if title in titles] != titles:
        out.append(Finding(structure, RULES_FILE, f'repository_rules.sections: nur {REPOSITORY_SECTIONS} in dieser Reihenfolge erlaubt, gefunden {titles}'))
    scopes = []
    for index, area in enumerate(rules.get('area_rules', [])):
        scope = area.get('scope', '')
        scopes.append(scope)
        if not re.fullmatch(r'[A-Za-z0-9._-]+(?:/[A-Za-z0-9._-]+)*', scope) or scope.startswith(('/', '.')) or '..' in scope.split('/'):
            out.append(Finding(structure, RULES_FILE, f'area_rules[{index}]: ungültiger scope {scope!r}'))
        if not isinstance(area.get('includes_descendants'), bool):
            out.append(Finding(structure, RULES_FILE, f'area_rules[{index}]: includes_descendants ist nicht boolesch'))
        for problem in check_sections(area.get('sections'), f'area_rules[{index}].sections'):
            out.append(Finding(structure, RULES_FILE, problem))
        titles = [section.get('title') for section in area.get('sections', []) if isinstance(section, dict)]
        is_area_root = repo.profile == 'monorepo' and re.fullmatch(r'project/[^/]+', scope)
        if is_area_root and titles[:1] != [AREA_FIRST_SECTION]:
            out.append(Finding(structure, scope, f'area_rules {scope}: erster Abschnitt muss „{AREA_FIRST_SECTION}“ sein'))
        if not is_area_root and AREA_FIRST_SECTION in titles:
            out.append(Finding(structure, scope, f'area_rules {scope}: „{AREA_FIRST_SECTION}“ nur in Bereichswurzeln'))
        if DEVIATIONS in titles and titles[-1] != DEVIATIONS:
            out.append(Finding(structure, scope, f'area_rules {scope}: „{DEVIATIONS}“ muss der letzte Abschnitt sein'))
    if len(scopes) != len(set(scopes)):
        out.append(Finding(structure, RULES_FILE, 'area_rules: doppelte scopes'))
    for entry in [repository, *rules.get('area_rules', [])]:
        for line in deviation_lines(entry):
            if not DEVIATION_FORMAT.match(line):
                out.append(Finding(structure, RULES_FILE, f'Benannte Abweichung nicht im Format „<Schlüsselpfad>: <Stand>. Grund: <Grund>. Abbau: auf Auftrag.“: {line[:90]}…'))
    return out


# ---------------------------------------------------------------------------
# Dateikatalog und Dokumente


def base_contents_findings(repo):
    out = []
    base = repo.rules['common_standard']['prompt']['project_directory_standard']['file_catalog']['base_contents']
    for name in ('.gitattributes', '.editorconfig'):
        if not (repo.root / name).is_file():
            out.append(Finding(('file_catalog', 'repository_root'), name, f'{name} fehlt im Stamm'))
            continue
        lines = repo.text(name).rstrip('\n').split('\n')
        expected = base[name]
        extra = lines[len(expected):]
        allowed = all(re.fullmatch(r'(?:"[^"]+"|\S+) (?:binary|-whitespace|-text)', line) for line in extra if line.strip() and not line.startswith('#'))
        if lines[:len(expected)] != expected or not allowed:
            out.append(Finding(('file_catalog', 'base_contents'), name, f'{name}: Grundinhalt aus base_contents weicht ab'))
    return out


def catalog_findings(repo):
    """Stamm, project/, Produktwurzeln und docs/ gegen den Dateikatalog."""
    out = []
    unit_roots = set(repo.units.values())

    def add(leaf, path, message):
        finding = Finding(('file_catalog', leaf), path, message)
        if finding not in out:
            out.append(finding)

    for path in repo.files:
        parts = path.split('/')
        name = parts[-1]
        if name in ('README.md', 'AGENTS.md', 'AGENTS.override.md', RULES_FILE, '.editorconfig', 'SECURITY.md', '.gitattributes') and len(parts) > 1:
            add('not_allowed', path, f'{path}: nur im Repository-Stamm zulässig')
        if '.github' in parts[1:-1] or (FORBIDDEN_DIRS & set(parts[:-1]) and 'src' not in parts) or FORBIDDEN_FILE.search(name) or BACKUP_ZIP.search(name):
            add('not_allowed', path, f'{path}: nicht zulässig (zweites .github, Archiv-, Sicherungs- oder Entscheidungsordner, TODO, Roadmap oder ZIP-Sicherung)')
        if len(parts) == 1:
            if name not in ROOT_FILES and not (repo.profile == 'einzelrepo' and name in PRODUCT_DOCS):
                add('repository_root', path, f'{path}: im Repository-Stamm nicht vorgesehen')
        elif parts[0] == '.github':
            if not (len(parts) == 3 and parts[1] == 'workflows' and name.endswith('.yml')) and path != '.github/dependabot.yml':
                add('repository_root', path, f'{path}: .github/ enthält nur workflows/*.yml und dependabot.yml')
        elif parts[0] != 'project':
            if not (repo.profile == 'einzelrepo' and (name in PRODUCT_DOCS or parts[0] == 'licenses')):
                add('repository_root', path, f'{path}: im Repository-Stamm nicht vorgesehen')
    if repo.profile == 'monorepo':
        for path in repo.files:
            parts = path.split('/')
            if parts[0] != 'project':
                continue
            if len(parts) == 2:
                add('project_level', path, f'{path}: Dateien gehören nicht direkt nach project/')
            elif parts[1] not in PROJECT_DIRS and f'project/{parts[1]}' not in unit_roots:
                add('project_level', f'project/{parts[1]}', f'project/{parts[1]}/ ist weder Bereich noch gemeinsamer Ort')
            elif parts[1] == 'docs' and len(parts) == 3 and not DOC_NAME.fullmatch(parts[2]):
                add('project_level', path, f'{path}: project/docs/ enthält nur Dokumente in Großbuchstaben')
            elif parts[1] == 'docs' and len(parts) > 3:
                add('project_level', path, f'{path}: project/docs/ hat keine Unterordner')
    for unit, unit_root in repo.units.items():
        prefix = unit_root + '/'
        for path in repo.files:
            if not path.startswith(prefix):
                continue
            relative = path[len(prefix):]
            parts = relative.split('/')
            name = parts[-1]
            if len(parts) == 1:
                if SCRIPT.search(name) and name != 'gradlew.bat':
                    add('not_allowed', path, f'{path}: Skript in der Wurzel der Produkteinheit')
                elif name not in PRODUCT_DOCS and not TECHNIQUE_FILES.fullmatch(name) \
                        and not (repo.profile == 'einzelrepo' and DOC_NAME.fullmatch(name)):
                    add('product_root', path, f'{path}: in der Wurzel der Produkteinheit nicht vorgesehen')
                continue
            folder = parts[0]
            if repo.profile == 'einzelrepo' and folder in PROJECT_DIRS - {'docs'}:
                continue
            if folder == 'signing' and relative != 'signing/release.json':
                add('product_root', path, f'{path}: signing/ enthält nur release.json')
            elif folder == 'dist' and 'dist/' not in json.dumps(repo.areas.get(unit, {}), ensure_ascii=False):
                add('product_root', prefix + folder, f'{prefix}dist/ nur mit Ausgabevertrag in area_rules')
            elif folder == 'project' and repo.profile == 'monorepo':
                add('product_root', prefix + folder, f'{prefix}project/: innere project/-Ebene (profiles.monorepo.area_root)')
            elif folder not in PRODUCT_DIRS and not KEBAB.fullmatch(folder):
                add('product_root', prefix + folder, f'{prefix}{folder}/: Komponentenordner heißen kebab-case')
            elif folder == 'docs':
                out.extend(docs_findings(path, parts[1:]))
    return out


def docs_findings(path, parts):
    name = parts[-1]
    rule = ('document_names', 'rules')
    if parts[0] == 'screenshots':
        return []
    if len(parts) == 1:
        if not name.endswith('.md'):
            return [Finding(('file_catalog', 'product_docs'), path, f'{path}: docs/ enthält nur Dokumente und screenshots/')]
        if name in SYNONYM_DOCS or re.fullmatch(r'RELEASE-.+\.md', name):
            return [Finding(rule, path, f'{path}: synonymer Dokumentname')]
        if name not in FIXED_DOCS and not DOC_NAME.fullmatch(name):
            return [Finding(rule, path, f'{path}: Dokumentname nicht in Großbuchstaben mit Bindestrich')]
        return []
    if len(parts) == 2 and KEBAB.fullmatch(parts[0]) and name.endswith('.md'):
        return []
    return [Finding(('file_catalog', 'product_docs'), path, f'{path}: docs/ hat nur screenshots/ und je Objektart einen Unterordner mit Dokumenten')]


def tool_name_findings(repo):
    out = []
    for path in repo.files:
        if not path.startswith('project/tools/'):
            continue
        parts = path.split('/')[2:]
        name = parts[-1]
        stem, suffix = name.rsplit('.', 1) if '.' in name else (name, '')
        ok = True
        if suffix == 'py':
            ok = re.fullmatch(r'[a-z][a-z0-9_]*', stem) is not None
        elif suffix in ('js', 'mjs', 'cjs'):
            ok = re.fullmatch(r'[a-z0-9]+(?:-[a-z0-9]+)*(?:\.[a-z]+)*', stem) is not None
        elif suffix == 'ps1':
            ok = re.fullmatch(r'[A-Z][a-z]+-[A-Za-z0-9]+', stem) is not None
        folders_ok = all(KEBAB.fullmatch(folder) or folder in ('src', 'test', 'java', 'resources', 'main') or '.' in folder
                         or re.fullmatch(r'[a-z]+', folder) for folder in parts[:-1])
        if not ok or not folders_ok:
            out.append(Finding(('file_catalog', 'tool_names'), path, f'{path}: Werkzeugname folgt nicht der Konvention seiner Technik'))
    return out


def product_version(repo, unit_root):
    """Produktversion an ihrer maßgeblichen Stelle (Gradle, .NET, npm oder Python)."""
    for base in (unit_root, unit_root + '/project'):
        config = f'{base}/config/app.config'
        if config in repo.file_set:
            match = re.search(r'^appVersion[ \t]*=[ \t]*(.*)$', repo.text(config), re.M)
            if match:
                return match.group(1).strip()
        properties = f'{base}/gradle.properties'
        if properties in repo.file_set:
            match = re.search(r'^(?:release\.versionName|versionName|VERSION_NAME)\s*=\s*(\S+)$', repo.text(properties), re.M)
            if match:
                return match.group(1)
        props = f'{base}/Directory.Build.props'
        if props in repo.file_set:
            match = re.search(r'<Version>([^<]+)</Version>', repo.text(props))
            if match:
                return match.group(1).strip()
        package = f'{base}/package.json'
        if package in repo.file_set:
            version = json.loads(repo.text(package)).get('version')
            if version:
                return version
        pyproject = f'{base}/pyproject.toml'
        if pyproject in repo.file_set:
            match = re.search(r'^version\s*=\s*"([^"]+)"', repo.text(pyproject), re.M)
            if match:
                return match.group(1)
    return None


def unit_findings(repo, tags):
    out = []
    for unit, unit_root in repo.units.items():
        prefix = '' if repo.profile == 'einzelrepo' else unit_root + '/'
        docs = unit_root + '/docs/'
        entry = 'README.md' if repo.profile == 'einzelrepo' else prefix + 'UEBERBLICK.md'
        for required in [entry, prefix + 'CHANGELOG.md', docs + 'ENTWICKLUNG.md']:
            if required not in repo.file_set:
                out.append(Finding(('document_names', 'product_root'), required, f'{required} fehlt'))
        name = None
        if entry in repo.file_set:
            titles = re.findall(r'^# (.+)$', repo.text(entry), re.M)
            name = titles[0].strip() if len(titles) == 1 else None
            if name is None:
                out.append(Finding(('area_overview',), entry, f'{entry}: genau eine Hauptüberschrift erwartet'))
            if repo.profile == 'monorepo':
                out.extend(overview_findings(repo, unit, entry))
        changelog = prefix + 'CHANGELOG.md'
        if changelog in repo.file_set:
            lines = repo.text(changelog).split('\n')
            if lines[:1] != ['# Änderungen']:
                out.append(Finding(('document_names', 'rules'), changelog, f'{changelog}: erste Zeile muss „# Änderungen“ sein'))
            for line in lines:
                if line.startswith('## ') and not CHANGELOG_HEADING.fullmatch(line):
                    out.append(Finding(('document_names', 'rules'), changelog, f'{changelog}: ungültige Überschrift {line!r}'))
        development = docs + 'ENTWICKLUNG.md'
        if development in repo.file_set:
            headings = [h for h in re.findall(r'^## (.+)$', repo.text(development), re.M) if h in DEVELOPMENT_ORDER]
            if headings != [h for h in DEVELOPMENT_ORDER if h in headings] or len(headings) != len(set(headings)):
                out.append(Finding(('document_names', 'rules'), development, f'{development}: Abschnittsfolge weicht von {DEVELOPMENT_ORDER} ab'))
        version = product_version(repo, unit_root)
        tag = (f'{unit}/v{version}' if repo.profile == 'monorepo' else f'v{version}') if version else None
        notes = docs + 'RELEASE_NOTES.md'
        if tag and tag in tags:
            if notes not in repo.file_set:
                out.append(Finding(('document_names', 'docs'), notes, f'{notes} fehlt, obwohl {tag} existiert'))
            elif name:
                first = repo.text(notes).split('\n')[0]
                if first != f'{name} {version}' and not first.startswith(f'{name} {version} – '):
                    out.append(Finding(('document_names', 'docs'), notes, f'{notes}: erste Zeile muss „{name} {version}“ lauten, optional „ – <Thema>“'))
        elif tag:
            out.append(Finding(('versions_and_tags',), unit_root, f'{unit_root}: Versions-Tag {tag} zur aktuellen Version fehlt'))
    return out


def overview_findings(repo, unit, path):
    out, text = [], repo.text(path)
    if f'actions/workflows/{unit}-check.yml/badge.svg' not in text:
        out.append(Finding(('workflow_catalog', 'names'), path, f'{path}: CI-Statusbadge von {unit}-check.yml fehlt'))
    if '../../README.md' not in text:
        out.append(Finding(('area_overview',), path, f'{path}: Rückverweis auf die README fehlt'))
    out.extend(image_findings(repo, path))
    headings = [h for h in re.findall(r'^## (.+)$', text, re.M)]
    order = [OVERVIEW_ORDER.index('Funktionen' if h == 'Beschreibung' else h) for h in headings if h in OVERVIEW_ORDER or h == 'Beschreibung']
    unknown = [h for h in headings if h not in OVERVIEW_ORDER and h != 'Beschreibung']
    if unknown or order != sorted(order) or len(order) != len(set(order)):
        out.append(Finding(('area_overview',), path, f'{path}: Hauptabschnitte und Reihenfolge weichen von {OVERVIEW_ORDER} ab'))
    return out


def link_findings(repo):
    """Lokale Markdown-Verweise aller versionierten Dokumente, mit Groß-/Kleinschreibung."""
    out, names = [], set(repo.files) | {str(PurePosixPath(p).parent) for p in repo.files}
    for directory in list(names):
        names |= {str(parent) for parent in PurePosixPath(directory).parents}
    for path in repo.files:
        if not path.endswith('.md') or '/node_modules/' in path:
            continue
        text = repo.text(path)
        for match in re.finditer(r'!?\[[^\]]*\]\(([^)]+)\)|src="([^"]+)"', text):
            raw = (match.group(1) or match.group(2)).strip()
            target = unquote(re.split(r'\s+["\']', raw, maxsplit=1)[0].strip('<>').split('#', 1)[0].split('?', 1)[0])
            if not target or re.match(r'^[A-Za-z][A-Za-z0-9+.-]*:', target):
                continue
            resolved = PurePosixPath(*[part for part in (PurePosixPath(path).parent / target).parts])
            normal = []
            for part in resolved.parts:
                if part == '..':
                    normal = normal[:-1]
                elif part != '.':
                    normal.append(part)
            if '/'.join(normal) not in names and not (repo.root / '/'.join(normal)).exists():
                line = text.count('\n', 0, match.start()) + 1
                out.append(Finding(('rules_and_documentation',), path, f'{path}:{line}: Verweis {raw} zeigt ins Leere'))
    return out


def readme_findings(repo, tags):
    out = []
    if 'README.md' not in repo.file_set:
        return [Finding(('file_catalog', 'repository_root'), 'README.md', 'README.md fehlt')]
    text = repo.text('README.md')
    if repo.profile == 'monorepo':
        for unit, unit_root in repo.units.items():
            if f'{unit_root}/UEBERBLICK.md' not in text:
                out.append(Finding(('rules_and_documentation',), 'README.md', f'README.md: Verweis auf {unit_root}/UEBERBLICK.md fehlt'))
    for unit, unit_root in repo.units.items():
        version = product_version(repo, unit_root)
        tag = (f'{unit}/v{version}' if repo.profile == 'monorepo' else f'v{version}') if version else None
        if tag in tags and f'releases/tag/{tag}' not in text:
            out.append(Finding(('rules_and_documentation',), 'README.md', f'README.md: Download der aktuellen Version {tag} fehlt'))
    if repo.profile == 'monorepo':
        out.extend(root_readme_findings(repo))
    out.extend(image_findings(repo, 'README.md', header_allowed=True))
    return out


def without_code(text):
    """Text ohne Inhalt eingezäunter Codeblöcke; die Zeilenzahl bleibt erhalten."""
    return re.sub(r'^(```|~~~).*?^\1[^\n]*$', lambda m: '\n' * m.group(0).count('\n'), text, flags=re.M | re.S)


def image_size(path):
    """Breite und Höhe einer PNG-, GIF-, WebP- oder JPEG-Datei, sonst None."""
    try:
        data = path.read_bytes()
    except OSError:
        return None
    if data[:8] == b'\x89PNG\r\n\x1a\n':
        return struct.unpack('>II', data[16:24])
    if data[:6] in (b'GIF87a', b'GIF89a'):
        return struct.unpack('<HH', data[6:10])
    if data[:4] == b'RIFF' and data[8:12] == b'WEBP':
        chunk = data[12:16]
        if chunk == b'VP8 ':
            width, height = struct.unpack('<HH', data[26:30])
            return width & 0x3fff, height & 0x3fff
        if chunk == b'VP8L':
            bits = int.from_bytes(data[21:25], 'little')
            return (bits & 0x3fff) + 1, ((bits >> 14) & 0x3fff) + 1
        if chunk == b'VP8X':
            return int.from_bytes(data[24:27], 'little') + 1, int.from_bytes(data[27:30], 'little') + 1
    if data[:2] == b'\xff\xd8':
        i = 2
        while i + 9 < len(data) and data[i] == 0xff:
            marker, length = data[i + 1], struct.unpack('>H', data[i + 2:i + 4])[0]
            if 0xc0 <= marker <= 0xcf and marker not in (0xc4, 0xc8, 0xcc):
                height, width = struct.unpack('>HH', data[i + 5:i + 9])
                return width, height
            i += 2 + length
    return None


def local_target(path, target):
    return not re.match(r'^[A-Za-z][A-Za-z0-9+.-]*:', target)


def image_findings(repo, path, header_allowed=False):
    """Bilder in README und Bereichsüberblick nach readme.preview_images."""
    out, text = [], without_code(repo.text(path))
    rule = ('readme', 'preview_images')
    for match in re.finditer(r'!\[[^\]]*\]\(<?([^)\s>]+)', text):
        if local_target(path, match.group(1)):
            line = text.count('\n', 0, match.start()) + 1
            out.append(Finding(rule, path, f'{path}:{line}: Bild {match.group(1)} als <img> mit width einbinden, nicht als Markdown-Bild'))
    for match in re.finditer(r'<img\b[^>]*>', text):
        tag, line = match.group(0), text.count('\n', 0, match.start()) + 1
        source = re.search(r'\bsrc="([^"]+)"', tag)
        if not source or not local_target(path, source.group(1)):
            continue
        width = re.search(r'\bwidth="([^"]*)"', tag)
        if header_allowed and source.group(1) == 'project/assets/header.png' and width and width.group(1) == '100%':
            continue
        if not width or not width.group(1).isdigit():
            out.append(Finding(rule, path, f'{path}:{line}: Bild {source.group(1)} ohne feste Breite in Pixeln'))
            continue
        size = image_size(repo.root / PurePosixPath(path).parent / unquote(source.group(1)))
        if size:
            limit = PORTRAIT_MAX if size[1] >= size[0] else LANDSCAPE_MAX
            if int(width.group(1)) > limit:
                out.append(Finding(rule, path, f'{path}:{line}: Bild {source.group(1)} mit Breite {width.group(1)}, höchstens {limit}'))
    return out


def root_readme_findings(repo):
    """Fester Aufbau der Stamm-README im Profil monorepo (root_readme)."""
    out, text = [], without_code(repo.text('README.md'))
    rule = ('root_readme',)

    def add(message):
        out.append(Finding(rule, 'README.md', f'README.md: {message}'))

    lines = text.split('\n')
    first = next((line for line in lines if line.strip()), '')
    if not README_HEADER.match(first):
        add('erste Zeile muss das Kopfbild <p align="center"><img src="project/assets/header.png" alt="…" width="100%"></p> sein')
    if len(re.findall(r'^# .+$', text, re.M)) != 1:
        add('genau eine Hauptüberschrift „# <Repository-Name>“ erwartet')
    sections = re.findall(r'^## (.+)$', text, re.M)
    if (any(h not in README_SECTIONS for h in sections) or len(sections) != len(set(sections))
            or sections != [h for h in README_SECTIONS if h in sections]
            or any(h not in sections for h in README_SECTIONS if h != 'Zusammenspiel')):
        add(f'Hauptabschnitte und Reihenfolge weichen von {README_SECTIONS} ab (Zusammenspiel optional)')
    products = re.search(r'^## Produkte\n(.*?)(?=^## |\Z)', text, re.M | re.S)
    if not products:
        return out
    body = products.group(1)
    rows = [[cell.strip() for cell in line.strip().strip('|').split('|')] for line in body.split('\n') if line.startswith('|')]
    if not rows or rows[0] != README_TABLE:
        add(f'„Produkte“ muss mit der Tabelle {" | ".join(README_TABLE)} beginnen')
        return out
    names, units = [], []
    for row in rows[2:]:
        link = re.fullmatch(r'\[([^\]]+)\]\((project/[^/)]+)/UEBERBLICK\.md\)', row[0])
        if not link:
            add(f'Tabellenzeile {row[0]!r}: Produktname muss auf den Bereichsüberblick verweisen')
            continue
        names.append(link.group(1))
        units.append(link.group(2))
    for unit_root in repo.units.values():
        if units.count(unit_root) != 1:
            add(f'Produkttabelle muss genau eine Zeile für {unit_root} enthalten')
    parts = re.split(r'^### (.+)$', body, flags=re.M)
    headings = parts[1::2]
    if headings != names:
        add(f'Unterabschnitte {headings} müssen der Produkttabelle {names} entsprechen')
    for heading, section, unit_root in zip(headings, parts[2::2], units):
        images = [s for s in re.findall(r'<img\b[^>]*\bsrc="([^"]+)"', section) if local_target('README.md', s)]
        if len(images) != 1 or not images[0].startswith(unit_root + '/docs/screenshots/'):
            add(f'Unterabschnitt „{heading}“ braucht genau ein Vorschaubild aus {unit_root}/docs/screenshots/')
    return out


def tag_findings(repo, tags):
    out = []
    for tag in tags:
        if repo.profile == 'monorepo':
            match = re.fullmatch(r'([a-z0-9-]+)/v[0-9][0-9A-Za-z.\-+]*', tag)
            ok = match and match.group(1) in repo.units
        else:
            ok = re.fullmatch(r'v[0-9][0-9A-Za-z.\-+]*', tag)
        if not ok:
            out.append(Finding(('versions_and_tags',), f'refs/tags/{tag}', f'Tag {tag}: keine Versions-Tag-Form des Profils {repo.profile}'))
    return out


# ---------------------------------------------------------------------------
# Workflows


def triggers(text):
    block = re.search(r'(?ms)^on:[ \t]*\n(.*?)(?=^\S|\Z)', text)
    return re.findall(r'(?m)^  ([a-z_]+):', block.group(1)) if block else []


def trigger_paths(text, event):
    # Ohne DOTALL: .* darf nicht über das Zeilenende hinaus lesen, sonst verschluckt die Listenform Folgezeilen.
    match = re.search(r'(?m)^  ' + event + r':\n((?:    .*\n|\s*\n)*)', text)
    if not match:
        return None
    paths = re.search(r'(?m)^    paths:\s*(?:\[([^\]]*)\]|\n((?:      - .*\n)+))', match.group(1))
    if not paths:
        return None
    raw = paths.group(1).split(',') if paths.group(1) is not None else [line.strip()[2:] for line in paths.group(2).splitlines()]
    return [item.strip().strip('\'"') for item in raw if item.strip()]


def workflow_findings(repo):
    out, uploads, texts, pins = [], [], {}, {}
    names = repo.units if repo.profile == 'monorepo' else {}
    for path in [p for p in repo.files if re.fullmatch(r'\.github/workflows/[^/]+\.ya?ml', p)]:
        name = PurePosixPath(path).name
        text = repo.text(path)
        texts[name] = text
        on = triggers(text)
        owner = next((unit for unit in sorted(names, key=len, reverse=True) if name.startswith(unit + '-')), None)
        purpose = name[len(owner) + 1:-4] if owner else None
        repository = re.fullmatch(r'repository-([a-z0-9-]+)\.yml', name)
        if repo.profile == 'monorepo':
            valid = repository or (owner and re.fullmatch(r'check(?:-[a-z0-9]+)?|release', purpose))
        else:
            valid = repository or re.fullmatch(r'check(?:-[a-z0-9]+)?\.yml|release\.yml', name)
        if not valid:
            out.append(Finding(('workflow_catalog', 'names'), path, f'{path}: Name nicht nach workflow_catalog.names'))
        kind = 'reusable' if repository and repository.group(1).endswith('-check') else \
            'stem' if name == 'repository-check.yml' else \
            'release' if name.endswith('release.yml') else \
            'check' if re.search(r'(?:^|-)check(?:-[a-z0-9]+)?\.yml$', name) else 'other'
        if kind == 'reusable' and on != ['workflow_call']:
            out.append(Finding(('workflow_catalog', 'triggers'), path, f'{path}: wiederverwendbarer Prüfablauf nur mit workflow_call'))
        if kind == 'check' and (sorted(on) != ['pull_request', 'push', 'workflow_call', 'workflow_dispatch']
                                or not re.search(r"(?m)^    branches: \['\*\*'\]", text)):
            out.append(Finding(('workflow_catalog', 'triggers'), path, f"{path}: Prüfweg mit push (branches: ['**']), pull_request, workflow_call und workflow_dispatch"))
        if kind == 'release' and (on != ['workflow_dispatch'] or not re.search(r'(?m)^      tag:', text) or not re.search(r'(?m)^      publish:', text)):
            out.append(Finding(('workflow_catalog', 'release_workflow'), path, f'{path}: Release-Weg nur über workflow_dispatch mit Eingaben tag und publish'))
        if kind == 'stem' and (trigger_paths(text, 'push') is not None or 'pull_request' not in on or not re.search(r"(?m)^    branches: \['\*\*'\]", text)):
            out.append(Finding(('workflow_catalog', 'triggers'), path, f'{path}: Stammprüfung bei jedem Push auf Branches und Pull Request ohne Pfadfilter'))
        structure = ('workflow_catalog', 'structure')
        if not re.search(r'(?m)^permissions:\s*\n\s+contents: read', text):
            out.append(Finding(structure, path, f'{path}: permissions mit contents: read auf Workflow-Ebene fehlen'))
        has_concurrency = re.search(r'(?m)^concurrency:', text)
        if kind == 'reusable' and has_concurrency:
            out.append(Finding(structure, path, f'{path}: wiederverwendbarer Prüfablauf ohne eigene concurrency'))
        if kind != 'reusable' and not has_concurrency:
            out.append(Finding(structure, path, f'{path}: concurrency fehlt'))
        # Der Dateiname hält die Gruppe eindeutig, auch wenn ein Release-Weg mehrere Prüfwege per workflow_call aufruft.
        group = re.escape(name[:-4]) + r'-\$\{\{ github\.workflow \}\}-\$\{\{ github\.ref \}\}'
        if kind in ('check', 'stem') and not re.search(r'group: ' + group + r'\s*\n\s*cancel-in-progress: true', text):
            out.append(Finding(structure, path, f'{path}: Prüfweg löst überholte Läufe nicht eindeutig ab '
                                                f'(group {name[:-4]}-${{{{ github.workflow }}}}-${{{{ github.ref }}}})'))
        checkouts = len(re.findall(r'uses:\s*actions/checkout@', text))
        if checkouts > len(re.findall(r'persist-credentials:\s*false', text)):
            out.append(Finding(structure, path, f'{path}: Checkout ohne persist-credentials: false'))
        for action in re.findall(r'(?m)^\s*(?:-\s*)?uses:\s*(\S+.*)$', text):
            if action.startswith('./'):
                continue
            if not SHA_PIN.search(action):
                out.append(Finding(structure, path, f'{path}: Action nicht an Commit-SHA gebunden: {action}'))
            pins.setdefault(action.split('@')[0], set()).add(action.split('@')[1].split()[0] if '@' in action else '')
        count = text.count('actions/upload-artifact@')
        if count:
            title = re.search(r'(?m)^name:\s*(.+)$', text)
            uploads.append(title.group(1).strip().strip('\'"') if title else name)
            if len(re.findall(r'(?m)retention-days:\s*1\s*$', text)) < count:
                out.append(Finding(('permissions_and_artifacts',), path, f'{path}: Artefakt-Upload ohne retention-days: 1'))
        if kind == 'check':
            out.extend(path_filter_findings(repo, path, text, owner))
    for action, shas in sorted(pins.items()):
        if len(shas) > 1:
            out.append(Finding(('monorepo', 'ci'), '.github/workflows', f'Action {action} ist in mehreren Ständen gepinnt'))
    cleanup = texts.get('repository-artifact-cleanup.yml')
    if uploads and cleanup is not None:
        block = re.search(r'workflow_run:\s*\n(?:\s*#[^\n]*\n)*\s*workflows:\s*(?:\[([^\]]*)\]|\n((?:\s*- [^\n]+\n)+))', cleanup)
        listed = [] if not block else [item.strip().lstrip('- ').strip('\'"') for item in
                                       (block.group(1).split(',') if block.group(1) is not None else block.group(2).splitlines()) if item.strip()]
        if sorted(listed) != sorted(uploads) or re.search(r'(?m)^\s*schedule:', cleanup):
            out.append(Finding(('permissions_and_artifacts',), '.github/workflows/repository-artifact-cleanup.yml',
                               'repository-artifact-cleanup.yml: Auslöser sind genau die Workflows mit Artefakt-Uploads, ohne Zeitplan'))
    return out


def shared_source(repo, item):
    """Wahr, wenn ein Pfadfilter in einem anderen Bereich eine in „Gemeinsame Quellen“ benannte Quelle beobachtet."""
    base = item.rstrip('*').rstrip('/')
    lines = [line for section in repo.rules.get('repository_rules', {}).get('sections', []) if section.get('title') == 'Gemeinsame Quellen'
             for line in section.get('content', [])]
    named = {match.rstrip('/.,;:)') for line in lines for match in re.findall(r'project/[^\s,;()]+', line)}
    return any(base == source or base.startswith(source + '/') for source in named if source.count('/') >= 2)


def path_filter_findings(repo, path, text, owner):
    out = []
    rule = ('monorepo', 'ci') if repo.profile == 'monorepo' else ('einzelrepo', 'ci')
    push, pull = trigger_paths(text, 'push'), trigger_paths(text, 'pull_request')
    if push != pull:
        out.append(Finding(rule, path, f'{path}: push und pull_request verwenden unterschiedliche Pfade'))
    if push is None:
        return out
    called = set(re.findall(r'uses:\s*\./\.github/workflows/([^\s@]+)', text))
    filtered = {item.rsplit('/', 1)[-1] for item in push if item.startswith('.github/workflows/')}
    if path not in push:
        out.append(Finding(rule, path, f'{path}: eigene Workflow-Datei fehlt im Pfadfilter'))
    for flow in sorted(called - filtered):
        out.append(Finding(rule, path, f'{path}: aufgerufener Workflow {flow} fehlt im Pfadfilter'))
    if owner and not any(item.startswith(f'project/{owner}/') for item in push):
        out.append(Finding(rule, path, f'{path}: Pfadfilter ohne Pfad im eigenen Bereich'))
    for item in push:
        if item in (RULES_FILE, 'README.md', 'AGENTS.md'):
            out.append(Finding(rule, path, f'{path}: Pfadfilter enthält {item}'))
        other = re.match(r'project/([^/*]+)', item)
        if owner and other and other.group(1) not in (owner, *PROJECT_DIRS) and not shared_source(repo, item):
            out.append(Finding(rule, path, f'{path}: Pfadfilter enthält fremden Bereich {item}'))
        flow = re.match(r'\.github/workflows/(.+)$', item)
        if flow and flow.group(1) not in called | {PurePosixPath(path).name}:
            out.append(Finding(rule, path, f'{path}: Pfadfilter enthält fremde Workflow-Datei {item}'))
    return out


# ---------------------------------------------------------------------------
# Android: gemeinsame Plattformwerte und Bausteine


ANDROID_VERSIONS = 'project/gradle/android.versions.toml'
ANDROID_INCLUDES = ('android-grundtest.gradle', 'android-release.gradle', 'android-store-inhalte.gradle')


def sdk_numbers(name, text):
    return re.findall(rf'(?<![A-Za-z.]){name}(?:Version)?\s*(?:(?:=|:)\s*)?["\']?([0-9]+)', text)


def android_findings(repo):
    """Plattformwerte nur aus androidCommon (file_catalog.project_level), Bausteine in jedem App-Modul."""
    out = []
    for unit, unit_root in repo.units.items():
        prefix = unit_root + '/'
        builds = [p for p in repo.files if p.startswith(prefix) and re.search(r'(?:^|/)build\.gradle(?:\.kts)?$', p)
                  and not {'node_modules', 'build'} & set(p.split('/'))]
        settings = [p for p in repo.files if p.startswith(prefix) and re.search(r'(?:^|/)settings\.gradle(?:\.kts)?$', p)]
        if not builds or not any('com.android' in repo.text(p) or 'android' in repo.text(p) for p in builds):
            continue
        rule = ('file_catalog', 'project_level')
        if not any('gradle/android.versions.toml' in repo.text(p) and 'androidCommon' in repo.text(p) for p in settings):
            out.append(Finding(rule, unit_root, f'{unit_root}: bindet {ANDROID_VERSIONS} nicht als Version Catalog androidCommon ein'))
        for path in builds:
            text = repo.text(path)
            for name in ('minSdk', 'compileSdk', 'targetSdk'):
                if sdk_numbers(name, text):
                    out.append(Finding(rule, path, f'{path}: setzt {name} als eigene Zahl; Quelle ist androidCommon'))
            if re.search(r'JavaVersion\.VERSION_[0-9_]+|JvmTarget\.JVM_[0-9_]+|jvmToolchain\([0-9]+\)', text):
                out.append(Finding(rule, path, f'{path}: setzt eine eigene Java-Version; Quelle ist androidCommon'))
            is_app = any('android.application' in line and 'apply false' not in line for line in text.splitlines())
            for include in ANDROID_INCLUDES if is_app else ():
                if include not in text:
                    out.append(Finding(('shared_building_blocks',), path, f'{path}: App-Modul bindet project/gradle/{include} nicht ein'))
    return out


# ---------------------------------------------------------------------------
# Bausteine


def building_block_findings(repo):
    rule = ('shared_building_blocks',)
    if BUILDING_BLOCKS not in repo.file_set:
        return [Finding(rule, BUILDING_BLOCKS, f'{BUILDING_BLOCKS} fehlt')]
    out, names = [], set()
    for block in json.loads(repo.text(BUILDING_BLOCKS)).get('building_blocks', []):
        name = block.get('name', '')
        if not name or name in names or not block.get('leading') or not block.get('files'):
            out.append(Finding(rule, BUILDING_BLOCKS, f'{BUILDING_BLOCKS}: Baustein „{name}“ braucht eindeutigen Namen, führendes Repository und Dateien'))
        names.add(name)
        for entry in block.get('files', []):
            relative = entry.get('path', '')
            if not relative or not (repo.root / relative).is_file():
                out.append(Finding(rule, relative or BUILDING_BLOCKS, f'{BUILDING_BLOCKS}: {name}: Datei {relative} fehlt'))
            elif file_digest(repo.root / relative) != entry.get('sha256'):
                out.append(Finding(rule, relative, f'{BUILDING_BLOCKS}: {name}: {relative} weicht vom eingetragenen Stand ab'))
    return out


# ---------------------------------------------------------------------------
# Ablauf


def open_repository(root, findings):
    rules = load_rules(root, findings)
    if rules is None:
        return None
    profile = rules.get('repository_rules', {}).get('profile')
    files = tracked_files(root)
    areas, units = {}, {}
    if profile == 'monorepo':
        for entry in rules.get('area_rules', []):
            scope = entry.get('scope', '')
            if re.fullmatch(r'project/[^/]+', scope):
                areas[scope.split('/')[1]] = entry
        on_disk = {path.split('/')[1] for path in files if path.startswith('project/') and path.count('/') >= 2} - PROJECT_DIRS
        for area in sorted(on_disk ^ set(areas)):
            findings.append(Finding(('monorepo', 'area_root'), f'project/{area}', f'project/{area}: Bereichswurzel und area_rules-Eintrag passen nicht zusammen'))
        for area in sorted(on_disk | set(areas)):
            if not KEBAB.fullmatch(area):
                findings.append(Finding(('monorepo', 'area_root'), f'project/{area}', f'project/{area}: Bereichsname ist nicht kebab-case'))
            units[area] = f'project/{area}'
    elif profile == 'einzelrepo':
        units['.'] = 'project'
    return Repository(root, files, rules, profile, areas, units)


def local_extension(repo):
    module_path = repo.root / 'project' / 'tools' / 'check_repository_local.py'
    if not module_path.is_file():
        return []
    spec = importlib.util.spec_from_file_location('check_repository_local', module_path)
    module = importlib.util.module_from_spec(spec)
    module.Finding = Finding
    spec.loader.exec_module(module)
    return list(module.local_findings(repo))


def collect(root):
    findings = []
    repo = open_repository(root, findings)
    if repo is None:
        return findings
    tags = [tag for tag in git(root, 'tag', '--list').split('\n') if tag]
    findings += rules_findings(repo)
    findings += base_contents_findings(repo)
    findings += link_findings(repo)
    findings += readme_findings(repo, tags)
    findings += workflow_findings(repo)
    if repo.profile in ('monorepo', 'einzelrepo'):
        findings += catalog_findings(repo)
        findings += tool_name_findings(repo)
        findings += unit_findings(repo, tags)
        findings += tag_findings(repo, tags)
        findings += building_block_findings(repo)
        findings += android_findings(repo)
    findings += local_extension(repo)
    return [finding for finding in dict.fromkeys(findings) if not suppressed(repo, finding)]


def main(argv=None):
    parser = argparse.ArgumentParser(description='Gemeinsame Stammprüfung nach common_standard.')
    parser.add_argument('--root', type=Path, default=TOOLS.parents[1], help='Repository-Stamm')
    args = parser.parse_args(argv)
    findings = collect(args.root.resolve())
    for finding in findings:
        print(f'FEHLER: {finding.message} [{".".join(finding.rule)}]')
    print(f'Stammprüfung: {len(findings)} Befund(e).')
    return 1 if findings else 0


if __name__ == '__main__':
    sys.exit(main())
