#!/usr/bin/env python3
"""bakes_vs_master.py - which baked models were made on code that never reached master (2026-12-26, review 9).

WHY THIS EXISTS. The Unity editor compiles the package from the main checkout, and that checkout often holds a LOCAL MERGE
of a branch whose pull request is still open ("Local merge for the editor: ..."). A model baked in such a window was
baked by code no review had passed, and after the merge nothing could find it again: the ninth critical review counted
seven such models in the live registry by hand, from dates. Since that review a bake writes `bakedRev` beside `bakedUtc`
in the pack registry - the full 40-hex commit id of the checkout the editor compiled from; absent or empty when unknown.
This reads a pack.json and this repository's history and says, per model, where that commit stands against master.

  python tools/bakes_vs_master.py <pack.json> [<ref>] [--repo <dir>] [--all]
  bash tools/bakes-vs-master.sh <pack.json> [<ref>]            (the same)

<ref> is the branch the bakes are held to, default origin/master AS THIS CLONE HAS IT: nothing is fetched (no network),
so fetch first when the answer matters. --repo is the repository to read (default: the one this script is in). --all
prints a row for every NO REV model instead of a count and the newest few.

THE VERDICTS, worst first; one row per model, within a verdict the newest bake first:

  NEVER LANDED            a non-merge commit reachable from the bake's revision is not reachable from <ref>
                          (git rev-list <rev> --not <ref> --no-merges is not empty), AND the code a bake depends on
                          (BAKE_PATHS) is that of no commit on <ref>'s own line: up to three of the commits' subjects
                          are named. The editor checkout's own "Local merge for the editor" commits are MERGES and do
                          not count: what counts is the branch's commits they brought in. Its single-parent local
                          commits whose code landed under another id do not make a bake NEVER LANDED either (see OK).
  UNKNOWN REV             the id cannot identify a bake in this repository (a malformed id, a missing commit, or a
                          commit without the editor package).
  LANDED, BAKED EARLIER   every commit landed, but the bake predates the merged state: M is the EARLIEST commit on
                          <ref>'s first-parent line that contains all of the revision's non-merge commits, the trees
                          of the paths a bake depends on (BAKE_PATHS) differ between the revision and M, and they are
                          those of no other commit on that line either. Named: M and the number of files that differ.
                          This is "baked on a branch before its review fixes" - and also a bake on a local merge under
                          which master then moved; either way no state of master baked this model.
  NO REV                  the entry has no bakedRev: every bake before this field existed. A count, and the newest few.
  OK                      the trees are equal at M - or, whatever landed by id, equal to those of SOME commit on
                          <ref>'s first-parent line (the newest such is named): the code that baked this model is code
                          master holds or held. The second half is what makes a bake from the editor checkout readable
                          at all: that checkout carries single-parent local commits whose changes were merged under
                          other ids (the review of this tool, 2026-12-26). `editor/` must exist at both commits.

WHAT IT CANNOT SEE, said: uncommitted edits in the checkout at bake time (the id says nothing of them); a stale <ref>
(see above); the modding project's own copies of the Blender scripts (`<project>/Tools/*.py` shadow the package's
`Tools~`: an OK says nothing of them); and WHICH state of master an OK means when the twin is an old one (it is named).
A pull request merged by SQUASH or after a REBASE leaves its original commits unreachable from master: its bakes read
OK when the squashed code equals a commit of master's line, NEVER LANDED otherwise (this repository merges with merge
commits). In the main checkout a bake on a local merge of an OPEN pull request reads NEVER LANDED even after the merge,
where LANDED, BAKED EARLIER would be the finer word, because that checkout's own local commits never land by id.

Exit status: 0 whenever the inputs could be read - it is a report, not a gate; 2 for unreadable inputs (no such file,
not JSON, not a git repository, no such ref). Git is called a fixed number of times whatever the registry's size (one
log for the whole history, at most three batched object checks, and one diff per distinct revision whose trees differ): process
starts are slow on this machine.
"""
import json
import os
import re
import subprocess
import sys

# the paths a bake's result depends on: the editor package (the Factory, the Lab, the ports), the plugin's patches (the
# registry's shape) and the shaders
BAKE_PATHS = ["editor", "Patches", "shaders"]
NEWEST_NO_REV = 5       # how many NO REV models are named when --all is not given
SUBJECTS_NAMED = 3      # how many unlanded commits a NEVER LANDED row names
ORDER = ["NEVER LANDED", "UNKNOWN REV", "LANDED, BAKED EARLIER", "NO REV", "OK"]
HEX40 = re.compile(r"^[0-9a-f]{40}$")


