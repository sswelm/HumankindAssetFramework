#!/usr/bin/env bash
# The Vehicle Lab's Save, pressed for real (2026-12-02: with the Centurion's recipe loaded and the Barbaros browsed in, two
# Saves put the Barbaros into rss_centurion_split_fused.json and then into its .bak~). Runs the real Vehicle Lab window in
# an isolated Unity project and saves recipes there, answering the Save's two questions through the window's seams: a
# fresh session, the same model again, ANOTHER file with the old recipe still loaded - answered "new recipe" (the loaded
# recipe and its backup stay byte for byte), "cancel" (nothing written) and "re-point" (the name kept, a second backup the
# next Save does not replace) -, an existing recipe of the new name (asked about), a hand-named recipe, an unreadable one.
#   HAF_EDITOR_ROOT   the checkout whose editor/ is compiled (default: this one) - point it at a checkout without the
#                     fix for the counterfactual: scenario 3 fails there, the loaded recipe is overwritten.
# Not part of the gate (a batch Unity start); run it after touching VehicleLabWindow.SaveRecipe or VehicleLabRecipeRules.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
EROOT="${HAF_EDITOR_ROOT:-$ROOT}"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; the Vehicle Lab Save was NOT drilled'; exit 3; }
TASK_TEMP_ROOT="$(cd "${TMPDIR:-/tmp}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-vehiclelab-save.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  if [ "$result" -ne 0 ]; then echo "EVIDENCE retained $TMPD"; return 0; fi
  [ -d "$TMPD" ] || return 0
  local resolved="$(cd "$TMPD" && pwd -P)"
  case "$resolved" in
    "$TASK_TEMP_ROOT"/haf-vehiclelab-save.*)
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
sed -e "s|@UNITY@|$WUNITY|g" -e "s|@ROOT@|$WEROOT|g" -e "s|@NEWTONSOFT@|$WJSON|g" -e "s|@OUT@|$WTMP/project/Assets/Editor/HafSaveTests.dll|g" "$ROOT/tools/editor_compile_check.rsp.in" > "$TMPD/compile.rsp"
for f in "$EROOT"/editor/*.cs; do printf '"%s/editor/%s"\n' "$WEROOT" "${f##*/}" >> "$TMPD/compile.rsp"; done
printf '"%s/tools/vehiclelab-save-drill/UnityVehicleLabSaveTests.cs"\n' "$WROOT" >> "$TMPD/compile.rsp"
dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" "@$WTMP/compile.rsp" > "$TMPD/compile.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/compile.log"; echo 'FAIL — the Save harness did not compile'; exit 1; }
"$EDITOR" -batchmode -nographics -projectPath "$WTMP/project" -executeMethod UnityVehicleLabSaveTests.Run -hafSaveOutput "$WTMP/result.txt" -logFile "$WTMP/unity.log"
rc=$?
[ -f "$TMPD/result.txt" ] || { tail -30 "$TMPD/unity.log"; echo 'FAIL — the Save harness did not run'; exit 1; }
cat "$TMPD/result.txt"
[ "$rc" -eq 0 ] && grep -q '^TOTAL failed 0' "$TMPD/result.txt" || { echo "FAIL — the Vehicle Lab's Save (rc=$rc)"; exit 1; }
echo "PASS — the Vehicle Lab's Save asks before another model goes into a loaded recipe, and each answer does what it says"
