"""Prüft die gemeinsamen Repository-Verträge ohne persönliche Daten oder Netzverkehr."""
import ast
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
ERRORS = []

def check(condition, message):
    if not condition:
        ERRORS.append(message)

def unique_pairs(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f'Doppelter JSON-Schlüssel: {key}')
        result[key] = value
    return result

def sections_valid(sections):
    return isinstance(sections, list) and all(
        isinstance(s, dict) and isinstance(s.get('title'), str)
        and isinstance(s.get('content'), list) and all(isinstance(line, str) for line in s['content'])
        and sections_valid(s.get('sections')) for s in sections)

def workflow_paths(text):
    """Liest die hier verwendeten einzeiligen Listen; unbekannte Schreibweisen werden abgewiesen."""
    paths = re.findall(r"(?m)^    paths:\s*(\[[^\n]+\])\s*$", text)
    if len(paths) != 2:
        raise ValueError("Pfadfilter für Push und Pull Request fehlen oder sind nicht prüfbar")
    parsed = [ast.literal_eval(value) for value in paths]
    if any(not isinstance(value, list) or not all(isinstance(item, str) for item in value) for value in parsed):
        raise ValueError("Ungültiger Pfadfilter")
    return parsed

def workflow_issues(filename, text, areas):
    issues = []
    def require(value, message):
        if not value:
            issues.append(f"{filename}: {message}")
    area = next((name for name in areas if filename.startswith(name + "-")), None)
    require(area is not None or filename.startswith("repository-"), "Workflowname ist keinem Bereich zugeordnet")
    root_permissions = re.search(r"(?m)^permissions:\s*\n((?:  [^\n]+\n)+)", text)
    expected_permissions = {"contents: read", "actions: write"} if filename == "repository-artifact-cleanup.yml" else {"contents: read"}
    permissions = {line.strip() for line in root_permissions.group(1).splitlines()} if root_permissions else set()
    require(permissions == expected_permissions, "Repositoryrechte sind nicht zweckgerecht begrenzt")
    for match in re.finditer(r"(?m)^    permissions:\s*\n((?:      [^\n]+\n)+)", text):
        permissions = {line.strip() for line in match.group(1).splitlines()}
        prior = text[:match.start()]
        job = list(re.finditer(r"(?m)^  ([A-Za-z0-9_-]+):\s*$", prior))
        require(bool(job) and job[-1].group(1) == "release" and permissions == {"contents: write"}, "Unzulässige Jobrechte")
    require("concurrency:" in text and "cancel-in-progress:" in text, "Parallelitätsbegrenzung fehlt")
    if area:
        try:
            push, pr = workflow_paths(text)
            require(set(push) == set(pr), "Push und Pull Request verwenden unterschiedliche Pfadfilter")
            require(f"project/{area}/**" in push and f".github/workflows/{filename}" in push, "Eigener Bereich oder Workflow fehlt im Pfadfilter")
            require(not any(item in push for item in ("agent-rules.json", "AGENTS.md", "README.md")), "Stammdatei löst Bereichsbuild aus")
            require(not any(item.startswith("project/") and item.split("/")[1] in areas and item.split("/")[1] != area for item in push), "Fremder Bereich löst Bereichsbuild aus")
        except (ValueError, SyntaxError) as error:
            issues.append(f"{filename}: {error}")
        require("github.ref" in text and "!startsWith(github.ref, 'refs/tags/')" in text and "github.event_name != 'workflow_dispatch'" in text, "Release-Läufe sind nicht gegen Abbruch geschützt")
        require(f"tags: ['{area}/v*']" in text, "Bereichstag als Auslöser fehlt")
        require("--notes-file" in text, "Release-Text wird nicht übergeben")
        require("inputs.publish == true" in text and "workflow_dispatch" in text, "Release erfordert keine ausdrückliche Auslösung")
    elif filename == "repository-artifact-cleanup.yml":
        require("cancel-in-progress: false" in text and "workflow_run:" in text and "schedule:" in text, "Auslöser oder Schutz der Bereinigung fehlen")
        require("ref: ${{ github.event.repository.default_branch }}" in text and "pull_request_target:" not in text, "Bereinigung nutzt keinen vertrauenswürdigen Standardbranch")
    else:
        require("cancel-in-progress: true" in text and "github.ref" in text, "Überholte Prüfläufe werden nicht branchbezogen abgelöst")
        if "pull_request:" in text and "push:" in text:
            try:
                push, pr = workflow_paths(text)
                require(set(push) == set(pr), "Push und Pull Request verwenden unterschiedliche Pfadfilter")
            except (ValueError, SyntaxError) as error:
                issues.append(f"{filename}: {error}")
    require("pull_request_target:" not in text, "Privilegierter Pull-Request-Auslöser ist nicht zugelassen")
    for action in re.findall(r"uses:\s*([^\s#]+)", text):
        if not action.startswith("./"):
            require(bool(re.search(r"@[0-9a-f]{40}$", action)), f"Action nicht an vollständigen SHA gebunden: {action}")
    if "actions/upload-artifact@" in text:
        require(text.count("retention-days: 1") == text.count("actions/upload-artifact@"), "Artefaktfrist fehlt")
    return issues

