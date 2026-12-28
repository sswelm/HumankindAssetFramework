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
# THE ONE LINE BOTH SIDES ARE TESTED ON: Tests/BakeTestRunRecordTests.cs composes it in C# and compares it with this
# file; here the reader reads it. A change of the format has to change the file, and then this side's test fails.
SHARED_LINE = (ROOT / "Tests/slow_tier_run_line.txt").read_text(encoding="utf-8").strip()


class SlowTiersTests(unittest.TestCase):
    """THE HISTORY (first-parent line of master left to right):

        base -- M1 ------------ M2 ------------ M3 -- tip -------- M4        open: o1   (never merged)
                /               /               /                 /
              b1              d1              p1             e1 - e2

      M1  "Merge pull request #1": b1 changes editor/a.cs
      M2  "Merge pull request #2": d1 changes docs/x.md only          (not code a slow tier runs)
      M3  "Merge pull request #3": p1 changes Patches/p.cs
      tip one commit made on master itself, changing editor/a.cs      (named by its id: it has no pull request)
          origin/master is the TIP; M4 is asked for with --ref
      M4  "Merge pull request #4": e1 changes editor/b.cs, e2 (made after L4 below) changes native/k.cpp

    THE LOCAL MERGES ("Local merge for the editor": what the editor's checkout usually holds):
      L1  open merged into M1                 (master is the FIRST parent)
      L2  M2 merged into L1                   (master is the SECOND parent, as in the real checkout; its fork point with
                                               master is M2, so the first merge after it is M3, a CODE merge)
      L3  p1 merged into M2                   (holds #3's branch whole, before #3 merged)
      L4  e1 merged into the tip              (holds #4's branch as it was; the branch grew by e2 before it merged)
      L5  M3 merged into L2                   (master, with a code merge at its head, comes in as the SECOND parent)
      L6  a notes branch merged into the tip  (its one commit changes docs/n.md: nothing a slow tier runs)

    So, against origin/master: a run at M1, at L1 or at L2 is behind by TWO changes that touch covered code (#3 and
    the tip; #2 is docs), a run at M3 or at L5 by one (the tip), a run at L3 by one (the tip: it held #3's branch), a
    run at the tip or at L4 by none. Against M4: a run at L4 is behind by one (#4: e2 was not in it).

    A second line, `long`, off the base: fourteen commits that each change editor/l.cs, with the subjects of pull
    requests #100 to #113. A run at the base, held to `long`, is behind by fourteen.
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
        git("checkout", "-q", "-b", "local2", cls.l1)
        git("merge", "-q", "--no-ff", "-m", "Local merge for the editor: master beside the last local merge", "master")
        cls.l2 = git("rev-parse", "HEAD")
        git("checkout", "-q", "-b", "patch", cls.m2)
        commit("change for 3", "Patches/p.cs", "p\n")
        git("checkout", "-q", "-b", "local3", cls.m2)
        git("merge", "-q", "--no-ff", "-m", "Local merge for the editor: patch beside master", "patch")
        cls.l3 = git("rev-parse", "HEAD")
        git("checkout", "-q", "master")
        git("merge", "-q", "--no-ff", "-m", "Merge pull request #3 from someone/patch", "patch")
        cls.m3 = git("rev-parse", "HEAD")
        git("checkout", "-q", "-b", "local5", cls.l2)
        git("merge", "-q", "--no-ff", "-m", "Local merge for the editor: master with #3 beside the last local merge", "master")
        cls.l5 = git("rev-parse", "HEAD")
        git("checkout", "-q", "master")
        cls.tip = commit("a change made on master itself", "editor/a.cs", "a2\n")
        git("update-ref", "refs/remotes/origin/master", cls.tip)
        git("checkout", "-q", "-b", "notes")
        commit("notes only", "docs/n.md", "n\n")
        git("checkout", "-q", "-b", "local6", cls.tip)
        git("merge", "-q", "--no-ff", "-m", "Local merge for the editor: notes beside master", "notes")
        cls.l6 = git("rev-parse", "HEAD")
        git("checkout", "-q", "-b", "late", cls.tip)
        commit("late work, as the editor ran it", "editor/b.cs", "b\n")
        git("checkout", "-q", "-b", "local4", cls.tip)
        git("merge", "-q", "--no-ff", "-m", "Local merge for the editor: late beside master", "late")
        cls.l4 = git("rev-parse", "HEAD")
        git("checkout", "-q", "late")
        commit("late work, a fix after the run", "native/k.cpp", "k\n")
        git("checkout", "-q", "master")
        git("merge", "-q", "--no-ff", "-m", "Merge pull request #4 from someone/late", "late")
        cls.m4 = git("rev-parse", "HEAD")
        git("checkout", "-q", "-b", "long", cls.base)
        for number in range(100, 114):
            cls.long = commit("Merge pull request #%d from someone/long-%d" % (number, number), "editor/l.cs", "l%d\n" % number)
        git("checkout", "-q", "master")                     # HEAD is M4: not what origin/master names

    def setUp(self):
        self.project = Path(tempfile.mkdtemp(prefix="project-", dir=self.tmp.name))
        self.runs = self.project / "Logs" / "haf_slow_tier_runs.txt"

    def lines(self, *lines):
        self.runs.parent.mkdir(parents=True, exist_ok=True)
        self.runs.write_text("".join(line + "\n" for line in lines), encoding="utf-8", newline="\n")

    def bake(self, utc, rev, verdict="PASS", start=None, end=None, set_="everything", done="30/30", cancelled="0", fails=None,
             passed=None, blender="1", kernels="Both"):
        fails = (6 if verdict == "FAIL" else 0) if fails is None else fails
        passed = (0 if verdict == "NONE" else 836) if passed is None else passed
        return ("run v1 tier=bake-tests utc=%s verdict=%s pass=%d fail=%d skip=126 minutes=267.6 set=%s rows=19/21 done=%s cancelled=%s "
                "blender=%s kernels=%s rev=%s revStart=%s revEnd=%s" % (utc, verdict, passed, fails, set_, done, cancelled, blender, kernels, rev or "-",
                                                                        (rev if start is None else start) or "-", (rev if end is None else end) or "-"))

    def gate(self, utc, rev, verdict="PASS", steps=(21, 0, 0), dirty="0"):
        return ("run v1 tier=unity-drills utc=%s verdict=%s pass=%d fail=%d skip=%d minutes=30.2 set=everything cancelled=0 "
                "rev=%s revStart=%s revEnd=%s dirty=%s" % ((utc, verdict) + tuple(steps) + (rev, rev, rev, dirty)))

    def tool(self, *args, env=None, repo=None, runs=True):
        done = subprocess.run([sys.executable, str(TOOL)] + (["--runs", str(self.runs)] if runs else []) + ["--repo", str(repo or self.repo)] + list(args),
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

    def test_the_shared_line_holds_every_key_the_reader_needs_and_losing_one_makes_it_no_run(self):
        words = SHARED_LINE.split(" ")
        self.assertEqual([w.partition("=")[0] for w in words[2:]],
                         ["tier", "utc", "verdict", "pass", "fail", "skip", "minutes", "set", "rows", "done", "cancelled", "blender", "kernels",
                          "rev", "revStart", "revEnd"])
        for drop in ("set", "done", "cancelled", "blender", "kernels", "rev", "revStart", "revEnd", "verdict", "skip"):
            with self.subTest(drop=drop):
                self.lines(" ".join(w for w in words if not w.startswith(drop + "=")))
                out = self.tool()[1]
                self.assertIn("(0 run(s), 1 line(s) not understood)", out)
                self.assertIn("NOT ON RECORD", self.block(out, "Bake Tests"))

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

    def test_a_local_merge_whose_next_master_merge_changes_code_counts_that_merge(self):
        # THE DEFECT OF PR #420's FIRST PUSH: `git log --first-parent L2..master -- <paths>` drops M3, the first merge
        # after L2's fork point - one short. In L1's history the dropped merge is the docs one, so nothing showed.
        self.lines(self.bake("2026-12-02T10:00:00Z", self.l2))
        rc, out = self.tool()
        bake = self.block(out, "Bake Tests")
        self.assertIn("BEHIND by 2 change(s) merged to origin/master", bake)
        self.assertIn(": %s, #3;" % self.tip[:9], bake)
        self.assertIn("the run also held 1 commit(s) of its own that origin/master does not have", bake)   # o1
        self.assertIn("Bake Tests 2 behind (%s, #3), last run PASS" % self.tip[:9], out.splitlines()[-1])

    def test_what_a_local_merge_took_from_master_through_its_second_parent_is_not_behind(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.l5))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("BEHIND by 1 change(s)", bake)
        self.assertIn(": %s;" % self.tip[:9], bake)
        self.assertNotIn("#3", bake)                            # reached through the merge's second parent

    def test_exactly_one_code_merge_after_a_local_merge_is_behind_by_one_not_up_to_date(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.l2))
        bake = self.block(self.tool("--ref", self.m3)[1], "Bake Tests")
        self.assertIn("BEHIND by 1 change(s)", bake)
        self.assertIn("#3", bake)
        self.assertNotIn("UP TO DATE", bake)

    def test_a_merged_branch_the_run_already_held_whole_is_not_counted_and_is_named(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.l3))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("BEHIND by 1 change(s)", bake)
        self.assertIn(": %s; not counted, the run already held the merged branch: #3" % self.tip[:9], bake)
        self.assertNotIn("of its own", bake)                    # p1 is on master now

    def test_a_branch_that_grew_after_the_run_counts_when_it_merges(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.l4))
        bake = self.block(self.tool("--ref", self.m4)[1], "Bake Tests")
        self.assertIn("BEHIND by 1 change(s)", bake)
        self.assertIn(": #4", bake)
        self.assertNotIn("not counted", bake)

    def test_a_run_that_held_an_open_branch_is_up_to_date_and_says_it_was_not_masters_code(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.l4))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("UP TO DATE", bake)
        self.assertIn("; the run also held 1 commit(s) of its own that origin/master does not have", bake)
        self.lines(self.bake("2026-12-02T10:00:00Z", self.tip))
        self.assertNotIn("of its own", self.block(self.tool()[1], "Bake Tests"))

    def test_a_run_that_held_only_documents_of_its_own_ran_masters_code(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.l6))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("on %s: PASS" % self.l6[:9], bake)
        self.assertIn("UP TO DATE", bake)
        self.assertNotIn("of its own", bake)

    def test_more_than_a_dozen_are_counted_whole_and_shown_in_part_with_whole_pull_request_numbers(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.base))
        rc, out = self.tool("--ref", self.long)
        bake = self.block(out, "Bake Tests")
        self.assertIn("BEHIND by 14 change(s)", bake)
        self.assertIn(": " + ", ".join("#%d" % n for n in range(113, 101, -1)) + " and 2 more", bake)
        self.assertNotIn("#101", bake)
        self.assertIn("Bake Tests 14 behind (#113, #112, #111, #110, #109, #108, ...), last run", out.splitlines()[-1])

    def test_six_or_fewer_are_all_named_in_the_summary(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.git("rev-parse", self.long + "~6")))
        last = self.tool("--ref", self.long)[1].splitlines()[-1]
        self.assertIn("Bake Tests 6 behind (#113, #112, #111, #110, #109, #108), last run", last)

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
        incomplete_run = self.bake("2026-12-03T10:00:00Z", self.tip).replace(" done=30/30", " done=29/30")
        no_checks = self.bake("2026-12-04T10:00:00Z", self.tip, verdict="NONE").replace("pass=836", "pass=0")
        self.lines(complete_run, incomplete_run, no_checks)
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("last run        2026-12-02 10:00 UTC", bake)
        self.assertIn("2 newer partial, incomplete or stopped run(s)", bake)
        self.assertIn("nothing passed and nothing failed, NONE", bake)

    def test_a_run_whose_loaded_commit_could_not_be_read_is_never_up_to_date(self):
        # what Unity COMPILED is the loaded reading: without it the checkout's two readings do not name the code
        self.lines(self.bake("2026-12-02T10:00:00Z", "", start=self.tip, end=self.tip))
        rc, out = self.tool()
        bake = self.block(out, "Bake Tests")
        self.assertIn("on NO SINGLE COMMIT (%s, and a reading that is missing)" % self.tip[:9], bake)
        self.assertIn("NOT KNOWN: a commit reading is missing", bake)
        self.assertNotIn("UP TO DATE", bake)
        self.assertIn("Bake Tests behind not known", out.splitlines()[-1])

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
        self.assertIn("4 newer partial, incomplete or stopped run(s), not counted; the newest 2026-12-07 10:00 UTC: stopped, PASS (rows 19/21)", bake)

    def test_a_run_without_blender_does_not_count_and_says_why(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1), self.bake("2026-12-03T10:00:00Z", self.tip, blender="0"))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("last run        2026-12-02 10:00 UTC", bake)
        self.assertIn("1 newer partial, incomplete or stopped run(s), not counted; the newest 2026-12-03 10:00 UTC: run without Blender", bake)

    def test_a_partial_run_older_than_the_last_complete_one_is_not_called_newer(self):
        self.lines(self.bake("2026-12-01T10:00:00Z", self.tip, set_="partial"), self.bake("2026-12-02T10:00:00Z", self.m1))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("last run        2026-12-02 10:00 UTC", bake)
        self.assertNotIn("newer partial", bake)

    def test_a_run_under_one_kernels_mode_counts_and_names_the_mode(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.tip, kernels="Managed"))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("on %s, kernels Managed only: PASS" % self.tip[:9], bake)
        self.assertIn("UP TO DATE", bake)
        self.lines(self.bake("2026-12-02T10:00:00Z", self.tip))
        self.assertNotIn("kernels", self.block(self.tool()[1], "Bake Tests"))

    def test_a_gate_run_with_a_skipped_step_does_not_count(self):
        self.lines(self.gate("2026-12-02T10:00:00Z", self.m1), self.gate("2026-12-03T10:00:00Z", self.tip, steps=(20, 0, 1)))
        unity = self.block(self.tool()[1], "Unity drills")
        self.assertIn("last run        2026-12-02 10:00 UTC", unity)
        self.assertIn("1 newer partial, incomplete or stopped run(s), not counted; the newest 2026-12-03 10:00 UTC: 1 step(s) skipped, PASS (20 passed, 1 skipped)", unity)

    def test_a_run_where_nothing_passed_is_not_a_run_of_the_tier_whatever_its_word(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1),
                   self.bake("2026-12-04T10:00:00Z", self.tip, verdict="NONE"),
                   self.bake("2026-12-05T10:00:00Z", self.tip, verdict="PASS", passed=0))      # a writer that said PASS for nothing
        rc, out = self.tool()
        bake = self.block(out, "Bake Tests")
        self.assertIn("last run        2026-12-02 10:00 UTC", bake)
        self.assertIn("2 newer partial, incomplete or stopped run(s), not counted; the newest 2026-12-05 10:00 UTC: "
                      "nothing passed and nothing failed, NONE", bake)
        self.lines(self.bake("2026-12-04T10:00:00Z", self.tip, verdict="NONE"))
        self.assertIn("NOT ON RECORD", self.block(self.tool()[1], "Bake Tests"))

    def test_the_last_clean_run_is_the_newest_clean_one(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1), self.bake("2026-12-03T10:00:00Z", self.m3),
                   self.bake("2026-12-06T10:00:00Z", self.tip, verdict="FAIL"))
        bake = self.block(self.tool()[1], "Bake Tests").splitlines()
        self.assertIn("last clean run  2026-12-03 10:00 UTC", bake[2])
        self.assertIn("BEHIND by 1 change(s)", bake[3])

    def test_days_ago_are_days(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.tip))
        self.assertIn("2026-12-02 10:00 UTC, 3.5 day(s) ago, on", self.block(self.tool("--now", "2026-12-05T22:00:00Z")[1], "Bake Tests"))
        self.assertEqual(self.tool("--now", "yesterday")[0], 2)

    def test_a_run_dated_in_the_future_is_set_aside_and_said(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1), self.bake("2099-01-01T00:00:00Z", self.tip))
        rc, out = self.tool()
        self.assertIn("(1 run(s), 1 dated in the future and set aside)", out)
        self.assertIn("last run        2026-12-02 10:00 UTC", self.block(out, "Bake Tests"))

    def test_another_clones_run_does_not_hide_the_last_one_this_clone_can_place(self):
        self.lines(self.gate("2026-12-02T10:00:00Z", self.m3), self.gate("2026-12-03T10:00:00Z", "c" * 40))
        rc, out = self.tool()
        unity = self.block(out, "Unity drills").splitlines()
        self.assertIn("last run        2026-12-03 10:00 UTC", unity[0])
        self.assertIn("NOT KNOWN: commit ccccccccc is not in this clone", unity[1])
        self.assertIn("last run this clone can place  2026-12-02 10:00 UTC", unity[2])
        self.assertIn("BEHIND by 1 change(s)", unity[3])
        self.assertIn("Unity drills behind not known", out.splitlines()[-1])

    def test_only_partial_runs_means_not_on_record(self):
        self.lines(self.bake("2026-12-03T10:00:00Z", self.tip, set_="partial"))
        bake = self.block(self.tool()[1], "Bake Tests")
        self.assertIn("NOT ON RECORD", bake)
        self.assertIn("1 newer partial, incomplete or stopped run(s), not counted; the newest 2026-12-03 10:00 UTC: not the Everything set", bake)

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

    def test_two_runs_in_one_second_keep_the_files_order(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.m1), self.bake("2026-12-02T10:00:00Z", self.tip))
        self.assertIn("UP TO DATE", self.block(self.tool()[1], "Bake Tests"))

    def test_a_line_cut_short_is_not_a_run_wherever_the_cut_falls(self):
        whole = self.bake("2026-12-06T10:00:00Z", self.tip)
        good = self.bake("2026-12-02T10:00:00Z", self.m1)
        for cut in (whole.index(" done="), whole.index(" cancelled="), whole.index(" revStart="), whole.index(" revEnd=") + 8,
                    len(whole) - 1, whole.index(" kernels=") + 9):
            with self.subTest(cut=whole[:cut][-24:]):
                self.lines(good, whole[:cut])
                rc, out = self.tool()
                self.assertIn("(1 run(s), 1 line(s) not understood)", out)
                self.assertIn("last run        2026-12-02 10:00 UTC", self.block(out, "Bake Tests"))
        cut_gate = self.gate("2026-12-06T10:00:00Z", self.tip)
        self.lines(self.gate("2026-12-02T10:00:00Z", self.m1), cut_gate[:cut_gate.index(" dirty=")])
        self.assertIn("last run        2026-12-02 10:00 UTC", self.block(self.tool()[1], "Unity drills"))

    def test_a_line_with_a_key_twice_a_negative_count_or_a_bad_id_is_not_a_run(self):
        good = self.bake("2026-12-02T10:00:00Z", self.tip)
        for bad in (good + " rev=" + self.m1, good.replace("pass=836", "pass=-3"), good.replace("rev=" + self.tip, "rev=" + self.tip[:12]),
                    good.replace("cancelled=0", "cancelled=no"), good.replace("set=everything", "set=all"), good.replace("done=30/30", "done=30")):
            with self.subTest(bad=bad[-60:]):
                self.lines(bad)
                self.assertIn("(0 run(s), 1 line(s) not understood)", self.tool()[1])

    def test_a_byte_order_mark_and_windows_line_ends_cost_no_line(self):
        self.runs.parent.mkdir(parents=True, exist_ok=True)
        self.runs.write_bytes(b"\xef\xbb\xbf" + (self.bake("2026-12-02T10:00:00Z", self.tip) + "\r\n"
                                                 + self.gate("2026-12-02T11:00:00Z", self.tip) + "\r\n").encode("utf-8"))
        rc, out = self.tool()
        self.assertIn("(2 run(s))", out)
        self.assertIn("UP TO DATE", self.block(out, "Bake Tests"))
        self.assertIn("UP TO DATE", self.block(out, "Unity drills"))

    def test_the_default_record_is_the_unity_projects_and_bears_the_shared_name(self):
        self.lines(self.bake("2026-12-02T10:00:00Z", self.tip))
        self.assertEqual(self.runs.name, "haf_slow_tier_runs.txt")
        rc, out = self.tool(runs=False, env=dict(CLEAN, HAF_UNITY_PROJECT=str(self.project)))
        self.assertIn("(1 run(s))", out)
        self.assertIn("UP TO DATE", self.block(out, "Bake Tests"))
        editor = (ROOT / "editor/BakeTestRunRecord.cs").read_text(encoding="utf-8")
        self.assertIn('public const string FileName = "haf_slow_tier_runs.txt";', editor)   # the writer on the other side

    def test_lines_that_are_not_records_are_counted_and_skipped(self):
        self.lines("not a record", "run v2 tier=bake-tests utc=2026-12-02T10:00:00Z", "run v1 tier=other utc=2026-12-02T10:00:00Z verdict=PASS pass=1 fail=0 skip=0",
                   "run v1 tier=bake-tests utc=yesterday verdict=PASS pass=1 fail=0 skip=0", "", self.bake("2026-12-02T10:00:00Z", self.tip))
        rc, out = self.tool()
        self.assertEqual(rc, 0, out)
        self.assertIn("(1 run(s), 4 line(s) not understood)", out)
        self.assertIn("UP TO DATE", self.block(out, "Bake Tests"))

    # ---- the gate's own line ----
    def test_the_gate_records_a_unity_run_at_head_and_the_report_reads_it_back(self):
        # HEAD of the repository is M4, origin/master is the tip, and the start commit given is M3: three different ids
        rc, out = self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "1810", "--rev-start", self.m3,
                            "--dirty-start", "0")
        self.assertEqual(rc, 0, out)
        line = self.runs.read_text(encoding="utf-8").strip()
        self.assertRegex(line, r"^run v1 tier=unity-drills utc=20\d\d-\d\d-\d\dT\d\d:\d\d:\d\dZ ")
        self.assertTrue(line.endswith(" verdict=PASS pass=21 fail=0 skip=0 minutes=30.2 set=everything cancelled=0 rev=%s revStart=%s revEnd=%s dirty=0"
                                      % (self.m4, self.m3, self.m4)), line)
        rc, out = self.tool("--ref", self.m4)
        unity = self.block(out, "Unity drills")
        self.assertIn("on NO SINGLE COMMIT (%s, %s): PASS - 21 passed, 0 failed, 0 skipped" % tuple(sorted([self.m3[:9], self.m4[:9]])), unity)
        self.assertIn("BEHIND by 2 change(s)", unity)                      # held to M3, the reading furthest behind: the tip and #4
        self.assertIn("NOT ON RECORD", self.block(out, "Bake Tests"))      # one tier's run says nothing of the other

    def test_the_gates_own_line_at_one_commit_reads_back_up_to_date(self):
        self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "60", "--rev-start", self.m4,
                  "--dirty-start", "0")
        unity = self.block(self.tool("--ref", self.m4)[1], "Unity drills")
        self.assertIn("on %s: PASS - 21 passed" % self.m4[:9], unity)
        self.assertIn("UP TO DATE", unity)

    def test_a_start_commit_that_is_no_commit_id_is_written_as_none(self):
        self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "60", "--rev-start", "HEAD")
        self.assertIn(" revStart=- ", self.runs.read_text(encoding="utf-8"))

    def test_a_gate_where_every_step_was_skipped_is_recorded_as_nothing_verified(self):
        self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "0,0,21", "--seconds", "60", "--rev-start", self.m4)
        self.assertIn(" verdict=NONE pass=0 fail=0 skip=21 ", self.runs.read_text(encoding="utf-8"))
        rc, out = self.tool("--ref", self.m4)
        self.assertIn("NOT ON RECORD", self.block(out, "Unity drills"))
        self.assertIn("21 step(s) skipped, NONE", self.block(out, "Unity drills"))

    def test_a_record_starts_on_a_new_line_when_the_last_one_was_cut_off(self):
        self.runs.parent.mkdir(parents=True, exist_ok=True)
        self.runs.write_bytes((self.gate("2026-12-02T10:00:00Z", self.m1) + "\nrun v1 tier=unity-drills utc=2026-12-0").encode("utf-8"))
        self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "60", "--rev-start", self.m4,
                  "--dirty-start", "0")
        text = self.runs.read_text(encoding="utf-8")
        self.assertEqual(len(text.splitlines()), 3, text)
        self.assertTrue(text.endswith(" dirty=0\n"), text)
        rc, out = self.tool("--ref", self.m4)
        self.assertIn("(2 run(s), 1 line(s) not understood)", out)
        self.assertIn("on %s: PASS" % self.m4[:9], self.block(out, "Unity drills"))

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
        self.assertIn("with uncommitted edits", self.block(self.tool("--ref", self.m4)[1], "Unity drills"))

    def test_a_new_script_git_does_not_track_yet_is_an_uncommitted_edit(self):
        # Unity compiles a script it finds, tracked or not: the run did not see the commit's code alone
        work = Path(self.tmp.name) / ("untracked-" + self.project.name)
        subprocess.run(["git", "clone", "-q", str(self.repo), str(work)], check=True, env=CLEAN)
        (work / "editor/new-and-untracked.cs").write_text("a script nobody added yet\n", encoding="utf-8")
        self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "60", "--rev-start", self.m4,
                  "--dirty-start", "0", repo=work)
        self.assertIn(" dirty=1", self.runs.read_text(encoding="utf-8"))

    def test_a_status_that_was_not_read_at_the_start_is_a_dash_and_is_said(self):
        self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0", "--seconds", "60", "--rev-start", self.m4)
        self.assertTrue(self.runs.read_text(encoding="utf-8").endswith(" dirty=-\n"))
        self.assertIn("with incomplete worktree status", self.block(self.tool("--ref", self.m4)[1], "Unity drills"))

    def test_a_gate_run_dirty_at_start_stays_marked_after_the_tree_is_clean(self):
        rc, out = self.tool("--record", "unity-drills", "--verdict", "PASS", "--steps", "21,0,0",
                            "--rev-start", self.tip, "--dirty-start", "1")
        self.assertEqual(rc, 0, out)
        self.assertTrue(self.runs.read_text(encoding="utf-8").endswith(" dirty=1\n"))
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
                     ["--record", "unity-drills", "--verdict", "PASS", "--steps", "1,0"],
                     ["--record", "unity-drills", "--verdict", "PASS", "--steps", "-3,0,0"],
                     ["--record", "unity-drills", "--verdict", "PASS", "--steps", "1,0,0", "--seconds", "nan"]):
            rc, out = self.tool(*args)
            self.assertEqual(rc, 2, (args, out))
            self.assertFalse(self.runs.exists(), args)


if __name__ == "__main__":
    unittest.main()
