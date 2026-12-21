#!/usr/bin/env python3
"""check-drill-wiring.py - every drill is run by a gate (2026-12-21, review 8).

Review 8 counted 45 drill scripts under tools/ and found 21 of them named by no step of tools/check.sh and by no CI job:
twenty Unity drills and the .max reader drill, five of the eight drills that month's features added among them. A
drill nobody runs holds nothing - planted defects that only those drills would have failed passed every gate. Since
then tools/check.sh has a Unity mode (HAF_GATE=unity) that runs them, and this push step keeps it that way: a tracked
tools/*drill*.sh (top level) must be named, as tools/<name>, on a line of tools/check.sh or of a workflow under
.github/workflows/ that is not a comment. A name in a comment does not count: that is how a step is switched off.

    python tools/check-drill-wiring.py               the push's step: 0 every drill wired, 1 a drill no gate runs
    python tools/check-drill-wiring.py --self-test   the rule on planted inputs: an unnamed drill, a drill named only
                                                     in a comment, a drill named by CI, a drill named by a step,
                                                     a drill whose name only begins another one's
"""
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
DRILL = re.compile(r"^tools/[^/]*drill[^/]*\.sh$")


def uncommented(text, comment):
    """The lines of a file that are not whole-line comments."""
    out = []
    for line in text.replace("\r", "").split("\n"):
        stripped = line.lstrip()
        if not stripped or stripped.startswith(comment):
            continue
        out.append(line)
    return out


def unwired(drills, gate_text, workflow_texts):
    """The drills (repo paths, tools/<name>.sh) that no step of the gate and no CI line names."""
    lines = uncommented(gate_text, "#")
    for text in workflow_texts:
        lines += uncommented(text, "#")
    joined = "\n".join(lines)
    missing = []
    for d in drills:
        # tools/<name>.sh, as $ROOT/tools/<name>.sh in the gate or tools/<name>.sh / ./tools/<name>.sh in a workflow
        if not re.search(r"(?<![A-Za-z0-9_.-])" + re.escape(d) + r"(?![A-Za-z0-9_.-])", joined):
            missing.append(d)
    return missing


def tracked_drills():
    out = subprocess.run(["git", "-C", str(ROOT), "ls-files", "--", "tools"], capture_output=True, text=True)
    if out.returncode != 0:
        print("FAIL — git ls-files failed: " + out.stderr.strip())
        sys.exit(2)
    return sorted(p for p in out.stdout.splitlines() if DRILL.match(p))


def self_test():
    gate = (
        "push_step run_bg \"a\" bash \"$ROOT/tools/named_drill.sh\"\n"
        "# unity_step run_lane \"switched off\" bash \"$ROOT/tools/commented_drill.sh\"\n"
        "unity_step run_lane \"b\" bash \"$ROOT/tools/unity_named_drill.sh\" --self-test\n"
    )
    ci = "      - run: bash tools/ci_drill.sh\n      # - run: bash tools/ci_commented_drill.sh\n"
    drills = ["tools/named_drill.sh", "tools/commented_drill.sh", "tools/unity_named_drill.sh", "tools/ci_drill.sh",
              "tools/ci_commented_drill.sh", "tools/forgotten_drill.sh", "tools/named_drill2.sh"]
    gate += "push_step run_lane \"c\" bash \"$ROOT/tools/named_drill2.sh.off\"\n"   # not tools/named_drill2.sh
    got = unwired(drills, gate, [ci])
    want = ["tools/commented_drill.sh", "tools/ci_commented_drill.sh", "tools/forgotten_drill.sh", "tools/named_drill2.sh"]
    if got != want:
        print("FAIL — self-test: wanted %s, got %s" % (want, got))
        return 1
    print("PASS — drill wiring self-test: a step and a CI line wire a drill; a comment, a longer name and no mention do not")
    return 0


def main():
    try:
        sys.stdout.reconfigure(encoding="utf-8")   # the gate's log is UTF-8; a Windows console's code page is not
    except Exception:
        pass
    if len(sys.argv) > 1 and sys.argv[1] == "--self-test":
        return self_test()
    if len(sys.argv) > 1:
        print("FAIL — expected no argument or --self-test")
        return 2
    gate = (ROOT / "tools/check.sh").read_text(encoding="utf-8")
    workflows = [p.read_text(encoding="utf-8") for p in sorted((ROOT / ".github/workflows").glob("*.y*ml"))]
    drills = tracked_drills()
    if len(drills) < 30:
        print("FAIL — only %d drills found under tools/; there are over forty (the pattern or the checkout is wrong)" % len(drills))
        return 1
    missing = unwired(drills, gate, workflows)
    if missing:
        print("FAIL — %d drill(s) that no gate runs: no step of tools/check.sh (push, parity or unity mode) and no CI job names them." % len(missing))
        for d in missing:
            print("  " + d)
        print("Add each as a step: push_step (fast, no Unity window), parity_step (Blender) or unity_step (Unity, run by "
              "HAF_GATE=unity and the Bake Tests row \"Do the Unity drills still pass?\"), or delete a drill that holds nothing.")
        return 1
    print("PASS — every one of the %d drills under tools/ is run by a gate mode or by CI" % len(drills))
    return 0


if __name__ == "__main__":
    sys.exit(main())
