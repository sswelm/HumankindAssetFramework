"""tools/bakes_vs_master.py on a small repository built here: one model per verdict, each expected from the history as
it is made below (never from the tool). No network, no fetch; the author's repository is not touched."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
TOOL = ROOT / "tools/bakes_vs_master.py"
BASH = (str(Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Git/bin/bash.exe")
        if os.name == "nt" else shutil.which("bash"))
# a hook exports these; inherited, every git below would act on the AUTHOR'S repository (2026-10-31, PR #228)
CLEAN = {key: value for key, value in os.environ.items()
         if key not in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_PREFIX", "GIT_COMMON_DIR")}


class BakesVsMasterTests(unittest.TestCase):
    """THE HISTORY (first-parent line of master left to right, branches below it):

        base -- m1 ---------------- M1 ------------- M2 ---------------- M3 -- tip
                  \\                /                /                    /
                   b1 ---------- b2      k1 -------+        f1 ------ f2            open: o1 -- o2   (never merged)
                    \\                     \\                  \\                              \\
                     L1 (local merge)       L2 (local merge)   L4 (local merge)               L3 (local merge of open on tip)

      feat   b1 adds editor/b.cs; L1 = "Local merge for the editor" of b1 on m1; b2 FIXES editor/b.cs; M1 merges feat.
      clean  k1 adds editor/c.cs; L2 = local merge of k1 on M1; M2 merges clean with nothing added.
      feat2  f1 adds Patches/e.cs; L4 = local merge of f1 on M2; f2 touches README.md only; M3 merges feat2.
      tip    one more commit on master that changes editor/a.cs (so "the tip" and "the merge" are different trees).
      open   o1, o2 add shaders/o.shader; L3 = local merge of open on tip; no pull request merged it.
    """

    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory(prefix="haf-bakes-vs-master-")
        cls.addClassCleanup(cls.tmp.cleanup)
        cls.repo = Path(cls.tmp.name) / "repo"
        cls.repo.mkdir()
        cls.clock = 0

        def git(*args):
            cls.clock += 60
            stamp = "2026-12-01T00:%02d:%02dZ" % (cls.clock // 3600, cls.clock // 60 % 60)
            env = dict(CLEAN, GIT_AUTHOR_DATE=stamp, GIT_COMMITTER_DATE=stamp, GIT_CONFIG_NOSYSTEM="1")
            done = subprocess.run(["git", "-C", str(cls.repo), "-c", "user.name=bakes-test", "-c", "user.email=bakes@self.test",
                                   "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false", "-c", "advice.detachedHead=false"] + list(args),
                                  env=env, capture_output=True, text=True)
            if done.returncode != 0:
                raise AssertionError("git %s: %s%s" % (" ".join(args), done.stdout, done.stderr))
            return done.stdout.strip()

        def commit(message, files):
            for name, text in files.items():
                path = cls.repo / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(text, encoding="utf-8", newline="\n")
            git("add", "-A")
            git("commit", "-q", "-m", message)
            return git("rev-parse", "HEAD")

        def merge(branch, message):
            git("merge", "-q", "--no-ff", "-m", message, branch)
            return git("rev-parse", "HEAD")

        cls.git = staticmethod(git)
        git("init", "-q", "-b", "master")
        c = cls.commits = {}
        c["preEditor"] = commit("before the editor package", {"README.md": "first\n"})
        c["base"] = commit("base", {"editor/a.cs": "one\n", "Patches/p.cs": "patch\n", "shaders/s.shader": "shader\n", "README.md": "readme\n"})
        c["m1"] = commit("master moves", {"editor/a.cs": "two\n"})
        # feat: baked on a local merge of its first commit, then fixed in review, then merged
        git("checkout", "-q", "-b", "feat"); c["b1"] = commit("feat: first cut", {"editor/b.cs": "first cut\n"})
        git("checkout", "-q", "-b", "local1", c["m1"]); c["L1"] = merge("feat", "Local merge for the editor: feat (PR #1, not merged yet)")
        git("checkout", "-q", "feat"); c["b2"] = commit("fix: the review's finding", {"editor/b.cs": "fixed\n"})
        git("checkout", "-q", "master"); c["M1"] = merge("feat", "Merge pull request #1 from feat")
        # clean: baked on a local merge, merged as it was
        git("checkout", "-q", "-b", "clean"); c["k1"] = commit("clean: a feature", {"editor/c.cs": "clean\n"})
        git("checkout", "-q", "-b", "local2", c["M1"]); c["L2"] = merge("clean", "Local merge for the editor: clean (PR #2, not merged yet)")
        git("checkout", "-q", "master"); c["M2"] = merge("clean", "Merge pull request #2 from clean")
        # copy: the same change committed in the editor checkout by hand - ONE parent, another id, the merge's trees
        git("checkout", "-q", "-b", "local5", c["M1"]); git("cherry-pick", c["k1"]); c["X1"] = git("rev-parse", "HEAD")
        git("checkout", "-q", "master")
        # feat2: baked on a local merge; the later commit touches nothing a bake depends on
        git("checkout", "-q", "-b", "feat2"); c["f1"] = commit("feat2: a patch", {"Patches/e.cs": "patch two\n"})
        git("checkout", "-q", "-b", "local4", c["M2"]); c["L4"] = merge("feat2", "Local merge for the editor: feat2 (PR #3, not merged yet)")
        git("checkout", "-q", "feat2"); c["f2"] = commit("docs: say it", {"README.md": "readme, said\n"})
        git("checkout", "-q", "master"); c["M3"] = merge("feat2", "Merge pull request #3 from feat2")
        c["tip"] = commit("master moves again", {"editor/a.cs": "three\n"})
        # open: baked on a local merge; never merged
        git("checkout", "-q", "-b", "open"); c["o1"] = commit("open: half a feature", {"shaders/o.shader": "half\n"})
        c["o2"] = commit("open: the other half", {"shaders/o.shader": "whole\n"})
        git("checkout", "-q", "-b", "local3", c["tip"]); c["L3"] = merge("open", "Local merge for the editor: open (PR #4, not merged yet)")
        git("checkout", "-q", "master")
        git("update-ref", "refs/remotes/origin/master", c["tip"])   # the default ref, with no remote and no network
        # feat3, AFTER the tip (so `master` is one merge ahead of origin/master, which stays the tip): baked before a
        # review fix that touches Patches/ alone
        git("checkout", "-q", "-b", "feat3"); c["p1"] = commit("feat3: a patch, first cut", {"Patches/q.cs": "first cut\n"})
        git("checkout", "-q", "-b", "local6", c["tip"]); c["L6"] = merge("feat3", "Local merge for the editor: feat3 (PR #5, not merged yet)")
        git("checkout", "-q", "feat3"); c["p2"] = commit("fix: the patch", {"Patches/q.cs": "fixed\n"})
        git("checkout", "-q", "master"); c["M4"] = merge("feat3", "Merge pull request #5 from feat3")
        # late: a branch off an OLD master (m1) that adds a note outside the three folders and is merged at the very end.
        # Its commit landed, and its three folders are m1's - not the merged state's
        git("checkout", "-q", "-b", "late", c["m1"]); c["d1"] = commit("docs: late", {"NOTES-late.md": "late\n"})
        git("checkout", "-q", "master"); c["M5"] = merge("late", "Merge pull request #6 from late")
        cls.state = git("rev-parse", "HEAD") + git("status", "--porcelain")

    def pack(self, models, name="pack.json", text=None):
        path = Path(self.tmp.name) / name
        path.write_text(text if text is not None else json.dumps({"schemaVersion": 3, "models": models}, indent=1), encoding="utf-8")
        return path

    def run_tool(self, *args, launcher=None):
        # the hook's environment, deliberately bogus: the tool must read the repository it is given
        env = dict(os.environ, GIT_DIR=str(Path(self.tmp.name) / "no-such-git-dir"), GIT_WORK_TREE=str(Path(self.tmp.name)))
        command = launcher or [sys.executable, str(TOOL)]
        return subprocess.run(command + [str(a) for a in args] + ["--repo", str(self.repo)], env=env, capture_output=True, text=True,
                              encoding="utf-8", timeout=120)

    def rows(self, result):
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        return result.stdout.splitlines()

    def row(self, lines, name):
        found = [line for line in lines if (" " + name + " ") in line and not line.startswith("bakes against")]
        self.assertEqual(len(found), 1, "one row for %s in:\n%s" % (name, "\n".join(lines)))
        return found[0]

    @staticmethod
    def model(name, utc, rev=None):
        entry = {"resourceName": name, "pawnDescription": "Era_" + name, "bakedUtc": utc}
        if rev is not None:
            entry["bakedRev"] = rev
        return entry

    def test_a_local_commit_that_carries_landed_code_is_ok_and_a_fix_under_patches_alone_is_seen(self):
        c = self.commits
        self.assertNotEqual(c["X1"], c["k1"])   # another id ...
        self.assertEqual(self.git("rev-parse", c["X1"] + "^{tree}"), self.git("rev-parse", c["M2"] + "^{tree}"))   # ... the merge's tree
        self.assertEqual(len(self.git("rev-list", "--parents", "-n", "1", c["X1"]).split()), 2)                    # ... and ONE parent
        lines = self.rows(self.run_tool(self.pack([
            self.model("LocalCopy", "2026-12-16T10:00:00Z", c["X1"]),          # not on master by id; its code is master's
            self.model("PatchBeforeFix", "2026-12-16T11:00:00Z", c["L6"]),     # the review fix changed Patches/q.cs only
            self.model("OpenBranchTip", "2026-12-14T09:00:00Z", c["o2"]),      # single-parent and really not landed
        ]), "master"))
        self.assertRegex(self.row(lines, "LocalCopy"),
                         r"^OK +LocalCopy .* equal to %s Merge pull request #2 from clean in editor, Patches, shaders \(1 commit\(s\) of its own are not on master\)$" % c["M2"][:9])
        self.assertRegex(self.row(lines, "PatchBeforeFix"),
                         r"^LANDED, BAKED EARLIER +PatchBeforeFix .* 1 file\(s\) under editor, Patches, shaders differ from %s Merge pull request #5 from feat3$" % c["M4"][:9])
        self.assertTrue(self.row(lines, "OpenBranchTip").startswith("NEVER LANDED "))
        self.assertEqual(lines[-1], "bakes against master: 3 model(s) - 1 NEVER LANDED, 0 UNKNOWN REV, 1 LANDED, BAKED EARLIER, 0 NO REV, 1 OK")

    def test_the_same_code_reads_the_same_whether_its_commit_landed_or_not(self):
        c = self.commits
        # d1 is on master (merged as #6) with the three folders of m1, an old master state; X2 is the same three folders
        # on a commit that never landed. One verdict for both: OK, the old state named.
        self.git("checkout", "-q", "-b", "local7", c["m1"])
        (self.repo / "NOTES.md").write_text("local\n", encoding="utf-8")
        self.git("add", "-A"); self.git("commit", "-q", "-m", "local: a note")
        x2 = self.git("rev-parse", "HEAD")
        self.git("checkout", "-q", "master")
        lines = self.rows(self.run_tool(self.pack([
            self.model("LandedOnOldCode", "2026-12-17T10:00:00Z", c["d1"]),
            self.model("LocalOnOldCode", "2026-12-17T11:00:00Z", x2),
        ]), "master"))
        self.assertRegex(self.row(lines, "LandedOnOldCode"), r"^OK +LandedOnOldCode .* equal to %s master moves in editor, Patches, shaders \(not the merged state %s\)$" % (c["m1"][:9], c["M5"][:9]))
        self.assertRegex(self.row(lines, "LocalOnOldCode"), r"^OK +LocalOnOldCode .* equal to %s master moves in editor, Patches, shaders \(1 commit\(s\) of its own are not on master\)$" % c["m1"][:9])

    def test_each_verdict_on_its_own_model(self):
        c = self.commits
        lines = self.rows(self.run_tool(self.pack([
            self.model("OnMaster", "2026-12-10T10:00:00Z", c["M2"]),             # a commit of master's own line
            self.model("OnTip", "2026-12-10T11:00:00Z", c["tip"]),
            self.model("CleanLocalMerge", "2026-12-11T10:00:00Z", c["L2"]),      # a local merge, merged as it was
            self.model("DocsAfter", "2026-12-12T10:00:00Z", c["L4"]),            # the later commit changed README.md only
            self.model("BeforeTheFix", "2026-12-13T10:00:00Z", c["L1"]),         # baked before the review fix
            self.model("OnTheBranch", "2026-12-13T11:00:00Z", c["b1"]),          # baked on the branch commit itself
            self.model("StillOpen", "2026-12-14T10:00:00Z", c["L3"]),            # its pull request never merged
            self.model("OpenBranchTip", "2026-12-14T09:00:00Z", c["o2"]),
            self.model("Gone", "2026-12-15T10:00:00Z", "ab" * 20),               # no such commit here
            self.model("Garbled", "2026-12-15T09:00:00Z", c["tip"][:12]),        # not a 40-hex id
            self.model("Old", "2026-11-20T10:00:00Z"),                           # baked before bakedRev
            self.model("Older", ""),                                             # ... and before bakedUtc
            self.model("EmptyRev", "2026-11-25T10:00:00Z", ""),                  # the key present and empty
        ]), "master"))

        # OK: on the line itself, and a local merge whose tree is the merge's
        self.assertRegex(self.row(lines, "OnMaster"), r"^OK +OnMaster +2026-12-10T10:00:00Z +%s +on master's first-parent line$" % c["M2"][:9])
        self.assertTrue(self.row(lines, "OnTip").startswith("OK "))
        self.assertRegex(self.row(lines, "CleanLocalMerge"), r"^OK .* equal to %s Merge pull request #2 from clean in editor, Patches, shaders$" % c["M2"][:9])
        # ... and a later commit outside editor/, Patches/ and shaders/ is no difference: M is M3, README.md differs, OK
        self.assertRegex(self.row(lines, "DocsAfter"), r"^OK .* equal to %s Merge pull request #3 from feat2 in editor" % c["M3"][:9])

        # LANDED, BAKED EARLIER: M is the EARLIEST commit of master's line holding b1 - the merge of pull request #1, not
        # the tip - and ONE file under the bake paths differs from it (editor/b.cs, the fix). Against the tip it would be
        # four (b.cs, a.cs moved again, c.cs and Patches/e.cs came in).
        for name, rev in (("BeforeTheFix", c["L1"]), ("OnTheBranch", c["b1"])):
            self.assertRegex(self.row(lines, name), r"^LANDED, BAKED EARLIER +%s +\S+ +%s +1 file\(s\) under editor, Patches, shaders differ from %s Merge pull request #1 from feat$"
                             % (name, rev[:9], c["M1"][:9]))

        # NEVER LANDED: the branch's two commits, the newest first; the local merge commit itself is a merge and is not counted
        still = self.row(lines, "StillOpen")
        self.assertRegex(still, r"^NEVER LANDED +StillOpen +\S+ +%s +2 commit\(s\) not on master: %s open: the other half; %s open: half a feature$"
                         % (c["L3"][:9], c["o2"][:9], c["o1"][:9]))
        self.assertNotIn("Local merge", still)
        self.assertRegex(self.row(lines, "OpenBranchTip"), r"^NEVER LANDED .* 2 commit\(s\) not on master: ")

        # UNKNOWN REV: not in this repository, and not an id at all
        self.assertRegex(self.row(lines, "Gone"), r"^UNKNOWN REV +Gone +\S+ +ababababa +not a commit of this repository$")
        self.assertRegex(self.row(lines, "Garbled"), r"^UNKNOWN REV +Garbled +\S+ +%s +not a 40-hex commit id$" % c["tip"][:9])

        # NO REV: a count and the newest few, not a row each - an absent key, an empty one, with a bake date and without
        norev = [line for line in lines if line.startswith("NO REV")]
        self.assertEqual(len(norev), 1, lines)
        self.assertRegex(norev[0], r"^NO REV +3 model\(s\) with no bakedRev - baked before it was recorded, or a bake whose commit could not be named \(2 with a bake date\); the newest: "
                                   r"EmptyRev \(2026-11-25T10:00:00Z\), Old \(2026-11-20T10:00:00Z\), Older \(no bake date\)$")

        # RANKED WORST FIRST, and within a verdict the newest bake first
        verdicts = ("NEVER LANDED", "UNKNOWN REV", "LANDED, BAKED EARLIER", "NO REV", "OK")
        ranked = [(verdict, line[len(verdict):].split()[0]) for line in lines[:-1] for verdict in verdicts if line.startswith(verdict + " ")]
        self.assertEqual(ranked, [("NEVER LANDED", "StillOpen"), ("NEVER LANDED", "OpenBranchTip"), ("UNKNOWN REV", "Gone"), ("UNKNOWN REV", "Garbled"),
                                  ("LANDED, BAKED EARLIER", "OnTheBranch"), ("LANDED, BAKED EARLIER", "BeforeTheFix"), ("NO REV", "3"),
                                  ("OK", "DocsAfter"), ("OK", "CleanLocalMerge"), ("OK", "OnTip"), ("OK", "OnMaster")])
        self.assertEqual(lines[-1], "bakes against master: 13 model(s) - 2 NEVER LANDED, 2 UNKNOWN REV, 2 LANDED, BAKED EARLIER, 3 NO REV, 4 OK")

    def test_the_ref_decides_and_the_default_is_origin_master(self):
        c = self.commits
        pack = self.pack([self.model("StillOpen", "2026-12-14T10:00:00Z", c["L3"]), self.model("OnTip", "2026-12-10T11:00:00Z", c["tip"])])
        # held to the open branch itself, its commits HAVE landed; the local merge's tree is the branch tip's (tip is its ancestor)
        lines = self.rows(self.run_tool(pack, "open"))
        self.assertTrue(self.row(lines, "StillOpen").startswith("OK "), lines)
        # no ref given: origin/master as this clone has it (refs/remotes/origin/master, set above without a remote)
        lines = self.rows(self.run_tool(pack))
        self.assertTrue(self.row(lines, "StillOpen").startswith("NEVER LANDED "), lines)
        self.assertTrue(lines[-1].startswith("bakes against origin/master: 2 model(s) - 1 NEVER LANDED, "), lines)
        # held to an older master, the tip itself has not landed: one commit, named
        lines = self.rows(self.run_tool(pack, c["M3"]))
        self.assertRegex(self.row(lines, "OnTip"), r"^NEVER LANDED .* 1 commit\(s\) not on %s: %s master moves again$" % (c["M3"], c["tip"][:9]))

    def test_more_unlanded_commits_than_are_named_are_counted(self):
        c = self.commits
        # held to the base commit, the open branch's local merge is ahead by m1, b1, b2, k1, f1, f2, tip, o1, o2: nine non-merge
        # commits (the four merges M1..M3 and L3 are not counted); the three nearest the revision are named
        lines = self.rows(self.run_tool(self.pack([self.model("StillOpen", "2026-12-14T10:00:00Z", c["L3"])]), c["base"]))
        self.assertRegex(self.row(lines, "StillOpen"), r"^NEVER LANDED .* 9 commit\(s\) not on \S+: \S+ [^;]+; \S+ [^;]+; \S+ [^;]+ \(\+6 more\)$")

    def test_all_lists_every_model_without_a_revision(self):
        pack = self.pack([self.model("Old%d" % i, "2026-11-%02dT10:00:00Z" % (10 + i)) for i in range(8)])
        lines = self.rows(self.run_tool(pack, "master"))
        self.assertRegex(lines[0], r"^NO REV +8 model\(s\) with no bakedRev - baked before it was recorded, or a bake whose commit could not be named \(8 with a bake date\); the newest: "
                                   r"Old7 \(2026-11-17T10:00:00Z\), Old6 \(2026-11-16T10:00:00Z\), Old5 \(2026-11-15T10:00:00Z\), Old4 \(2026-11-14T10:00:00Z\), "
                                   r"Old3 \(2026-11-13T10:00:00Z\) \.\.\. \(--all lists every one\)$")
        self.assertEqual(len(lines), 2)
        lines = self.rows(self.run_tool(pack, "master", "--all"))
        self.assertEqual([line.split()[2] for line in lines[:-1]], ["Old%d" % i for i in range(7, -1, -1)])
        self.assertTrue(all(line.startswith("NO REV ") for line in lines[:-1]))

    def test_only_models_are_reported_including_models_without_stamp_keys(self):
        c = self.commits
        document = {"bakedUtc": "2026-12-01T10:00:00Z", "models": [
            {"resourceName": "Legacy", "nested": self.model("Nested", "", c["tip"])},
            self.model("PredatesEditor", "", c["preEditor"]),
            self.model("Uppercase", "", c["tip"].upper()),
        ]}
        lines = self.rows(self.run_tool(self.pack([], text=json.dumps(document)), "master", "--all"))
        self.assertTrue(self.row(lines, "Legacy").startswith("NO REV "))
        self.assertTrue(self.row(lines, "PredatesEditor").endswith("commit does not contain editor/"))
        self.assertTrue(self.row(lines, "Uppercase").startswith("OK "))
        self.assertEqual(lines[-1], "bakes against master: 3 model(s) - 0 NEVER LANDED, 1 UNKNOWN REV, 0 LANDED, BAKED EARLIER, 1 NO REV, 1 OK")

    def test_unreadable_inputs_are_an_error_and_everything_else_is_a_report(self):
        c = self.commits
        good = self.pack([self.model("StillOpen", "2026-12-14T10:00:00Z", c["L3"])])
        # a report, not a gate: models that never landed are exit 0
        self.assertEqual(self.run_tool(good, "master").returncode, 0)
        for what, result in (("no such registry", self.run_tool(Path(self.tmp.name) / "none.json", "master")),
                             ("not JSON", self.run_tool(self.pack([], name="bad.json", text="{ not json"), "master")),
                             ("no such ref", self.run_tool(good, "origin/nowhere")),
                             ("no ref argument but two", self.run_tool(good, "master", "master")),
                             ("an unknown option", self.run_tool(good, "--fetch"))):
            with self.subTest(what=what):
                self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
                self.assertEqual(result.stdout, "")
                self.assertTrue(result.stderr.startswith("FAIL — bakes-vs-master: ") or result.stderr.startswith("usage: "), result.stderr)
        outside = Path(self.tmp.name) / "not-a-repo"
        outside.mkdir(exist_ok=True)
        result = subprocess.run([sys.executable, str(TOOL), str(good), "master", "--repo", str(outside)], env=dict(CLEAN, GIT_CEILING_DIRECTORIES=self.tmp.name),
                                capture_output=True, text=True, encoding="utf-8", timeout=120)
        self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
        self.assertIn("not a git repository", result.stderr)
        for document in ({}, {"models": {}}, {"models": [None]}):
            with self.subTest(document=document):
                result = self.run_tool(self.pack([], text=json.dumps(document)), "master")
                self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
                self.assertIn("models", result.stderr)
        # a registry without a single model is a report too
        lines = self.rows(self.run_tool(self.pack([]), "master"))
        self.assertEqual(lines, ["bakes against master: 0 model(s) - 0 NEVER LANDED, 0 UNKNOWN REV, 0 LANDED, BAKED EARLIER, 0 NO REV, 0 OK"])

    def test_the_shell_entry_point_runs_the_same_report(self):
        c = self.commits
        pack = self.pack([self.model("BeforeTheFix", "2026-12-13T10:00:00Z", c["L1"])])
        direct = self.run_tool(pack, "master")
        shell = self.run_tool(pack, "master", launcher=[BASH, (ROOT / "tools/bakes-vs-master.sh").as_posix()])
        self.assertEqual(shell.returncode, 0, shell.stdout + shell.stderr)
        self.assertEqual(shell.stdout, direct.stdout)
        self.assertIn("LANDED, BAKED EARLIER", shell.stdout)

    def test_the_repository_it_read_is_as_it_was(self):
        # a report reads: no checkout, no ref moved, nothing written
        c = self.commits
        self.rows(self.run_tool(self.pack([self.model("StillOpen", "2026-12-14T10:00:00Z", c["L3"]), self.model("BeforeTheFix", "2026-12-13T10:00:00Z", c["L1"])]), "master"))
        self.assertEqual(self.git("rev-parse", "HEAD") + self.git("status", "--porcelain"), self.state)


if __name__ == "__main__":
    unittest.main()
