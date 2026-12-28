#!/usr/bin/env python3
"""slow_tiers.py - how far the slow tiers are behind master (2026-12-28, the tenth critical review).

WHY THIS EXISTS. Two tiers of checks are too slow for a push and run only when somebody starts them: the Bake Tests
window's "Everything" set (the whole catalog baked, every recipe generated, the Workshop and Lab goldens; four to five
hours in the Unity editor) and the Unity drills (`HAF_GATE=unity bash tools/check.sh`, about half an hour). Three
reviews in a row (2026-12-20, 12-26, 12-28) found the Bake Tests several pull requests behind master - the Unity mode,
which exists since 12-21, in the last two - and each time the number had to be dug out of file dates, the progress log
and golden headers, because a run left no record of the code it ran on: the Bake Tests report is overwritten by the
next run and named no commit. Since this file a finished run of either tier appends ONE LINE to

    <the Unity project>/Logs/haf_slow_tier_runs.txt        (the project: HAF_UNITY_PROJECT, default C:/Repo/ENCReload)

- the Bake Tests window writes it (editor/BakeTestRunRecord.cs composes it, BakeTestRunnerWindow.FinishRun appends it),
the gate's Unity mode writes it through `--record` below - and the push gate prints what this reads from it: per tier
the last run, its verdict, and HOW MANY CHANGES MERGED TO MASTER SINCE touch the code the tier runs. A report, never a
gate: a push is not the moment to start a five-hour run, it is the moment to see that one is owed.

  python tools/slow_tiers.py [--runs <file>] [--ref <ref>] [--repo <dir>] [--now <utc, as in a line>]
  python tools/slow_tiers.py --record unity-drills --verdict PASS|FAIL --steps <pass>,<fail>,<skip> --seconds <n>
                             [--rev-start <id>] [--dirty-start 0|1|-] [--incomplete 0|1] [--runs <file>] [--repo <dir>]

<ref> is the branch the tiers are held to, default origin/master AS THIS CLONE HAS IT: nothing is fetched. --repo is
the repository whose history is read (default: the one this script is in). --now is for the tests: the time "N day(s)
ago" is counted from.

THE LINE (version 1; `key=value` words separated by one space, a value never holds a space, `-` is "none"):

  run v1 tier=bake-tests utc=2026-12-28T12:15:03Z verdict=FAIL pass=836 fail=6 skip=126 minutes=267.6 set=everything
         rows=19/21 done=30/30 cancelled=0 blender=1 kernels=Both rev=<40 hex> revStart=<40 hex> revEnd=<40 hex>
  run v1 tier=unity-drills utc=... verdict=PASS pass=21 fail=0 skip=0 minutes=30.2 set=everything cancelled=0
         rev=<40 hex> revStart=<40 hex> revEnd=<40 hex> dirty=0

The first of these, whole, is Tests/slow_tier_run_line.txt: the editor's test composes it and compares
(Tests/BakeTestRunRecordTests.cs), this reader's test reads it (Tests/test_slow_tiers.py). A change of the format has to
change that file, and then the other side's test fails.

  tier       bake-tests | unity-drills
  verdict    PASS (no failure, at least one pass) | FAIL | NONE (nothing passed and nothing failed). A line that says
             PASS with pass=0 is read as NONE.
  set        everything: the rows the window's Everything button picks, no more and no fewer; partial: any other choice.
             Unity gate lines say partial if a drill was skipped or did not finish, and everything otherwise.
  rows       rows ticked / rows the window has;  done  passes finished / passes planned (a row runs twice under the
             Kernels mode Both);  cancelled  1 when the run was stopped;  blender  0 when Blender was not found, and
             every row that needs it was skipped;  kernels  the window's Kernels mode (Native | Managed | Both)
  rev        the commit the code was at. Bake Tests: read WHEN UNITY LOADED the editor package (what was compiled),
             with revStart and revEnd read from the checkout when the run started and ended - the checkout is shared
             and has moved under a running suite before. The gate: HEAD of its checkout at the end, revStart at the
             start, and dirty=1 when the tree held uncommitted changes or untracked files at either point (- if a
             status was unavailable).

A LINE IS READ ONLY WHOLE: every key of its tier present and of its kind, no key twice, no empty value. A line cut
short by a crash, or one this reader does not understand, is counted as "not understood" and is never a run. Both
writers start on a new line when the file's last one has no line end, so a cut line costs itself and not the next.

WHAT COUNTS. Only a COMPLETE run counts as "the last run": set=everything, not cancelled, something passed or
failed, and for the Bake Tests every planned pass done WITH Blender (without it most rows are skipped), for the gate
every step finished and none skipped, whatever HAF_ALLOW_SKIP said. Every other run is counted, and the newest is
named with the reason. The last run is the newest by its time; a line dated more than a
day in the future (a wrong clock) is set aside and said. A Bake Tests run under one Kernels mode counts, and its line
names the mode: only Both runs the kernels and their C# twins.

BEHIND is the number of commits on <ref>'s own line (its first-parent line: one per merged pull request in this
repository) that the run's commit does not reach and whose change AGAINST THEIR FIRST PARENT touches one of COVERED
below; the pull requests are named. (Until the review of PR #420 this was `git log --first-parent <run>..<ref> --
<paths>`, which drops the first merge after the commit a local merge holds: one short, and UP TO DATE when exactly one
pull request had merged.) The editor checkout usually holds a LOCAL MERGE of master with an open branch, so two more
rules: a merged pull request whose branch tip the run's commit already reaches is NOT counted - the run held that
branch whole - and is named as such; and the line says how many commits of its own the run held that <ref> does not
have, since "up to date" is then not "master's code". A run whose three ids differ is held to the one furthest behind
and names NO SINGLE COMMIT; a run that lacks one of them, a run with an id this clone does not have, and any run
read in a clone with shallow history are "not known", never a number - and under a run this clone does not have, the
newest run whose commits it does have is shown.

WHAT IT CANNOT SEE, said: uncommitted edits in the checkout during a run (dirty=1 says so for the gate; the editor
cannot tell); a stale <ref> (fetch first when the answer matters); whether a FAIL was a stale golden or a defect (read
the report); runs made before this record began, which left no line; a change to the tier's OWN harness outside
COVERED (a new Unity drill under tools/, the gate's step list: 3 of the 120 merges before this file) - the run before
it still reads up to date; a merge commit that itself changes code beyond the branch it merges; and whose run a line
is: every checkout's Unity-mode gate writes the one record of the project.

Exit status: 0 when a report is available (including when there is no record); 2 for a bad command line, a <ref>
that is not a commit of the repository, or a record that cannot be read. --record never fails on what it cannot
read: an id it cannot read is written `-`.
Git runs three times per distinct commit named by the runs it reports (at most a handful).
"""
import datetime
import os
import re
import subprocess
import sys

