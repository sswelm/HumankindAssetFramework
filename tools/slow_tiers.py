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
                             [--rev-start <id>] [--runs <file>] [--repo <dir>]

<ref> is the branch the tiers are held to, default origin/master AS THIS CLONE HAS IT: nothing is fetched. --repo is
the repository whose history is read (default: the one this script is in).

THE LINE (version 1; `key=value` words separated by one space, a value never holds a space, `-` is "none"):

  run v1 tier=bake-tests utc=2026-12-28T12:15:03Z verdict=FAIL pass=836 fail=6 skip=126 minutes=267.6 set=everything
         rows=27/29 done=40/40 cancelled=0 kernels=Both rev=<40 hex> revStart=<40 hex> revEnd=<40 hex>

  tier       bake-tests | unity-drills
  verdict    PASS (no failure, at least one pass) | FAIL | NONE (nothing passed and nothing failed)
  set        everything: the rows the window's Everything button picks, no more and no fewer; partial: any other choice.
             The Unity gate always runs its whole step list, so its lines say everything.
  rows       rows ticked / rows the window has;  done  passes finished / passes planned (a row runs twice under the
             Kernels mode Both);  cancelled  1 when the run was stopped
  rev        the commit the code was at. Bake Tests: read WHEN UNITY LOADED the editor package (what was compiled),
             with revStart and revEnd read from the checkout when the run started and ended - the checkout is shared
             and has moved under a running suite before. The gate: HEAD of its checkout at the end, revStart at the
             start, and dirty=1 when the tree held uncommitted changes.

WHAT COUNTS. Only a COMPLETE run counts as "the last run": set=everything, not cancelled, every planned pass done.
Partial and cancelled runs are counted and the newest is named, nothing more. BEHIND is the number of commits on
<ref>'s own line (its first-parent line: one per merged pull request in this repository) that are not reachable from
the run's commit and that change one of COVERED below; the pull requests are named. A run whose three ids differ, or
that lacks one of them, is held to the one that is furthest behind, and the line says it names NO SINGLE COMMIT. A run with no id is "not known", never
a number. The editor checkout usually holds a LOCAL MERGE of master with an open branch: reachability handles that,
since the merge reaches everything master had at the time.

WHAT IT CANNOT SEE, said: uncommitted edits in the checkout during a run (dirty=1 says so for the gate; the editor
cannot tell); a stale <ref> (fetch first when the answer matters); whether a FAIL was a stale golden or a defect (read
the report); and runs made before this record began, which left no line.

