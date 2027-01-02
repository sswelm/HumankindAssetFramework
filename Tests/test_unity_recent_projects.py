"""tools/unity_recent_projects.ps1 on a registry key of its own: a drill's project goes, everything else stays."""
import pathlib
import subprocess
import sys
import tempfile
import unittest
import uuid

SCRIPT = pathlib.Path(__file__).resolve().parents[1] / 'tools/unity_recent_projects.ps1'
if sys.platform == 'win32':
    import winreg


@unittest.skipUnless(sys.platform == 'win32', 'the registry')
class RecentProjectsTests(unittest.TestCase):
    def setUp(self):
        self.sub = 'Software\\HafRecentProjectsTest-' + uuid.uuid4().hex
        winreg.CloseKey(winreg.CreateKey(winreg.HKEY_CURRENT_USER, self.sub))
        self.addCleanup(winreg.DeleteKey, winreg.HKEY_CURRENT_USER, self.sub)
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.before = str(pathlib.Path(folder.name) / 'before.txt')

    def write(self, paths):
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, self.sub, 0, winreg.KEY_ALL_ACCESS) as key:
            for place in range(21):
                try:
                    winreg.DeleteValue(key, f'RecentlyUsedProjectPaths-{place}_h{100 + place}')
                except FileNotFoundError:
                    pass
            for place, path in enumerate(paths):
                winreg.SetValueEx(key, f'RecentlyUsedProjectPaths-{place}_h{100 + place}', 0, winreg.REG_BINARY, path.encode('utf-8') + b'\0')
            winreg.SetValueEx(key, 'Another_h1', 0, winreg.REG_DWORD, 7)

    def read(self):
        found = {}
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, self.sub) as key:
            self.assertEqual(winreg.QueryValueEx(key, 'Another_h1'), (7, winreg.REG_DWORD))
            for i in range(winreg.QueryInfoKey(key)[1]):
                name, value, kind = winreg.EnumValue(key, i)
                if name.startswith('Recently'):
                    self.assertEqual(kind, winreg.REG_BINARY)
                    found[int(name.split('-')[1].split('_')[0])] = value.rstrip(b'\0').decode('utf-8')
        self.assertEqual(sorted(found), list(range(len(found))))   # no gap
        return [found[i] for i in sorted(found)]

    def call(self, *more):
        result = subprocess.run(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', str(SCRIPT), '-Key', 'HKCU:\\' + self.sub,
                                 '-Before', self.before, *more], capture_output=True, text=True, timeout=120)
        self.assertEqual((result.returncode, result.stderr), (0, ''), result.stdout)
        return result.stdout

    def test_the_drills_project_goes_and_the_gap_closes(self):
        self.write(['C:/Repo/Mod', 'D:/Umlaut \u00e4 project'])
        self.call()
        self.write(['C:/Temp/haf-x.1/project', 'C:/Repo/Mod', 'D:/Umlaut \u00e4 project'])
        self.assertEqual(self.call('-Remove', 'C:\\Temp\\haf-x.1\\project\\'), '')
        self.assertEqual(self.read(), ['C:/Repo/Mod', 'D:/Umlaut \u00e4 project'])

    def test_what_another_editor_did_meanwhile_stays(self):
        self.write(['C:/Repo/Mod', 'C:/Repo/Old'])
        self.call()
        self.write(['D:/Opened/Meanwhile', 'C:/Temp/haf-x.1/project', 'C:/Repo/Mod', 'C:/Temp/haf-x.10/project'])
        self.call('-Remove', 'C:/Temp/haf-x.1/project')
        self.assertEqual(self.read(), ['D:/Opened/Meanwhile', 'C:/Repo/Mod', 'C:/Temp/haf-x.10/project'])

    def test_a_full_list_gets_its_last_entry_back(self):
        full = [f'C:/P{i}' for i in range(21)]
        self.write(full)
        self.call()
        self.write(['C:/Temp/haf-x.1/project'] + full[:20])
        self.call('-Remove', 'C:/Temp/haf-x.1/project')
        self.assertEqual(self.read(), full)

    def test_a_full_list_that_another_editor_changed_loses_only_what_it_would_have_lost(self):
        full = [f'C:/P{i}' for i in range(21)]
        self.write(full)
        self.call()
        # the drill pushes P20 off, a project opened meanwhile P19: without the drill only P20 would be gone
        self.write(['D:/New', 'C:/Temp/haf-x.1/project'] + full[:19])
        self.call('-Remove', 'C:/Temp/haf-x.1/project')
        self.assertEqual(self.read(), ['D:/New'] + full[:20])
        # the entry pushed off is itself opened again
        self.write([full[20], 'C:/Temp/haf-x.1/project'] + full[:19])
        self.call('-Remove', 'C:/Temp/haf-x.1/project')
        self.assertEqual(self.read(), [full[20]] + full[:20])

    def test_a_list_without_the_project_or_with_it_alone(self):
        self.write(['C:/Repo/Mod'])
        self.call()
        self.assertIn('was not among', self.call('-Remove', 'C:/Temp/haf-x.1/project'))
        self.assertEqual(self.read(), ['C:/Repo/Mod'])
        self.write(['C:/Temp/haf-x.1/project'])
        self.call('-Remove', 'C:/Temp/haf-x.1/project')
        self.assertEqual(self.read(), [])

    def test_an_empty_project_is_refused_and_the_note_kept(self):
        self.write(['C:/Repo/Mod'])
        self.call()
        noted = pathlib.Path(self.before).read_bytes()
        result = subprocess.run(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command',
                                 f"& '{SCRIPT}' -Key 'HKCU:\\{self.sub}' -Before '{self.before}' -Remove ''; exit $LASTEXITCODE"],
                                capture_output=True, text=True, timeout=120)
        self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
        self.assertIn('no project', result.stdout)
        self.assertEqual(pathlib.Path(self.before).read_bytes(), noted)
        self.assertEqual(self.read(), ['C:/Repo/Mod'])

    def test_both_drills_of_the_push_tidy_up_after_the_editor(self):
        # the long spelling (-l) is the one Unity stores; with the short one nothing is found
        for name, project in (('camera_view_game_drill.sh', '$TMPD/project'), ('native_kernels_drill.sh', '$TMPD/unity/project')):
            lines = (SCRIPT.parent / name).read_text(encoding='utf-8').splitlines()
            editor = max(i for i, line in enumerate(lines) if '-projectPath' in line)
            self.assertLess(lines.index('recent_projects'), editor, name)
            self.assertGreater(lines.index(f'recent_projects -Remove "$(cygpath -m -l "{project}")"'), editor, name)


if __name__ == '__main__':
    unittest.main()