# what a slow tier's result depends on: the editor package (the Factory, the Lab, the Workshop, the ports and their
# scripts under Tools~), the plugin and its patches, the shaders, the native kernels, the shared schema
COVERED = ["editor", "Patches", "shaders", "native", "baker", "Haf.Schema", "Plugin.cs", "Prober.cs"]
TIERS = [("bake-tests", "Bake Tests (Everything)"), ("unity-drills", "Unity drills (HAF_GATE=unity)")]
FILE_NAME = "haf_slow_tier_runs.txt"
# the keys a line must hold to be read: all of them, each once (a line cut short is not a run)
KEYS = ("tier", "utc", "verdict", "pass", "fail", "skip", "set", "cancelled", "rev", "revStart", "revEnd")
TIER_KEYS = {"bake-tests": ("rows", "done", "blender", "kernels"), "unity-drills": ("dirty",)}
IDS = ("rev", "revStart", "revEnd")
HEX40 = re.compile(r"^[0-9a-f]{40}$")
# Repository-local variables (git rev-parse --local-env-vars) can redirect Git away from --repo: a hook exports some.
GIT_LOCAL_ENV = {"GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_CONFIG", "GIT_CONFIG_PARAMETERS", "GIT_CONFIG_COUNT",
                 "GIT_OBJECT_DIRECTORY", "GIT_DIR", "GIT_WORK_TREE", "GIT_IMPLICIT_WORK_TREE", "GIT_GRAFT_FILE",
                 "GIT_INDEX_FILE", "GIT_NO_REPLACE_OBJECTS", "GIT_REPLACE_REF_BASE", "GIT_PREFIX", "GIT_SHALLOW_FILE",
                 "GIT_COMMON_DIR"}