class Unreadable(Exception):
    pass


def git(repo, args, stdin=None):
    # the repository named, whatever a hook exported (GIT_DIR inherited would answer for another one)
    env = {key: value for key, value in os.environ.items() if key not in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_PREFIX", "GIT_COMMON_DIR")}
    try:
        done = subprocess.run(["git", "-C", repo, "-c", "core.quotepath=off", "-c", "log.showSignature=false"] + args, input=stdin,
                              capture_output=True, text=True, encoding="utf-8", errors="replace", env=env)
    except OSError as error:
        raise Unreadable("git cannot be started: %s" % error)
    return done.returncode, done.stdout, done.stderr


def entries_of(document):
    """Every model in the pack's models array, including entries without bake metadata."""
    models = document.get("models") if isinstance(document, dict) else None
    if not isinstance(models, list):
        raise Unreadable("the registry must contain a models array")
    found = []
    for index, model in enumerate(models):
        if not isinstance(model, dict):
            raise Unreadable("models[%d] must be an object" % index)
        name = next((str(model[key]) for key in ("resourceName", "name", "pawnDescription") if model.get(key)), "models[%d]" % index)
        found.append({"name": name, "utc": str(model.get("bakedUtc") or ""),
                      "rev": str(model.get("bakedRev") or "").strip().lower()})
    return found


def history(repo, tips):
    """One `git log` for everything reachable from the tips: parents and subject per commit."""
    # the tips on stdin: several hundred revisions on a command line are refused by Windows ([WinError 206])
    code, out, err = git(repo, ["log", "--format=%H%x09%P%x09%s", "--stdin"], stdin="".join(tip + "\n" for tip in tips))
    if code != 0:
        raise Unreadable("git log failed: %s" % err.strip())
    parents, subject = {}, {}
    for line in out.split("\n"):
        if not line:
            continue
        sha, _, rest = line.partition("\t")
        ps, _, text = rest.partition("\t")
        parents[sha] = ps.split()
        subject[sha] = text
    return parents, subject


def ancestors(parents, tip):
    seen, stack = set(), [tip]
    while stack:
        commit = stack.pop()
        if commit in seen:
            continue
        seen.add(commit)
        stack.extend(parents.get(commit, ()))
    return seen


def first_parent_line(parents, tip):
    line, commit = [], tip
    while commit is not None:
        line.append(commit)
        ps = parents.get(commit, [])
        commit = ps[0] if ps else None
    return line   # newest first


def landing_index(parents, line):
    """For every commit reachable from the ref: the place, counted from the OLDEST commit of the ref's first-parent
    line, of the earliest commit on that line that contains it."""
    landed = {}
    for place, commit in enumerate(reversed(line)):
        stack = [commit]
        while stack:
            node = stack.pop()
            if node in landed:
                continue
            landed[node] = place
            stack.extend(parents.get(node, ()))
    return landed


def batch_check(repo, names):
    """`git cat-file --batch-check` for many names in one process: name -> object id, or None when it does not exist."""
    if not names:
        return {}
    code, out, err = git(repo, ["cat-file", "--batch-check"], stdin="".join(name + "\n" for name in names))
    if code != 0:
        raise Unreadable("git cat-file failed: %s" % err.strip())
    lines = out.split("\n")
    result = {}
    for name, line in zip(names, lines):
        fields = line.split()
        result[name] = fields[0] if len(fields) >= 2 and fields[1] in ("commit", "tree", "blob", "tag") else None
    return result


def short(sha):
    return sha[:9]


def judge(repo, ref, entries):
    """-> rows: (verdict, name, utc, rev, detail)."""
    code, out, err = git(repo, ["rev-parse", "--verify", "--quiet", "--end-of-options", ref + "^{commit}"])
    if code != 0 or not out.strip():
        raise Unreadable("no such ref in %s: %s (nothing is fetched: `git fetch` first, or name another ref)" % (repo, ref))
    ref_sha = out.strip()

    revs = sorted({entry["rev"] for entry in entries if entry["rev"]})
    wellformed = [rev for rev in revs if HEX40.match(rev)]
    exists = batch_check(repo, [rev + suffix for rev in wellformed for suffix in ("^{commit}", ":editor")])
    commits = {rev for rev in wellformed if exists[rev + "^{commit}"] == rev}
    known = sorted(rev for rev in commits if exists[rev + ":editor"] is not None)

    parents, subject = history(repo, [ref_sha] + known)
    on_ref = ancestors(parents, ref_sha)
    line = first_parent_line(parents, ref_sha)
    oldest_first = line[::-1]
    landed = landing_index(parents, line)

    verdict_of = {}
    pairs = []   # (rev, M) whose trees are to be compared
    unlanded = {}   # rev -> its non-merge commits that are not on the ref
    for rev in known:
        own = [commit for commit in ancestors(parents, rev) if len(parents.get(commit, ())) <= 1]   # the non-merge commits
        missing = [commit for commit in own if commit not in on_ref]
        if missing:
            # the newest first, as `git rev-list` would list them: by how far they are from the revision
            depth, frontier, seen = {}, [rev], {rev}
            step = 0
            while frontier:
                nxt = []
                for commit in frontier:
                    depth[commit] = step
                    for parent in parents.get(commit, ()):
                        if parent not in seen:
                            seen.add(parent)
                            nxt.append(parent)
                frontier, step = nxt, step + 1
            missing.sort(key=lambda commit: (depth[commit], commit))
            unlanded[rev] = missing
            continue
        place = max(landed[commit] for commit in own)
        merged = oldest_first[place]
        pairs.append((rev, merged))

    # A revision with commits that are not on the ref has still LANDED when the code a bake depends on is, tree for
    # tree, the code of a commit on the ref's own line. The editor checkout carries such commits: a fix made there and
    # merged later under another id, a local commit of a pull request that was rebased (the review of this tool,
    # 2026-12-26: the main checkout's six single-parent local commits made every bake from it NEVER LANDED, although
    # its editor/, Patches/ and shaders/ were master's bit for bit). One more batch for all of them.
    # ONE answer for a landed and an unlanded revision alike: the three trees of every revision that needs it are read
    # in one batch, and those of the ref's line in one more, only when some revision is not simply at its merged state.
    names = []
    for rev, merged in pairs:
        if rev != merged:
            names += ["%s:%s" % (commit, path) for commit in (rev, merged) for path in BAKE_PATHS]
    names += ["%s:%s" % (rev, path) for rev in unlanded for path in BAKE_PATHS]
    trees = batch_check(repo, sorted(set(names)))

    def at_merged(rev, merged):
        return rev == merged or all(trees["%s:%s" % (rev, path)] == trees["%s:%s" % (merged, path)] for path in BAKE_PATHS)

    twin_of = {}   # the three trees -> the newest commit of the ref's line that has them
    if unlanded or any(not at_merged(rev, merged) for rev, merged in pairs):
        line_trees = batch_check(repo, ["%s:%s" % (commit, path) for commit in line for path in BAKE_PATHS])
        for commit in oldest_first:   # the newest commit of the line with these trees wins
            key = tuple(line_trees["%s:%s" % (commit, path)] for path in BAKE_PATHS)
            if key[0] is not None:   # no editor/ at that commit: nothing a bake could have run (and None == None is no match)
                twin_of[key] = commit

    def twin(rev):
        return twin_of.get(tuple(trees["%s:%s" % (rev, path)] for path in BAKE_PATHS))

    for rev, missing in unlanded.items():
        twin_commit = twin(rev)
        if twin_commit is not None:
            verdict_of[rev] = ("OK", "equal to %s %s in %s (%d commit(s) of its own are not on %s)"
                               % (short(twin_commit), subject.get(twin_commit, ""), ", ".join(BAKE_PATHS), len(missing), ref))
            continue
        named = "; ".join("%s %s" % (short(commit), subject.get(commit, "")) for commit in missing[:SUBJECTS_NAMED])
        more = "" if len(missing) <= SUBJECTS_NAMED else " (+%d more)" % (len(missing) - SUBJECTS_NAMED)
        verdict_of[rev] = ("NEVER LANDED", "%d commit(s) not on %s: %s%s" % (len(missing), ref, named, more))

    for rev, merged in pairs:
        if at_merged(rev, merged):
            where = "on %s's first-parent line" % ref if rev == merged else "equal to %s %s in %s" % (short(merged), subject.get(merged, ""), ", ".join(BAKE_PATHS))
            verdict_of[rev] = ("OK", where)
            continue
        # the same code as ANOTHER commit of the ref's line (a branch off an older master that only moved files outside
        # the three folders, say): the same answer as for an unlanded revision with those trees - OK, the twin named
        twin_commit = twin(rev)
        if twin_commit is not None:
            verdict_of[rev] = ("OK", "equal to %s %s in %s (not the merged state %s)"
                               % (short(twin_commit), subject.get(twin_commit, ""), ", ".join(BAKE_PATHS), short(merged)))
            continue
        code, out, err = git(repo, ["diff", "--name-only", rev, merged, "--"] + BAKE_PATHS)
        if code != 0:
            raise Unreadable("git diff failed: %s" % err.strip())
        count = len([name for name in out.split("\n") if name])
        verdict_of[rev] = ("LANDED, BAKED EARLIER", "%d file(s) under %s differ from %s %s" % (count, ", ".join(BAKE_PATHS), short(merged), subject.get(merged, "")))

    rows = []
    for entry in entries:
        rev = entry["rev"]
        if not rev:
            rows.append(("NO REV", entry["name"], entry["utc"], "", ""))
        elif rev not in verdict_of:
            if rev in commits:
                why = "commit does not contain editor/"
            elif HEX40.match(rev):
                why = "not a commit of this repository"
            else:
                why = "not a 40-hex commit id"
            rows.append(("UNKNOWN REV", entry["name"], entry["utc"], rev, why))
        else:
            verdict, detail = verdict_of[rev]
            rows.append((verdict, entry["name"], entry["utc"], rev, detail))
    return rows


def report(rows, ref, show_all, out):
    by = {verdict: [row for row in rows if row[0] == verdict] for verdict in ORDER}
    for verdict in ORDER:
        by[verdict].sort(key=lambda row: row[2], reverse=True)   # stable: the newest bake first, file order among equals
    width = max([len(row[1]) for row in rows] + [5])
    for verdict in ORDER:
        group = by[verdict]
        if not group:
            continue
        if verdict == "NO REV" and not show_all:
            newest = ", ".join("%s (%s)" % (row[1], row[2] or "no bake date") for row in group[:NEWEST_NO_REV])
            dated = len([row for row in group if row[2]])
            out.write("%-22s %d model(s) with no bakedRev - baked before it was recorded, or a bake whose commit could not be named (%d with a bake date); the newest: %s%s\n"
                      % (verdict, len(group), dated, newest, "" if len(group) <= NEWEST_NO_REV else " ... (--all lists every one)"))
            continue
        for _, name, utc, rev, detail in group:
            out.write("%-22s %-*s  %-20s  %-9s  %s\n" % (verdict, width, name, utc or "no bake date", short(rev) if HEX40.match(rev) else rev[:9], detail))
    counts = ", ".join("%d %s" % (len(by[verdict]), verdict) for verdict in ORDER)
    out.write("bakes against %s: %d model(s) - %s\n" % (ref, len(rows), counts))


def main(argv):
    for stream in (sys.stdout, sys.stderr):   # the same bytes on every console and in every pipe
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace", newline="\n")
    args = list(argv)
    repo = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    show_all = False
    positional = []
    while args:
        arg = args.pop(0)
        if arg == "--all":
            show_all = True
        elif arg == "--repo" and args:
            repo = args.pop(0)
        elif arg.startswith("--"):
            positional = None
            break
        else:
            positional.append(arg)
    if not positional or len(positional) > 2:
        sys.stderr.write("usage: bakes_vs_master.py <pack.json> [<ref>, default origin/master] [--repo <dir>] [--all]\n")
        return 2
    pack, ref = positional[0], (positional[1] if len(positional) > 1 else "origin/master")
    try:
        try:
            with open(pack, encoding="utf-8-sig") as handle:
                document = json.load(handle)
        except (OSError, ValueError) as error:
            raise Unreadable("cannot read the registry %s: %s" % (pack, error))
        code, _, err = git(repo, ["rev-parse", "--git-dir"])
        if code != 0:
            raise Unreadable("not a git repository: %s (%s)" % (repo, err.strip()))
        entries = entries_of(document)
        rows = judge(repo, ref, entries)
    except Unreadable as error:
        sys.stderr.write("FAIL — bakes-vs-master: %s\n" % error)
        return 2
    report(rows, ref, show_all, sys.stdout)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
