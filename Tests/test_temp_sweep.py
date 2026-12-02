"""tools/temp_sweep.sh against a fake temp root: every pattern it owns goes when old, every decoy stays, young ones stay."""
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[1]
if os.name == "nt":
    BASH = str(Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Git/bin/bash.exe")
else:
    BASH = shutil.which("bash")
SWEEP = (ROOT / "tools/temp_sweep.sh").as_posix()
OLD = time.time() - 3 * 86400     # older than the default 2 days
YOUNG = time.time() - 3600

# ---- the limits on the shells in this file are HANG GUARDS, not speed requirements ----
# Until 2026-12-02 every shell here ran under a fixed limit (120 s for a sweep, 60 s for the rest). This machine falls now
# and then into a state where one file, Git's usr/bin/bash.exe, takes 0.5 to 0.9 s to start instead of 0.02
# (docs/Building.md; a reboot clears it), and every `$(...)` in the sweeper pays that. The sweep of every generated name
# then outlasted its 120 s: three push gates failed on it (2026-12-01, and twice on 2026-12-02) while the sweeper was
# right. And the limit ended nothing: on Windows Git's bin/bash.exe starts usr/bin/bash.exe and waits for it, and
# subprocess.run's timeout kills the first and then waits for the pipes the second still holds (a 1 s limit on
# `sleep 8` raised after 8.0 s). So it failed a slow sweep after it had finished, and a hung one would have hung.
#
# Now the cost is MEASURED when the run begins (an empty sweep, and a sweep of CALIBRATION_ENTRIES entries), and each
# guard is SAFETY times what its shell should then cost, never under FLOOR. A shell that outlasts its guard is stopped
# with everything it started (run_guarded), and the failure says what was measured.
# What this gives up: a sweeper that became slower by itself passes. This file holds what the sweeper deletes and what it
# keeps; it never held its speed, and the gate's log gives every step's duration.
FLOOR = 120                # seconds: the guard on a healthy machine, the old limit of a sweep
SAFETY = 4                 # a guard allows this many times the cost measured as the run began
CALIBRATION_GUARD = 600    # the measurement's own guard, for each of its three sweeps
CALIBRATION_ENTRIES = 4
GATE_SHELL_CALLS = 50      # a run of the gate's own helpers, counted in empty sweeps
COST = None                # (seconds for an empty sweep, seconds for each entry); setUpModule measures it
STARTS = None              # (seconds bash.exe starts in, seconds sh.exe beside it); Windows only
SLOW_NOTE = ("bash.exe starts many times slower than sh.exe beside it: the machine is in the slow-shell state of "
             "docs/Building.md. Every gate step that forks pays it, and a reboot clears it.")


def stop_tree(p):
    if os.name == "nt":
        subprocess.run(["taskkill", "/F", "/T", "/PID", str(p.pid)], capture_output=True)
    else:
        try:
            os.killpg(p.pid, signal.SIGKILL)
        except ProcessLookupError:
            pass
    p.kill()


def run_guarded(argv, env, guard):
    """subprocess.run(capture_output=True, text=True) under a limit that holds: at the limit the shell is stopped with
    everything it started, and subprocess.TimeoutExpired is raised."""
    own = {"creationflags": subprocess.CREATE_NEW_PROCESS_GROUP} if os.name == "nt" else {"start_new_session": True}
    p = subprocess.Popen(argv, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, **own)
    try:
        out, err = p.communicate(timeout=guard)
    except subprocess.TimeoutExpired:
        stop_tree(p)
        try:
            p.communicate(timeout=10)
        except subprocess.TimeoutExpired:
            pass
        raise
    return subprocess.CompletedProcess(argv, p.returncode, out, err)


def hang_guard(entries=0, calls=1, cost=None):
    """The guard for a shell that costs `calls` empty sweeps and sweeps `entries` entries."""
    empty, entry = COST if cost is None else cost
    return max(float(FLOOR), SAFETY * (calls * empty + entries * entry))


def slow_shell():
    return STARTS is not None and STARTS[0] > 0.1 and STARTS[0] > 5 * STARTS[1]


def describe_cost():
    text = ("Measured as this run began: an empty sweep took %.2f s and each entry %.2f s; a guard is %d times the "
            "cost expected from that, and at least %d s." % (COST[0], COST[1], SAFETY, FLOOR))
    if STARTS is not None:
        text += " bash.exe started in %.0f ms, sh.exe beside it in %.0f ms." % (1000 * STARTS[0], 1000 * STARTS[1])
    if slow_shell():
        text += " " + SLOW_NOTE
    return text


def timed_sweep(root, env):
    began = time.perf_counter()
    try:
        r = run_guarded([BASH, SWEEP, "--root", root.as_posix()], env, CALIBRATION_GUARD)
    except subprocess.TimeoutExpired:
        raise RuntimeError("temp sweep tests: measuring the sweeper's cost, one sweep of at most %d entries did not finish "
                           "within %d s and was stopped: the sweeper hangs, or the shell is far slower than any state seen "
                           "so far (0.9 s a start)." % (CALIBRATION_ENTRIES, CALIBRATION_GUARD)) from None
    if r.returncode != 0:
        raise RuntimeError("temp sweep tests: measuring the sweeper's cost, it exited %d\n%s%s" % (r.returncode, r.stdout, r.stderr))
    return time.perf_counter() - began


def measure_cost():
    """What a sweep costs on this machine now: (an empty sweep, each entry more), in seconds."""
    with tempfile.TemporaryDirectory(prefix="haf-sweep-test-") as tmp:
        root = Path(tmp)
        env = dict(os.environ, TEMP=root.as_posix(), TMP=root.as_posix(), TMPDIR=root.as_posix())
        timed_sweep(root, env)                 # the first start after a boot or a build is not the usual one
        empty = timed_sweep(root, env)
        for i in range(CALIBRATION_ENTRIES):
            d = root / ("haf-gate.calibrat%02d" % i)
            d.mkdir()
            (d / "0.out").write_text("x", encoding="utf-8")
            age(d / "0.out", OLD)
            age(d, OLD)
        full = timed_sweep(root, env)
        return empty, max(0.0, full - empty) / CALIBRATION_ENTRIES


def measure_starts():
    """How fast bash.exe starts against sh.exe beside it (the best of three each). They start alike on a healthy machine."""
    if os.name != "nt":
        return None
    usr = Path(BASH).parents[1] / "usr/bin"
    best = []
    for exe in (usr / "bash.exe", usr / "sh.exe"):
        if not exe.exists():
            return None
        times = []
        for _ in range(3):
            began = time.perf_counter()
            run_guarded([str(exe), "-c", ":"], dict(os.environ), CALIBRATION_GUARD)
            times.append(time.perf_counter() - began)
        best.append(min(times))
    return tuple(best)


def slow_shell_note():
    """The line this file puts in the gate's log when the machine is in the slow-shell state; None when it is not."""
    return "NOTE temp sweep tests: " + describe_cost() if slow_shell() else None


def setUpModule():
    global COST, STARTS
    STARTS = measure_starts()
    COST = measure_cost()
    if slow_shell_note():
        print(slow_shell_note(), file=sys.stderr, flush=True)


def age(path, when):
    os.utime(path, (when, when))


class TempSweepTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="haf-sweep-test-")
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        # Even invalid/default-root tests must never inspect the host's real temp root.
        self.env = dict(os.environ, TEMP=self.root.as_posix(), TMP=self.root.as_posix(), TMPDIR=self.root.as_posix())

    def d(self, name, *files, when=OLD, sub=None):
        p = self.root / name
        p.mkdir()
        for f in files:
            (p / f).write_text("x", encoding="utf-8")
            age(p / f, when)
        if sub:
            for s in sub:
                (p / s).mkdir(); age(p / s, when)
        age(p, when)
        return name

    def f(self, name, when=OLD):
        p = self.root / name
        p.write_text("x", encoding="utf-8"); age(p, when)
        return name

    def shell(self, argv, entries=0, calls=1, env=None, guard=None):
        """Run a shell under its hang guard. A shell that outlasts it is stopped with everything it started, and the
        failure says what the guard was sized from: a slow machine reads differently from a hung sweeper."""
        guard = hang_guard(entries, calls) if guard is None else guard
        try:
            return run_guarded(argv, env or self.env, guard)
        except subprocess.TimeoutExpired:
            self.fail("%s did not finish within its hang guard of %.0f s and was stopped. %s"
                      % (" ".join(str(a) for a in argv[:3]), guard, describe_cost()))

    def sweep(self, *args):
        r = self.shell([BASH, SWEEP, "--root", self.root.as_posix(), *args], entries=len(os.listdir(self.root)))
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        return r.stdout

    def remaining(self):
        return sorted(p.name for p in self.root.iterdir())

    def populate(self):
        ours = [
            self.d("haf-gate.aaaaaaaaaa"),
            self.d("haf-gate.bbbbbbbbbb", "0.rc", "0.out", "0.cmd"),
            self.d("haf-gate.cccccccccc", sub=["tmp.dddddddddd"]),
            self.d("haf-gate-test-abcdefgh", "progress.md"),
            self.d("haf-oracle-sh-abcdefgh", "repo.txt"),
            self.d("haf-vehicle-generate.0123456789", "big.bin"),
            self.d("haf_checkedreplace_" + "a" * 32, "pack.json"),
            self.d("haf-vehiclerig.abcdefghij", "Newtonsoft.Json.dll", "jobs.txt"),   # a killed vehicle rig drill (vr.* until 2026-11-08)
            self.d("haf-deploy.0123456789", sub=["export"]),                        # a killed standalone drill (an anonymous tmp.* until then)
            self.f("riganim_inproc_" + "b" * 32 + ".glb"),
            self.d("haf-techall-drill-" + "e" * 32, "haf_tech_requires_all.json"),   # a killed TechRequireAll game drill (the push gate runs it since 2026-11-23)
        ]
        decoys = [
            self.d("tmp.aaaaaaaaaa"),
            self.d("tmp.bbbbbbbbbb", "Newtonsoft.Json.dll", "notes.txt"),
            self.d("vr.abcdef", "user-data.txt"),
            self.d("haf-pr264-work", "notes.txt"),
            self.d("haf-gate.short"),
            self.d("haf-Deploy.9876543210"),       # a producer name is lower-case (a distinct suffix: Windows names are case-insensitive)
            self.d("haf-deploy.012345678"),        # nine characters: not mktemp's suffix
            self.d("haf-oracle-sh-near-miss"),
            self.d("haf_checkedreplace_notes"),
            self.d("haf-techall-drill-notes"),
            self.d("haf-techall-drill-" + "f" * 31),   # 31 hex digits: not a Guid
            self.f("riganim_inproc_notes.glb"),
            self.d("0003c9ad-db78-4b51-bff6-aa4f9ea39202"),
            self.d("Microsoft.NET.Workload_1_2", "x.json"),
            self.d("haf-gate.lock", "holder"),
            self.f("000ab83e-c3d5-4bec-af6f-4c371f9d4664.tmp.node"),
            self.f("haf-gate.eeeeeeeeee"),  # files never qualify as generated directories
            self.d("riganim_inproc_" + "c" * 32 + ".glb"),  # directories never qualify as GLB files
        ]
        young = [
            self.d("haf-gate.ffffffffff", when=YOUNG),
            self.d("haf-oracle-sh-ijklmnop", "x", when=YOUNG),
            self.f("riganim_inproc_" + "d" * 32 + ".glb", when=YOUNG),
        ]
        return ours, decoys, young

    def test_old_leftovers_of_ours_go_and_everything_else_stays(self):
        ours, decoys, young = self.populate()
        out = self.sweep()
        self.assertEqual(sorted(decoys + young), self.remaining(), out)
        self.assertIn("TEMP SWEEP SWEPT %d of our leftover(s)" % len(ours), out)
        self.assertIn("%d of ours kept as younger" % len(young), out)

    def test_dry_run_deletes_nothing_and_names_what_would_go(self):
        ours, decoys, young = self.populate()
        before = self.remaining()
        out = self.sweep("--dry-run")
        self.assertEqual(before, self.remaining())
        for name in ours:
            self.assertIn("WOULD SWEEP", out); self.assertIn(name, out)
        for name in decoys + young:
            self.assertNotIn(" " + name + "\n", out)
        self.assertIn("TEMP SWEEP WOULD SWEEP %d of our leftover(s)" % len(ours), out)

    def test_age_is_a_dial(self):
        self.d("haf-gate.aaaaaaaaaa", when=YOUNG)
        out = self.sweep("--age-days", "0")
        self.assertEqual([], self.remaining(), out)

    def test_generic_names_and_common_markers_do_not_prove_ownership(self):
        names = [
            self.d("tmp.aaaaaaaaaa"),
            self.d("tmp.bbbbbbbbbb", "Newtonsoft.Json.dll", "user-data.txt"),
            self.d("tmp.cccccccccc", "jobs.txt"),
            self.d("tmp.dddddddddd", "0.rc", "0.out", "0.cmd"),
            self.d("tmp.eeeeeeeeee", sub=["fixtures"]),
            self.d("tmp.ffffffffff", "..important"),
            self.d("vr.abcdef", "user-data.txt"),
            self.d("haf-pr264-work", "user-data.txt"),
        ]
        out = self.sweep()
        self.assertEqual(sorted(names), self.remaining(), out)

    def test_recent_nested_activity_keeps_an_old_parent(self):
        self.d("haf-oracle-sh-active01", sub=["nested"])
        nested = self.root / "haf-oracle-sh-active01" / "nested"
        (nested / "active.log").write_text("still running", encoding="utf-8")
        age(nested / "active.log", YOUNG)
        age(nested, OLD)
        age(nested.parent, OLD)
        out = self.sweep()
        self.assertTrue(nested.exists(), out)

    def test_unknown_producer_with_ten_character_suffix_is_not_owned(self):
        self.d("haf-manual.checkpoint", "important.txt")
        out = self.sweep()
        self.assertTrue((self.root / "haf-manual.checkpoint" / "important.txt").exists(), out)

    def test_activity_during_size_inspection_keeps_the_directory(self):
        self.d("haf-deploy.abcdefghij", "active.log")
        wrapper = '''du() {
  command du "$@"
  touch "$2/active.log"
}
export -f du
exec bash "$@"
'''
        r = self.shell([BASH, "-c", wrapper, "_", SWEEP, "--root", self.root.as_posix()], entries=1, calls=2)
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertTrue((self.root / "haf-deploy.abcdefghij" / "active.log").exists(), r.stdout)

    def test_all_script_generated_directory_names_are_sweepable(self):
        names = set()
        for script in (ROOT / "tools").glob("*.sh"):
            for prefix, suffix in re.findall(r"(haf-[a-z][a-z0-9_-]*\.)(X{8,10})(?!X)", script.read_text(encoding="utf-8")):
                names.add(prefix + "a" * len(suffix))
        self.assertIn("haf-vehiclerig.aaaaaaaaaa", names)
        for name in names:
            self.d(name)
        out = self.sweep()
        # Git Bash can leave its own anonymous temp entries here under load; those are deliberately not ours.
        self.assertFalse(names.intersection(self.remaining()), out)
        self.assertIn("TEMP SWEEP SWEPT %d of our leftover(s)" % len(names), out)

    def test_unreadable_age_is_not_permission_to_delete(self):
        self.d("haf-oracle-sh-noaccess", "data.bin")
        # Simulate a stat/traversal failure even when the runner has admin rights.
        wrapper = '''find() {
  case "$1" in */haf-oracle-sh-noaccess) return 1;; esac
  command find "$@"
}
export -f find
exec bash "$@"
'''
        r = self.shell([BASH, "-c", wrapper, "_", SWEEP, "--root", self.root.as_posix()], entries=1, calls=2)
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertTrue((self.root / "haf-oracle-sh-noaccess" / "data.bin").exists(), r.stdout)

    def test_missing_option_values_are_usage_errors(self):
        for args in (("--root",), ("--age-days",), ("--root", ""), ("--root", "--dry-run")):
            with self.subTest(args=args):
                r = self.shell([BASH, SWEEP, *args])
                self.assertEqual(2, r.returncode, r.stdout + r.stderr)

    def test_bad_arguments_and_a_missing_root_are_refused(self):
        r = self.shell([BASH, SWEEP, "--root", (self.root / "nope").as_posix()])
        self.assertEqual(2, r.returncode)
        r = self.shell([BASH, SWEEP, "--age-days", "two"])
        self.assertEqual(2, r.returncode)
        r = self.shell([BASH, SWEEP, "--what"])
        self.assertEqual(2, r.returncode)

    def gate_helpers(self):
        source = (ROOT / "tools/check.sh").read_text(encoding="utf-8")
        return source[source.index("fail=0\n"):source.index("# ==== the gate itself")]

    def gate_shell(self, body):
        env = dict(self.env, HAF_GATE="push", HAF_GATE_LOCK=(self.root / "lock").as_posix(),
                   HAF_PROGRESS=(self.root / "progress.md").as_posix())
        script = self.root / "gate-test.sh"
        script.write_text('set -uo pipefail\nROOT="$1"\n' + self.gate_helpers() + body, encoding="utf-8", newline="\n")
        # the gate's own helpers: a lock, a temp directory, a background worker - GATE_SHELL_CALLS empty sweeps' worth
        return self.shell([BASH, script.as_posix(), self.root.as_posix()], calls=GATE_SHELL_CALLS, env=env)

    def test_gate_namespaces_and_removes_its_directory_at_exit(self):
        r = self.gate_shell('''
trap gate_unlock EXIT
printf '%s' "$BG_LOGS" > "$ROOT/allocated"
run_bg worker true
run_bg_wait
[ -d "$TMPDIR" ] || exit 1
''')
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        allocated = (self.root / "allocated").read_text()
        # Translate the MSYS path using cygpath for the Python host.
        r = self.shell([BASH, "-c", 'cygpath -am "$1"', "_", allocated]) if os.name == "nt" else None
        allocated = Path(r.stdout.strip() if r else allocated)
        self.assertRegex(allocated.name, r"^haf-gate\.[A-Za-z0-9]{10}$")
        self.assertEqual(self.root.resolve(), allocated.parent.resolve())
        self.assertFalse(allocated.exists())

    def test_every_script_temp_directory_is_namespaced(self):
        # the sweeper owns only haf-<producer>.XXXXXXXXXX: an anonymous `mktemp -d` in tools/ would leave an unsweepable directory
        anonymous = []
        for script in sorted((ROOT / 'tools').glob('*.sh')):
            for n, line in enumerate(script.read_text(encoding='utf-8', errors='replace').splitlines(), 1):
                if 'mktemp -d' in line and '/haf-' not in line and '-p "$ROOT/obj"' not in line and not line.lstrip().startswith('#'):
                    anonymous.append('%s:%d: %s' % (script.name, n, line.strip()[:100]))
        self.assertEqual([], anonymous, '\n'.join(anonymous))

    def test_housekeeping_timeout_does_not_fail_the_gate(self):
        source = (ROOT / "tools/check.sh").read_text(encoding="utf-8")
        housekeeping = source[source.index("# 0)"):source.index("# 1) plugin compiles")]
        r = self.gate_shell('''
trap gate_unlock EXIT
timeout() { return 124; }
''' + housekeeping + "\nverdict\n")
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertIn("TEMP SWEEP unavailable", r.stdout)
        self.assertIn("CHECK: PASS", r.stdout)

    def test_a_sweep_is_guarded_by_the_entries_in_its_root(self):
        global COST, run_guarded
        for i in range(10):
            self.d("haf-gate.%010d" % i)
        kept = COST, run_guarded
        seen = []

        def record(argv, env, guard):
            seen.append(guard)
            return subprocess.CompletedProcess(argv, 0, "", "")
        try:
            COST, run_guarded = (2.0, 4.0), record
            self.sweep()
        finally:
            COST, run_guarded = kept
        self.assertEqual([SAFETY * (2.0 + 10 * 4.0)], seen)

    def test_a_shell_that_outlasts_its_guard_is_stopped_with_what_it_started(self):
        marker = self.root / "still-running"
        began = time.perf_counter()
        with self.assertRaises(AssertionError) as caught:
            self.shell([BASH, "-c", 'while :; do echo x > "$1"; sleep 1; done', "_", marker.as_posix()], guard=3)
        self.assertLess(time.perf_counter() - began, 60)
        self.assertIn("did not finish within its hang guard of 3 s and was stopped", str(caught.exception))
        self.assertIn("an empty sweep took", str(caught.exception))
        # nothing it started is left to write the marker
        written = marker.stat().st_mtime_ns
        time.sleep(3)
        self.assertEqual(written, marker.stat().st_mtime_ns)