CLEAN_ENV = {key: value for key, value in os.environ.items() if key not in GIT_LOCAL_ENV}


def utc_now():
    return datetime.datetime.now(datetime.timezone.utc).replace(tzinfo=None)


def default_runs_file():
    project = os.environ.get("HAF_UNITY_PROJECT") or "C:/Repo/ENCReload"
    return project.replace("\\", "/").rstrip("/") + "/Logs/" + FILE_NAME


def git(repo, *args):
    done = subprocess.run(["git", "-C", repo] + list(args), stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                          env=CLEAN_ENV, encoding="utf-8", errors="replace")
    return done.returncode, done.stdout


def parse_line(line):
    """One record line as a dict, or None when it is not a WHOLE version-1 line."""
    words = line.strip().split(" ")
    if len(words) < 3 or words[0] != "run" or words[1] != "v1":
        return None
    rec = {}
    for word in words[2:]:
        key, eq, value = word.partition("=")
        if not eq or not key or not value or key in rec:    # an empty value is a cut line; a key twice is not one run
            return None
        rec[key] = "" if value == "-" else value
    tier = rec.get("tier")
    if tier not in TIER_KEYS or any(key not in rec for key in KEYS + TIER_KEYS[tier]):
        return None
    if rec["verdict"] not in ("PASS", "FAIL", "NONE") or rec["set"] not in ("everything", "partial") or rec["cancelled"] not in ("0", "1"):
        return None
    if any(rec[key] and not HEX40.match(rec[key]) for key in IDS):
        return None
    if tier == "bake-tests" and (not re.match(r"^[0-9]+/[0-9]+$", rec["done"]) or rec["blender"] not in ("0", "1")):
        return None
    if tier == "unity-drills" and rec["dirty"] not in ("0", "1", ""):     # "-": the status could not be read
        return None
    try:
        rec["when"] = datetime.datetime.strptime(rec["utc"], "%Y-%m-%dT%H:%M:%SZ")
        for key in ("pass", "fail", "skip"):
            rec[key] = int(rec[key])
            if rec[key] < 0:
                return None
    except ValueError:
        return None
    if rec["verdict"] == "PASS" and rec["pass"] == 0:
        rec["verdict"] = "NONE"                             # nothing passed: nothing was verified, whatever the word
    return rec


def why_not_complete(rec):
    """Why a run does not count as the tier's last run, or "" when it does."""
    nothing = "nothing passed and nothing failed" if rec["verdict"] == "NONE" or rec["pass"] + rec["fail"] == 0 else ""
    if rec["tier"] == "unity-drills":
        if rec["skip"]:
            return "%d step(s) skipped" % rec["skip"]
        if rec["set"] != "everything":
            return "a step did not start or did not finish"
        return "stopped" if rec["cancelled"] != "0" else nothing
    if rec["set"] != "everything":
        return "not the Everything set"
    if rec["cancelled"] != "0":
        return "stopped"
    done, _, planned = rec["done"].partition("/")
    if not re.fullmatch(r"[1-9][0-9]*", planned) or done != planned:
        return "its plan not finished (%s)" % rec["done"]
    if rec["blender"] != "1":
        return "run without Blender: every row that needs it was skipped"
    return nothing


def complete(rec):
    return why_not_complete(rec) == ""


def revisions(rec):
    """The distinct commit ids a run names, whether it names ONE for certain, and whether a reading is missing."""
    ids = [rec[key] for key in IDS]
    good = sorted(set(i for i in ids if i))
    return good, len(good) == 1 and all(ids), not all(ids)


def is_covered(path):
    return any(path == c or path.startswith(c + "/") for c in COVERED)


