"""Auslieferungsziele und Schutz vorhandener Ergebnisse mit synthetischen Dateien."""
from pathlib import Path
import hashlib
import io
import subprocess
import unittest
from unittest.mock import patch
import uuid
import build
from recycle import recycle


class ReleaseOutputTests(unittest.TestCase):
    def setUp(self):
        self.root = build.ROOT / 'build/md-readedit' / ('output-test-' + uuid.uuid4().hex)
        self.root.mkdir(parents=True)
        self.candidate = self.root / 'candidate/MDReadEdit-1.0-Setup.exe'
        self.candidate.parent.mkdir()
        self.candidate.write_bytes('Geprüfter synthetischer Installer'.encode('utf-8'))
        self.output = self.root / 'Ausgabe mit Umlauten äöü'

    def tearDown(self):
        recycle(self.root, build.ROOT)

    def test_redirected_documents(self):
        documents = self.root / 'Umgeleitete Dokumente'
        with patch.object(build, 'documents_directory', return_value=documents):
            self.assertEqual(build.release_directory(), documents / 'Releases/Windows/MD ReadEdit')

    def test_native_folder_result(self):
        with patch.object(build.subprocess, 'run', return_value=subprocess.CompletedProcess([], 0, str(self.output), '')) as command:
            self.assertEqual(build.documents_directory(), self.output)
            self.assertIn('MyDocuments', command.call_args.args[0][-1])

    def test_invalid_native_folder(self):
        with patch.object(build.subprocess, 'run', return_value=subprocess.CompletedProcess([], 0, 'relative Ablage', '')):
            with self.assertRaises(RuntimeError):
                build.documents_directory()

    def test_verified_copy_preserves_unrelated_files(self):
        self.output.mkdir()
        sentinel = self.output / 'Fremde Datei.md'
        sentinel.write_text('Erhalten', encoding='utf-8')
        target, digest = build.place_installer(self.candidate, self.output)
        self.assertEqual(target.read_bytes(), self.candidate.read_bytes())
        self.assertEqual(digest, hashlib.sha256(self.candidate.read_bytes()).hexdigest())
        self.assertEqual(sentinel.read_text(encoding='utf-8'), 'Erhalten')
        self.assertFalse(list(self.output.parent.glob('.mdreadedit-*')))

    def test_existing_file_recycled_after_verification(self):
        self.output.mkdir()
        target = self.output / self.candidate.name
        target.write_bytes(b'Bisherige Auslieferung')
        observed = []
        def verified_recycle(path, root):
            if path == target:
                staged = list(self.output.parent.glob('.mdreadedit-*/*'))
                self.assertEqual(len(staged), 1)
                self.assertEqual(staged[0].read_bytes(), self.candidate.read_bytes())
                observed.append(target.read_bytes())
            recycle(path, root)
        with patch.object(build, 'recycle', side_effect=verified_recycle):
            build.place_installer(self.candidate, self.output)
        self.assertEqual(observed, [b'Bisherige Auslieferung'])
        self.assertEqual(target.read_bytes(), self.candidate.read_bytes())

    def test_copy_failure_preserves_previous_release(self):
        self.output.mkdir()
        target = self.output / self.candidate.name
        target.write_bytes(b'Bisherige Auslieferung')
        with patch.object(build.shutil, 'copy2', side_effect=OSError('Abgebrochene Übertragung')):
            with self.assertRaises(OSError):
                build.place_installer(self.candidate, self.output)
        self.assertEqual(target.read_bytes(), b'Bisherige Auslieferung')
        self.assertFalse(list(self.output.parent.glob('.mdreadedit-*')))

    def test_corrupted_copy_preserves_previous_release(self):
        self.output.mkdir()
        target = self.output / self.candidate.name
        target.write_bytes(b'Bisherige Auslieferung')
        with patch.object(build.shutil, 'copy2', side_effect=lambda _, dst: Path(dst).write_bytes('Unvollständig'.encode('utf-8'))):
            with self.assertRaises(RuntimeError):
                build.place_installer(self.candidate, self.output)
        self.assertEqual(target.read_bytes(), b'Bisherige Auslieferung')
        self.assertFalse(list(self.output.parent.glob('.mdreadedit-*')))

    def test_isolated_cli_does_not_resolve_personal_folder(self):
        with patch('sys.argv', ['build.py', 'release', '--iscc', str(self.candidate), '--test-output-dir', str(self.output)]), \
             patch.object(build, 'release_directory', side_effect=AssertionError('Kein Zugriff auf persönliche Ablage')), \
             patch.object(build, 'checks'), patch.object(build, 'installer') as installer:
            build.main()
        self.assertEqual(installer.call_args.args, (self.candidate, self.output))

    def test_default_release_build_keeps_personal_release_untouched(self):
        with patch('sys.argv', ['build.py', 'release', '--iscc', str(self.candidate)]), \
             patch.object(build, 'release_directory', side_effect=AssertionError('Kein Zugriff auf persönliche Ablage')), \
             patch.object(build, 'checks'), patch.object(build, 'installer') as installer:
            build.main()
        self.assertEqual(installer.call_args.args, (self.candidate, build.ROOT / 'build/md-readedit/delivery'))
    def test_dist_target_rejected_before_checks(self):
        with patch('sys.argv', ['build.py', 'release', '--test-output-dir', str(build.ROOT / 'dist/installer')]), \
             patch.object(build, 'checks') as checks, patch('sys.stderr', new_callable=io.StringIO):
            with self.assertRaises(SystemExit):
                build.main()
        checks.assert_not_called()

    def test_cleanup_retries_webview_file_lock(self):
        with patch.object(build, 'recycle', side_effect=[PermissionError('Profil noch gesperrt'), None]) as cleanup, \
             patch.object(build.time, 'sleep') as sleep:
            build.remove_work(self.root)
        self.assertEqual(cleanup.call_count, 2)
        sleep.assert_called_once_with(1)

    def test_cleanup_does_not_hide_persistent_file_lock(self):
        with patch.object(build, 'recycle', side_effect=PermissionError('Weiterhin gesperrt')) as cleanup, \
             patch.object(build.time, 'sleep'):
            with self.assertRaises(PermissionError):
                build.remove_work(self.root)
        self.assertEqual(cleanup.call_count, 10)


if __name__ == '__main__':
    unittest.main()
