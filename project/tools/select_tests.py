"""Wählt die Funktionstest-Einheiten, deren Pfade sich geändert haben (Baustein testauswahl).

Jede Produkteinheit mit Funktionstests trägt in ihrer Wurzel project/<bereich>/testplan.json:
{"version": 1, "einheiten": {"<einheit>": ["<Glob relativ zur Produktwurzel>", …]},
 "ignoriert": ["docs/**", "UEBERBLICK.md", "CHANGELOG.md"]}
Eine Einheit wird gewählt, sobald sich ein Pfad ändert, der zu einem ihrer Globs passt.
Änderungen außerhalb aller Einheiten und außerhalb von ignoriert lösen nur Stufe 1 und 2 aus.

Aufruf aus dem Repository-Stamm:
    python project/tools/select_tests.py --base <commit> [--head <commit>]
    python project/tools/select_tests.py --all
Ausgabe: JSON {"<bereich>": ["<einheit>", …]} für jeden Bereich mit testplan.json.
"""
import argparse
import fnmatch
import json
from pathlib import Path, PurePosixPath
import re
import subprocess

ROOT = Path(__file__).resolve().parents[2]
UNIT_NAME = re.compile(r'[a-z0-9]+(?:-[a-z0-9]+)*')


def load_plans(root=ROOT):
    """Liest alle testplan.json unter project/<bereich>/ und prüft ihr Format."""
    plans = {}
    for path in sorted((Path(root) / 'project').glob('*/testplan.json')):
        name = f'project/{path.parent.name}/testplan.json'
        plan = json.loads(path.read_text(encoding='utf-8'))
        units = plan.get('einheiten')
        ignored = plan.get('ignoriert', [])
        if plan.get('version') != 1 or not isinstance(units, dict) or not units:
            raise ValueError(f'{name}: version 1 und mindestens eine Einheit erforderlich.')
        for unit, patterns in units.items():
            if not UNIT_NAME.fullmatch(unit):
                raise ValueError(f'{name}: Einheitenname „{unit}“ ist nicht kebab-case.')
            if not isinstance(patterns, list) or not patterns or not all(isinstance(p, str) and p for p in patterns):
                raise ValueError(f'{name}: Einheit „{unit}“ braucht eine Liste von Globs.')
        if not isinstance(ignored, list) or not all(isinstance(p, str) and p for p in ignored):
            raise ValueError(f'{name}: ignoriert muss eine Liste von Globs sein.')
        plans[path.parent.name] = plan
    return plans


def matches(relative, patterns):
    return any(fnmatch.fnmatchcase(relative, pattern) for pattern in patterns)


def select(plans, paths):
    selected = {area: set() for area in plans}
    for path in paths:
        parts = PurePosixPath(path).parts
        if not parts or path.startswith('/') or '..' in parts or '\\' in path:
            raise ValueError(f'Ungültiger Repositorypfad: {path}')
        if parts[0] != 'project' or len(parts) < 3 or parts[1] not in plans:
            continue
        plan = plans[parts[1]]
        relative = '/'.join(parts[2:])
        if matches(relative, plan.get('ignoriert', [])):
            continue
        selected[parts[1]].update(unit for unit, patterns in plan['einheiten'].items() if matches(relative, patterns))
    return {area: sorted(units) for area, units in selected.items()}


def changed_paths(base, head):
    data = subprocess.check_output(
        ['git', 'diff', '--name-only', '-z', '--no-renames', base, head, '--'], cwd=ROOT)
    return [path.decode('utf-8') for path in data.split(b'\0') if path]


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--base', help='Ausgangscommit')
    parser.add_argument('--head', default='HEAD', help='Zu prüfender Commit')
    parser.add_argument('--all', action='store_true', help='Alle Einheiten wählen')
    args = parser.parse_args()
    if args.all == bool(args.base):
        parser.error('Genau eines von --base oder --all angeben.')
    plans = load_plans()
    selection = ({area: sorted(plan['einheiten']) for area, plan in plans.items()}
                 if args.all else select(plans, changed_paths(args.base, args.head)))
    print(json.dumps(selection, ensure_ascii=False))


if __name__ == '__main__':
    main()
