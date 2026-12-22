#!/usr/bin/env python3
"""check-drill-wiring.py - every drill is named by a gate mode (2026-12-21, review 8).

Review 8 counted 45 drill scripts under tools/ and found 21 of them named by no step of tools/check.sh and by no CI job:
twenty Unity drills and the .max reader drill, five of the eight drills that month's features added among them. A
drill nobody runs holds nothing - planted defects that only those drills would have failed passed every gate. Since
then tools/check.sh has a Unity mode (HAF_GATE=unity) that runs them, and this push step keeps it that way: a tracked
tools/*drill*.sh (top level) must be invoked by a step in tools/check.sh or a run command in .github/workflows/.

What it does not see, said: NAMED is not RUN. The Unity mode runs when someone starts it (the Bake Tests row - in the
Everything preset - or `HAF_GATE=unity bash tools/check.sh`); nothing schedules it and, unlike the parity mode, it has
no stamp that tells a push which of its drills' files changed since it last passed (the review of PR #399).

    python tools/check-drill-wiring.py               the push's step: 0 every drill wired, 1 a drill no gate runs
    python tools/check-drill-wiring.py --self-test   the rule on planted inputs: an unnamed drill, a drill named only
                                                     in a comment, a drill named by CI, a drill named by a step,
                                                     a drill whose name only begins another one's
"""
import pathlib
import re
import shlex
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
DRILL = re.compile(r"^tools/[^/]*drill[^/]*\.sh$")
GATE_STEP = re.compile(r"^\s*(?:(?:push|parity|unity)_step|! is_parity \|\| \[ \"\$HAF_ORACLE\" = replay \] \|\|)\s+run_(?:bg|lane)\s+")
WORKFLOW_RUN = re.compile(r"^\s*(?:-\s+)?run:\s*(.*)$")


def strip_comment(line, comment):
    """The line without its comment: a `#` at the start or after whitespace, outside quotes, ends the code (shell and
    YAML alike). A trailing comment is how a step's command is switched off too (the review of PR #399)."""
    quote = None
    escaped = False
    for i, ch in enumerate(line):
        if escaped:
            escaped = False
        elif ch == "\\" and quote != "'":
            escaped = True
        elif quote:
            if ch == quote:
                quote = None
        elif ch in "'\"":
            quote = ch
        elif ch == comment and (i == 0 or line[i - 1] in " \t"):
            return line[:i]
    return line


def command_drill(command, *, gate=False):
    """Read the script in a direct invocation, optionally prefixed by env and shell assignments."""
    try:
        words = shlex.split(strip_comment(command, "#"))
    except ValueError:
        return None   # a line of prose or an incomplete command cannot establish an invocation
    if gate:
        words = words[1:]   # skip the gate step's label
    if words and words[0] == "env":
        words = words[1:]
    while words and re.match(r"^[A-Za-z_][A-Za-z0-9_]*=", words[0]):
        words = words[1:]
    if words and words[0] in ("bash", "sh"):
        words = words[1:]
    if not words:
        return None
    path = words[0].removeprefix("$ROOT/" if gate else "./")
    return path if DRILL.fullmatch(path) else None


def workflow_commands(text):
    block_indent = None
    for line in text.splitlines():
        if not line.strip() or line.lstrip().startswith("#"):
            continue
        indent = len(line) - len(line.lstrip())
        if block_indent is not None and indent > block_indent:
            yield line
            continue
        block_indent = None
        run = WORKFLOW_RUN.match(line)
        if run:
            command = strip_comment(run[1], "#").strip()
            if command in ("|", "|-", "|+"):
                # The key begins after the list marker when the step starts with `- run:`.
                block_indent = line.index("run:")
            else:
                yield command


def unwired(drills, gate_text, workflow_texts):
    """The drills (repo paths, tools/<name>.sh) that no step of the gate and no CI line names."""
    wired = set()
    for line in gate_text.splitlines():
        step = GATE_STEP.match(line)
        if step:
            wired.add(command_drill(line[step.end():], gate=True))
    for text in workflow_texts:
        wired.update(command_drill(command) for command in workflow_commands(text))
    return [drill for drill in drills if drill not in wired]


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
        "unity_step run_lane \"c\" true  # bash \"$ROOT/tools/trailing_drill.sh\"\n"
        "unity_step run_lane \"d #1\" bash \"$ROOT/tools/hash_label_drill.sh\"\n"
        "unity_step run_lane \"tools/label_drill.sh\" true\n"
        "push_step run_lane \"e\" echo bash \"$ROOT/tools/echo_drill.sh\"\n"
        "tools_dir=tools/variable_drill.sh\n"
    )
    ci = (
        "      - run: bash tools/ci_drill.sh\n"
        "      # - run: bash tools/ci_commented_drill.sh\n"
        "      - name: bash tools/ci_label_drill.sh\n"
        "        run: |\n"
        "          TEST=1 bash ./tools/ci_block_drill.sh\n"
        "          echo bash tools/ci_echo_drill.sh\n"
        "      - name: another step\n"
    )
    drills = ["tools/named_drill.sh", "tools/commented_drill.sh", "tools/unity_named_drill.sh", "tools/ci_drill.sh",
              "tools/ci_commented_drill.sh", "tools/forgotten_drill.sh", "tools/named_drill2.sh", "tools/trailing_drill.sh",
              "tools/hash_label_drill.sh", "tools/label_drill.sh", "tools/echo_drill.sh", "tools/variable_drill.sh",
              "tools/ci_label_drill.sh", "tools/ci_block_drill.sh", "tools/ci_echo_drill.sh"]
    gate += "push_step run_lane \"c\" bash \"$ROOT/tools/named_drill2.sh.off\"\n"   # not tools/named_drill2.sh
    got = unwired(drills, gate, [ci])
    want = ["tools/commented_drill.sh", "tools/ci_commented_drill.sh", "tools/forgotten_drill.sh", "tools/named_drill2.sh",
            "tools/trailing_drill.sh", "tools/label_drill.sh", "tools/echo_drill.sh", "tools/variable_drill.sh",
            "tools/ci_label_drill.sh", "tools/ci_echo_drill.sh"]
    if got != want:
        print("FAIL — self-test: wanted %s, got %s" % (want, got))
        return 1
    print("PASS — drill wiring self-test: gate and CI invocations count; labels, comments, echo, assignments and longer names do not")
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
    print("PASS — every one of the %d drills under tools/ is named by a gate mode or a CI job" % len(drills))
    return 0


if __name__ == "__main__":
    sys.exit(main())