def main():
    rules = json.loads((ROOT / 'agent-rules.json').read_text(encoding='utf-8'), object_pairs_hook=unique_pairs,
                       parse_constant=lambda value: (_ for _ in ()).throw(ValueError(value)))
    standard = rules['common_standard']
    digest = hashlib.sha256(json.dumps(standard, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode()).hexdigest()
    source = rules['standard_source']
    check(source['common_standard_sha256'] == digest, 'Der kanonische Standard-Hash stimmt nicht.')
    check(source['version'] == standard['version'] and bool(re.fullmatch(r'[0-9a-f]{64}', source['sha256'])), 'Standardversion oder Quellenhash ungültig.')
    repo = rules['repository_rules']
    check(repo.get('scope') == '.' and repo.get('includes_descendants') is True and repo.get('profile') == 'monorepo' and repo.get('rules_file') == 'agent-rules.json' and sections_valid(repo.get('sections')), 'Allgemeine Projektregeln ungültig.')
    entry = (ROOT / 'AGENTS.md').read_text(encoding='utf-8').strip()
    check(entry == standard['prompt']['agent_instructions']['entry_file']['content'], 'AGENTS.md entspricht nicht dem Einstieg des Standards.')
    tracked = subprocess.check_output(['git', 'ls-files', '-co', '--exclude-standard'], cwd=ROOT, text=True, encoding='utf-8').splitlines()
    allowed_root = {'.gitattributes', '.gitignore', 'AGENTS.md', 'README.md', 'agent-rules.json'}
    for path in tracked:
        if '/' not in path:
            check(path in allowed_root, f'Unerwartete Stammdatei: {path}')
    own = [p for p in tracked if Path(p).name.lower() in ('agents.md', 'agents.override.md', 'readme.md')]
    check(sorted(own) == ['AGENTS.md', 'README.md'], f'Weitere Einstiegsdateien: {own}')
    areas = rules['area_rules']; scopes = [a.get('scope') for a in areas]
    check(len(scopes) == len(set(scopes)), 'Doppelte Bereichszuordnung.')
    names = {'ablage-lotse': 'AblageLotse', 'md-readedit': 'MD ReadEdit', 'sprecherai': 'SprecherAI', 'update-checker': 'UpdateChecker'}
    check(set(scopes) == {f'project/{area}' for area in names}, 'Bereichswurzeln und Regeln stimmen nicht überein.')
    readme = (ROOT / 'README.md').read_text(encoding='utf-8')
    order = ['Vorschau', 'Funktionen', 'Voraussetzungen und Installation', 'Erste Schritte', 'Konfiguration und Daten', 'Entwicklung', 'Hilfe und Mitwirken', 'Lizenz und Verantwortliche']
    for area in areas:
        scope = area['scope']; check(bool(re.fullmatch(r'project/[a-z0-9]+(?:-[a-z0-9]+)*', scope)) and area.get('includes_descendants') is True and sections_valid(area.get('sections')), f'Ungültiger Bereich: {scope}')
    for area, name in names.items():
        base = ROOT / 'project' / area
        for file in ['UEBERBLICK.md', 'CHANGELOG.md', 'docs/ENTWICKLUNG.md', 'docs/RELEASE_NOTES.md', 'docs/VORSCHAU.md']:
            check((base / file).is_file(), f'{area}: Pflichtdatei fehlt: {file}')
        overview = (base / 'UEBERBLICK.md').read_text(encoding='utf-8')
        headers = re.findall(r'^## (.+)$', overview, re.M)
        check(all(h in order for h in headers) and headers == sorted(headers, key=order.index), f'{area}: Abschnittsfolge ungültig: {headers}')
        check(f'actions/workflows/{next((p.name for p in (ROOT / '.github/workflows').glob(f'{area}-*.yml')), '')}/badge.svg' in overview, f'{area}: passendes CI-Badge fehlt.')
        check(f'project/{area}/UEBERBLICK.md' in readme, f'{area}: README verweist nicht auf den Überblick.')
        check((base / 'CHANGELOG.md').read_text(encoding='utf-8').startswith('# Änderungen\n'), f'{area}: Änderungshistorie beginnt falsch.')
        props = base / ('UpdateChecker/UpdateChecker.csproj' if area == 'update-checker' else 'Directory.Build.props')
        tree = ET.parse(props); version = tree.findtext('.//InformationalVersion' if area == 'update-checker' else './/Version')
        notes = (base / 'docs/RELEASE_NOTES.md').read_text(encoding='utf-8').splitlines()
        first = notes[0] if notes else ''
        check(bool(version) and first.startswith(f'{name} {version}') and not first.startswith('#'), f'{area}: Version oder Release-Text unklar.')
        row = next((line for line in readme.splitlines() if line.startswith(f'| {name} |')), '')
        check(bool(version) and f'/releases/download/{area}/v{version}/' in row and f'project/{area}/UEBERBLICK.md' in row, f'{area}: README-Tabelle benötigt aktuelle Version, Download und Überblick.')
        development = (base / 'docs/ENTWICKLUNG.md').read_text(encoding='utf-8')
        expected_development = ['Voraussetzungen', 'Einrichtung', 'Aufbau', 'Bauen', 'Prüfen', 'Vorschau', 'Version und Release', 'CI']
        dev_headers = re.findall(r'^## (.+)$', development, re.M)
        check(dev_headers[:len(expected_development)] == expected_development, f'{area}: Entwicklungsanleitung hat keine einheitliche Abschnittsfolge.')
        history = (base / 'CHANGELOG.md').read_text(encoding='utf-8')
        for heading in re.findall(r'^## (.+)$', history, re.M):
            check(bool(re.fullmatch(r'Noch nicht veröffentlicht|Version .+ – \d{1,2}\. [A-Za-zÄÖÜäöü]+ \d{4}(?: – .+)?', heading)), f'{area}: Ungültiger Änderungsabschnitt: {heading}')
        tag = subprocess.run(['git', 'rev-parse', '--verify', f'refs/tags/{area}/v{version}'], cwd=ROOT, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        if os.environ.get('GITHUB_REF_TYPE') == 'tag':
            check(tag.returncode == 0, f'{area}: Versionstag fehlt im Taglauf.')
        workflows = list((ROOT / '.github/workflows').glob(f'{area}-*.yml'))
        check(bool(workflows), f'{area}: Workflow fehlt.')
    workflow_files = list((ROOT / '.github/workflows').glob('*.yml'))
    pins = {}
    for wf in workflow_files:
        text = wf.read_text(encoding='utf-8')
        ERRORS.extend(workflow_issues(wf.name, text, names))
        for action in re.findall(r'uses:\s*([^\s#]+)', text):
            if '@' in action and not action.startswith('./'):
                package, pin = action.rsplit('@', 1)
                pins.setdefault(package, set()).add(pin)
    for package, versions in pins.items():
        check(len(versions) == 1, f'{package}: uneinheitliche Action-Pins.')
    shared = (ROOT / '.github/workflows/repository-release-export-tests.yml').read_text(encoding='utf-8')
    try:
        push, pr = workflow_paths(shared)
        check(set(push) == set(pr), 'Gemeinsame Werkzeuge: Pfadfilter unterscheiden sich.')
        for path in ('project/tools/cleanup-artifacts.cjs', 'project/tools/cleanup-artifacts.test.cjs'):
            check(path in push and path in pr, f'Änderungen an {path} lösen keine Werkzeugprüfung aus.')
        check('node --test project/tools/cleanup-artifacts.test.cjs' in shared, 'Artefaktbereinigung wird bei Änderungen nicht geprüft.')
    except (ValueError, SyntaxError) as error:
        check(False, f'Gemeinsame Werkzeuge: {error}')
    cleanup = (ROOT / '.github/workflows/repository-artifact-cleanup.yml').read_text(encoding='utf-8')
    check('workflow_run:' in cleanup and "workflows: ['*', '!Actions-Artefakte bereinigen']" in cleanup and 'schedule:' in cleanup, 'Bereinigungsauslöser fehlen.')
    documents = [ROOT / 'README.md', *(ROOT / 'project').rglob('*.md')]
    for path in documents:
        relative = path.relative_to(ROOT).as_posix()
        content = re.sub(r'```.*?```|`[^`]*`', '', path.read_text(encoding='utf-8'), flags=re.S)
        targets = re.findall(r'\]\(([^)]+)\)', content) + re.findall(r'\bsrc="([^"]+)"', content)
        for target in targets:
            target = target.split('#', 1)[0].split('?', 1)[0]
            if target and not re.match(r'^[a-zA-Z][a-zA-Z0-9+.-]*:', target):
                check((path.parent / target).exists(), f'{relative}: Linkziel fehlt: {target}')
    if ERRORS:
        for error in ERRORS: print('FEHLER:', error, file=sys.stderr)
        return 1
    print('Gemeinsame Repository-Prüfung bestanden.')
    return 0

if __name__ == '__main__':
    sys.exit(main())
