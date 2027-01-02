#!/usr/bin/env bash
# check.sh — the one fast pre-push gate for the HAF plugin. Runs every quick guard so a push can't land a broken
# build, a failing unit test, a broken doc link, or a drifted registry schema. Wired as the pre-push hook (tools/git-hooks/pre-push);
# also runnable by hand any time:  bash tools/check.sh   (lowercase tools/ — this repo, unlike ENCReload's Tools/)
#
# Deliberately NOT here (too slow / need Unity or a RUNNING game): deploy_regression.sh (Blender golden-master), the
# in-editor Feature Test, and the in-game binding report (haf_bindings_report.txt). One step reads the INSTALLED game's
# assemblies without starting it: the TechRequireAll game drill (2026-11-23). The source-only steps take
# seconds; with the Unity-backed drills (in parallel since 2026-10-11, the source guards on a lane beside them since
# 2026-10-29) the push takes a few minutes.
#
# THE GATE HAS MODES (2026-10-30; user: "for pushes to github it should no longer use any blender!!! ... it should only be
# part of the bake test"). The push runs NO Blender-parity drill - not Blender, not a record of Blender, not a refresh.
#   HAF_GATE=push    (the default; the pre-push hook) the build, the unit tests, the source guards, the Unity-backed drills
#   HAF_GATE=parity  ONLY the nine parity drills that hold the C# ports to Blender's own output, with Blender
#                    (HAF_ORACLE=live unless set): tools/blender_parity.sh, and the Bake Tests row
#                    "Do the C# ports still match Blender?" runs exactly that from Unity
#   HAF_GATE=unity   ONLY the Unity drills no other mode runs (2026-12-21, review 8: 21 drills were wired to no gate, 5 of
#                    them new that month): each boots Unity on a throwaway project, one after another - about an hour.
#                    The Bake Tests row "Do the Unity drills still pass?" runs exactly that from Unity
#   HAF_GATE=all     push and parity (the gate as it was until 2026-10-30); not the Unity mode
#
# A step's exit status means: 0 PASS (its claim held), 3 SKIP (a prerequisite was absent, so its claim was NOT
# tested; the step's own SKIP line says what did run), anything else FAIL. SKIP is not PASS (2026-10-11): until then a
# drill that printed "PASS … Blender not found, so NO parity comparison" and exited 0 kept its green on a machine
# without Blender, and the gate reported 26/26 while eight steps had lost their defining claim. A SKIP is printed as
# [SKIP], recorded in PROGRESS.md, and FAILS the push — unless HAF_ALLOW_SKIP=1 says a partial gate is what was meant.
set -uo pipefail
cd "$(dirname "$0")/.." && ROOT="$(pwd)" || exit 2
fail=0
skipped=()
steps_pass=0; steps_fail=0   # counted by record(), for the Unity mode's run record (slow_tiers_say)
steps_incomplete=0
# Progress: every step appends a line to PROGRESS.md (the file beside the worktrees, kept open by the user) when it
# ends, so a 20-minute gate can be watched without asking. Nothing here fails on its absence. The main checkout's
# parent has no such file; its gate reports to the worktrees' one, so every session sees every gate (2026-10-12).
PROGRESS="${HAF_PROGRESS:-$ROOT/../PROGRESS.md}"
[ -f "$PROGRESS" ] || [ ! -f "$ROOT/../haf-wt/PROGRESS.md" ] || PROGRESS="$ROOT/../haf-wt/PROGRESS.md"
# A step may take this long; a hung Blender or Mono used to block the push forever, with no message (2026-10-12).
# 2,700 s since 2026-12-26: with every saved recipe the vehicle_rig drill takes 1,290 s on a quiet machine (about 820 s
# under the old 40 MB sample, which reached 1,458 s under load), and 1,800 s left a loaded day too little room.
STEP_TIMEOUT="${HAF_STEP_TIMEOUT:-2700}"
# The mode (see the header): push_step and parity_step prefix every step with the mode it belongs to.
GATE="${HAF_GATE:-push}"
case "$GATE" in push|parity|unity|all) ;; *) echo "FAIL — HAF_GATE must be push, parity, unity or all (got '$GATE')"; exit 2;; esac
is_push() { [ "$GATE" = push ] || [ "$GATE" = all ]; }
is_parity() { [ "$GATE" = parity ] || [ "$GATE" = all ]; }
can_stamp_parity() { is_parity && [ "$HAF_ORACLE" != replay ]; }
! is_parity || export HAF_ORACLE="${HAF_ORACLE:-live}"   # the parity drills run Blender unless a record is asked for
push_step() { ! is_push || "$@"; }                # push_step run_lane "<label>" <command...>
parity_step() { ! is_parity || "$@"; }            # parity_step run_bg "<label>" <command...>
unity_step() { [ "$GATE" != unity ] || "$@"; }    # unity_step run_lane "<label>" <command...>
note() { [ -f "$PROGRESS" ] && printf '%s  gate  %s\n' "$(date +%H:%M)" "$*" >> "$PROGRESS"; return 0; }
word() { case "$1" in 0) echo PASS;; 3) echo SKIP;; *) echo FAIL;; esac; }
record() {  # record <label> <rc> <seconds>: the verdict line, counted (the PROGRESS note is the caller's)
  local label="$1" rc="$2" s="$3"
  case "$rc" in
    0) printf '[PASS] %s (%d s)\n' "$label" "$s"; steps_pass=$((steps_pass + 1)) ;;
    3) printf '[SKIP] %s (%d s) — its claim was NOT tested on this machine; the SKIP line above says what did run\n' "$label" "$s"; skipped+=("$label") ;;
    124) printf '[FAIL] %s (%d s) — timed out: the step limit is %s s (HAF_STEP_TIMEOUT)\n' "$label" "$s" "$STEP_TIMEOUT"; fail=1; steps_fail=$((steps_fail + 1)); steps_incomplete=1 ;;
    125|126|127|137) printf '[FAIL] %s (%d s) — the step could not start or was killed\n' "$label" "$s"; fail=1; steps_fail=$((steps_fail + 1)); steps_incomplete=1 ;;
    *) printf '[FAIL] %s (%d s)\n' "$label" "$s"; fail=1; steps_fail=$((steps_fail + 1)) ;;
  esac
}
run() {  # run <label> <command...>: in sequence, the output as it comes
  local label="$1"; shift; local t0=$(date +%s) rc s
  printf '\n=== %s ===\n' "$label"
  timeout -k 30 "$STEP_TIMEOUT" "$@"; rc=$?; s=$(( $(date +%s) - t0 ))
  record "$label" "$rc" "$s"; note "$(word "$rc") $label ($s s)"
}
# ---- ONE GATE AT A TIME on this machine (2026-10-12) ----
# Two gates at once — two sessions pushing, or a push beside a drill run — have failed each other for weeks: the
# reader-gate drill's plant vanishing under the other gate (it plants in a copy of the tree since 2026-10-29), and the
# timing test in Tests/test_parallel_gate.py missing its deadline under the other gate's thirteen drills (two rejected
# pushes on 2026-10-11 alone). The lock is a DIRECTORY
# (mkdir is atomic) under the user's temp dir, so every checkout and worktree shares it. A waiter says so once, here and
# in PROGRESS.md, then polls. The holder heartbeats; a holder that stopped beating (a killed shell) is taken over.
LOCK="${HAF_GATE_LOCK:-${TEMP:-${TMP:-/tmp}}/haf-gate.lock}"
LOCK_BEAT_PID=""
CANCEL_PID=""
gate_cancel_watch() {
  [ -n "${HAF_GATE_CANCEL_FILE:-}" ] || return 0
  ( sleeper=""
    trap '[ -z "$sleeper" ] || { kill "$sleeper" 2>/dev/null; wait "$sleeper" 2>/dev/null; }; exit 0' TERM INT
    while [ ! -f "$HAF_GATE_CANCEL_FILE" ]; do sleep 1 & sleeper=$!; wait "$sleeper"; done
    kill -TERM "$$"
  ) </dev/null >/dev/null 2>&1 & CANCEL_PID=$!
}
gate_lock() {
  local t0=$(date +%s) said=0 holder beat now poll="${HAF_GATE_LOCK_POLL:-10}" stale="${HAF_GATE_LOCK_STALE:-180}" max="${HAF_GATE_LOCK_WAIT:-3600}"
  while ! mkdir "$LOCK" 2>/dev/null; do
    holder=$(cat "$LOCK/holder" 2>/dev/null || echo unknown); beat=$(cat "$LOCK/beat" 2>/dev/null) || beat=""; now=$(date +%s)
    # an unreadable or empty beat is NOT a dead holder (2026-10-12): the holder rewrites the file every 20 s, and a read
    # that lands on the rewrite (or a sharing violation on Windows) came back empty, read as 0, and took over a LIVE gate
    # eight minutes into its run - two gates then ran side by side. Only a beat that is readable and old is stale.
    case "$beat" in ''|*[!0-9]*) beat=$now ;; esac
    if [ $(( now - beat )) -gt "$stale" ]; then
      rm -rf "$LOCK"; printf 'took over a stale gate lock (%s; no heartbeat for %d s)\n' "$holder" "$((now - beat))"; note "took over a stale gate lock ($holder)"; continue
    fi
    if [ "$said" = 0 ]; then printf 'another gate is running (%s); waiting for it, polling every %s s\n' "$holder" "$poll"; note "waiting: another gate holds the lock ($holder)"; said=1; fi
    sleep "$poll"
    if [ $(( $(date +%s) - t0 )) -gt "$max" ]; then
      printf 'FAIL — another gate has held %s for over %s s (holder: %s); if it is dead, remove that directory\n' "$LOCK" "$max" "$holder"
      note "DONE FAIL (the gate lock was held by $holder for over $max s)"; exit 1
    fi
  done
  printf '%s  %s  pid %s\n' "$(date +%H:%M)" "$ROOT" "$$" > "$LOCK/holder"; date +%s > "$LOCK/beat"
  # the beat is written beside and renamed over (a reader never sees a half-written or truncated file), and a failed
  # write is retried on the next beat, never a reason to stop beating (2026-10-12: the old `|| exit 0` let one failed
  # write end the heartbeat, and 180 s later the gate read as dead)
  ( sleeper=""
    trap '[ -z "$sleeper" ] || { kill "$sleeper" 2>/dev/null; wait "$sleeper" 2>/dev/null; }; exit 0' TERM INT
    while :; do
      sleep "${HAF_GATE_LOCK_BEAT:-20}" & sleeper=$!; wait "$sleeper"
      [ -d "$LOCK" ] || exit 0
      date +%s > "$LOCK/beat.$$" 2>/dev/null && mv -f "$LOCK/beat.$$" "$LOCK/beat" 2>/dev/null
    done
  ) </dev/null >/dev/null 2>&1 & LOCK_BEAT_PID=$!
}
gate_stop_aux() {  # reap sleepers too: inherited pipe/log handles otherwise survive their parent shell.
  local pid
  for pid in "$CANCEL_PID" "$LOCK_BEAT_PID"; do
    [ -z "$pid" ] || { kill "$pid" 2>/dev/null; wait "$pid" 2>/dev/null; }
  done
  CANCEL_PID=""; LOCK_BEAT_PID=""
}
gate_unlock() {  # only the holder removes the lock: a waiter that gave up must not free another gate's
  gate_stop_aux
  rm -rf "$BG_LOGS" 2>/dev/null   # emptied after the steps (run_bg_wait), removed here at exit: a gate left one empty tmp.* per run until 2026-11-08
  if grep -q "pid $$\$" "$LOCK/holder" 2>/dev/null; then rm -rf "$LOCK"; fi
  return 0
}
unity_run_start() {
  local git_vars snapshot
  GATE_T0=$(date +%s)
  UNITY_REV_START=""
  UNITY_DIRTY_START="-"
  git_vars=$(git rev-parse --local-env-vars 2>/dev/null) || return
  UNITY_REV_START=$(unset $git_vars; git -C "$ROOT" rev-parse HEAD 2>/dev/null)
  if snapshot=$(unset $git_vars; git -C "$ROOT" status --porcelain 2>/dev/null); then
    UNITY_DIRTY_START=0
    [ -z "$snapshot" ] || UNITY_DIRTY_START=1
  fi
}
# A SLOW bash.exe (2027-01-01). On this PC a start of bash.exe has gone from 30 ms to 1.5-4.8 s several times after days of
# uptime, while the same file named sh.exe stayed at 20 ms; the gate starts bash hundreds of times, so a push took 80 to 107
# minutes instead of 23 until the PC was restarted, and nothing in the log said why. Every gate now times both, the best of three
# starts, before its steps. A report, never a step: nothing here can change the verdict.
shell_start_ms() {  # shell_start_ms <shell>: the best of three starts, in ms; 20000 when one takes longer than that; nothing when it cannot be run or timed
  local best="" t0 t1 i rc
  for i in 1 2 3; do
    t0=${EPOCHREALTIME:-}; rc=0; timeout -k 5 20 "$1" -c : 2>/dev/null || rc=$?; t1=${EPOCHREALTIME:-}
    t0=${t0//[!0-9]/}; t1=${t1//[!0-9]/}
    case "$rc" in 0) ;; 124|137) echo 20000; return 0 ;; *) return 0 ;; esac
    [ -n "$t0" ] && [ -n "$t1" ] || return 0
    t1=$(( (t1 - t0) / 1000 )); if [ -z "$best" ] || [ "$t1" -lt "$best" ]; then best=$t1; fi
  done
  echo "$best"
}
shell_start_say() {
  local b s; b=$(shell_start_ms bash); s=$(shell_start_ms sh)
  if [ -z "$b" ] || [ -z "$s" ]; then echo "shell start: not measured"; return 0; fi
  echo "shell start: bash $b ms, sh $s ms"
  if [ "$b" -ge 300 ] && [ "$b" -ge $((s * 5)) ]; then
    echo "WARNING - bash.exe starts slowly on this PC ($b ms against $s ms for sh.exe): this gate will take several times as long; restarting the PC has cured it"
    note "WARNING bash.exe starts slowly ($b ms, sh.exe $s ms): expect a gate several times as long; restarting the PC has cured it"
  fi
  return 0
}
# THE SLOW TIERS (2026-12-28, review 10). The Bake Tests' Everything set and the Unity mode run only when somebody starts
# them, and three reviews in a row found them several pull requests behind master with nothing saying so. A finished run
# of either now leaves one line in <the Unity project>/Logs/haf_slow_tier_runs.txt (tools/slow_tiers.py has the format
# and the rules): the Unity mode writes its line HERE, whatever its verdict, and every push PRINTS what the record says -
# per tier the last complete run and how many changes merged to master since touch the code it runs. A report and a
# record, never a step: nothing in this function can change the gate's verdict, and a push is not held for a five-hour
# run. Said before the one CHECK line, which the Bake Tests rows read (BlenderParityGateTest: exactly one such line).
slow_tiers_say() {  # slow_tiers_say <PASS|FAIL>: the verdict this gate is about to give
  local out rc=0
  if [ "$GATE" = unity ]; then
    out=$(timeout -k 5 30 python "$ROOT/tools/slow_tiers.py" --record unity-drills --verdict "$1" \
            --steps "$steps_pass,$steps_fail,${#skipped[@]}" --seconds "$(( $(date +%s) - GATE_T0 ))" \
            --rev-start "$UNITY_REV_START" --dirty-start "$UNITY_DIRTY_START" --incomplete "$steps_incomplete" 2>&1) || rc=$?
    printf '\n%s\n' "$out"
  elif is_push; then
    out=$(timeout -k 5 30 python "$ROOT/tools/slow_tiers.py" 2>&1) || rc=$?
    printf '\n=== slow tiers (a report, not a step: how far the Bake Tests and the Unity drills are behind master) ===\n%s\n' "$out"
    out=$(printf '%s\n' "$out" | grep -a '^SUMMARY ' | tail -1)
    [ -z "$out" ] || note "${out#SUMMARY }"
  fi
  if [ "$rc" -eq 124 ] || [ "$rc" -eq 137 ]; then
    printf 'slow tiers: the record tool timed out\n'
    if is_push; then note "slow tiers: record tool timed out"; fi
  fi
  return 0
}
verdict() {  # the one summary line, and the status the hook returns
  local n=${#skipped[@]} list="" word=PASS
  [ "$n" -eq 0 ] || list=$(printf '\n  [SKIP] %s' "${skipped[@]}")
  if [ "$fail" -ne 0 ] || { [ "$n" -gt 0 ] && [ "${HAF_ALLOW_SKIP:-0}" != "1" ]; }; then word=FAIL; fi
  slow_tiers_say "$word"
  printf '\n========================================\n'
  if [ "$fail" -ne 0 ]; then
    printf 'CHECK: FAIL — fix the [FAIL] step(s) above before pushing (or, only in a real emergency, git push --no-verify).%s\n' "$list"
    note "DONE FAIL"; return 1
  fi
  if [ "$n" -eq 0 ]; then
    # THE PARITY STAMP (2026-10-31): a parity-mode PASS with every drill run is what the push's stamp step remembers.
    # Written here, before the one CHECK line (the Bake Tests row reads that line last), and only on a full PASS.
    # The write needs this run's PASS RECORD (review 8: `check-parity-stamp.sh --write` by hand turned a STALE stamp
    # into a PASS with no drill run, and wrote "oracle live"): the digest taken before the drills, this gate's pid -
    # which must hold the gate lock - and the oracle and Blender the drills ran with. Since review 9 also WHAT RAN: the
    # drills' population lines (run_bg_wait gathered them), one `population ...` line each; the writer asks that Blender
    # for its version and build, and refuses a record without the vehicle_rig drill's population.
    if can_stamp_parity; then
      local rec="$BG_LOGS/parity-pass" pop_line
      if ! { printf 'pass %s\ngate %s\ngatepid %s\noracle %s\nblender %s\nblender_exe %s\n' \
               "${PARITY_START_DIGEST%% *}" "$GATE" "$$" "$HAF_ORACLE" "${BLENDER:-}" "${PARITY_BLENDER_MARK:-}"
             while IFS= read -r pop_line; do [ -z "$pop_line" ] || printf 'population %s\n' "${pop_line#POPULATION }"; done <<< "$PARITY_POPULATION"
           } > "$rec" ||
         ! HAF_PARITY_PASS="$rec" bash "$ROOT/tools/check-parity-stamp.sh" --write "${PARITY_START_DIGEST:-}"; then
        printf 'CHECK: FAIL — the parity drills passed but the parity stamp could not be written (see above).\n'; note "DONE FAIL (stamp)"; return 1
      fi
    elif is_parity; then
      printf 'CHECK: PASS — parity replay passed against recorded output. Run with HAF_ORACLE=live to refresh the push stamp.\n'
      note "DONE PASS (replay)"; return 0
    fi
    printf 'CHECK: PASS — safe to push.\n'; note "DONE PASS"; return 0
  fi
  if [ "${HAF_ALLOW_SKIP:-0}" = "1" ]; then
    printf 'CHECK: PASS WITH %d SKIP — accepted by HAF_ALLOW_SKIP=1; these claims were NOT tested on this machine:%s\n' "$n" "$list"
    note "DONE PASS ($n skipped, allowed by HAF_ALLOW_SKIP=1)"; return 0
  fi
  printf 'CHECK: FAIL — %d step(s) SKIPPED: their claim was NOT tested on this machine, and a gate that cannot see is not green:%s\n' "$n" "$list"
  printf 'Install the missing prerequisite (the modding project, HAF_UNITY_PROJECT; the game, HK_MANAGED; Blender for the parity mode), or, meaning it: HAF_ALLOW_SKIP=1 git push\n'
  note "DONE FAIL ($n skipped)"; return 1
}
# The drills are independent of one another (each works in its own mktemp directory and builds its own exe), and the
# Blender-backed ones took the gate from a minute to 25 in sequence: they run AT ONCE, each into its own log, and the
# logs are printed in declaration order; each worker reports progress and records its duration when it finishes.
HOST_TMP="$(cd "${TMPDIR:-${TEMP:-${TMP:-/tmp}}}" 2>/dev/null && pwd -P)"   # the user's temp root, for the sweep (TMPDIR is redirected below)
BG_LOGS=$(mktemp -d "${HOST_TMP:-${TMPDIR:-/tmp}}/haf-gate.XXXXXXXXXX") || exit 2
bg_n=0; declare -a BG_LABEL BG_PID BG_T0; LANE_STEPS=()   # assigned, not only declared: set -u counts an unassigned array as unbound
PARITY_POPULATION=""   # the parity drills' `POPULATION ...` lines, gathered by run_bg_wait for the stamp (review 9)
export TMPDIR="$BG_LOGS"   # every step's mktemp lands under the gate's own directory: what an abort has to find (gate_abort)
prepare_step_log() {  # <log prefix> <label>: stale files from a prior phase must never stand in for this step.
  local log="$1" label="$2"
  if ! rm -f -- "$log.out" "$log.end" "$log.rc" "$log.t0" "$log.cmd"; then
    printf '[FAIL] %s — cannot clear old step metadata\n' "$label"
    note "FAIL $label (cannot clear old step metadata)"; fail=1; steps_fail=$((steps_fail + 1)); steps_incomplete=1; return 1
  fi
}
run_bg() {  # run_bg <label> <command...>: started now, judged by run_bg_wait
  local label="$1"; shift; local log="$BG_LOGS/$bg_n"
  prepare_step_log "$log" "$label" || return 1
  BG_LABEL[$bg_n]="$label"; BG_T0[$bg_n]=$(date +%s)
  local t0="${BG_T0[$bg_n]}"
  ( timeout -k 30 "$STEP_TIMEOUT" "$@" > "$log.out" 2>&1; rc=$?; t1=$(date +%s)
    echo "$t1" > "$log.end"
    note "$(word "$rc") $label ($((t1 - t0)) s)"
    echo "$rc" > "$log.rc"
  ) &
  BG_PID[$bg_n]=$!; bg_n=$((bg_n + 1))
}
# THE LANE (2026-10-29): the source guards are shell scripts that fork for a living (a find, a perl, a grep per file),
# and twenty-five such steps at once did not overlap, they queued on process creation - the member-shape gate took
# 544 s beside the others where it takes 99 s alone, and the whole block outlasted the sequence it replaced. The guards
# run IN SEQUENCE on one background lane beside the drills (which are Mono and Python compute, not forks): each lane
# step is judged exactly as a run_bg step is - its own log, exit code, duration and PROGRESS note - and the lane's wall
# hides under the longest drill's.
run_lane() {  # run_lane <label> <command...>: queued on the lane; run_lane_go starts it
  local label="$1"; shift
  prepare_step_log "$BG_LOGS/$bg_n" "$label" || return 1
  BG_LABEL[$bg_n]="$label"; BG_T0[$bg_n]=$(date +%s); BG_PID[$bg_n]=""
  if ! printf '%s\0' "$@" > "$BG_LOGS/$bg_n.cmd"; then
    printf '[FAIL] %s — cannot write queued command\n' "$label"
    note "FAIL $label (cannot write queued command)"; fail=1; steps_fail=$((steps_fail + 1)); steps_incomplete=1; return 1
  fi
  LANE_STEPS+=("$bg_n"); bg_n=$((bg_n + 1))
}
run_lane_go() {  # the queued lane steps, one after another, in one background job
  [ "${#LANE_STEPS[@]}" -gt 0 ] || return 0
  local steps=("${LANE_STEPS[@]}") i; LANE_STEPS=()
  ( local cmd t0 t1 rc
    for i in "${steps[@]}"; do
      t0=$(date +%s); echo "$t0" > "$BG_LOGS/$i.t0"
      cmd=()
      if ! mapfile -d '' -t cmd < "$BG_LOGS/$i.cmd" || [ "${#cmd[@]}" -eq 0 ]; then
        printf 'FAIL — cannot read queued command\n' > "$BG_LOGS/$i.out"
        note "FAIL ${BG_LABEL[$i]} (cannot read queued command)"
        continue
      fi
      timeout -k 30 "$STEP_TIMEOUT" "${cmd[@]}" > "$BG_LOGS/$i.out" 2>&1; rc=$?
      t1=$(date +%s)
      echo "$t1" > "$BG_LOGS/$i.end"
      note "$(word "$rc") ${BG_LABEL[$i]} ($((t1 - t0)) s)"
      echo "$rc" > "$BG_LOGS/$i.rc"
    done ) &
  local pid=$!
  for i in "${steps[@]}"; do BG_PID[$i]=$pid; done
}
run_bg_wait() {
  local i t1 completed rc t0
  run_lane_go   # a lane nobody started runs now, so no queued step is ever forgotten
  for ((i = 0; i < bg_n; i++)); do
    [ -z "${BG_PID[$i]}" ] || wait "${BG_PID[$i]}" 2>/dev/null   # a lane's pid is shared by its steps: waited once, then already gone
    t0=$(cat "$BG_LOGS/$i.t0" 2>/dev/null); [[ "$t0" =~ ^[0-9]+$ ]] && BG_T0[$i]=$t0   # a lane step's clock starts when its turn comes
    t1=$(cat "$BG_LOGS/$i.end" 2>/dev/null)
    # Missing completion metadata is also a failed worker, never a fabricated success.
    completed=1
    if ! [[ "$t1" =~ ^[0-9]+$ ]]; then t1="${BG_T0[$i]}"; completed=0; fi
    printf '\n=== %s ===\n' "${BG_LABEL[$i]}"; cat "$BG_LOGS/$i.out"
    rc=$(cat "$BG_LOGS/$i.rc" 2>/dev/null)
    if [ "$completed" = "1" ] && [[ "$rc" =~ ^[0-9]+$ ]]; then record "${BG_LABEL[$i]}" "$rc" "$((t1 - BG_T0[$i]))"
    else printf '[FAIL] %s (%d s) — no completion status\n' "${BG_LABEL[$i]}" "$((t1 - BG_T0[$i]))"; fail=1; steps_fail=$((steps_fail + 1)); steps_incomplete=1; fi
  done
  # WHAT THE PARITY DRILLS RAN (2026-12-26, review 9): a drill says its population in one line of its own output,
  # `POPULATION <drill> <what ran>` (tools/vehiclerig_drill.sh: recipes run of recipes found, fixture jobs, the size cap),
  # and the verdict carries those lines into the pass record and so into the stamp - until then a run under a lower cap or
  # on a smaller project wrote the same stamp as a full one. Read here, from the logs the steps just left, before they
  # are emptied: nothing is run again. One grep for all logs, in the parity modes only (forks are slow on this machine).
  if is_parity && [ "$bg_n" -gt 0 ]; then
    PARITY_POPULATION+="$(grep -ahE '^POPULATION [a-z_]+ ' "$BG_LOGS"/[0-9]*.out 2>/dev/null | tr -d '\r')"$'\n'
  fi
  # emptied, not removed: TMPDIR still names it for every step after the parallel phase (2026-10-12: the goldens step,
  # the first tail step to call mktemp, found its TMPDIR gone and failed on "No such file or directory")
  find "$BG_LOGS" -mindepth 1 -delete 2>/dev/null; bg_n=0
}
gate_abort() {  # INT/TERM: stop everything this gate spawned, drop the logs, free the lock, say so
  local self tag rt holder_beat="$LOCK_BEAT_PID"
  gate_stop_aux   # stop auxiliaries gracefully before the Windows worker sweep can kill their shells
  # Windows keeps no usable parent chain for what Cygwin exec'd — every drill script, Blender shard and Mono run has
  # a parent that is already gone — so `taskkill /T` stops at the worker's shell and the drills ran on underneath
  # (drilled 2026-10-12: a gate killed at 60 s into its drills left eleven processes that were still starting
  # Blender a minute later). What this gate spawned names, on its command line, this checkout's tools/ or a temp
  # directory under the gate's own one (TMPDIR, exported for every step): those are killed by name, this process
  # and gate coordinator processes excluded. A push can be waiting on the same checkout with its own temp directory.
  self=$(ps -W -p $$ 2>/dev/null | awk 'NR == 2 { print $4 }'); [ -n "$self" ] || self=0
  tag=$(basename "$BG_LOGS"); rt=$(basename "$ROOT")
  if [ -n "$holder_beat" ] && [ -n "$tag" ] && [ -n "$rt" ]; then
    # the gate's temp directory name is unique (mktemp): anything naming it is this gate's; the checkout's tools/ path
    # is shared with other shells. Only the lock holder has started workers.
    powershell -NoProfile -Command "
      \$workerNames = @('bash.exe','sh.exe','timeout.exe','blender.exe','mono.exe','python.exe','perl.exe','dotnet.exe','csc.exe')
      Get-CimInstance Win32_Process | Where-Object {
        \$commandLine = \$_.CommandLine
        \$_.ProcessId -ne $self -and \$commandLine -and
          -not \$commandLine.Contains('git-hooks/pre-push') -and -not \$commandLine.Contains('$rt/tools/check.sh') -and
          (\$commandLine.Contains('$tag') -or (\$workerNames -contains \$_.Name -and \$commandLine.Contains('$rt/tools/')))
      } | ForEach-Object { Stop-Process -Id \$_.ProcessId -Force -ErrorAction SilentlyContinue }" > /dev/null 2>&1
  fi
  local p; for p in ${BG_PID[@]+"${BG_PID[@]}"}; do kill "$p" 2>/dev/null; done
  rm -rf "$BG_LOGS" 2>/dev/null; note "DONE ABORTED (interrupted)"; gate_unlock; exit 130
}

# ==== the gate itself: the lock, the traps, the steps (everything above is a definition; Tests/test_parallel_gate.py drives those) ====
trap gate_abort INT TERM
trap gate_unlock EXIT
gate_cancel_watch
gate_lock
note "started ($(git rev-parse --short HEAD 2>/dev/null) $(git branch --show-current 2>/dev/null); $GATE)"
shell_start_say
# the commit the Unity mode starts on, for its run record: set beside the commit at the end (a checkout that moved
# under the drills names no single commit). This checkout's own, whatever git directory a caller's environment names.
[ "$GATE" != unity ] || unity_run_start

# 0) Best-effort housekeeping, not a validation step: only known HAF-generated names and trees wholly older than two
# days. Generic legacy tmp.* / vr.* and manual scratch directories need manual review. An unavailable root/script,
# permissions error or timeout must not turn an otherwise valid gate red.
if [ -n "${HOST_TMP:-}" ]; then
  timeout -k 5 120 bash "$ROOT/tools/temp_sweep.sh" --root "$HOST_TMP" || printf 'TEMP SWEEP unavailable; continuing the gate\n'
fi

# 1) plugin compiles — dotnet build exits non-zero on ERRORS only (the one benign CS0169 warning is fine).
push_step run "plugin build (dotnet build -c Release)" dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q

# 2) unit tests — the pure logic that runs outside Unity (parse/schema/reflection-resolution/smoke rule).
#    Under the suite's OWN culture (Tests/TestBootstrap.cs forces nl-NL): HAF_TEST_CULTURE is a hand tool for looking
#    at another culture, and a shell that still exports en-US from such a look would make every later push run the
#    culture-blind suite the bootstrap replaced, with the same "Passed" line (the review of PR #313).
#    In EVERY spelling: a Windows environment name is one name to the test host whatever its case, and three to bash.
#    `$env:haf_test_culture = 'en-US'` in PowerShell reaches this shell in lower case, an `env -u HAF_TEST_CULTURE`
#    left it standing, and the suite ran under en-US (the second review of that PR).
for culture_var in $(compgen -e | grep -ix 'HAF_TEST_CULTURE'); do unset "$culture_var"; done
push_step run "plugin unit tests (dotnet test)" dotnet test "$ROOT/Tests/HumankindAssetFramework.Tests.csproj" -c Release --nologo -v q
push_step run "empire tint lifecycle (CPU stand-ins)" dotnet run --project "$ROOT/tools/tint-test-drill/TintTestDrill.csproj" -c Release

# These suites time subprocesses. Run them before starting the Unity and native drills, whose load on Windows
# caused the regression suite's two-second controls and the temp sweep's 120-second sweep to time out.
push_step run "parallel gate regression tests (completion, paths and verdicts)" python "$ROOT/Tests/test_parallel_gate.py"
push_step run "temp sweep tests (our patterns go when old, decoys and young ones stay, the gate removes its own directory)" python "$ROOT/Tests/test_temp_sweep.py"
# The suite's culture override seen from outside (it runs the assembly the unit-test step just built): a listed name runs
# the suite under it, a made-up one fails the run and says why. No test inside the assembly can hold what its own
# module initializer does with a refusal.
push_step run_lane "test culture override tests (a listed name is honoured, a made-up one fails the run and says why)" python "$ROOT/Tests/test_culture_override.py"
push_step run_lane "deploy timing wrapper tests (runtime failures, oracles and isolated artifacts)" python "$ROOT/Tests/test_deploy_time.py"
push_step run_lane "FBX model coverage tests (lost inputs and skipped fixtures cannot pass)" python "$ROOT/Tests/test_fbx_model_verdict.py"
# THE PARITY STAMP'S DIGEST IS TAKEN HERE, before any parity drill starts: the verdict's write refuses a different one,
# so a covered file edited during the run - which the drills did not test - gets no stamp (the review of PR #228).
PARITY_START_DIGEST=""
if can_stamp_parity; then
  # Resolve once for all drills, and refuse a stamp if the executable is replaced during the run.
  BLENDER="$(. "$ROOT/tools/blender_oracle.sh" && oracle_find_blender && printf '%s' "$BLENDER")"
  if [ ! -x "$BLENDER" ] || ! PARITY_BLENDER_MARK="$(stat -Lc '%s %Y' "$BLENDER")"; then
    printf 'FAIL — cannot mark the parity run'\''s Blender executable (BLENDER=%s).\n' "$BLENDER"
    fail=1; verdict; exit 1
  fi
  export BLENDER
  PARITY_START_DIGEST="$(bash "$ROOT/tools/check-parity-stamp.sh" --digest)" || { printf 'FAIL — the parity stamp cannot be prepared:\n%s\n' "$PARITY_START_DIGEST"; fail=1; }
fi
parity_step run_lane "blender oracle tests (the recorded Blender oracle: keyed by its inputs, stale-aware, replayable)" python "$ROOT/Tests/test_blender_oracle.py"

# ---- THE GUARD LANE BESIDE THE DRILLS (2026-10-29) ----
# The source guards and the small Python test files are queued on the lane (run_lane: in sequence, one background job);
# the drills and the Unity-backed checks start at once (run_bg). Each works in its own mktemp directory or reads the
# tree only (the reader-gate drill plants in a COPY of the tree since this date). Before this date the guards ran in
# sequence BEFORE the first drill started, nine minutes the drills then followed; now the lane runs under them.
# The logs are printed in declaration order when the last one ends (run_bg_wait), so a failure's output is still
# found under its heading.
# 3) docs guard — relative links resolve, docs/notes/ banners present, no flat-wiki basename collisions. The docs
#    publish to the repo, the Pages site AND the wiki, all resolving relative links, so one bad move breaks three.
push_step run_lane "docs guard (links + notes convention)" bash "$ROOT/tools/check-docs.sh"
push_step run_lane "parity preflight tests (LEFT population and fail-closed texture-search query)" python "$ROOT/Tests/test_parity_preflight.py"

# 3a) yield shader stamp — HAF's yield icon shader reaches the game as a bundle a Unity editor compiled
#     (Patches/Resources/haf_yield_icons.bundle, tools/yield_shader_build.sh --write). The push starts no Unity for it,
#     so a source edit that was never built would ship the old programs beside the new source, in silence. The stamp
#     holds what the last build was made from and what it made; a difference FAILS here (not a SKIP: the remedy is one
#     command). Its drill plants the three differences on a copy.
push_step run_lane "yield shader stamp (the bundle the plugin carries was built from the shader source as it is)" bash "$ROOT/tools/check-yield-shader-stamp.sh"
push_step run_lane "yield shader stamp drill (a changed source, a changed bundle and a missing stamp are each refused, on a copy)" bash "$ROOT/tools/check-yield-shader-stamp.sh" --self-test

# 3b) binding-catalog SURFACE — bindcheck proves the catalog RESOLVES against the game; this proves it COVERS the code.
#     Pure source analysis (no game DLLs), so it belongs in the fast gate; bindcheck stays on the game-update trigger.
push_step run_lane "binding catalog surface (every by-name site catalogued)" bash "$ROOT/tools/check-catalog.sh"

# 3c) hot path — nothing Plugin.Update() runs every frame may still call itself a SPIKE (a label that outlives its
#     experiment is how 1,350 µs/frame hid for weeks). EXPERIMENTAL is allowed only when it names its config gate.
push_step run_lane "hot path (no shipped spikes in Update)" bash "$ROOT/tools/check-hot-path.sh"

# 3d) parse shape — `float x = D; TryParse(…, out x)` silently overwrites D with 0. Four sites carried it before
#     2026-08-23; two were live and NOTHING else could see them (no throw, no log, a plausible number). Source-only.
push_step run_lane "parse shape (no dead-default TryParse)" bash "$ROOT/tools/check-parse-shape.sh"

# 3e) member shape — the same bug class one layer down: `bool x = true; try { x = Convert.ToBoolean(GetMember(…)) }
#     catch {}`. GetMember returns null for a renamed member and Convert.To*(null) does NOT throw, so the catch
#     never runs and the default is dead. Two live sites then did `if (!x) continue;` — work skipped forever.
push_step run_lane "member shape (no dead-sentinel Convert(GetMember))" bash "$ROOT/tools/check-member-shape.sh"

# 3f) the gate that tests 3b and 3e — plants a null-guarded reader wrapper under an unknown name plus the shapes
#     those gates exist to catch, and FAILS if either gate passes. Their helper lists are hand-maintained; a review of
#     PR #48 (2026-09-14) showed a 3-line body window let exactly this wrapper through. Source-only; it plants in
#     its own copy of the tree, so it runs beside the gates it tests.
push_step run_lane "reader-gate drill (the gates refuse an unknown wrapper)" bash "$ROOT/tools/drill-reader-gates.sh"

# 4) registry schema parity — IN-REPO since 2026-08-24. The authoring tools moved from the ENCReload Unity project
#    into editor/, so both halves of the contract now live here: the guard compares the plugin's Newtonsoft + regex
#    parse against the baker's ModelDef with no sibling checkout, no best-effort [SKIP] branch, and no direction it
#    can only be checked from. That [SKIP] used to fire on every runner, which is exactly how a plugin-side change
#    went unguarded until somebody happened to push the other repo.
push_step run_lane "registry schema parity" bash "$ROOT/tools/check_schema_parity.sh"

# 4b) THE PARITY STAMP (2026-10-31). The push runs no Blender-parity drill (PR #222), and until today nothing told it
#     whether the ports had EVER been held to Blender as they are: a ported script or its C# port could change and
#     push green with the parity claim untested (the 2026-10-31 review, P1). The parity mode's PASS writes
#     tools/parity-stamp.txt, a digest of every file the parity drills compile, run or read (derived from the drill
#     scripts, not hand-listed); this step compares it with those files as they are now and SKIPs - which the verdict
#     counts as a FAIL unless HAF_ALLOW_SKIP=1 says, meaning it - when a covered file changed since, naming the files.
#     No Blender, no record: a few seconds of git. Its drill, in a shared clone, proves the guard refuses a changed
#     Blender script, C# port and fixture, ignores an uncovered file, and refuses a missing stamp.
#     The stamp step is the PUSH mode's alone: in the combined mode the parity drills themselves are the claim and write
#     a fresh stamp at the verdict, which a stale-stamp SKIP beside them would have forbidden (the review of PR #228).
[ "$GATE" != push ] || run_lane "parity stamp (every file the parity drills cover is as the last Blender-parity PASS held it; SKIP when one changed since)" bash "$ROOT/tools/check-parity-stamp.sh"
push_step run_lane "parity stamp drill (the guard refuses a changed covered file, in a shared clone, and leaves the author's repository alone)" bash "$ROOT/tools/check-parity-stamp.sh" --self-test

# 5) editor source guards — also in-repo since the move. Both guard editor/, so they belong with it.
# CI had this one and the hook did not (2026-10-12): a vehicle_rig.py helper change passed the hook and failed after the push.
push_step run_lane "vehicle lab math tests (oar calibration guard)" python "$ROOT/Tests/test_vehicle_rig_math.py"
push_step run_lane "recipe migration tests (a Vehicle Lab recipe across a Model Workshop fuse)" python "$ROOT/Tests/test_recipe_migrate.py"
push_step run_lane "advisor corpus tests (the Workshop advisor's corpus export and metrics: unique names, sidecar resolution, split children, recipe joins, pair agreement)" python "$ROOT/Tests/test_advisor_corpus.py"
# WHICH BAKES WERE MADE ON CODE THAT NEVER REACHED MASTER (2026-12-26, review 9: seven models in the live registry were
# baked while the editor compiled a local merge of an open pull request, and nothing could find them afterwards). The
# registry keeps `bakedRev` since; tools/bakes-vs-master.sh reads it against this clone's history. The report is run by
# hand (it is no gate: a model baked on an open branch is the author's to judge); its rules are held here, on a small
# repository the test builds - one model per verdict.
push_step run_lane "bakes against master tests (a bake's revision against master: never landed, unknown, landed but baked earlier, no revision, OK - on a repository built for it)" python "$ROOT/Tests/test_bakes_vs_master.py"
# The slow tiers' record and its "how far behind" report (slow_tiers_say above prints it at every push): the line the
# editor writes, which runs count, the count against a history built for it, the Unity mode's own line.
push_step run_lane "slow tier tests (a run's record against master: behind by the merges that touch its code, up to date, no commit, a moved checkout, partial runs, the gate's own line - on a repository built for it)" python "$ROOT/Tests/test_slow_tiers.py"
#    5a) The editor compiles. Roslyn against Unity's own reference assemblies — the ONE check that needs a licensed
#        Unity install (UnityEditor.dll + the MonoBleedingEdge profile), so it stays hook-only and never runs in CI.
# No guard: the script itself fails LOUD when Unity/dotnet/Newtonsoft are absent. The old guard here was
# always-true (it accepted the committed .rsp as proof of Unity), and the script then PASSed while compiling
# nothing on any machine without Unity at the author's path — a fabricated green found 2026-09-02.
push_step run_bg "editor scripts compile (Roslyn)" bash "$ROOT/tools/editor_compile_check.sh"
#    5a') The shared registry engine (districts, formations, sounds) RUN against real files: its own source, Unity's
#         Roslyn and Mono, tiny stand-ins for JsonUtility/EditorPrefs. Same Unity prerequisite as 5a, same loud FAIL.
push_step run_bg "registry engine drill (SingleSourceRegistry on real files)" bash "$ROOT/tools/registry_engine_drill.sh"
push_step run_bg "backup dedup drill (BackupDedup on real files: unchanged means the bytes)" bash "$ROOT/tools/backup_dedup_drill.sh"
push_step run_bg "GPU buffer hook drill (real Harmony adapters and configuration)" bash "$ROOT/tools/buffer_hook_drill.sh"
# THE NATIVE FBX READER, step 1 (2026-10-31): the binary record tree (editor/FbxDocument.cs) against an independent
# Python reader, record for record, over every FBX the project holds, the recipes' FBX sources and generated fixtures.
# No Blender in it: the claim is two readers written apart agreeing on every record, property and array.
push_step run_bg "FBX reader drill (the binary record tree in C# equal to an independent reader's on every project FBX, recipe source and fixture; SKIP without the project)" bash "$ROOT/tools/fbx_drill.sh"
# THE PARITY DRILLS ARE NOT IN THE PUSH (2026-10-30; user: "for pushes to github it should no longer use any blender!!!").
# They hold the C# ports to Blender's own output and run in the parity mode only (HAF_GATE=parity: tools/blender_parity.sh,
# the Bake Tests row "Do the C# ports still match Blender?"), with Blender (HAF_ORACLE=live) - or, asked for explicitly,
# against a record of it (tools/blender_oracle.sh: HAF_ORACLE=record stores one, replay reads one; a missing or stale
# record is that drill's SKIP, which fails the run and names what changed). Until 2026-10-28 they ran Blender on every push;
# until this date they replayed a record that went stale with every script change and asked for Blender again to refresh.
# The blender exit drill tests Blender's own exit behaviour and has no record: it runs when Blender does.
! is_parity || [ "$HAF_ORACLE" = replay ] || run_bg "blender exit drill (a crashed script fails the process)" bash "$ROOT/tools/blender_exit_drill.sh"
parity_step run_bg "GLB reader drill (every registry GLB read; a sample compared with Blender; SKIP without the project)" bash "$ROOT/tools/glb_reader_drill.sh"
parity_step run_bg "GLB writer drill (every registry GLB written, read back equal; a sample as Blender imports it; SKIP without the project)" bash "$ROOT/tools/glb_writer_drill.sh"
parity_step run_bg "vehicle probe drill (the Lab's probe in C#: every source probed, a sample's rows equal to Blender's own probe)" bash "$ROOT/tools/vehicle_probe_drill.sh"
push_step run_lane "vehicle probe comparator tests (diagnostic rows must be complete)" python "$ROOT/Tests/test_compare_vehicle_probe.py"
push_step run_bg "native kernels drill (the probe's C++ kernels: hafkernels.dll equal to a fresh build of native/, and every output hash on every recipe source equal to the managed twins'; SKIP without g++)" bash "$ROOT/tools/native_kernels_drill.sh"
push_step run_lane "vehicle probe jobs tests (the recipes' arguments as the Lab formats them)" python "$ROOT/Tests/test_probe_jobs.py"
push_step run_lane "carried paths tests (index accessor extras are carried; unsupported source metadata fails)" python "$ROOT/Tests/test_carried_paths.py"
parity_step run_bg "mesh layout drill (Blender's vertex and edge order in C#: a sample's edge lists equal to Blender's own)" bash "$ROOT/tools/decimate_drill.sh"
parity_step run_bg "prep drill (the reduce plus the glTF exporter's mesh layout in C#: a sample equal to what Blender's prep_model.py wrote)" bash "$ROOT/tools/prep_drill.sh"
parity_step run_bg "FBX model drill (the FBX path into the Factory in C#: every static FBX source and fixture read as Blender's FBX importer reads it and laid out as its glTF exporter writes it - nodes, transforms, meshes, names, bit for bit; the rest left to Blender by name; SKIP without Blender)" bash "$ROOT/tools/fbx_model_drill.sh"
parity_step run_bg "TGA drill (the FBX reader's TGA pixels: every TGA shape read as Blender 5.1 reads it through OpenImageIO and saved as its glTF exporter saves it - size, planes, held pixels, PNG colour type and pixels; refused where Blender holds none; SKIP without Blender)" bash "$ROOT/tools/tga_drill.sh"
parity_step run_bg "deploy drill (Blender's posed state of an imported animation in C#: every object matrix and evaluated property at up to thirteen frames equal to Blender's own, the sign of a zero included; and deploy_convert.py's decisions and the armature it builds - its log, its parts, its bones at rest, its anchors and the scene it leaves - against the script itself, run up to the bake, and then the bake: every key of the action to the bit)" bash "$ROOT/tools/deploy_drill.sh"
parity_step run_bg "Workshop compaction drill (what no node uses is left out; every part reads as before - GLB reader and Blender; SKIP without the project)" bash "$ROOT/tools/workshop_compact_drill.sh"
parity_step run_bg "rig_anim drill (step (a) the stage dump, Blender ran rig_anim.py on every animated recipe as the Factory does, cut at its four stages, the scene after each on record, complete and consistent, the census of the branches the recipes take; steps (b) to (e), all four stages in C#: BlenderRigAnim's scene equal to Blender's row for row on every dumped job after each stage, the albedo by its dimensions; step (f): the GLB rig route - BlenderRigExport's file equal to the one Blender's glTF exporter writes of the same scene, nodes, skins, primitives, materials, channels and bytes; step (g): the Factory's wrapper (BlenderRigAnimInProcess) writes each exported job's file and names its clips; SKIP without the project)" bash "$ROOT/tools/riganim_drill.sh"
parity_step run_bg "vehicle_rig drill (all five ported stages and the Generate wrapper: saved recipes and fixtures against Blender, GLB bytes and ordered logs, damaged-evidence rejection; SKIP without the recipes)" bash "$ROOT/tools/vehiclerig_drill.sh"
parity_step run_bg "rig_anim connected-chain drill (direct FBX through rig_anim.py: absolute heads and lengths at the fixed export scale, every parent and connected joint, finite centred/grounded mesh bounds; old-loop, missing placement and wrong scale controls rejected)" bash "$ROOT/tools/riganim_connected_drill.sh"
#    5b) The ownership-rebase hand-lists. A field the UI edits but the window's rebase doesn't re-apply is thrown
#        away on every Save — silent, and the reason this gate exists. Pure source analysis, so CI can run it too.
push_step run_lane "hand-list gate (ownership rebases)" bash "$ROOT/tools/check_handlists.sh"

#    5a') THE WORKER THREAD (2026-10-31). The daily backup's delete-guard prune never ran once: its Task.Run body read
#         KeepGuardDays - EditorPrefs behind a property - and EditorPrefs throws off the main thread, a faulted Task
#         says nothing, and the log went silent exactly there (720 guards, 321 past the 14 days). This refuses a
#         main-thread Unity API inside a worker body, directly or ONE HOP away through a member of the same file;
#         delegates passed by name are listed as unseen. Python, source-only, self-tested on a plant first.
push_step run_lane "worker thread (no main-thread Unity API inside a Task.Run body, directly or one hop away)" python "$ROOT/tools/check-worker-thread.py"

#    5c) Every path in editor/ has a COMMITTED .meta. Unity generates missing ones under Assets/ and cannot in a
#        package folder, so the working copy is always right and only the commit is short — invisible from the
#        authoring side by construction. Broke the install three times on 2026-08-24 (package.json + asmdef, then
#        HafPackageContext.cs, then the Plugins FOLDER); an ignored asmdef means the package compiles to nothing.
push_step run_lane "package meta (every editor/ path has one)" bash "$ROOT/tools/check-package-meta.sh"
#    5d) EVERY DRILL IS WIRED TO A GATE (2026-12-21, review 8: 21 of 45 drills were named by no step and no CI job). A
#        tools/*drill*.sh must be a push, parity or unity step here, or a CI job. Python, source-only, self-tested.
push_step run_lane "drill wiring (every tools/*drill*.sh is a step of a gate mode or a CI job)" python "$ROOT/tools/check-drill-wiring.py"
push_step run_lane "drill wiring self-test (an unnamed drill and one named only in a comment are refused)" python "$ROOT/tools/check-drill-wiring.py" --self-test
push_step run_lane "bake-test golden checksums (SKIP without the project)" bash "$ROOT/tools/check-goldens.sh"
push_step run_lane "exit status (no gate script reads a status from the end of a pipeline)" bash "$ROOT/tools/check-exit-status.sh"
# THE WORKSHOP ROW OUTSIDE UNITY (2026-12-07, critical review): the Split, Tear and Fuse on every Vehicle Lab recipe source,
# judged against the Bake Tests goldens - the only check of the fuse on real ships, and until now it ran only when the
# Bake Tests did (last 11-15; 51 editor merges later 19 of 53 sources had moved, 14 of them #320's hidden twins). The
# checksum step above sees an edited golden, not a moved count. --gate: a source re-cut since its golden is NOT JUDGED
# (that says nothing about the code being pushed); re-bless it in the Unity row. A golden is still blessed only there.
# The longest step of a push, so it starts with the drills (run_bg) and does several sources at once, each in its own
# process; on the lane, behind the guards and one source after another, it ran alone for the last 9 to 15 minutes of every push
# (until 2027-01-01). Uses the Unity compiler and reference assemblies. SKIP without the project.
push_step run_bg "Workshop golden drill (the Bake Tests' Workshop row outside Unity: split, tear and fuse recipe GLBs against their goldens; changed inputs are not judged; SKIP without the project)" env HAF_EDITOR_ROOT="$ROOT" bash "$ROOT/tools/workshop_golden_drill.sh" --gate
push_step run_lane "Workshop golden drill self-test (stand-in sources: four at once say what one after another says; a source that fails, crashes, ends silently, is killed or is moved after its verdict is never lost)" bash "$ROOT/tools/workshop_golden_drill.sh" --self-test
push_step run_lane "Unity recent projects tests (a drill's temporary project leaves Unity Hub's list and nothing else does, on a registry key of the test's own)" python "$ROOT/Tests/test_unity_recent_projects.py"
# The game drill's own statuses, without the game: a missing folder is a SKIP and never a PASS, a folder that is not the
# game's is a FAIL that names it, every pass sets its own stage (the second review of PR #312: none of it was tested).
push_step run_lane "TechRequireAll drill script tests (a missing game is a SKIP, a wrong folder a named FAIL, every pass sets its stage)" python "$ROOT/Tests/test_tech_drill_script.py"
# THE TECHREQUIREALL HOOKS AGAINST THE GAME'S OWN ASSEMBLIES (2026-11-23). The unit suite holds the pure rules
# (TechRequireAllRules); the hook bodies - the ALL rule in the state update, the locked enqueue, the cascading removal's
# guard - run only here. The 2026-11-23 review planted `names.Length < 2` -> `< 3` in StillLocked (a technology with two
# prerequisites unlocks on either one): 2,908 of 2,908 unit tests stayed green, this drill failed four checks, and no
# gate ran it. It reads the installed game's Managed folder (HK_MANAGED, default the Steam path) and needs neither Unity
# nor Blender; without the game it SKIPs.
# LAST ON THE LANE, not started beside the drills: the script builds the plugin itself (so it judges the tree being
# pushed, and a tree that does not build fails here by name), and the buffer hook drill builds the same project the
# moment the drills start - the two at once, with a recompile forced in every round, failed one round in ten on each
# other's files (the review of PR #312; in the gate the plugin's build stamp forces that recompile whenever the minute
# has turned). By the end of the lane, minutes later, nothing else builds or reads bin/Release.
# A game update that changes a hooked method fails this step, and so every push, until the hooks follow it: that is also
# when the feature is broken in the game.
push_step run_lane "TechRequireAll game drill (the hooks against the installed game's assemblies: the ALL rule, the locked enqueue and the cascading removal, with a list and without one; SKIP without the game)" bash "$ROOT/tools/tech_requires_all_game_drill.sh"
# SMALL YIELD AMOUNTS AS ICONS AGAINST THE GAME'S OWN ASSEMBLIES (2026-12-10). The unit suite holds the pure rules
# (YieldClusterRules); the hook body, the copy in and out of the game's own tile structs and our cell table as the
# game's FxComponentTextureAtlasManager reads it run only here. Six planted faults on 2026-12-10 (a cell index, the
# flags read as a slot, the game's array written, a cell of 0 x 0 pictures, another renderer's tiles recoded, a replaced
# type table not noticed) each failed it; the 0 x 0 cell and the three hook faults failed NO unit test. It runs twice,
# on .NET Framework and on Unity's 64-bit Mono (the game's runtime: the game's own compiled call of the hooked method
# is one of its checks), and SKIPs when either the game or the Unity editor is missing. After the TechRequireAll
# drill on the same lane, for its reason: both build the plugin, and never at once.
push_step run_lane "yield cluster game drill (small amounts as icons against the installed game's assemblies: the recode hook on tiles the game packed, our cell table through the game's atlas manager, the shapes the game side relies on, on .NET Framework and on Unity's Mono; SKIP without the game or the Unity editor)" bash "$ROOT/tools/yield_cluster_drill.sh"
# THE TECH SCREEN'S LINK HOOK AGAINST THE GAME'S OWN CODE (2026-12-12). The unit suite holds the pure rule
# (TechLinkRules: where a link runs between two cards); the hooks - reading the game's private link, filling its
# path struct through the game's own methods, handing a link back to the game on a failure - run only here, on the
# game's TechnologyScreen_Links.Link.RebuildCurve and RefreshViewport. The control is the game's code unhooked: its elbow, and its slanted
# line from centre to centre for two cards that are close together. Twelve planted faults on 2026-12-12 (the path not
# written back, not closed, a piece left out, the game's own links taken over, the game's code run over ours, the
# switch ignored, a failure swallowed, a link class of another shape retried, four in the rule) each failed a named
# check. ON UNITY'S 64-BIT MONO ONLY, the game's runtime: .NET Framework cannot compile the game's method (it names an
# engine call), so it SKIPs when either the game or the Unity editor is missing. After the yield cluster drill on the
# same lane, for its reason: both build the plugin, and never at once. The viewport stage reproduces the game's
# culling of a mirrored elbow that crosses the viewport, then verifies it remains visible with the hook applied, and
# holds the hook to what the game's every-frame refresh can afford: no rectangle read, nothing allocated over 334
# hidden links (the first form: 54 KB per refresh; five checks fail on it).
push_step run_lane "tech link game drill (the tech screen's link hook against the installed game's assemblies on Unity's Mono: the game's own routes untouched, close cards get the elbow or the vertical line, a failure hands the link back, the switch; SKIP without the game or the Unity editor)" bash "$ROOT/tools/tech_link_game_drill.sh"
# THE TECH SCREEN'S CARD IMAGE HOOK AGAINST THE GAME'S OWN CODE (2026-12-20). The unit suite holds the pure rule
# (TechCardArtRules: where a card's image stands for an offset) and the list's parser; the hook - finding the one image
# that stands out of the card by its anchors, writing the offset into those anchors through the game's own setters,
# putting a pooled card's image back - runs only here, entered through the game's TechnologyItem.Bind, and the place
# is then computed by the game's own layout step (UITransform.RecomputeLocalPosAndSizeWithAnchoring) and compared
# with the rule the Tech Tree window draws by. The control is the game's code unhooked on the prefab's numbers. Its
# first run found what no unit test could: with no list at all the hook allocated 22 bytes on every card bind (a
# closure made at the top of the method); a check holds that at 0, through the game's own Bind. The review added the
# card's tooltip anchor (the image's box IS where the game opens the card's tooltips) and a box with a valid sorting
# range, which the game's setter moves by itself. ON UNITY'S 64-BIT MONO ONLY, like the link drill
# and for its reason, so it SKIPs when either the game or the Unity editor is missing. After the link drill on the
# same lane: both build the plugin, and never at once.
push_step run_lane "tech card image game drill (the tech screen's card image hook against the installed game's assemblies on Unity's Mono: the game's own layout puts a moved image where the Tech Tree window draws it, pooled cards, a failure leaves the card alone, the switch, no list costs nothing; SKIP without the game or the Unity editor)" bash "$ROOT/tools/tech_card_art_game_drill.sh"
# THE NAVAL STEALTH HOOKS AGAINST THE GAME'S OWN CODE (2026-12-29). The unit suite holds the pure rules
# (NavalStealthRules: what the file means, a territory's naval and air values, which value wears a unit down); what only the
# game can show runs here: that the eleven detection reads HAF rewrites are still where they were, that the rewritten
# methods compile on the game's runtime, and that the game's own turn pass then takes the naval value from a submarine,
# the air one from a stealth plane and the regular one from a spy. The game's property engine is started for real and its own stealth methods are
# called on a small world built through its allocator; the control is the same code unhooked (both lose the same).
# A second process applies the hooks with no file: all nine rewritten methods must give the unhooked
# numbers. The planted faults it caught are listed in docs/Testing.md. ON UNITY'S
# 64-BIT MONO ONLY (the engine scans every simulation type and .NET Framework cannot load one of them), so it SKIPs
# when either the game or the Unity editor is missing. After the card image drill on the same lane: both build the
# plugin, and never at once.
push_step run_lane "naval stealth game drill (the naval and air detection values against the installed game's assemblies on Unity's Mono: the game's turn pass takes the naval value from a submarine, the air one from a stealth plane and the regular one from a spy, a unit's own line, a mixed army, a city's infrastructure, another empire leading, no file is vanilla; SKIP without the game or the Unity editor)" bash "$ROOT/tools/naval_stealth_game_drill.sh"
# A MODEL'S MESHES STORED WHEN ITS UNIT APPEARS (2027-01-01, [Buffers] LoadOnFirstUse). The unit suite holds the
# bookkeeping (LazyMeshes); this runs the hooks inside the game's own registration, load, unload and upload code. Near
# the end of the lane: it builds the plugin like the drills beside it.
push_step run_lane "load on first use game drill (the mesh hooks against the installed game's assemblies on Unity's Mono: a held model gets its skeleton number and no mesh, its unit's appearance stores the meshes, the game's own skeletons and props are untouched, a second game in one run; SKIP without the game or the Unity editor)" bash "$ROOT/tools/lazy_meshes_game_drill.sh"
# THE CAMERA AND YIELD ICON HOOKS AGAINST THE GAME'S OWN CODE (on the push since 2027-01-01; until then in the Unity mode, which
# only a person starts). The unit suite holds the geometry and the side-file; the hooks - the view kept over save, quit and load,
# free map rotation, the icons turned with the map - run only here, on the game's camera code with a real Camera. A review of
# 2027-01-01 planted faults in them: the unit suite passed, this drill failed by name. It boots Unity on a
# temporary project, takes that project out of Unity Hub's list again, and SKIPs without the game or the editor. Last on the
# lane: it builds the plugin like the drills before it.
push_step run_lane "map view and rotation game drill (the camera and yield icon hooks against the installed game's assemblies in a temporary Unity project: the view comes back after save, quit and load, a full circle, face north, a cinematic, the icons turn along; SKIP without the game or the Unity editor)" bash "$ROOT/tools/camera_view_game_drill.sh"

# ==== THE UNITY MODE (HAF_GATE=unity; 2026-12-21, review 8) ====
# (The map view drill moved from here to the push on 2027-01-01.)
# Twenty Unity drills and the .max reader drill ran only when someone typed their names: review 8 found 21 of 45 drills
# wired to no gate, five of the eight that month's features added among them, and planted defects that only those
# drills would have failed. They are too slow and too heavy for the push (each boots Unity on a throwaway project; the
# window drills move real windows and restore the user's saved places; the .max drills read the model folders), so they
# run here, ON THE LANE, ONE AFTER ANOTHER: never two Unity editors from this mode at once. tools/check-drill-wiring.py
# (a push step) fails a tools/*drill*.sh that no gate step and no CI job names, so the next drill cannot be forgotten.
# Left out, said: parity_row_unity_drill.sh runs here as --self-test only - its full form runs the parity gate, which
# takes the lock this mode holds (the parity row itself is the Bake Tests' parity row).
unity_step run_lane "Animation Lab previews (Unity)" bash "$ROOT/tools/animationlab_unity_drill.sh"
unity_step run_lane "bake commit safety on real files (Unity)" bash "$ROOT/tools/bake_commit_unity_drill.sh"
unity_step run_lane "Bake Tests runner kernel (Unity)" bash "$ROOT/tools/bake_tests_kernel_unity_drill.sh"
unity_step run_lane "definition lists and their caches (Unity)" bash "$ROOT/tools/definition_caches_unity_drill.sh"
unity_step run_lane "empire flag tint bake step (Unity)" bash "$ROOT/tools/flag_tint_unity_drill.sh"
unity_step run_lane ".max reader on every .max of HAF_MAX_ROOTS (SKIP without them)" bash "$ROOT/tools/max_drill.sh"
unity_step run_lane ".max door in Unity (SKIP without the .max files)" bash "$ROOT/tools/max_unity_drill.sh"
unity_step run_lane "Nation Flags window (Unity)" bash "$ROOT/tools/nation_flags_unity_drill.sh"
unity_step run_lane "parity row verdicts and cancellation (Unity; --self-test, no Blender)" bash "$ROOT/tools/parity_row_unity_drill.sh" --self-test
unity_step run_lane "rig_anim native import against Blender's (Unity; SKIP without Blender)" bash "$ROOT/tools/riganim_unity_import_drill.sh"
unity_step run_lane "Tech Requires All window (Unity, a real window; the user's saved place restored)" bash "$ROOT/tools/tech_requires_all_unity_drill.sh"
unity_step run_lane "Units window layout (Unity)" bash "$ROOT/tools/unit_table_unity_drill.sh"
unity_step run_lane "vehicle source guard (Unity)" bash "$ROOT/tools/vehicle_source_guard_unity_drill.sh"
unity_step run_lane "Vehicle Lab filters (Unity)" bash "$ROOT/tools/vehiclelab_filter_unity_drill.sh"
unity_step run_lane "Vehicle Lab Save (Unity)" bash "$ROOT/tools/vehiclelab_save_unity_drill.sh"
unity_step run_lane "Vehicle Lab stale probe Generate (Unity; SKIP without the model)" bash "$ROOT/tools/vehiclelab_stale_probe_unity_drill.sh"
unity_step run_lane "Vehicle Lab Verify report place (Unity, a real window; SKIP on one screen)" bash "$ROOT/tools/vehiclelab_verify_place_unity_drill.sh"
unity_step run_lane "Vehicle Generate in Unity (the Lab's Generate, C# and its seams)" bash "$ROOT/tools/vehiclerig_unity_generate_drill.sh"
unity_step run_lane "Model Workshop group ticks (Unity)" bash "$ROOT/tools/workshop_ticks_unity_drill.sh"
unity_step run_lane "Yield Icons window (Unity)" bash "$ROOT/tools/yield_icons_editor_unity_drill.sh"

run_lane_go
run_bg_wait

verdict; exit $?