class HangGuardTests(unittest.TestCase):
    def test_guard_is_the_old_limit_on_a_healthy_machine(self):
        # measured on 2026-12-02 a minute after a reboot, three times: an empty sweep 0.05 to 0.06 s, each entry 0.10 to 0.11 s
        healthy = (0.06, 0.11)
        self.assertEqual(FLOOR, hang_guard(entries=60, cost=healthy))
        self.assertEqual(FLOOR, hang_guard(calls=GATE_SHELL_CALLS, cost=healthy))

    def test_guard_grows_with_the_measured_cost(self):
        self.assertEqual(SAFETY * (2.0 + 45 * 4.0), hang_guard(entries=45, cost=(2.0, 4.0)))
        self.assertEqual(SAFETY * 3 * 50.0, hang_guard(calls=3, cost=(50.0, 0.0)))
        self.assertEqual(FLOOR, hang_guard(cost=(0.0, 0.0)))

    def test_the_cost_was_measured_on_this_machine(self):
        self.assertGreater(COST[0], 0)
        self.assertGreater(COST[1], 0)
        self.assertEqual(hang_guard(entries=7, calls=2), hang_guard(entries=7, calls=2, cost=COST))

    def test_the_slow_shell_is_named_only_when_bash_starts_far_slower_than_sh(self):
        global STARTS
        kept = STARTS
        try:
            for starts, slow in (((0.49, 0.024), True), ((0.016, 0.016), False), ((0.09, 0.01), False),
                                 ((0.4, 0.2), False), (None, False)):
                STARTS = starts
                self.assertEqual(slow, slow_shell(), starts)
                self.assertEqual(slow, SLOW_NOTE in describe_cost(), starts)
                self.assertEqual(slow, (slow_shell_note() or "").startswith("NOTE temp sweep tests: Measured as this run began"), starts)
        finally:
            STARTS = kept


if __name__ == "__main__":
    unittest.main()
