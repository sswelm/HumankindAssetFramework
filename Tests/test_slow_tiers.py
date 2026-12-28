"""tools/slow_tiers.py on a small repository and run records built here: each expected line follows from the history
as it is made below (never from the tool). No network, no fetch; the author's repository is not touched."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
TOOL = ROOT / "tools/slow_tiers.py"
# a hook exports these; inherited, every git below would act on the AUTHOR'S repository (2026-10-31, PR #228)
CLEAN = {key: value for key, value in os.environ.items()
         if key not in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_PREFIX", "GIT_COMMON_DIR")}
A = "a" * 40
# the line Tests/BakeTestRunRecordTests.cs composes in C# under the name SharedLine: keep the two equal
SHARED_LINE = ("run v1 tier=bake-tests utc=2026-12-28T12:15:03Z verdict=FAIL pass=836 fail=6 skip=126 minutes=267.6 "
               "set=everything rows=27/29 done=40/40 cancelled=0 kernels=Both rev=" + A + " revStart=" + A + " revEnd=" + A)


class SlowTiersTests(unittest.TestCase):
    """THE HISTORY (first-parent line of master left to right):

        base -- M1 ------------ M2 ------------ M3 -- tip          open: o1   (never merged)
                /               /               /                          \\
              b1              d1              p1                            L1 = local merge of open on M1

      M1  "Merge pull request #1": b1 changes editor/a.cs
      M2  "Merge pull request #2": d1 changes docs/x.md only          (not code a slow tier runs)
      M3  "Merge pull request #3": p1 changes Patches/p.cs
      tip one commit made on master itself, changing editor/a.cs      (named by its id: it has no pull request)
      L1  "Local merge for the editor" of the open branch on M1: what the editor's checkout usually holds

    So, against master: a run at M1 or at L1 is behind by TWO changes that touch covered code (#3 and the tip; #2 is
    docs), a run at M3 by one (the tip), a run at the tip by none.
    """

    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory(prefix="haf-slow-tiers-")
        cls.addClassCleanup(cls.tmp.cleanup)
        cls.repo = Path(cls.tmp.name) / "repo"
        cls.repo.mkdir()
        cls.clock = 0

        def git(*args):
            cls.clock += 60
            stamp = "2026-12-01T00:%02d:00Z" % (cls.clock // 60)
            env = dict(CLEAN, GIT_AUTHOR_DATE=stamp, GIT_COMMITTER_DATE=stamp, GIT_CONFIG_NOSYSTEM="1")
            done = subprocess.run(["git", "-C", str(cls.repo), "-c", "user.name=tiers-test", "-c", "user.email=tiers@self.test",
                                   "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false", "-c", "advice.detachedHead=false"] + list(args),
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env, encoding="utf-8", errors="replace")
            if done.returncode != 0:
                raise AssertionError("git %s: %s" % (" ".join(args), done.stdout))
            return done.stdout.strip()

        def write(rel, text):
            path = cls.repo / rel
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8", newline="\n")

        def commit(message, rel, text):
            write(rel, text)
            git("add", "-A")
            git("commit", "-q", "-m", message)
            return git("rev-parse", "HEAD")

        def merged(number, branch, rel, text):
            git("checkout", "-q", "-b", branch)
            commit("change for %d" % number, rel, text)
            git("checkout", "-q", "master")
            git("merge", "-q", "--no-ff", "-m", "Merge pull request #%d from someone/%s" % (number, branch), branch)
            return git("rev-parse", "HEAD")

        cls.git = staticmethod(git)
        git("init", "-q", "-b", "master")
        cls.base = commit("base", "editor/a.cs", "a0\n")
        cls.m1 = merged(1, "feat", "editor/a.cs", "a1\n")
        git("checkout", "-q", "-b", "open")
        commit("open work", "shaders/o.shader", "o\n")
        git("checkout", "-q", "-b", "local", cls.m1)
        git("merge", "-q", "--no-ff", "-m", "Local merge for the editor: open beside master", "open")
        cls.l1 = git("rev-parse", "HEAD")
        git("checkout", "-q", "master")
        cls.m2 = merged(2, "docs", "docs/x.md", "x\n")
        cls.m3 = merged(3, "patch", "Patches/p.cs", "p\n")
        cls.tip = commit("a change made on master itself", "editor/a.cs", "a2\n")
        git("update-ref", "refs/remotes/origin/master", cls.tip)

    def setUp(self):
        self.project = Path(tempfile.mkdtemp(prefix="project-", dir=self.tmp.name))
        self.runs = self.project / "Logs" / "haf_slow_tier_runs.txt"

    def lines(self, *lines):
        self.runs.parent.mkdir(parents=True, exist_ok=True)
        self.runs.write_text("".join(line + "\n" for line in lines), encoding="utf-8", newline="\n")

    def bake(self, utc, rev, verdict="PASS", start=None, end=None, set_="everything", done="40/40", cancelled="0", fails=None):
        fails = (6 if verdict == "FAIL" else 0) if fails is None else fails
        return ("run v1 tier=bake-tests utc=%s verdict=%s pass=836 fail=%d skip=126 minutes=267.6 set=%s rows=27/29 done=%s cancelled=%s "
                "kernels=Both rev=%s revStart=%s revEnd=%s" % (utc, verdict, fails, set_, done, cancelled, rev or "-",
                                                               (rev if start is None else start) or "-", (rev if end is None else end) or "-"))

    def tool(self, *args, env=None, repo=None):
        done = subprocess.run([sys.executable, str(TOOL), "--runs", str(self.runs), "--repo", str(repo or self.repo)] + list(args),
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env or CLEAN, encoding="utf-8", errors="replace")
        return done.returncode, done.stdout

    def block(self, out, title):
        """The lines printed under one tier's title."""
        rows, on = [], False
        for line in out.splitlines():
            if line.startswith(title):
                on = True
            elif on and not line.startswith("  "):
                break
            elif on:
                rows.append(line)
        return "\n".join(rows)

    # ---- nothing on record ----
    def test_no_record_file_is_said_for_both_tiers_and_is_not_an_error(self):
        rc, out = self.tool()
        self.assertEqual(rc, 0, out)
        self.assertIn("does not exist", out)
        self.assertIn("NOT ON RECORD", self.block(out, "Bake Tests"))
        self.assertIn("NOT ON RECORD", self.block(out, "Unity drills"))
        self.assertTrue(out.strip().splitlines()[-1].startswith("SUMMARY slow tiers: Bake Tests not on record; Unity drills not on record"), out)

    # ---- the line the editor writes ----
    def test_the_line_the_editor_composes_is_read_and_its_unknown_commit_is_not_a_number(self):
        self.lines(SHARED_LINE)
        rc, out = self.tool()
        self.assertEqual(rc, 0, out)
        bake = self.block(out, "Bake Tests")
        self.assertIn("2026-12-28 12:15 UTC", bake)
        self.assertIn("on aaaaaaaaa: FAIL - 836 passed, 6 failed, 126 skipped", bake)
        self.assertIn("NOT KNOWN: commit aaaaaaaaa is not in this clone", bake)
        self.assertNotIn("BEHIND by", bake)
        self.assertIn("last clean run  none on record", bake)

    # ---- how far behind ----
    def test_a_run_at_an_old_merge_is_behind_by_the_later_changes_that_touch_covered_code(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1))
        rc, out = self.tool()
        bake = self.block(out, "Bake Tests")
        self.assertIn("BEHIND by 2 change(s) merged to origin/master", bake)
        self.assertIn(": %s, #3" % self.tip[:9], bake)          # newest first; the tip has no pull request, so its id
        self.assertNotIn("#2", bake)                            # docs only
        self.assertNotIn("#1", bake)                            # the run had it
        self.assertIn("Bake Tests 2 behind (%s, #3), last run PASS 2026-12-02" % self.tip[:9], out.splitlines()[-1])

    def test_a_run_on_a_local_merge_is_held_to_what_master_had_when_it_was_made(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.l1))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("on %s: PASS" % self.l1[:9], bake)
        self.assertIn("BEHIND by 2 change(s)", bake)
        self.assertIn("#3", bake)

    def test_a_run_after_the_docs_merge_counts_the_same_as_one_before_it(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m2))
        self.assertIn("BEHIND by 2 change(s)", self.block(self.tool()[1], "Bake Tests"))

    def test_a_run_at_the_last_merge_is_behind_by_the_change_made_on_master_itself(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m3))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("BEHIND by 1 change(s)", bake)
        self.assertIn(self.tip[:9], bake)
        self.assertNotIn("#3", bake)

    def test_a_run_at_the_tip_is_up_to_date(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.tip))
        rc, out = self.tool()
        bake = self.block(out, "Bake Tests")
        self.assertIn("UP TO DATE", bake)
        self.assertNotIn("BEHIND", bake)
        self.assertIn("Bake Tests up to date, last run PASS 2026-12-02", out.splitlines()[-1])

    def test_another_ref_can_be_asked(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1))
        rc, out = self.tool("--ref", self.m3)                   # held to M3: only #3 is ahead
        bake = self.block(out, "Bake Tests")
        self.assertIn("BEHIND by 1 change(s)", bake)
        self.assertIn("#3", bake)

    # ---- a checkout that moved, and a run that names no commit ----
    def test_a_checkout_that_moved_during_the_run_is_held_to_the_commit_furthest_behind(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1, start=self.m1, end=self.tip))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("on NO SINGLE COMMIT (", bake)
        self.assertIn(self.m1[:9], bake)
        self.assertIn(self.tip[:9], bake)
        self.assertNotIn("a reading that is missing", bake)
        self.assertIn("BEHIND by 2 change(s)", bake)
        self.assertIn("held to the commit furthest behind", bake)
        self.assertNotIn("UP TO DATE", bake)

    def test_a_run_with_a_missing_revision_cannot_be_called_current(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.tip, start=self.tip, end=""))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("on NO SINGLE COMMIT (%s, and a reading that is missing)" % self.tip[:9], bake)
        self.assertIn("NOT KNOWN: a commit reading is missing", bake)
        self.assertNotIn("UP TO DATE", bake)

    def test_a_bake_record_without_pass_completion_cannot_replace_a_complete_run(self):
        complete_run = self.bake("2026-12-02T10:00:00Z", self.m1)
        incomplete_run = self.bake("2026-12-03T10:00:00Z", self.tip).replace(" done=40/40", "")
        no_checks = self.bake("2026-12-04T10:00:00Z", self.tip, verdict="NONE").replace("pass=836", "pass=0")
        self.lines(complete_run, incomplete_run, no_checks)
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("last run        2026-12-02 10:00 UTC", bake)
        self.assertIn("2 newer partial, incomplete or stopped run(s)", bake)

    def test_a_run_with_no_commit_is_not_known_never_zero(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", ""))
        rc, out = self.tool()
        bake = self.block(out, "Bake Tests")
        self.assertIn("on no commit on record: PASS", bake)
        self.assertIn("NOT KNOWN: the run recorded no commit", bake)
        self.assertNotIn("UP TO DATE", bake)
        self.assertIn("Bake Tests behind not known", out.splitlines()[-1])

    # ---- which runs count ----
    def test_partial_and_stopped_runs_do_not_count_and_the_newest_is_named(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1),
                   self.bake("2026-12-03T10:00:00Z", self.tip, set_="partial"),
                   self.bake("2026-12-04T10:00:00Z", self.tip, cancelled="1", done="12/40"),
                   self.bake("2026-12-05T10:00:00Z", self.tip, done="39/40"),
                   # stopped inside its LAST row: every planned pass is counted done, and it is still a stopped run
                   self.bake("2026-12-07T10:00:00Z", self.tip, cancelled="1", done="40/40"))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("last run        2026-12-02 10:00 UTC", bake)
        self.assertIn("BEHIND by 2 change(s)", bake)
        self.assertIn("4 newer partial, incomplete or stopped run(s), not counted; the newest 2026-12-07 10:00 UTC", bake)

    def test_only_partial_runs_means_not_on_record(self):
        self.lines(self.bake("2026-12-03T10:00:00Z", self.tip, set_="partial"))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("NOT ON RECORD", bake)
        self.assertIn("1 newer partial, incomplete or stopped run(s)", bake)

    def test_a_failed_last_run_also_shows_the_last_clean_one_and_how_far_that_is_behind(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1, verdict="PASS"),
                   self.bake("2026-12-06T10:00:00Z", self.tip, verdict="FAIL"))
        rc, out = self.tool()
        bake = self.block(out, "Bake Tests").splitlines()
        self.assertIn("last run        2026-12-06 10:00 UTC", bake[0])
        self.assertIn("FAIL - 836 passed, 6 failed", bake[0])
        self.assertIn("UP TO DATE", bake[1])
        self.assertIn("last clean run  2026-12-02 10:00 UTC", bake[2])
        self.assertIn("BEHIND by 2 change(s)", bake[3])
        self.assertIn("Bake Tests up to date, last run FAIL 2026-12-06", out.splitlines()[-1])

    def test_a_clean_last_run_prints_no_last_clean_line(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1, verdict="FAIL"), self.bake("2026-12-06T10:00:00Z", self.tip))
        self.assertNotIn("last clean run", self.block(self.tool()[1], "Bake Tests"))

    def test_the_newest_run_is_by_its_time_not_by_its_place_in_the_file(self):
        self.lines(self.bake("2026-12-06T10:00:00Z", self.tip), self.bake("2026-12-02T10:00:00Z", self.m1))
        self.assertIn("last run        2026-12-06 10:00 UTC", self.block(self.tool()[1], "Bake Tests"))

    def test_lines_that_are_not_records_are_counted_and_skipped(self):
        self.lines("not a record", "run v2 tier=bake-tests utc=2026-12-02T10:00:00Z", "run v1 tier=other utc=2026-12-02T10:00:00Z verdict=PASS pass=1 fail=0 skip=0",
                   "run v1 tier=bake-tests utc=yesterday verdict=PASS pass=1 fail=0 skip=0", "", self.bake("2026-12-02T10:00:00Z", self.tip))
        rc, out = self.tool()
        self.assertEqual(rc, 0, out)
        self.assertIn("(1 run(s), 4 line(s) not understood)", out)
        self.assertIn("UP TO DATE", self.block(out, "Bake Tests"))

    # ---- the gate's own line ----
    def test_the_gate_records_a_unity_run_at_head_and_the_report_reads_it_back(self):
        rc, out = self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "1810",
                            "--rev-start", self.tip, "--dirty-start", "0")
        self.assertEqual(rc, 0, out)
        line = self.runs.read_text(encoding="utf-8").strip()
        self.assertTrue(line.startswith("run v1 tier=unity-drills utc="), line)
        self.assertIn(" verdict=PASS pass=21 fail=0 skip=0 minutes=30.2 set=everything cancelled=0 rev=%s revStart=%s revEnd=%s dirty=0"
                      % (self.tip, self.tip, self.tip), line)
        rc, out = self.tool()
        unity = self.block(out, "Unity drills")
        self.assertIn("on %s: PASS - 21 passed, 0 failed, 0 skipped" % self.tip[:9], unity)
        self.assertIn("UP TO DATE", unity)
        self.assertIn("NOT ON RECORD", self.block(out, "Bake Tests"))      # one tier's run says nothing of the other

    def test_a_second_record_is_appended_not_written_over_the_first(self):
        self.tool("--record", "unity-drills", "--verdict", "FAIL", "--steps", "20,1,0", "--seconds", "60")
        self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "60")
        lines = self.runs.read_text(encoding="utf-8").splitlines()
        self.assertEqual(len(lines), 2)
        self.assertIn(" verdict=FAIL pass=20 fail=1 ", lines[0])
        self.assertIn(" revStart=- ", lines[0])                 # no start id given: a dash, and the run is not "certain"
        self.assertIn(" verdict=PASS ", lines[1])

    def test_skipped_and_unfinished_drills_do_not_replace_a_complete_run(self):
        clean = ("run v1 tier=unity-drills utc=2026-12-02T10:00:00Z verdict=PASS pass=21 fail=0 skip=0 "
                 "minutes=30.0 set=everything cancelled=0 rev=%s revStart=%s revEnd=%s dirty=0" % ((self.m1,) * 3))
        # Older v1 writers used set=everything even for a run with skipped drills.
        skipped = clean.replace("10:00:00Z", "10:00:01Z").replace("pass=21 fail=0 skip=0", "pass=20 fail=0 skip=1")
        self.lines(clean, skipped)
        args = ("--record", "unity-drills", "--rev-start", self.tip)
        for extra in (("--verdict", "PASS", "--steps", "20,0,1"),
                      ("--verdict", "FAIL", "--steps", "20,1,0", "--incomplete", "1")):
            rc, out = self.tool(*args, *extra)
            self.assertEqual(rc, 0, out)
        lines = self.runs.read_text(encoding="utf-8").splitlines()
        self.assertTrue(all(" set=partial " in line for line in lines[2:]), lines)
        unity = self.block(self.tool()[1], "Unity drills")
        self.assertIn("BEHIND by 2 change(s)", unity)
        self.assertIn("3 newer partial, incomplete or stopped run(s)", unity)

    def test_partial_run_appended_in_the_same_second_is_reported_as_newer(self):
        when = "2026-12-02T10:00:00Z"
        self.lines(self.bake(when, self.tip), self.bake(when, self.tip, set_="partial"))
        self.assertIn("1 newer partial, incomplete or stopped run(s)", self.block(self.tool()[1], "Bake Tests"))

    def test_a_truncated_last_line_is_ignored(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1))
        with self.runs.open("a", encoding="utf-8") as file:
            file.write(self.bake("2026-12-03T10:00:00Z", self.tip))
        _, out = self.tool()
        self.assertIn("1 line(s) not understood", out)
        self.assertIn("BEHIND by 2 change(s)", self.block(out, "Bake Tests"))

    def test_a_gate_run_with_uncommitted_edits_says_so(self):
        work = Path(self.tmp.name) / ("dirty-" + self.project.name)
        subprocess.run(["git", "clone", "-q", str(self.repo), str(work)], check=True, env=CLEAN)
        (work / "editor/a.cs").write_text("edited and not committed\n", encoding="utf-8")
        rc, out = self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "60", "--rev-start", self.tip, repo=work)
        self.assertEqual(rc, 0, out)
        self.assertIn(" dirty=1", self.runs.read_text(encoding="utf-8"))
        self.assertIn("with uncommitted edits", self.block(self.tool()[1], "Unity drills"))

    def test_a_gate_run_dirty_at_start_stays_marked_after_the_tree_is_clean(self):
        rc, out = self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0",
                            "--rev-start", self.tip, "--dirty-start", "1")
        self.assertEqual(rc, 0, out)
        self.assertIn("with uncommitted edits", self.block(self.tool()[1], "Unity drills"))

    def test_no_project_means_no_record_and_no_failure(self):
        self.runs = Path(self.tmp.name) / "no-such-project" / "Logs" / "haf_slow_tier_runs.txt"
        rc, out = self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "60")
        self.assertEqual(rc, 0, out)
        self.assertIn("no record written", out)
        self.assertFalse(self.runs.parent.parent.exists())

    # ---- the environment and bad input ----
    def test_a_hooks_git_dir_does_not_point_the_tool_at_another_repository(self):
        other = Path(self.tmp.name) / ("other-" + self.project.name)
        other.mkdir()
        subprocess.run(["git", "-C", str(other), "init", "-q"], check=True, env=CLEAN)
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1))
        rc, out = self.tool(env=dict(os.environ, GIT_DIR=str(other / ".git"), GIT_WORK_TREE=str(other),
                                     GIT_OBJECT_DIRECTORY=str(other / ".git" / "objects")))
        self.assertEqual(rc, 0, out)
        self.assertIn("BEHIND by 2 change(s)", self.block(out, "Bake Tests"))

    def test_an_unknown_ref_is_refused(self):
        rc, out = self.tool("--ref", "origin/no-such-branch")
        self.assertEqual(rc, 2, out)
        self.assertIn("is not a commit", out)

    def test_a_shallow_clone_reports_unknown_instead_of_missing_changes(self):
        shallow = self.project / "shallow"
        subprocess.run(["git", "clone", "-q", "--depth", "1", self.repo.as_uri(), str(shallow)], check=True, env=CLEAN)
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1))
        rc, out = self.tool(repo=shallow)
        self.assertEqual(rc, 0, out)
        self.assertIn("NOT KNOWN: this clone has shallow history", self.block(out, "Bake Tests"))

    def test_an_unreadable_record_is_reported_as_unavailable(self):
        self.runs.mkdir(parents=True)
        rc, out = self.tool()
        self.assertEqual(rc, 2, out)
        self.assertIn("SUMMARY slow tiers: record unavailable", out)
        self.assertNotIn("NOT ON RECORD", out)

    def test_a_bad_command_line_is_refused(self):
        for args in (["--nonsense"], ["--record", "bake-tests", "--verdict", "PASS", "--steps", "1,0,0"],
                     ["--record", "unity-drills", "--verdict", "GREEN", "--steps", "1,0,0"],
                     ["--record", "unity-drills", "--verdict", "PASS", "--steps", "1,0"]):
            rc, out = self.tool(*args)
            self.assertEqual(rc, 2, (args, out))
            self.assertFalse(self.runs.exists(), args)


if __name__ == "__main__":
    unittest.main()