Exit status: 0 whenever the inputs could be read or were absent (a report); 2 for a bad command line or a repository
that cannot be read. Git runs once per distinct commit named by the runs it reports (at most a handful).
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
HEX40 = re.compile(r"^[0-9a-f]{40}$")
# a hook exports these; inherited, every git below would read the PUSHING repository's index, not --repo's
CLEAN_ENV = {k: v for k, v in os.environ.items()
             if k not in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_PREFIX", "GIT_COMMON_DIR")}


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
        if not eq or not key:
            return None
        rec[key] = "" if value == "-" else value
    if rec.get("tier") not in [t for t, _ in TIERS] or rec.get("verdict") not in ("PASS", "FAIL", "NONE"):
        return None
    try:
        rec["when"] = datetime.datetime.strptime(rec.get("utc", ""), "%Y-%m-%dT%H:%M:%SZ")
        for key in ("pass", "fail", "skip"):
            rec[key] = int(rec.get(key, ""))
    except ValueError:
        return None
    return rec


def complete(rec):
    """A run that counts: the whole set, not stopped, every planned pass finished."""
    if rec.get("set") != "everything" or rec.get("cancelled", "0") != "0":
        return False
    done, slash, planned = rec.get("done", "").partition("/")
    return not slash or done == planned     # the gate writes no done=; a window line must have finished its plan


def revisions(rec):
    """The distinct commit ids a run names, and whether it names one for certain."""
    ids = [rec.get(k, "") for k in ("rev", "revStart", "revEnd") if k in rec]
    good = sorted({i for i in ids if HEX40.match(i)})
    return good, bool(ids) and len(good) == 1 and all(HEX40.match(i) for i in ids), any(not HEX40.match(i) for i in ids)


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
    dirty = ", with uncommitted edits" if rec.get("dirty") == "1" else ""
    return "%s UTC, %.1f day(s) ago, on %s%s: %s - %d passed, %d failed, %d skipped" % (
        rec["when"].strftime("%Y-%m-%d %H:%M"), days, where, dirty, rec["verdict"], rec["pass"], rec["fail"], rec["skip"])


def how_far(repo, ref, rec):
    """(text, short) for the BEHIND line of one run."""
    ids, certain, _ = revisions(rec)
    if not ids:
        return ("how far behind is NOT KNOWN: the run recorded no commit (the editor package was not read from a "
                "checkout, or the checkout moved before Unity loaded it)", "behind not known")
    worst = None
    for rev in ids:
        commits = behind(repo, ref, rev)
        if commits is None:
            return ("how far behind is NOT KNOWN: commit %s is not in this clone" % rev[:9], "behind not known")
        if worst is None or len(commits) > len(worst):
            worst = commits
    moved = "" if certain else " (held to the commit furthest behind: the run's readings of its commit differ, or one is missing)"
    if not worst:
        return ("UP TO DATE: no change merged to %s since touches the code this tier runs%s" % (ref, moved), "up to date")
    listed = names(worst)
    shown = ", ".join(listed[:12]) + (" and %d more" % (len(listed) - 12) if len(listed) > 12 else "")
    return ("BEHIND by %d change(s) merged to %s that touch the code this tier runs%s: %s" % (len(worst), ref, moved, shown),
            "%d behind (%s)" % (len(worst), ", ".join(listed[:6]) + (", ..." if len(listed) > 6 else "")))


def report(runs_file, repo, ref, now=None):
    now = now or utc_now()
    rc, tip = git(repo, "rev-parse", "--verify", "--quiet", ref + "^{commit}")
    if rc != 0:
        print("FAIL - %s is not a commit of %s" % (ref, repo))
        return 2
    print("slow tiers against %s %s (as this clone has it: nothing is fetched)" % (ref, tip.strip()[:9]))
    recs, bad = [], 0
    if os.path.isfile(runs_file):
        with open(runs_file, encoding="utf-8", errors="replace") as f:
            for line in f:
                if not line.strip():
                    continue
                rec = parse_line(line)
                if rec is None:
                    bad += 1
                else:
                    recs.append(rec)
        print("record: %s (%d run(s)%s)" % (runs_file, len(recs), ", %d line(s) not understood" % bad if bad else ""))
    else:
        print("record: %s does not exist - no slow-tier run has been recorded on this machine yet" % runs_file)
    summary = []
    for tier, title in TIERS:
        mine = sorted((r for r in recs if r["tier"] == tier), key=lambda r: r["when"])
        whole = [r for r in mine if complete(r)]
        print(title)
        short = title.split(" (")[0]
        if not whole:
            print("  NOT ON RECORD: no complete run in the record")
            summary.append("%s not on record" % short)
        else:
            last = whole[-1]
            text, brief = how_far(repo, ref, last)
            print("  last run        " + describe(last, now))
            print("                  " + text)
            clean = [r for r in whole if r["verdict"] == "PASS"]
            if last["verdict"] != "PASS":
                if clean:
                    print("  last clean run  " + describe(clean[-1], now))
                    print("                  " + how_far(repo, ref, clean[-1])[0])
                else:
                    print("  last clean run  none on record")
            summary.append("%s %s, last run %s %s" % (short, brief, last["verdict"], last["when"].strftime("%Y-%m-%d")))
        newer = [r for r in mine if not complete(r) and (not whole or r["when"] > whole[-1]["when"])]
        if newer:
            n = newer[-1]
            print("  %d newer partial or stopped run(s), not counted; the newest %s UTC: rows %s, %s" % (
                len(newer), n["when"].strftime("%Y-%m-%d %H:%M"), n.get("rows") or "?", n["verdict"]))
    print("SUMMARY slow tiers: " + "; ".join(summary))
    return 0


def record(tier, verdict, steps, seconds, rev_start, runs_file, repo):
    """Append the gate's line. Never raises on a missing project: a gate must not fail on its own bookkeeping."""
    project = os.path.dirname(os.path.dirname(os.path.abspath(runs_file)))
    if not os.path.isdir(project):
        print("slow tiers: no record written - the Unity project %s does not exist" % project)
        return 0
    rc, head = git(repo, "rev-parse", "HEAD")
    head = head.strip() if rc == 0 and HEX40.match(head.strip()) else ""
    rc, status = git(repo, "status", "--porcelain", "--untracked-files=no")
    dirty = "1" if rc == 0 and status.strip() else "0"
    line = "run v1 tier=%s utc=%s verdict=%s pass=%d fail=%d skip=%d minutes=%.1f set=everything cancelled=0 rev=%s revStart=%s revEnd=%s dirty=%s" % (
        tier, utc_now().strftime("%Y-%m-%dT%H:%M:%SZ"), verdict, steps[0], steps[1], steps[2], seconds / 60.0,
        head or "-", (rev_start if HEX40.match(rev_start or "") else "") or "-", head or "-", dirty)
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
            "--record": None, "--verdict": None, "--steps": None, "--seconds": "0", "--rev-start": ""}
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
        if len(steps) != 3:
            raise ValueError
    except ValueError:
        print("FAIL - --steps takes <pass>,<fail>,<skip> and --seconds a number")
        return 2
    return record(opts["--record"], opts["--verdict"], steps, seconds, opts["--rev-start"], runs_file, opts["--repo"])


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
