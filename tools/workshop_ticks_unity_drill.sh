#!/usr/bin/env bash
# The Workshop's per-group ticks, saved and read back for real (critical review 2026-12-07: "Fix z-fighting" and "Leave out
# faces no camera can see" lived only in the window, so reopening a ship and fusing it again dropped them silently). Runs
# the real Fuser and Splitter windows in an isolated Unity project on a three-part GLB the harness writes: tick and Save
# groups, reopen, Load groups, an untick that is saved, a Fuse (the source's and the fused output's sidecars), the fused
# output opened, a Split (the split output's sidecar), another file opened.
#   HAF_EDITOR_ROOT   the checkout whose editor/ is compiled (default: this one) - point it at a checkout without the
#                     fix for the counterfactual: the reopen checks fail there.
# Not part of the gate (a batch Unity start); run it after touching the Workshop's sidecars or its group ticks.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
EROOT="${HAF_EDITOR_ROOT:-$ROOT}"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; the Workshop group ticks were NOT drilled'; exit 3; }
TASK_TEMP_ROOT="$(cd "${TMPDIR:-/tmp}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-workshop-ticks.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  if [ "$result" -ne 0 ]; then echo "EVIDENCE retained $TMPD"; return 0; fi
  [ -d "$TMPD" ] || return 0
  local resolved="$(cd "$TMPD" && pwd -P)"
  case "$resolved" in
    "$TASK_TEMP_ROOT"/haf-workshop-ticks.*)
      local attempt
      for ((attempt=0; attempt<30; attempt++)); do rm -rf -- "$resolved" 2>/dev/null && return 0; sleep 1; done
      echo "FAIL — could not clean the runner project: $resolved" >&2; return 1;;
    *) echo "FAIL — refusing cleanup outside the runner temp root: $resolved"; return 1;;
  esac
}
trap cleanup EXIT
echo "EVIDENCE $TMPD"
WROOT="$(cygpath -m "$ROOT")"; WEROOT="$(cygpath -m "$EROOT")"; WTMP="$(cygpath -m "$TMPD")"; WUNITY="$(cygpath -m "$UNITY")"
mkdir -p "$TMPD/project/Assets/Editor" "$TMPD/project/Assets/Plugins/x86_64" "$TMPD/project/Packages" "$TMPD/project/ProjectSettings"
printf '%s\n' '{"dependencies":{}}' > "$TMPD/project/Packages/manifest.json"
printf '%s\n' 'm_EditorVersion: 2021.3.1f1' > "$TMPD/project/ProjectSettings/ProjectVersion.txt"
NEWTONSOFT="$ROOT/References/Newtonsoft.Json.dll"
[ -f "$NEWTONSOFT" ] || { echo 'FAIL — Newtonsoft.Json missing'; exit 2; }
cp "$NEWTONSOFT" "$TMPD/project/Assets/Plugins/Newtonsoft.Json.dll"
cp "$EROOT/editor/Plugins/Haf.Schema.dll" "$TMPD/project/Assets/Plugins/Haf.Schema.dll"
cp "$EROOT/editor/Plugins/x86_64/hafkernels.dll" "$EROOT/editor/Plugins/x86_64/hafkernels.dll.meta" "$TMPD/project/Assets/Plugins/x86_64/"
WJSON="$(cygpath -m "$NEWTONSOFT")"
sed -e "s|@UNITY@|$WUNITY|g" -e "s|@ROOT@|$WEROOT|g" -e "s|@NEWTONSOFT@|$WJSON|g" -e "s|@OUT@|$WTMP/project/Assets/Editor/HafTicksTests.dll|g" "$ROOT/tools/editor_compile_check.rsp.in" > "$TMPD/compile.rsp"
for f in "$EROOT"/editor/*.cs; do printf '"%s/editor/%s"\n' "$WEROOT" "${f##*/}" >> "$TMPD/compile.rsp"; done
printf '"%s/tools/workshop-ticks-drill/UnityWorkshopTicksTests.cs"\n' "$WROOT" >> "$TMPD/compile.rsp"
dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" "@$WTMP/compile.rsp" > "$TMPD/compile.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/compile.log"; echo 'FAIL — the ticks harness did not compile'; exit 1; }
"$EDITOR" -batchmode -nographics -quit -projectPath "$WTMP/project" -executeMethod UnityWorkshopTicksTests.Run -hafTicksOutput "$WTMP/result.txt" -logFile "$WTMP/unity.log"
rc=$?
[ -f "$TMPD/result.txt" ] || { tail -30 "$TMPD/unity.log"; echo 'FAIL — the ticks harness did not run'; exit 1; }
cat "$TMPD/result.txt"
[ "$rc" -eq 0 ] && grep -q '^TOTAL failed 0' "$TMPD/result.txt" || { echo "FAIL — the Workshop group ticks (rc=$rc)"; exit 1; }
echo "PASS — the Workshop per-group z-fighting and unseen-faces ticks are saved with the groups, come back on reopen and Load groups, and pass to the fused and split outputs"