def behind(repo, ref, rev):
    """What <ref> has that the run at `rev` did not: (commits, held, own), or None when git cannot answer (an id this
    clone does not have).
      commits  the commits on <ref>'s first-parent line that `rev` does not reach and whose change against their FIRST
               PARENT touches COVERED, newest first, as (sha, subject) - less the ones in `held`
      held     of those, the merges whose merged branch tip (every parent after the first) `rev` already reaches: the
               run held that branch whole, as a local merge does before the pull request merges
      own      how many commits of its own, touching COVERED, `rev` holds that <ref> does not reach
    The diff is read per commit and filtered here. `git log <range> -- <paths>` must not be used: with a path it
    simplifies history, and drops the first merge after the commit a local merge holds."""
    rc, out = git(repo, "-c", "core.quotepath=false", "log", "--first-parent", "--diff-merges=first-parent", "--no-renames",
                  "--name-only", "--format=%x01%H%x09%P%x09%s", rev + ".." + ref)
    rc2, reached = git(repo, "rev-list", rev)
    rc3, own = git(repo, "rev-list", "--count", "--no-merges", "--full-history", ref + ".." + rev, "--", *COVERED)
    if rc != 0 or rc2 != 0 or rc3 != 0:
        return None
    reached = set(reached.split())
    commits, held = [], []
    for chunk in out.split("\x01")[1:]:
        head, _, files = chunk.partition("\n")
        sha, parents, subject = head.split("\t", 2)
        if not any(is_covered(name) for name in files.splitlines()):
            continue
        merged = parents.split()[1:]
        (held if merged and all(p in reached for p in merged) else commits).append((sha, subject))
    return commits, held, int(own.strip() or 0)


def names(commits):
    out = []
    for sha, subject in commits:
        m = re.match(r"Merge pull request #(\d+)", subject)
        out.append("#" + m.group(1) if m else sha[:9])
    return out


def describe(rec, now):
    days = (now - rec["when"]).total_seconds() / 86400.0
    ids, certain, missing = revisions(rec)
    where = ids[0][:9] if certain else ("no commit on record" if not ids else "NO SINGLE COMMIT ("
                                         + ", ".join(i[:9] for i in ids) + (", and a reading that is missing" if missing else "") + ")")
    dirty = ""
    if rec.get("dirty") == "1":
        dirty = ", with uncommitted edits"
    elif rec.get("dirty") == "":
        dirty = ", with incomplete worktree status"
    mode = ", kernels %s only" % rec["kernels"] if rec.get("kernels", "Both") != "Both" else ""
    return "%s UTC, %.1f day(s) ago, on %s%s%s: %s - %d passed, %d failed, %d skipped" % (
        rec["when"].strftime("%Y-%m-%d %H:%M"), days, where, dirty, mode, rec["verdict"], rec["pass"], rec["fail"], rec["skip"])


def how_far(repo, ref, tip, rec, shallow):
    """(text, short) for the BEHIND line of one run. `tip` is the commit <ref> named when the report began."""
    ids, certain, missing = revisions(rec)
    if not ids:
        return ("how far behind is NOT KNOWN: the run recorded no commit (the editor package was not read from a "
                "checkout, or the checkout moved before Unity loaded it)", "behind not known")
    if missing:
        return ("how far behind is NOT KNOWN: a commit reading is missing", "behind not known")
    if shallow:
        return ("how far behind is NOT KNOWN: this clone has shallow history", "behind not known")
    worst = None
    for rev in ids:
        found = behind(repo, tip, rev)
        if found is None:
            return ("how far behind is NOT KNOWN: commit %s is not in this clone" % rev[:9], "behind not known")
        if worst is None or len(found[0]) > len(worst[0]):
            worst = found
    commits, held, own = worst
    notes = ""
    if held:
        notes += "; not counted, the run already held the merged branch: " + ", ".join(names(held)[:12])
    if own:
        notes += "; the run also held %d commit(s) of its own that %s does not have" % (own, ref)
    moved = "" if certain else " (held to the commit furthest behind: the run's readings of its commit differ)"
    if not commits:
        return ("UP TO DATE: no change merged to %s since touches the code this tier runs%s%s" % (ref, moved, notes), "up to date")
    listed = names(commits)
    shown = ", ".join(listed[:12]) + (" and %d more" % (len(listed) - 12) if len(listed) > 12 else "")
    return ("BEHIND by %d change(s) merged to %s that touch the code this tier runs%s: %s%s" % (len(commits), ref, moved, shown, notes),
            "%d behind (%s)" % (len(commits), ", ".join(listed[:6]) + (", ..." if len(listed) > 6 else "")))


