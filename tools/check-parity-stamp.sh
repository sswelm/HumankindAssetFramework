#!/usr/bin/env bash
# check-parity-stamp.sh — the push's memory of the last Blender-parity PASS (2026-10-31).
#
# WHY THIS EXISTS. Since 2026-10-30 (PR #222) the push runs no parity drill: the drills that hold the C# ports to
# Blender's own output run only in the parity mode (HAF_GATE=parity: tools/blender_parity.sh, the Bake Tests row).
# Nothing then connected the two: a ported script or its C# port could change and be pushed, and the gate stayed green
# with its parity claim untested, in silence (the 2026-10-31 review, P1 "nothing enforces parity"). This guard closes
# that gap WITHOUT Blender in the push: the parity mode, when it PASSES with every drill run, writes tools/parity-stamp.txt
# - a digest of the blob ids of every file the parity drills compile, run or read, as they are in the working tree - and
# the push compares that digest with the same files as they are now. Equal: the ports were held to Blender as they are.
# Not equal: the push SKIPS the claim and names the covered files that changed since, and the verdict treats a SKIP as a
# FAIL unless HAF_ALLOW_SKIP=1 says, meaning it, that the push goes without the parity claim. The parity mode takes the
# digest BEFORE its drills start and the write refuses a different one: a covered file edited during the run is not
# what the drills tested, and gets no stamp.
#
# NOT BY HAND (2026-12-21, review 8). Until this date `--write` with no argument wrote a current stamp from any shell:
# a STALE stamp became a PASS with no drill run, and the stamp said "oracle live" whatever ran. The write now needs the
# parity run's PASS RECORD (HAF_PARITY_PASS: a file tools/check.sh's verdict writes after a full PASS): the digest taken
# before the drills, equal to the one given and to the files as they are; the gate's pid, which must hold the gate lock
# at the time of the write; and the oracle and the Blender the drills ran with, which the stamp records. This refuses
# a shortcut, not a forgery: a person who fakes a lock and a record has written the stamp on purpose.
# WHAT THE STAMP CANNOT PROVE, said (2026-12-26, review 9): that the parity run happened - it is a text file in the
# repository, and after an edit to a covered file, replacing its `digest` line by the output of `--digest` makes the push's
# check PASS; it keeps an honest author from forgetting the run, and is no evidence against one who writes it by hand.
#
# WHAT RAN, AND WITH WHICH BLENDER (2026-12-26, review 9). Until this date the stamp held the Blender's folder and nothing
# about the population: the newest `Blender*` folder is the oracle (tools/blender_oracle.sh), so an upgrade changed the
# oracle in silence, and a run under a lower VEHICLERIG_MAX_MB or on a smaller project wrote the same stamp as a full one.
# The stamp now also carries
#   blender_version <x.y.z> <build hash>   what `blender --version` of the run's Blender printed, asked once, at the write
#   blender_exe <bytes> <mtime>            the executable's size and time, checked before and after the parity run
#   population vehicle_rig recipes <run>/<found> capped <n> fixtures <jobs> cap <all|<n>MB>
#                                          the vehicle_rig drill's own `POPULATION` line, carried by the gate's pass record
# and the write refuses a pass record without that population or a Blender that gives no version. THE PUSH NEVER FAILS ON
# THEM - the stamp is a true record of the run that wrote it - it says so in one NOTE line each: a stamp that predates the
# lines, a run under a cap, no Blender on this machine, or an executable that differs from the one recorded.
# The push compares file identity, size and time. Only the parity run executes Blender to get a version.
#
# THE COVERED SET is derived from the drills, not hand-listed, and followed transitively: every parity_step drill in
# tools/check.sh is read for the paths it names under editor/ and tools/ ($E/..., $ROOT/editor/..., $WROOT/tools/...,
# Tools~/...); every tools/<folder> a path names contributes all its tracked files (fixtures, dumps, jobs, the oracle's
# oracle.py beside tools/blender_oracle.sh); every Blender script under editor/Tools~ contributes the scripts it names by
# file name; and every .sh or .py so reached is read the same way, until nothing new appears. Only TRACKED files count;
# each is hashed as git would store it (git hash-object, the clean filter applied), so a checkout with CRLF and one with
# LF agree (the lesson of PR #220). A referenced path under editor/ or tools/ that is NOT tracked fails the guard: either
# the drill is broken or this parser read a token wrong - both need a look. Anchors (rig_anim.py, vehicle_rig.py,
# BlenderRigAnim.cs, GlbReader.cs, hafkernels.dll, oracle.py) must be in the set, or the parser has decayed and the guard
# FAILS rather than guards nothing.
#
# What it cannot see, said: the inputs that live OUTSIDE this repository (the saved recipes, the registry's GLB sources
# and the fixtures' sample files in the Unity project) are not in the digest; a recipe change does not stale the stamp.
#
# The pre-push hook exports GIT_DIR and GIT_WORK_TREE; inherited, they make every git command of the self-test's clone
# act on the AUTHOR'S repository (2026-10-31: a stray "stamp" commit, the repo's identity overwritten, a dirty checkout,
# found by the review of PR #228). They are dropped here, first thing, and the self-test proves the author's repository
# is as it found it.
#
#   bash tools/check-parity-stamp.sh                the push's step: 0 current, 3 stale or missing (SKIP), 1 broken, 2 error
#   bash tools/check-parity-stamp.sh --digest       "<digest> <files>" of the covered files as they are now
#   HAF_PARITY_PASS=<record> bash tools/check-parity-stamp.sh --write <digest taken before the run>
#                                                   the parity mode's PASS (tools/check.sh's verdict only)
#   bash tools/check-parity-stamp.sh --list         the covered files, one per line
#   bash tools/check-parity-stamp.sh --notes        only the NOTE lines of the stamp as it is (no covered set built): what
#                                                   the push's step prints under its PASS
#   bash tools/check-parity-stamp.sh --self-test    in a shared clone: current, changed covered files refused, an uncovered
#                                                   one ignored, no stamp refused, a change during the run refused, a
#                                                   write without the run's pass record refused; the version and
#                                                   population lines written, required, and noted on the push
set -uo pipefail
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_PREFIX GIT_COMMON_DIR
ROOT="$(cd "$(dirname "$0")/.." && pwd)" || exit 2
cd "$ROOT" || exit 2
STAMP="tools/parity-stamp.txt"
MODE="${1:-check}"

