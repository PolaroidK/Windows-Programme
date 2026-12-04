import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import select_tests

PLAN = {
    'version': 1,
    'einheiten': {
        'wiedergabe': ['src/App/Playback*.cs', 'tests/PlaybackTests.cs'],
        'installer': ['tools/**', 'installer/**'],
    },
    'ignoriert': ['docs/**', 'UEBERBLICK.md', 'CHANGELOG.md'],
}


class TestauswahlTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.root = Path(self.directory.name)
        for area in ('demo', 'andere'):
            (self.root / 'project' / area).mkdir(parents=True)
            (self.root / 'project' / area / 'testplan.json').write_text(json.dumps(PLAN), encoding='utf-8')
        (self.root / 'project' / 'ohne-plan').mkdir()
        self.plans = select_tests.load_plans(self.root)

    def tearDown(self):
        self.directory.cleanup()

    def test_geänderter_pfad_wählt_nur_die_passende_einheit_seines_bereichs(self):
        result = select_tests.select(self.plans, ['project/demo/src/App/PlaybackSession.cs'])
        self.assertEqual(result, {'andere': [], 'demo': ['wiedergabe']})

    def test_änderung_außerhalb_aller_einheiten_wählt_nichts(self):
        paths = ['project/demo/src/App/Other.cs', 'project/tools/check.py', '.github/workflows/demo-check.yml',
                 'project/ohne-plan/src/x.cs']
        self.assertEqual(select_tests.select(self.plans, paths), {'andere': [], 'demo': []})

    def test_ignorierte_pfade_wählen_auch_passende_einheiten_nicht(self):
        plans = {'demo': dict(PLAN, ignoriert=['tools/notes/**'])}
        self.assertEqual(select_tests.select(plans, ['project/demo/tools/notes/a.md'])['demo'], [])
        self.assertEqual(select_tests.select(plans, ['project/demo/tools/build.ps1'])['demo'], ['installer'])

    def test_ungültige_pfade_brechen_ab_statt_tests_auszulassen(self):
        for path in ('../outside', '/absolute', 'project\\file'):
            with self.subTest(path=path), self.assertRaises(ValueError):
                select_tests.select(self.plans, [path])

    def test_ungültiger_testplan_wird_abgelehnt(self):
        for plan in ({'version': 2, 'einheiten': {'a': ['x']}}, {'version': 1, 'einheiten': {'Gross': ['x']}},
                     {'version': 1, 'einheiten': {'a': []}}):
            with self.subTest(plan=plan):
                (self.root / 'project' / 'demo' / 'testplan.json').write_text(json.dumps(plan), encoding='utf-8')
                with self.assertRaises(ValueError):
                    select_tests.load_plans(self.root)

    def test_git_diff_behält_gelöschte_und_umbenannte_pfade(self):
        paths = 'project/demo/src/alter Name.cs\0project/demo/src/neuer Name.cs\0'.encode('utf-8')
        with patch.object(select_tests.subprocess, 'check_output', return_value=paths) as git:
            self.assertEqual(select_tests.changed_paths('old', 'new'),
                             ['project/demo/src/alter Name.cs', 'project/demo/src/neuer Name.cs'])
            self.assertIn('--no-renames', git.call_args.args[0])


if __name__ == '__main__':
    unittest.main()