def report(runs_file, repo, ref, now=None):
    now = now or utc_now()
    rc, tip = git(repo, "rev-parse", "--verify", "--quiet", "--end-of-options", ref + "^{commit}")
    if rc != 0:
        print("slow tiers: no report - %s is not a commit of %s (fetch, or name another with --ref)" % (ref, repo))
        return 2
    tip = tip.strip()
    print("slow tiers against %s %s (as this clone has it: nothing is fetched)" % (ref, tip[:9]))
    _, shallow = git(repo, "rev-parse", "--is-shallow-repository")
    shallow = shallow.strip() == "true"
    recs, bad, ahead = [], 0, 0
    try:
        with open(runs_file, encoding="utf-8-sig", errors="replace") as f:
            for line in f:
                if not line.strip():
                    continue
                rec = parse_line(line) if line.endswith("\n") else None      # no line end: a writer was cut off
                if rec is None:
                    bad += 1
                elif rec["when"] > now + datetime.timedelta(days=1):
                    ahead += 1
                else:
                    recs.append(rec)
        print("record: %s (%d run(s)%s%s)" % (runs_file, len(recs), ", %d line(s) not understood" % bad if bad else "",
                                             ", %d dated in the future and set aside" % ahead if ahead else ""))
    except FileNotFoundError:
        print("record: %s does not exist - no slow-tier run has been recorded on this machine yet" % runs_file)
    except OSError as ex:
        print("slow tiers: could not read the record - %s" % ex)
        print("SUMMARY slow tiers: record unavailable")
        return 2
    summary = []
    for tier, title in TIERS:
        mine = sorted((r for r in recs if r["tier"] == tier), key=lambda r: r["when"])   # stable: the file's order within a second
        whole = [i for i, rec in enumerate(mine) if complete(rec)]
        print(title)
        short = title.split(" (")[0]
        if not whole:
            print("  NOT ON RECORD: no complete run in the record")
            summary.append("%s not on record" % short)
        else:
            last = mine[whole[-1]]
            text, brief = how_far(repo, ref, tip, last, shallow)
            print("  last run        " + describe(last, now))
            print("                  " + text)
            if "is not in this clone" in text:              # another clone's run: show the newest one this clone can place
                for i in reversed(whole[:-1]):
                    known = how_far(repo, ref, tip, mine[i], shallow)[0]
                    if "NOT KNOWN" not in known:
                        print("  last run this clone can place  " + describe(mine[i], now))
                        print("                  " + known)
                        break
            clean = [mine[i] for i in whole if mine[i]["verdict"] == "PASS"]
            if last["verdict"] != "PASS":
                if clean:
                    print("  last clean run  " + describe(clean[-1], now))
                    print("                  " + how_far(repo, ref, tip, clean[-1], shallow)[0])
                else:
                    print("  last clean run  none on record")
            summary.append("%s %s, last run %s %s" % (short, brief, last["verdict"], last["when"].strftime("%Y-%m-%d")))
        newer = mine[whole[-1] + 1:] if whole else mine
        if newer:
            n = newer[-1]
            print("  %d newer partial, incomplete or stopped run(s), not counted; the newest %s UTC: %s, %s (%s)" % (
                len(newer), n["when"].strftime("%Y-%m-%d %H:%M"), why_not_complete(n), n["verdict"],
                "rows " + n["rows"] if "rows" in n else "%d passed, %d skipped" % (n["pass"], n["skip"])))
    print("SUMMARY slow tiers: " + "; ".join(summary))
    return 0


def ends_mid_line(path):
    """True when the file's last byte is not a line end: a writer was cut off, and the next line must not join it."""
    try:
        with open(path, "rb") as f:
            f.seek(0, os.SEEK_END)
            if f.tell() == 0:
                return False
            f.seek(-1, os.SEEK_END)
            return f.read(1) != b"\n"
    except OSError:
        return False


