#!/usr/bin/env python3
"""slow_tiers.py - how far the slow tiers are behind master (2026-12-28, the tenth critical review).

WHY THIS EXISTS. Two tiers of checks are too slow for a push and run only when somebody starts them: the Bake Tests
window's "Everything" set (the whole catalog baked, every recipe generated, the Workshop and Lab goldens; four to five
hours in the Unity editor) and the Unity drills (`HAF_GATE=unity bash tools/check.sh`, about half an hour). Four
reviews in a row found them several pull requests behind master, and each time the number had to be dug out of file
dates, the progress log and golden headers, because a run left no record of the code it ran on: the Bake Tests report
is overwritten by the next run and named no commit. Since this file a finished run of either tier appends ONE LINE to

    <the Unity project>/Logs/haf_slow_tier_runs.txt        (the project: HAF_UNITY_PROJECT, default C:/Repo/ENCReload)

- the Bake Tests window writes it (editor/BakeTestRunRecord.cs composes it, BakeTestRunnerWindow.FinishRun appends it),
the gate's Unity mode writes it through `--record` below - and the push gate prints what this reads from it: per tier
the last run, its verdict, and HOW MANY CHANGES MERGED TO MASTER SINCE touch the code the tier runs. A report, never a
gate: a push is not the moment to start a five-hour run, it is the moment to see that one is owed.

  python tools/slow_tiers.py [--runs <file>] [--ref <ref>] [--repo <dir>]
  python tools/slow_tiers.py --record unity-drills --verdict PASS|FAIL --steps <pass>,<fail>,<skip> --seconds <n>
                             [--rev-start <id>] [--dirty-start 0|1|-] [--incomplete 0|1] [--runs <file>] [--repo <dir>]

<ref> is the branch the tiers are held to, default origin/master AS THIS CLONE HAS IT: nothing is fetched. --repo is
the repository whose history is read (default: the one this script is in).

THE LINE (version 1; `key=value` words separated by one space, a value never holds a space, `-` is "none"):

  run v1 tier=bake-tests utc=2026-12-28T12:15:03Z verdict=FAIL pass=836 fail=6 skip=126 minutes=267.6 set=everything
         rows=27/29 done=40/40 cancelled=0 kernels=Both rev=<40 hex> revStart=<40 hex> revEnd=<40 hex>

  tier       bake-tests | unity-drills
  verdict    PASS (no failure, at least one pass) | FAIL | NONE (nothing passed and nothing failed)
  set        everything: the rows the window's Everything button picks, no more and no fewer; partial: any other choice.
             Unity gate lines say partial if a drill was skipped or did not finish, and everything otherwise.
  rows       rows ticked / rows the window has;  done  passes finished / passes planned (a row runs twice under the
             Kernels mode Both);  cancelled  1 when the run was stopped
  rev        the commit the code was at. Bake Tests: read WHEN UNITY LOADED the editor package (what was compiled),
             with revStart and revEnd read from the checkout when the run started and ended - the checkout is shared
             and has moved under a running suite before. The gate: HEAD of its checkout at the end, revStart at the
             start, and dirty=1 when the tree held uncommitted changes at either point (- if a status was unavailable).

WHAT COUNTS. A complete run uses the Everything set, finishes all planned passes, and verifies something or fails.
For Unity drills, every step must also finish without a skip, regardless of HAF_ALLOW_SKIP.
The report counts newer partial, incomplete and cancelled runs. BEHIND is the number of commits on
<ref>'s own line (its first-parent line: one per merged pull request in this repository) that are not reachable from
the run's commit and that change one of COVERED below; the pull requests are named. A run whose three ids differ
is held to the one that is furthest behind, and the line says it names NO SINGLE COMMIT. If any reading is missing
or unavailable in this clone, the distance is "not known". The editor checkout usually holds a LOCAL MERGE of
master with an open branch. The merge reaches everything master had at the time.

WHAT IT CANNOT SEE, said: uncommitted edits between readings (the editor cannot tell at either endpoint);
a stale <ref> (fetch first when the answer matters); whether a FAIL was a stale golden or a defect (read
the report); and runs made before this record began, which left no line.

Exit status: 0 when a report is available (including when there is no record); 2 for a bad command line or an
unreadable repository or record.
"""
import datetime
import math
import os
import re
import subprocess
import sys

