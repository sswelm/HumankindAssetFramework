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

    # THE VEHICLE_RIG DRILL'S POPULATION (2026-12-26, review 9): every saved recipe is the default. Until then the drill
    # passed `--max-mb 40` unless FULL=1, and 13 of 68 recipes - the Galliot among them - skipped every default parity run.
    # The block that picks the cap, as the drill runs it, with the jobs writer replaced by a stand-in that prints the
    # options it was given (the folders dropped).
    def vehicle_rig_population(self, settings):
        source = (ROOT / "tools/vehiclerig_drill.sh").read_text(encoding="utf-8")
        block = source[source.index("CAP=(); CAP_SAID=all"):source.index("grep -E '^(INVALID|UNAVAILABLE)[[:space:]]' \"$TMPD/jobs.txt\"")]
        self.assertIn('"$TMPD/VehicleRigJobs.exe"', block)
        block = block.replace('"$TMPD/VehicleRigJobs.exe"', 'jobs_writer')
        return self.run_shell('''
unset FULL VEHICLERIG_MAX_MB
TMPD=$(mktemp -d)
trap 'rm -rf "$TMPD"' EXIT
RECIPES=/recipes; WTMP=/work
cygpath() { printf '%s\\n' "$2"; }
jobs_writer() { shift 2; printf 'OPTIONS[%s]\\n' "$*"; return "${JOBS_RC:-0}"; }
''' + settings + "\n" + block + 'cat "$TMPD/jobs.txt"; echo "SAID[$CAP_SAID]"\n')

    def test_the_vehicle_rig_drill_runs_every_recipe_unless_a_cap_is_asked_for_and_full_overrides_it(self):
        for settings, options, said in [("", "", "all"),                                   # the default: no cap at all
                                        ("VEHICLERIG_MAX_MB=", "", "all"),                 # set and empty is not a cap
                                        ("VEHICLERIG_MAX_MB=40", "--max-mb 40", "40MB"),   # a quick local run, asked for
                                        ("VEHICLERIG_MAX_MB=7.5", "--max-mb 7.5", "7.5MB"),
                                        ("FULL=1", "", "all"),
                                        ("FULL=1; VEHICLERIG_MAX_MB=40", "", "all"),       # FULL=1 means what it meant: all of them
                                        ("FULL=0; VEHICLERIG_MAX_MB=40", "--max-mb 40", "40MB")]:
            with self.subTest(settings=settings):
                result = self.vehicle_rig_population(settings)
                self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
                self.assertEqual(result.stdout.splitlines(), ["OPTIONS[" + options + "]", "SAID[" + said + "]"], result.stdout)

    def test_a_cap_the_jobs_writer_refuses_fails_the_drill_and_is_no_skip(self):
        # the writer answers a cap that is no number above zero with its usage line and exit 2; before this the drill went
        # on to "no recipe with a readable source" - a SKIP, which HAF_ALLOW_SKIP=1 would have passed
        result = self.vehicle_rig_population("VEHICLERIG_MAX_MB=0; JOBS_RC=2")
        self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
        self.assertTrue(result.stdout.startswith("FAIL "), result.stdout)   # (the dash after it is the console's to encode)
        self.assertIn("vehicle_rig drill: VEHICLERIG_MAX_MB must be a number of megabytes above 0, digits with at most one point (got '0')", result.stdout)
        self.assertNotIn("SAID[", result.stdout)
        # and a cap the stamp's population line could not hold (`cap <n>MB`: digits, at most one point) is refused before
        # the jobs writer runs - not after twenty minutes of Blender, at the stamp's write
        for cap in ("abc", "1e2", "40MB", "4 0", "-5", ".5", "5.", "1.2.3"):
            with self.subTest(cap=cap):
                result = self.vehicle_rig_population("VEHICLERIG_MAX_MB='" + cap + "'")
                self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
                self.assertTrue(result.stdout.startswith("FAIL "), result.stdout)
                self.assertIn("vehicle_rig drill: VEHICLERIG_MAX_MB must be a number of megabytes above 0", result.stdout)
                self.assertNotIn("OPTIONS[", result.stdout)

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