def record(tier, verdict, steps, seconds, rev_start, dirty_start, incomplete, runs_file, repo):
    """Append the gate's line. Never raises on a missing project: a gate must not fail on its own bookkeeping."""
    runs_file = os.path.abspath(runs_file)
    project = os.path.dirname(os.path.dirname(runs_file))
    if not os.path.isdir(project):
        print("slow tiers: no record written - the Unity project %s does not exist" % project)
        return 0
    rc, head = git(repo, "rev-parse", "HEAD")
    head = head.strip() if rc == 0 and HEX40.match(head.strip()) else ""
    rc, status = git(repo, "status", "--porcelain")           # untracked files too: Unity compiles a new script it finds
    dirty = "-"
    if dirty_start == "1" or (rc == 0 and status.strip()):
        dirty = "1"
    elif rc == 0 and dirty_start == "0":
        dirty = "0"
    run_set = "partial" if incomplete or steps[2] or not any(steps) else "everything"
    if verdict == "PASS" and steps[0] == 0:
        verdict = "NONE"                                    # a gate whose every step was skipped verified nothing
    line = "run v1 tier=%s utc=%s verdict=%s pass=%d fail=%d skip=%d minutes=%.1f set=%s cancelled=0 rev=%s revStart=%s revEnd=%s dirty=%s" % (
        tier, utc_now().strftime("%Y-%m-%dT%H:%M:%SZ"), verdict, steps[0], steps[1], steps[2], seconds / 60.0,
        run_set, head or "-", rev_start if HEX40.fullmatch(rev_start) else "-", head or "-", dirty)
    try:
        os.makedirs(os.path.dirname(runs_file), exist_ok=True)
        lead = "\n" if ends_mid_line(runs_file) else ""
        with open(runs_file, "a", encoding="utf-8", newline="\n") as f:
            f.write(lead + line + "\n")
    except OSError as ex:
        print("slow tiers: no record written - %s" % ex)
        return 0
    print("slow tiers: recorded in %s: %s" % (runs_file, line))
    return 0


def main(argv):
    opts = {"--runs": None, "--ref": "origin/master", "--repo": os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
            "--record": None, "--verdict": None, "--steps": None, "--seconds": "0", "--rev-start": "",
            "--dirty-start": "-", "--incomplete": "0", "--now": None}
    i = 0
    while i < len(argv):
        if argv[i] in opts and i + 1 < len(argv):
            opts[argv[i]] = argv[i + 1]
            i += 2
        else:
            print("FAIL - unknown or incomplete argument: %s (see the header of %s)" % (argv[i], __file__))
            return 2
    runs_file = opts["--runs"] or default_runs_file()
    if opts["--record"] is None:
        now = None
        if opts["--now"] is not None:
            try:
                now = datetime.datetime.strptime(opts["--now"], "%Y-%m-%dT%H:%M:%SZ")
            except ValueError:
                print("FAIL - --now takes a time as a line holds it, 2026-12-28T12:15:03Z")
                return 2
        return report(runs_file, opts["--repo"], opts["--ref"], now)
    if opts["--record"] != "unity-drills" or opts["--verdict"] not in ("PASS", "FAIL", "NONE"):
        print("FAIL - --record takes unity-drills, with --verdict PASS|FAIL|NONE")
        return 2
    try:
        steps = [int(x) for x in (opts["--steps"] or "").split(",")]
        seconds = float(opts["--seconds"])
        if len(steps) != 3 or min(steps) < 0 or not 0 <= seconds < float("inf"):
            raise ValueError
    except ValueError:
        print("FAIL - --steps takes three nonnegative counts and --seconds a finite nonnegative number")
        return 2
    if opts["--dirty-start"] not in ("0", "1", "-") or opts["--incomplete"] not in ("0", "1"):
        print("FAIL - --dirty-start takes 0|1|- and --incomplete takes 0|1")
        return 2
    return record(opts["--record"], opts["--verdict"], steps, seconds, opts["--rev-start"], opts["--dirty-start"],
                  opts["--incomplete"] == "1", runs_file, opts["--repo"])


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