# what a slow tier's result depends on: the editor package (the Factory, the Lab, the Workshop, the ports and their
# scripts under Tools~), the plugin and its patches, the shaders, the native kernels, the shared schema
COVERED = ["editor", "Patches", "shaders", "native", "baker", "Haf.Schema", "Plugin.cs", "Prober.cs"]
TIERS = [("bake-tests", "Bake Tests (Everything)"), ("unity-drills", "Unity drills (HAF_GATE=unity)")]
FILE_NAME = "haf_slow_tier_runs.txt"
HEX40 = re.compile(r"^[0-9a-f]{40}$")
# Repository-local variables (git rev-parse --local-env-vars) can redirect Git away from --repo.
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
    """One record line as a dict, or None when it is not a version-1 line."""
    words = line.strip().split(" ")
    if len(words) < 3 or words[0] != "run" or words[1] != "v1":
        return None
    rec = {}
    for word in words[2:]:
        key, eq, value = word.partition("=")
        if not eq or not key or key in rec:
            return None
        rec[key] = "" if value == "-" else value
    if rec.get("tier") not in [t for t, _ in TIERS] or rec.get("verdict") not in ("PASS", "FAIL", "NONE"):
        return None
    try:
        rec["when"] = datetime.datetime.strptime(rec.get("utc", ""), "%Y-%m-%dT%H:%M:%SZ")
        for key in ("pass", "fail", "skip"):
            rec[key] = int(rec.get(key, ""))
            if rec[key] < 0:
                return None
    except ValueError:
        return None
    return rec


def complete(rec):
    """A run that counts: the whole set, not stopped, every planned pass finished."""
    if rec.get("set") != "everything" or rec.get("cancelled") != "0" or rec["verdict"] == "NONE":
        return False
    if rec["pass"] + rec["fail"] == 0:
        return False
    if rec["tier"] == "unity-drills":
        return rec["skip"] == 0
    done, _, planned = rec.get("done", "").partition("/")
    return bool(re.fullmatch(r"[1-9][0-9]*", planned)) and done == planned


def revisions(rec):
    """The distinct commit ids a run names, and whether it names one for certain."""
    ids = [rec.get(k, "") for k in ("rev", "revStart", "revEnd")]
    good = sorted({i for i in ids if HEX40.fullmatch(i)})
    missing = any(not HEX40.fullmatch(i) for i in ids)
    return good, len(good) == 1 and not missing, missing


def behind(repo, ref, rev):
    """The commits on <ref>'s own line not reachable from `rev` that change COVERED, newest first: a list of
    (sha, subject), or None when git cannot answer (an id this clone does not have)."""
    rc, out = git(repo, "log", "--first-parent", "--format=%H%x09%s", rev + ".." + ref, "--", *COVERED)
    if rc != 0:
        return None
    return [tuple(line.split("\t", 1)) for line in out.splitlines() if "\t" in line]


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
    return "%s UTC, %.1f day(s) ago, on %s%s: %s - %d passed, %d failed, %d skipped" % (
        rec["when"].strftime("%Y-%m-%d %H:%M"), days, where, dirty, rec["verdict"], rec["pass"], rec["fail"], rec["skip"])


def how_far(repo, ref, tip, rec, shallow):
    """(text, short) for the BEHIND line of one run."""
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
        commits = behind(repo, tip, rev)
        if commits is None:
            return ("how far behind is NOT KNOWN: commit %s is not in this clone" % rev[:9], "behind not known")
        if worst is None or len(commits) > len(worst):
            worst = commits
    moved = "" if certain else " (held to the commit furthest behind: the run's readings of its commit differ)"
    if not worst:
        return ("UP TO DATE: no change merged to %s since touches the code this tier runs%s" % (ref, moved), "up to date")
    listed = names(worst)
    shown = ", ".join(listed[:12]) + (" and %d more" % (len(listed) - 12) if len(listed) > 12 else "")
    return ("BEHIND by %d change(s) merged to %s that touch the code this tier runs%s: %s" % (len(worst), ref, moved, shown),
            "%d behind (%s)" % (len(worst), ", ".join(listed[:6]) + (", ..." if len(listed) > 6 else "")))