# ---- the covered set --------------------------------------------------------------------------------------------------
drills() {  # the parity drills as tools/check.sh runs them: tools/<name>.sh
  grep -E '^parity_step run_(bg|lane) ' tools/check.sh | grep -oE '"\$ROOT/tools/[A-Za-z0-9_.-]+\.sh"' | tr -d '"' | sed 's#^\$ROOT/##' | sort -u
}
refs_of() {  # <a .sh or .py file>: the editor/ and tools/ paths its text names (the drills spell them $E/, $ROOT/editor/, $WROOT/tools/, Tools~/)
  grep -oE '(\$E|\$ROOT/editor|\$WROOT/editor|\$ROOT/tools|\$WROOT/tools|Tools~)/[A-Za-z0-9_~/.-]+' "$1" \
    | sed -e 's#^\$E/#editor/#' -e 's#^\$W\?ROOT/##' -e 's#^Tools~/#editor/Tools~/#' | sort -u
}
expand() {  # <a covered file> -> the files it brings in, one per line (one grep per file, one git for its folders: forks are slow here)
  local p="$1" r n folders=""
  case "$p" in *.sh|*.py) ;; *) return 0;; esac
  [ -f "$p" ] || return 0
  for r in $(refs_of "$p"); do
    case "$r" in */) continue;; esac
    [ -d "$r" ] || echo "$r"                          # a bare folder reference (a compiler's search directory) is not a file
    [[ "$r" =~ ^tools/[A-Za-z0-9_-]+ ]] && [ -d "${BASH_REMATCH[0]}" ] && folders="$folders ${BASH_REMATCH[0]}"
  done
  [ -z "$folders" ] || git ls-files -- $folders         # every tracked file of each tools/<folder> a path names
  case "$p" in editor/Tools~/*.py)                    # a Blender script names its helpers by file name (rig_anim.py: rig_anim_glb.py)
    for n in $(grep -oE '[A-Za-z0-9_]+\.py' "$p" | sort -u); do [ -f "editor/Tools~/$n" ] && echo "editor/Tools~/$n"; done;;
  esac
  return 0
}
covered() {  # every file a parity drill compiles, runs or reads, followed to a fixed point; MISSING-DRILL rows for a drill that is gone
  local all d p new; local -A scanned=()
  all="$(mktemp)" || return 2
  for d in $(drills); do [ -f "$d" ] && echo "$d" >> "$all" || echo "MISSING-DRILL $d" >> "$all"; done
  while :; do
    new=0
    for p in $(grep -v '^MISSING-DRILL' "$all" | sort -u); do
      [ -z "${scanned[$p]:-}" ] || continue
      scanned[$p]=1; expand "$p" >> "$all"; new=1
    done
    [ "$new" -eq 1 ] || break
  done
  sort -u "$all"; rm -f "$all"
}
untracked_refs() {  # <covered list file>: referenced paths that git does not track (parser or drill trouble); one git, not one per file
  local list="$1"
  grep '^MISSING-DRILL' "$list"
  comm -23 <(grep -v '^MISSING-DRILL' "$list" | sort -u) <(git ls-files -- $(grep -v '^MISSING-DRILL' "$list") | sort -u)
}
digest_of() {  # <covered list file> -> "digest files": the working tree's blob ids (git hash-object: filters applied, as git would store them)
  local list="$1" ids rows n
  ids="$(git hash-object --stdin-paths < "$list")" || return 2
  rows="$(paste -d ' ' <(printf '%s\n' "$ids") "$list")"
  n=$(grep -c . "$list")
  printf '%s\n' "$rows" | sha256sum | awk -v n="$n" '{ print $1, n }'
}
ANCHORS="editor/Tools~/rig_anim.py editor/Tools~/vehicle_rig.py editor/Tools~/deploy_convert.py editor/Tools~/prep_model.py
         editor/BlenderRigAnim.cs editor/BlenderVehicleRig.cs editor/BlenderDeploy.cs editor/GlbReader.cs editor/Plugins/x86_64/hafkernels.dll
         tools/riganim-drill/riganim_fixtures.py tools/vehiclerig-drill/vehiclerig_fixtures.py tools/blender_oracle.sh tools/blender-oracle/oracle.py"

build_list() {  # -> LIST (a temp file of covered paths); FAILs on a decayed parser or an untracked reference
  LIST="$(mktemp)" || exit 2
  covered > "$LIST" || { echo "FAIL — cannot derive the covered set"; exit 1; }
  local bad; bad="$(untracked_refs "$LIST")"
  if [ -n "$bad" ]; then
    printf 'FAIL — a parity drill references a path git does not track (a broken drill, or this guard read a token wrong):\n'
    printf '  %s\n' $bad; exit 1
  fi
  local a missing=""
  for a in $ANCHORS; do grep -qxF "$a" "$LIST" || missing="$missing $a"; done
  if [ -n "$missing" ]; then
    printf 'FAIL — the covered set lost an anchor the parity drills are known to compile or run; the parser of this guard has decayed:%s\n' "$missing"; exit 1
  fi
  local n; n=$(grep -c . "$LIST")
  [ "$n" -ge 100 ] || { echo "FAIL — only $n covered files derived; the parity drills compile far more (the parser of this guard has decayed)"; exit 1; }
}
stamp_field() { awk -v k="$1" '$1 == k { sub(/\r$/, "", $2); print $2 }' "$STAMP"; }   # the stamp may check out with CRLF
stamp_at() {  # the stamp's commit for a message: 12 characters, and "+dirty" kept (a stamp written from uncommitted edits says so)
  local c; c="$(stamp_field commit)"
  case "$c" in *+dirty) printf '%s+dirty' "${c:0:12}";; *) printf '%s' "${c:0:12}";; esac
}
record_field() { awk -v k="$1" '$1 == k { sub(/\r$/, ""); sub(/^[^ ]+ /, ""); print; exit }' "$HAF_PARITY_PASS"; }
# ---- what ran, and with which Blender (review 9) ------------------------------------------------------------------------
stamp_line() { awk -v k="$1" '$1 == k { sub(/\r$/, ""); sub(/^[^ ]+ /, ""); print }' "$STAMP"; }   # every line of that key, whole: a path has spaces
# the vehicle_rig drill's population as tools/vehiclerig_drill.sh prints it after `POPULATION ` (Tests/test_parallel_gate.py
# holds the drill's line to this pattern)
POP_RE='^vehicle_rig recipes [0-9]+/[0-9]+ capped [0-9]+ fixtures [0-9]+ cap (all|[0-9]+(\.[0-9]+)?MB)$'
record_population() {  # the vehicle drill must supply one consistent count
  local line
  line="$(awk '$1 == "population" && $2 == "vehicle_rig" { sub(/\r$/, ""); sub(/^[^ ]+ /, ""); print }' "$HAF_PARITY_PASS")"
  [[ "$line" =~ $POP_RE ]] || return 1
  awk '{ split($3, recipes, "/"); exit !(recipes[1] > 0 && $7 > 0 && recipes[1] + $5 <= recipes[2] &&
         ($9 == "all" ? $5 == 0 : $9 + 0 > 0)) }' <<< "$line"
}
blender_version_of() {  # <exe> -> "<x.y.z> <build hash>" as `--version` prints them; 1 when it gives no version (one process start)
  local exe="$1" out version hash
  [ -n "$exe" ] && [ -x "$exe" ] || return 1
  out="$(timeout -k 5 60 "$exe" --version 2>/dev/null)" || return 1
  out="${out//$'\r'/}"
  version="$(awk '$1 == "Blender" && NF >= 2 { print $2; exit }' <<< "$out")"
  hash="$(awk '$1 == "build" && $2 == "hash:" && NF >= 3 { print $3; exit }' <<< "$out")"
  [[ "$version" =~ ^[0-9]+(\.[0-9A-Za-z]+)+$ ]] || return 1
  printf '%s %s\n' "$version" "${hash:-nohash}"
}
exe_mark() { stat -Lc '%s %Y' "$1" 2>/dev/null; }
found_blender() {  # the Blender a parity run would use now (tools/blender_oracle.sh's rule; BLENDER=<exe> overrides); nothing when there is none
  ( BLENDER="${BLENDER:-}"; . "$ROOT/tools/blender_oracle.sh" >/dev/null 2>&1 && oracle_find_blender
    [ -n "${BLENDER:-}" ] && [ -x "$BLENDER" ] && printf '%s\n' "$BLENDER" )
}
stamp_notes() {  # the NOTE lines of a stamp: what it records beyond the digest, beside this machine. Never a FAIL
  local version pop line exe recorded
  version="$(stamp_line blender_version)"; pop="$(stamp_line population)"
  if [ -z "$version" ] || [ -z "$pop" ]; then
    printf 'NOTE — this parity stamp predates its blender_version and population lines (2026-12-26): it does not say which Blender build its run held the ports to, nor how many recipes. The next parity run records both.\n'
    return 0
  fi
  while IFS= read -r line; do
    case "$line" in *" cap "*MB) printf 'NOTE — the parity run behind this stamp ran under a size cap (%s): the recipes over it were NOT held to Blender. `bash tools/blender_parity.sh` without VEHICLERIG_MAX_MB runs every recipe.\n' "$line";; esac
  done <<< "$pop"
  exe="$(found_blender)"
  if [ -z "$exe" ]; then
    printf 'NOTE — no Blender found on this machine (BLENDER=<exe>), so the stamp'"'"'s Blender %s was not compared with one here.\n' "$version"
    return 0
  fi
  # the same file as at the stamp - path, size and time: the push starts no Blender
  # -ef, not the path's text: the Bake Tests row records `C:/Program Files/...` and a push finds `/c/Program Files/...` -
  # compared as text that stamp made EVERY push start Blender (the review of this change, 2026-12-26)
  recorded="$(stamp_line blender)"
  if [ "$exe" -ef "$recorded" ] && [ "$(exe_mark "$exe")" = "$(stamp_line blender_exe)" ]; then return 0; fi
  printf 'NOTE — the parity stamp was held to Blender %s (%s); the executable found here differs from the recorded file (%s). Run `bash tools/blender_parity.sh` to verify it.\n' \
    "$version" "$recorded" "$exe"
  return 0
}
LOCK="${HAF_GATE_LOCK:-${TEMP:-${TMP:-/tmp}}/haf-gate.lock}"   # tools/check.sh's lock, by its rule
not_by_hand() {  # <digest given>: the parity run's pass record, or a refusal that says why (before the covered set is built: cheap)
  local why="" pid
  if [ -z "${HAF_PARITY_PASS:-}" ] || [ ! -f "$HAF_PARITY_PASS" ]; then why="no pass record (HAF_PARITY_PASS names none)"
  elif [ -z "$1" ]; then why="no digest taken before the drills was given"
  elif [ "$(record_field pass)" != "$1" ]; then why="the pass record is for digest $(record_field pass | cut -c1-12), not ${1:0:12}"
  elif pid="$(record_field gatepid)"; ! [[ "$pid" =~ ^[0-9]+$ ]] || ! grep -q "pid $pid\$" "$LOCK/holder" 2>/dev/null; then why="the pass record's gate (pid $pid) does not hold the gate lock ($LOCK)"
  elif ! runs_blender "$(record_field oracle)"; then why="the pass record must be from a run with HAF_ORACLE=live or record"
  elif ! record_population; then why="the pass record does not say what the vehicle_rig drill ran (one \`population vehicle_rig recipes <run>/<found> capped <n> fixtures <jobs> cap <all|<n>MB>\` line: the drill's POPULATION line, carried by tools/check.sh)"
  fi
  [ -n "$why" ] || return 0
  printf 'FAIL — the parity stamp is written by the parity run that passed, not by hand: %s. Run `bash tools/blender_parity.sh` (or the Bake Tests row "Do the C# ports still match Blender?").\n' "$why"
  return 1
}
runs_blender() { [ "$1" = live ] || [ "$1" = record ]; }
changed_since() {  # the covered files that differ from the stamp's commit; "?" when that commit is not in this clone
  local at; at="$(stamp_field commit | sed 's/+dirty$//')"
  if ! { [ -n "$at" ] && git cat-file -e "$at^{commit}" 2>/dev/null; }; then echo "?"; return 0; fi
  git diff --name-only "$at" -- $(cat "$LIST") 2>/dev/null | sort -u
}
remedy() { printf 'Run `bash tools/blender_parity.sh` (or the Bake Tests row "Do the C# ports still match Blender?"), commit the stamp it writes, and push again; or, meaning it: HAF_ALLOW_SKIP=1 git push\n'; }

case "$MODE" in
  --list) build_list; cat "$LIST"; rm -f "$LIST"; exit 0;;
  --digest) build_list; digest_of "$LIST"; rc=$?; rm -f "$LIST"; exit $rc;;
  --notes) [ -f "$STAMP" ] || { echo "FAIL — no parity stamp ($STAMP)"; exit 2; }; stamp_notes; exit 0;;
  --write)
    before="${2:-}"
    not_by_hand "${before%% *}" || exit 1
    # the Blender the run used, asked for its version and build once, here (review 9): the folder's name says neither
    blender="$(record_field blender)"
    bmark="$(record_field blender_exe)"
    same_blender() { [ -n "$bmark" ] && [ "$bmark" = "$(exe_mark "$blender")" ]; }
    blender_changed() { printf 'FAIL — the Blender executable changed DURING the parity run or its initial size and time were unavailable (%s). No stamp is written.\n' "$blender"; }
    same_blender || { blender_changed; exit 1; }
    bversion="$(blender_version_of "$blender")" || {
      printf 'FAIL — the parity stamp records the Blender build its run was held to, and the Blender the pass record names gave no version (`%s --version`). No stamp is written.\n' "$blender"; exit 1; }
    same_blender || { blender_changed; exit 1; }
    build_list
    read -r dg n < <(digest_of "$LIST") || exit 2
    if [ "${before%% *}" != "$dg" ]; then
      printf 'FAIL — a covered file changed DURING the parity run (digest %s before the drills, %s now): the drills tested the old text, so no stamp is written. Run the parity mode again on the files as they are:\n' "${before:0:12}" "${dg:0:12}"
      git diff --name-only -- $(cat "$LIST") | sed 's/^/  /'
      rm -f "$LIST"; exit 1
    fi
    commit="$(git rev-parse HEAD 2>/dev/null || echo unknown)"
    git diff --quiet HEAD -- $(cat "$LIST") 2>/dev/null || commit="$commit+dirty"
    was=""; [ ! -f "$STAMP" ] || was="$(stamp_line blender_version)"   # the build the stamp being replaced was held to
    {
      printf '# tools/parity-stamp.txt - written by tools/check.sh after a PASS of the parity mode (HAF_GATE=parity:\n'
      printf '# tools/blender_parity.sh or the Bake Tests row), not by hand. The digest is over the blob ids of every file\n'
      printf '# the parity drills compile, run or read (tools/check-parity-stamp.sh --list); the push compares it.\n'
      printf '# blender_version, blender_exe and population say which Blender build that run used and what the vehicle_rig\n'
      printf '# drill ran. What this file cannot prove: that the run happened - a digest line edited by hand passes the push.\n'
      printf 'digest %s\nfiles %s\ncommit %s\ndate %s\noracle %s\nblender %s\nblender_version %s\nblender_exe %s\n' "$dg" "$n" "$commit" "$(date -u +%Y-%m-%dT%H:%M:%SZ)" \
        "$(record_field oracle)" "$blender" "$bversion" "$bmark"
      awk '$1 == "population" { sub(/\r$/, ""); print }' "$HAF_PARITY_PASS"
      printf 'gate %s\n' "$(record_field gate)"
    } > "$STAMP" || { echo "FAIL — cannot write $STAMP"; rm -f "$LIST"; exit 2; }
    printf 'parity stamp written: %s covered files, digest %s, at %s, Blender %s, %s (commit the stamp with the change it covers)\n' "$n" "${dg:0:12}" "$commit" "$bversion" "$(stamp_line population | paste -sd';' -)"
    [ -z "$was" ] || [ "$was" = "$bversion" ] || printf 'NOTE — the oracle changed: the stamp this one replaces was held to Blender %s, this run to Blender %s.\n' "$was" "$bversion"
    rm -f "$LIST"; exit 0;;
  --self-test)
    TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-parity-stamp.XXXXXXXXXX")" || exit 2
    trap 'rm -rf "$TMPD"' EXIT
    # the author's repository as the self-test found it: HEAD, the working tree's status, the identity - compared at the end
    author_state() { printf '%s\n%s\n%s %s\n' "$(git -C "$ROOT" rev-parse HEAD)" "$(git -C "$ROOT" status --porcelain=v1 --untracked-files=no)" "$(git -C "$ROOT" config user.name)" "$(git -C "$ROOT" config user.email)"; }
    found="$(author_state)"
    git clone --quiet --shared --no-hardlinks "$ROOT" "$TMPD/repo" || { echo "FAIL — cannot clone for the self-test"; exit 2; }
    # the clone carries HEAD; the guard and the gate under test are the working tree's
    cp tools/check-parity-stamp.sh tools/check.sh "$TMPD/repo/tools/" || exit 2
    # the hook's environment, deliberately: the guard under test must drop these, or every git below acts on the author's repository
    export GIT_DIR="$(git -C "$ROOT" rev-parse --absolute-git-dir)" GIT_WORK_TREE="$ROOT"
    cd "$TMPD/repo" || exit 2
    guard() { bash tools/check-parity-stamp.sh "$@"; }
    # the parity run's pass record and a gate lock held by "its" pid, both the self-test's own (never the real lock:
    # this self-test runs inside the push gate, which holds that one)
    export HAF_GATE_LOCK="$TMPD/lock"; mkdir -p "$HAF_GATE_LOCK"; printf '00:00  self-test  pid 424242\n' > "$HAF_GATE_LOCK/holder"
    # A STAND-IN BLENDER (review 9): the write asks the run's Blender for its version and the push compares the one it
    # finds, so the self-test brings its own - no real Blender is started here, in the push gate or in CI. It prints what
    # `blender --version` prints and leaves a mark each time it is started.
    fake_blender() {  # <version> <build hash> [<padding>]: the stand-in; the padding makes it another FILE that prints the same
      printf 'Blender %s\n\tbuild date: 2026-01-01\n\tbuild time: 00:00:00\n\tbuild hash: %s\n\tbuild platform: self-test\n' "$1" "$2" > "$TMPD/blender-version.txt"
      printf '#!/usr/bin/env bash\necho started >> "$(dirname "$0")/blender-starts"\ncat "$(dirname "$0")/blender-version.txt"\n# %s\n' "${3:-}" > "$TMPD/blender"
      chmod +x "$TMPD/blender"
    }
    starts() { grep -c . "$TMPD/blender-starts" 2>/dev/null || true; }
    fake_blender 9.8.7 abc123def456
    export BLENDER="$TMPD/blender"
    POPULATION="vehicle_rig recipes 3/4 capped 0 fixtures 5 cap all"
    passed_write() {  # <digest before>: the write as tools/check.sh's verdict makes it
      printf 'pass %s\ngate parity\ngatepid 424242\noracle live\nblender %s\nblender_exe %s\npopulation %s\n' \
        "${1%% *}" "$BLENDER" "$(exe_mark "$BLENDER")" "$POPULATION" > "$TMPD/record"
      HAF_PARITY_PASS="$TMPD/record" guard --write "$1"
    }
    in_clone() { env -u GIT_DIR -u GIT_WORK_TREE git -c core.safecrlf=false -c user.email=parity@self.test -c user.name=parity-self-test "$@"; }
    [ "$(in_clone rev-parse --show-toplevel)" != "$(git -C "$ROOT" rev-parse --show-toplevel)" ] || { echo "FAIL — self-test: the clone's git is the author's repository"; exit 1; }
    rc_of() { guard > "$TMPD/out" 2>&1; echo $?; }
    expect() {  # <case> <want rc> <got rc> [<needle in output>]
      local case="$1" want="$2" got="$3" needle="${4:-}"
      if [ "$got" != "$want" ] || { [ -n "$needle" ] && ! grep -qF -- "$needle" "$TMPD/out"; }; then
        printf 'FAIL — self-test %s: wanted rc %s%s, got rc %s:\n' "$case" "$want" "${needle:+ and \"$needle\"}" "$got"; sed 's/^/    /' "$TMPD/out"; exit 1
      fi
      printf 'PASS self-test %s (rc %s)\n' "$case" "$got"
    }
    quiet() {  # <case>: the last guard run printed no NOTE line
      if grep -q '^NOTE' "$TMPD/out"; then printf 'FAIL — self-test %s: a NOTE where none was due:\n' "$1"; sed 's/^/    /' "$TMPD/out"; exit 1; fi
      printf 'PASS self-test %s (no NOTE)\n' "$1"
    }
    notes_rc() { guard --notes > "$TMPD/out" 2>&1; echo $?; }
    passed_write "$(guard --digest)" > "$TMPD/out" 2>&1 || { echo "FAIL — self-test cannot write the stamp:"; cat "$TMPD/out"; exit 1; }
    grep -qx 'oracle live' tools/parity-stamp.txt && grep -qxF "blender $TMPD/blender" tools/parity-stamp.txt \
      || { echo "FAIL — self-test: the stamp does not carry the pass record's oracle and Blender:"; cat tools/parity-stamp.txt; exit 1; }
    # what ran, and with which Blender (review 9): the version and build hash the run's Blender printed, that file's size
    # and time, and the drill's population line as the pass record carried it
    grep -qx 'blender_version 9.8.7 abc123def456' tools/parity-stamp.txt && grep -qxE 'blender_exe [0-9]+ [0-9]+' tools/parity-stamp.txt \
      && grep -qxF "population $POPULATION" tools/parity-stamp.txt \
      || { echo "FAIL — self-test: the stamp does not carry the Blender's version and build, its file's mark and the population:"; cat tools/parity-stamp.txt; exit 1; }
    [ "$(starts)" = 1 ] || { echo "FAIL — self-test: the write started the run's Blender $(starts) times for its version, not once"; exit 1; }
    printf 'PASS self-test the stamp carries the Blender version and build, and the population\n'
    in_clone add -A tools && in_clone commit -q -m "stamp" || exit 2
    expect "a fresh stamp is current" 0 "$(rc_of)" "parity stamp current"
    quiet "a current stamp held to the Blender found here says nothing more"
    [ "$(starts)" = 1 ] || { echo "FAIL — self-test: the push's check started Blender ($(starts) starts) though the file the stamp names is unchanged"; exit 1; }
    printf 'PASS self-test the push starts no Blender while the stamp'"'"'s Blender file is unchanged\n'
    for touched in editor/Tools~/rig_anim.py editor/BlenderVehicleRig.Stage5.cs tools/vehiclerig-drill/vehiclerig_fixtures.py tools/blender-oracle/oracle.py; do
      printf '\n# self-test touch\n' >> "$touched"
      expect "a changed covered file is named ($touched)" 3 "$(rc_of)" "$touched"
      in_clone checkout -q HEAD -- "$touched"
    done
    printf '\nself-test touch\n' >> README.md
    expect "an uncovered file leaves the stamp current" 0 "$(rc_of)" "parity stamp current"
    in_clone checkout -q HEAD -- README.md
    # a covered file edited DURING a parity run: the digest taken before the drills differs from the one at the write
    before="$(guard --digest)" || exit 2
    printf '\n# self-test touch\n' >> editor/Tools~/vehicle_rig.py
    passed_write "$before" > "$TMPD/out" 2>&1; rc=$?
    expect "a change during the run gets no stamp" 1 "$rc" "changed DURING the parity run"
    grep -qF "editor/Tools~/vehicle_rig.py" "$TMPD/out" || { echo "FAIL — self-test: the file changed during the run is not named"; cat "$TMPD/out"; exit 1; }
    in_clone checkout -q HEAD -- editor/Tools~/vehicle_rig.py
    # ... and this second run used ANOTHER Blender build than the stamp it replaces: written, and said (review 9)
    fake_blender 9.8.8 0123456789ab
    passed_write "$before" > "$TMPD/out" 2>&1; rc=$?
    expect "the same digest before and after writes" 0 "$rc" "parity stamp written"
    grep -qF 'NOTE — the oracle changed: the stamp this one replaces was held to Blender 9.8.7 abc123def456, this run to Blender 9.8.8 0123456789ab.' "$TMPD/out" \
      && grep -qx 'blender_version 9.8.8 0123456789ab' tools/parity-stamp.txt \
      || { echo "FAIL — self-test: a parity run on another Blender build than the last stamp's did not say so, or did not record it:"; cat "$TMPD/out" tools/parity-stamp.txt; exit 1; }
    printf 'PASS self-test a run on another Blender build than the replaced stamp'"'"'s says the oracle changed\n'
    # NOT BY HAND (review 8): every shortcut to a current stamp refused, the stamp left byte for byte as it was. The
    # refusal comes before the covered set is built, so stand-in digests do: no guard run here derives the set
    now="1111111111111111111111111111111111111111111111111111111111111111 150"
    cp tools/parity-stamp.txt "$TMPD/stale-stamp"
    guard --write > "$TMPD/out" 2>&1; rc=$?
    expect "a write by hand, no record, is refused" 1 "$rc" "not by hand: no pass record"
    guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
    expect "a write by hand with a digest, no record, is refused" 1 "$rc" "not by hand: no pass record"
    printf 'pass %s\ngatepid 424242\n' "2222222222222222222222222222222222222222222222222222222222222222" > "$TMPD/record"
    HAF_PARITY_PASS="$TMPD/record" guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
    expect "a record for another digest is refused" 1 "$rc" "the pass record is for digest"
    printf 'pass %s\ngatepid 999999\n' "${now%% *}" > "$TMPD/record"
    HAF_PARITY_PASS="$TMPD/record" guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
    expect "a record whose gate holds no lock is refused" 1 "$rc" "does not hold the gate lock"
    printf 'pass %s\ngatepid 424242\noracle replay\n' "${now%% *}" > "$TMPD/record"
    HAF_PARITY_PASS="$TMPD/record" guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
    expect "a replay cannot write a stamp" 1 "$rc" "HAF_ORACLE=live or record"
    # WHAT RAN IS PART OF THE RECORD (review 9): no population line, a malformed one, two of them, and a Blender that
    # gives no version are each refused - a stamp that cannot say what its run held to Blender is not written
    live_record() {
      printf 'pass %s\ngate parity\ngatepid 424242\noracle live\nblender %s\nblender_exe %s\n' \
        "${now%% *}" "$1" "$(exe_mark "$1")" > "$TMPD/record"
      shift
      [ $# -eq 0 ] || printf 'population %s\n' "$@" >> "$TMPD/record"
    }
    live_record "$TMPD/blender"
    HAF_PARITY_PASS="$TMPD/record" guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
    expect "a record without the drill's population is refused" 1 "$rc" "does not say what the vehicle_rig drill ran"
    live_record "$TMPD/blender" "vehicle_rig recipes 3 of 4"
    HAF_PARITY_PASS="$TMPD/record" guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
    expect "a record with a malformed population is refused" 1 "$rc" "does not say what the vehicle_rig drill ran"
    live_record "$TMPD/blender" "$POPULATION" "vehicle_rig recipes 1/4 capped 3 fixtures 5 cap 1MB"
    HAF_PARITY_PASS="$TMPD/record" guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
    expect "a record with two populations of the one drill is refused" 1 "$rc" "does not say what the vehicle_rig drill ran"
    for bad_population in "0/0 capped 0 fixtures 5 cap all" "99/3 capped 0 fixtures 5 cap all" \
                          "3/4 capped 2 fixtures 5 cap 40MB" "3/4 capped 1 fixtures 5 cap all" \
                          "3/4 capped 0 fixtures 5 cap 0MB" "3/4 capped 0 fixtures 0 cap all"; do
      live_record "$TMPD/blender" "vehicle_rig recipes $bad_population"
      HAF_PARITY_PASS="$TMPD/record" guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
      expect "an inconsistent population is refused ($bad_population)" 1 "$rc" "does not say what the vehicle_rig drill ran"
    done
    printf '#!/usr/bin/env bash\nexit 0\n' > "$TMPD/no-version"
    chmod +x "$TMPD/no-version"
    live_record "$TMPD/no-version" "$POPULATION"
    HAF_PARITY_PASS="$TMPD/record" guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
    expect "a record whose Blender gives no version is refused" 1 "$rc" "gave no version"
    live_record "$TMPD/blender" "$POPULATION"
    fake_blender 9.9.0 fff000fff000 "a replacement after the initial mark"
    n0="$(starts)"
    HAF_PARITY_PASS="$TMPD/record" guard --write "$now" > "$TMPD/out" 2>&1; rc=$?
    expect "a changed Blender executable cannot be stamped" 1 "$rc" "Blender executable changed DURING the parity run"
    [ "$(starts)" = "$n0" ] || { echo "FAIL — self-test: a refused write started the replacement"; exit 1; }
    cmp -s tools/parity-stamp.txt "$TMPD/stale-stamp" || { echo "FAIL — self-test: a refused write changed the stamp"; exit 1; }
    printf 'PASS self-test the refused writes left the stamp as it was\n'
    # THE PUSH'S NOTES (review 9), on the stamp as it is (--notes: the lines the check prints under its PASS). The stamp
    # was held to Blender 9.8.8 0123456789ab, at $TMPD/blender, every recipe.
    n0="$(starts)"
    # Restore the stub recorded in the stamp for the unchanged-file checks.
    fake_blender 9.8.8 0123456789ab
    touch -m -d "@$(stamp_line blender_exe | cut -d ' ' -f2)" "$TMPD/blender"
    expect "the notes of a stamp held to the Blender found here" 0 "$(notes_rc)"; quiet "the same Blender file, every recipe"
    [ "$(starts)" = "$n0" ] || { echo "FAIL — self-test: the notes started Blender though the file the stamp names is unchanged"; exit 1; }
    # ... and the same FILE under another spelling of its path (the Bake Tests row records C:/..., a push finds /c/...:
    # compared as text, that stamp made every push start Blender). Where the shell has no second spelling, nothing to try.
    other="$(cygpath -m "$TMPD/blender" 2>/dev/null || true)"
    if [ -n "$other" ] && [ "$other" != "$TMPD/blender" ]; then
      sed "s|^blender .*|blender $other|" "$TMPD/stale-stamp" > tools/parity-stamp.txt
      grep -qx "blender $other" tools/parity-stamp.txt || { echo "FAIL — self-test: the stamp's Blender line was not respelled ($other)"; exit 1; }
      n0="$(starts)"
      expect "the notes of a stamp that spells the Blender's path another way" 0 "$(notes_rc)"; quiet "the same Blender file under another spelling of its path"
      [ "$(starts)" = "$n0" ] || { echo "FAIL — self-test: the notes started Blender for the same file under another spelling of its path ($other)"; exit 1; }
      cp "$TMPD/stale-stamp" tools/parity-stamp.txt
    fi
    fake_blender 9.9.0 fff000fff000 "an upgrade in the same folder"
    n0="$(starts)"
    expect "the full push check notes a changed executable" 0 "$(rc_of)" "the executable found here differs from the recorded file"
    expect "the notes name the stamped build and changed executable" 0 "$(notes_rc)" "Blender 9.8.8 0123456789ab ($TMPD/blender); the executable found here differs from the recorded file ($TMPD/blender)"
    [ "$(starts)" = "$n0" ] || { echo "FAIL — self-test: the push started a changed Blender executable"; exit 1; }
    BLENDER="$TMPD/no-blender" guard --notes > "$TMPD/out" 2>&1; rc=$?
    expect "no Blender on the machine is said, with the stamp's build" 0 "$rc" "NOTE — no Blender found on this machine (BLENDER=<exe>), so the stamp's Blender 9.8.8 0123456789ab was not compared"
    sed 's/ capped 0 fixtures 5 cap all$/ capped 1 fixtures 5 cap 40MB/' "$TMPD/stale-stamp" > tools/parity-stamp.txt
    expect "a population under a size cap is noted" 0 "$(notes_rc)" "ran under a size cap (vehicle_rig recipes 3/4 capped 1 fixtures 5 cap 40MB)"
    # A STAMP FROM BEFORE THESE LINES still passes the push - its digest is as true as it was - and says what it lacks
    grep -vE '^(blender_version|blender_exe|population) ' "$TMPD/stale-stamp" > tools/parity-stamp.txt
    expect "a stamp that predates the version and population lines is still current" 0 "$(rc_of)" "parity stamp current"
    grep -qF 'NOTE — this parity stamp predates its blender_version and population lines' "$TMPD/out" || { echo "FAIL — self-test: a stamp without the version and population lines passed without saying so:"; cat "$TMPD/out"; exit 1; }
    printf 'PASS self-test the stamp that predates the lines says so\n'
    grep -v '^population ' "$TMPD/stale-stamp" > tools/parity-stamp.txt
    expect "a stamp with a version and no population counts as predating them" 0 "$(notes_rc)" "predates its blender_version and population lines"
    cp "$TMPD/stale-stamp" tools/parity-stamp.txt
    sed 's/^oracle live$/oracle replay/' "$TMPD/stale-stamp" > tools/parity-stamp.txt
    expect "a replay stamp is a SKIP even when its digest matches" 3 "$(rc_of)" "Blender did not run"
    rm -f tools/parity-stamp.txt
    expect "no stamp is a SKIP" 3 "$(rc_of)" "no parity stamp"
    unset GIT_DIR GIT_WORK_TREE
    if [ "$(author_state)" != "$found" ]; then
      printf 'FAIL — the self-test touched the author'"'"'s repository (HEAD, working tree or identity changed):\n--- found\n%s\n--- now\n%s\n' "$found" "$(author_state)"; exit 1
    fi
    echo "PASS — parity stamp self-test: current, changed and uncovered files, invalid pass records, replay and missing stamps; the Blender build and the population written, required and noted on the push; the author's repository untouched"
    exit 0;;
  check) ;;
  *) echo "FAIL — unknown mode '$MODE' (check | --digest | --write <digest> | --list | --notes | --self-test)"; exit 2;;
esac

# ---- the push's step ----------------------------------------------------------------------------------------------------
if [ -f "$STAMP" ]; then
  oracle="$(stamp_field oracle)"
  if ! runs_blender "$oracle"; then
    printf 'SKIP — parity stamp does not attest a live comparison: Blender did not run (oracle %s).\n' "$oracle"
    remedy; exit 3
  fi
fi
build_list
read -r dg n < <(digest_of "$LIST") || exit 2
if [ ! -f "$STAMP" ]; then
  printf 'SKIP — no parity stamp (%s): the %s files the parity drills cover have never been held to Blender by a parity run that wrote one.\n' "$STAMP" "$n"
  remedy; rm -f "$LIST"; exit 3
fi
if [ "$(stamp_field digest)" = "$dg" ]; then
  printf 'PASS — parity stamp current: the %s files the parity drills compile, run or read are as the last parity PASS held them to Blender (%s, %s)\n' \
    "$n" "$(stamp_field date)" "$(stamp_at)"
  stamp_notes   # what the stamp says ran, beside this machine: NOTE lines, never a FAIL (review 9)
  rm -f "$LIST"; exit 0
fi
changed="$(changed_since)"
printf 'SKIP — parity stamp STALE: a file the parity drills compile, run or read changed since the last parity PASS (%s, %s), so the claim that the C# ports still match Blender is untested for this push.\n' \
  "$(stamp_field date)" "$(stamp_at)"
if [ "$changed" = "?" ]; then printf '(the stamp'"'"'s commit is not in this clone, so the changed files cannot be listed; `bash tools/check-parity-stamp.sh --list` prints the covered set)\n'
elif [ -n "$changed" ]; then printf 'Changed since that commit, among the covered files:\n'; printf '  %s\n' $changed
else printf 'No covered file differs from that commit: the covered SET changed (%s files at the stamp, %s now: a drill names other files) or the stamp was written from uncommitted edits (%s).\n' "$(stamp_field files)" "$n" "$(stamp_field commit)"; fi
remedy; rm -f "$LIST"; exit 3
