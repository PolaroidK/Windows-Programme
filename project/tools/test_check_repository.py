import importlib.util
import json
from pathlib import Path
import unittest
from unittest import mock

SPEC = importlib.util.spec_from_file_location('repository_check', Path(__file__).with_name('check-repository.py'))
checker = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(checker)

class RepositoryCheckTests(unittest.TestCase):
    def test_duplicate_keys_are_rejected_at_any_depth(self):
        with self.assertRaisesRegex(ValueError, 'Doppelter JSON-Schlüssel'):
            json.loads('{"outer":{"x":1,"x":2}}', object_pairs_hook=checker.unique_pairs)

    def test_malformed_nested_section_is_rejected(self):
        valid = [{'title': 'A', 'content': ['Text'], 'sections': []}]
        self.assertTrue(checker.sections_valid(valid))
        valid[0]['sections'] = [{'title': 'B', 'content': 'nicht als Liste', 'sections': []}]
        self.assertFalse(checker.sections_valid(valid))

    def test_modified_standard_hash_is_detected(self):
        with mock.patch.object(checker.hashlib, 'sha256') as sha, mock.patch.object(checker, 'ERRORS', []):
            sha.return_value.hexdigest.return_value = '0' * 64
            with mock.patch.object(checker.sys, 'stderr'):
                self.assertEqual(checker.main(), 1)
            self.assertIn('Der kanonische Standard-Hash stimmt nicht.', checker.ERRORS)

class WorkflowChecks(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.path = checker.ROOT / '.github/workflows/md-readedit-ci.yml'
        cls.original = cls.path.read_text(encoding='utf-8')
        cls.areas = {'ablage-lotse', 'md-readedit', 'sprecherai', 'update-checker'}

    def issues(self, text):
        return checker.workflow_issues(self.path.name, text, self.areas)

    def test_existing_product_workflow_passes(self):
        self.assertEqual(self.issues(self.original), [])

    def test_privileged_product_job_is_rejected(self):
        self.assertTrue(any('Repositoryrechte' in item for item in self.issues(self.original.replace('contents: read', 'contents: write', 1))))

    def test_mismatched_paths_are_rejected(self):
        altered = self.original.replace("paths: ['project/md-readedit/**', '.github/workflows/md-readedit-ci.yml']", "paths: ['project/md-readedit/**', 'README.md']", 1)
        self.assertTrue(any('Pfadfilter' in item for item in self.issues(altered)))

    def test_release_cancellation_is_rejected(self):
        altered = self.original.replace("!startsWith(github.ref, 'refs/tags/')", 'true')
        self.assertTrue(any('Abbruch' in item for item in self.issues(altered)))

    def test_unpinned_action_and_missing_retention_are_rejected(self):
        altered = self.original.replace('actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1', 'actions/checkout@v7').replace('retention-days: 1', 'retention-days: 7')
        issues = self.issues(altered)
        self.assertTrue(any('vollständigen SHA' in item for item in issues))
        self.assertTrue(any('Artefaktfrist' in item for item in issues))

    def test_shared_tool_workflow_covers_cleanup_changes(self):
        path = checker.ROOT / '.github/workflows/repository-release-export-tests.yml'
        text = path.read_text(encoding='utf-8')
        push, pull = checker.workflow_paths(text)
        self.assertEqual(push, pull)
        self.assertIn('project/tools/cleanup-artifacts.cjs', push)
        self.assertIn('node --test project/tools/cleanup-artifacts.test.cjs', text)

if __name__ == '__main__':
    unittest.main()