def report(runs_file, repo, ref, now=None):
    now = now or utc_now()
    rc, tip = git(repo, "rev-parse", "--verify", "--quiet", "--end-of-options", ref + "^{commit}")
    if rc != 0:
        print("FAIL - %s is not a commit of %s" % (ref, repo))
        return 2
    tip = tip.strip()
    print("slow tiers against %s %s (as this clone has it: nothing is fetched)" % (ref, tip[:9]))
    _, shallow = git(repo, "rev-parse", "--is-shallow-repository")
    shallow = shallow.strip() == "true"
    recs, bad = [], 0
    try:
        with open(runs_file, encoding="utf-8", errors="replace") as f:
            for line in f:
                if not line.strip():
                    continue
                rec = parse_line(line) if line.endswith("\n") else None
                if rec is None:
                    bad += 1
                else:
                    recs.append(rec)
        print("record: %s (%d run(s)%s)" % (runs_file, len(recs), ", %d line(s) not understood" % bad if bad else ""))
    except FileNotFoundError:
        print("record: %s does not exist - no slow-tier run has been recorded on this machine yet" % runs_file)
    except OSError as ex:
        print("slow tiers: could not read the record - %s" % ex)
        print("SUMMARY slow tiers: record unavailable")
        return 2
    summary = []
    for tier, title in TIERS:
        mine = sorted((r for r in recs if r["tier"] == tier), key=lambda r: r["when"])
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
            detail = "rows %s" % (n.get("rows") or "?") if tier == "bake-tests" else "%d step(s) skipped" % n["skip"]
            print("  %d newer partial, incomplete or stopped run(s), not counted; the newest %s UTC: %s, %s" % (
                len(newer), n["when"].strftime("%Y-%m-%d %H:%M"), detail, n["verdict"]))
    print("SUMMARY slow tiers: " + "; ".join(summary))
    return 0


def record(tier, verdict, steps, seconds, rev_start, dirty_start, incomplete, runs_file, repo):
    """Append the gate's line. Never raises on a missing project: a gate must not fail on its own bookkeeping."""
    runs_file = os.path.abspath(runs_file)
    project = os.path.dirname(os.path.dirname(runs_file))
    if not os.path.isdir(project):
        print("slow tiers: no record written - the Unity project %s does not exist" % project)
        return 0
    rc, head = git(repo, "rev-parse", "HEAD")
    head = head.strip() if rc == 0 and HEX40.match(head.strip()) else ""
    rc, status = git(repo, "status", "--porcelain")
    dirty = "-"
    if dirty_start == "1" or (rc == 0 and status.strip()):
        dirty = "1"
    elif rc == 0 and dirty_start == "0":
        dirty = "0"
    run_set = "partial" if incomplete or steps[2] or not any(steps) else "everything"
    line = "run v1 tier=%s utc=%s verdict=%s pass=%d fail=%d skip=%d minutes=%.1f set=%s cancelled=0 rev=%s revStart=%s revEnd=%s dirty=%s" % (
        tier, utc_now().strftime("%Y-%m-%dT%H:%M:%SZ"), verdict, steps[0], steps[1], steps[2], seconds / 60.0,
        run_set, head or "-", rev_start if HEX40.fullmatch(rev_start) else "-", head or "-", dirty)
    try:
        os.makedirs(os.path.dirname(runs_file), exist_ok=True)
        with open(runs_file, "a", encoding="utf-8", newline="\n") as f:
            f.write(line + "\n")
    except OSError as ex:
        print("slow tiers: no record written - %s" % ex)
        return 0
    print("slow tiers: recorded in %s: %s" % (runs_file, line))
    return 0


def main(argv):
    opts = {"--runs": None, "--ref": "origin/master", "--repo": os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
            "--record": None, "--verdict": None, "--steps": None, "--seconds": "0", "--rev-start": "",
            "--dirty-start": "-", "--incomplete": "0"}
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
        return report(runs_file, opts["--repo"], opts["--ref"])
    if opts["--record"] != "unity-drills" or opts["--verdict"] not in ("PASS", "FAIL", "NONE"):
        print("FAIL - --record takes unity-drills, with --verdict PASS|FAIL|NONE")
        return 2
    try:
        steps = [int(x) for x in (opts["--steps"] or "").split(",")]
        seconds = float(opts["--seconds"])
        if len(steps) != 3 or min(steps) < 0 or not math.isfinite(seconds) or seconds < 0:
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
