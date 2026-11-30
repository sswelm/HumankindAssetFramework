"""Run the production parity scripts' population/preflight blocks without Blender."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
BASH = (str(Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Git/bin/bash.exe")
        if os.name == "nt" else shutil.which("bash"))


class ParityPreflightTests(unittest.TestCase):
    def run_shell(self, source):
        with tempfile.TemporaryDirectory(prefix="haf-preflight-") as temp:
            path = Path(temp) / "test.sh"
            path.write_text("set -uo pipefail\n" + source, encoding="utf-8", newline="\n")
            # 120 s is a hang guard, not a measure: five such calls took 30 s together beside a parity run (2026-12-01),
            # and a tighter limit on a shell start has failed this gate under load before (PR #262)
            return subprocess.run([BASH, path.as_posix()], text=True, capture_output=True, timeout=120)

    def test_full_reader_sample_excludes_left_files_and_keeps_readable_fixtures(self):
        source = (ROOT / "tools/glb_reader_drill.sh").read_text(encoding="utf-8")
        key = next(line for line in source.splitlines() if line.startswith("key_of()"))
        filtering = source[source.index('if [ "$n_left" -gt 0 ]; then'):
                           source.index('echo "C# reader:')]
        sampling = source[source.index('if [ "${FULL:-0}" = "1" ]; then'):
                          source.index("oracle_blender counts")]
        result = self.run_shell('''
FILES=("C:/models/Left File.GLB" "C:/fixtures/readable.glb")
REGISTRY_ONLY=("${FILES[0]}")
LEFT_KEYS=("c:/models/left file.glb")
n_left=1
FULL=1
''' + key + "\n" + filtering + sampling + '''
[ "${#SAMPLE[@]}" = 1 ] && [ "${SAMPLE[0]}" = "C:/fixtures/readable.glb" ] || exit 11
[ "${#REGISTRY_ONLY[@]}" = 0 ] || exit 12
''')
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def preflight(self, answer, rc):
        source = (ROOT / "tools/fbx_model_drill.sh").read_text(encoding="utf-8")
        query = source[source.index('COUT=$("$TMPD/fbxmodel.exe" --search-cut'):
                       source.index('for f in "${FILES[@]}"; do', source.index('COUT=$("$TMPD/fbxmodel.exe" --search-cut'))]
        # Replace just the reader command; its production exit/count checks run unchanged.
        query = query.replace('"$TMPD/fbxmodel.exe"', 'fake_reader')
        return self.run_shell('''
TMPD=$(mktemp -d)
trap 'rm -rf "$TMPD"' EXIT
FILES=("one.fbx" "two.fbx")
fake_reader() { printf '%s\\n' "$ANSWER"; return "$RC"; }
''' + "ANSWER=" + "'" + answer + "'\nRC=" + str(rc) + "\n" + query + 'echo REACHED_BLENDER\n')

    def test_fbx_preflight_requires_success_and_an_answer_for_every_file(self):
        rows = "CUT\tone.fbx\nCLEAR\ttwo.fbx\n"
        # the last three isolate the three conditions: with every row and the count, only the exit status says no; with
        # every row and a clean exit, only the missing count; with the count and a clean exit, only the missing rows
        for answer, rc in [("", 0), ("ASKED\t1", 0), ("ASKED\t2", 1), (rows + "ASKED\t2", 1), (rows.rstrip("\n"), 0), ("ASKED\t2", 0),
                           ("CUT\tone.fbx\nERROR\ttwo.fbx\tInvalidOperationException: x\nASKED\t2", 0)]:
            with self.subTest(answer=answer, rc=rc):
                result = self.preflight(answer, rc)
                self.assertNotEqual(result.returncode, 0, result.stdout + result.stderr)
                self.assertNotIn("REACHED_BLENDER", result.stdout)
        result = self.preflight("CUT\tone.fbx\nCLEAR\ttwo.fbx\nASKED\t2", 0)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("REACHED_BLENDER", result.stdout)


if __name__ == "__main__":
    unittest.main()
