#!/usr/bin/env bash
# Drive the real Nation Flags window (Tools > HAF > Nation Flags) in a temporary Unity editor project: choose, scale,
# refuse, search, remove, the game's copy, a recompile, the smallest window. The pack's flags folder and the game's are
# temp folders (the window's seams); nothing under the Steam install or the modding project is touched. Not in the
# push gate (a Unity boot with graphics, about half a minute).
#
#   bash tools/nation_flags_unity_drill.sh                    the checks
#   bash tools/nation_flags_unity_drill.sh --picture <png>    also save the window as the editor drew it, to look at
set -uo pipefail
PICTURE=""
[ "${1:-}" = "--picture" ] && { PICTURE="$(cygpath -m "$(cd "$(dirname "$2")" && pwd)/$(basename "$2")")" || exit 2; }
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
EXPECT=42   # the drill's checks: a run that stops early, or a step that goes missing, is not a PASS
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; the Nation Flags window was NOT tested'; exit 3; }
TASK_TEMP_ROOT="$(cd "${TMPDIR:-/tmp}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-nation-flags.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  if [ "$result" -ne 0 ]; then echo "EVIDENCE retained $TMPD"; return 0; fi
  [ -d "$TMPD" ] || return 0
  local resolved="$(cd "$TMPD" && pwd -P)"
  case "$resolved" in
    "$TASK_TEMP_ROOT"/haf-nation-flags.*)
      local attempt
      for ((attempt=0; attempt<30; attempt++)); do rm -rf -- "${resolved:?}" 2>/dev/null && return 0; sleep 1; done
      echo "FAIL — could not clean the runner project: $resolved" >&2; return 1;;
    *) echo "FAIL — refusing cleanup outside the runner temp root: $resolved"; return 1;;
  esac
}
trap cleanup EXIT
echo "EVIDENCE $TMPD"
WROOT="$(cygpath -m "$ROOT")"; WTMP="$(cygpath -m "$TMPD")"; WUNITY="$(cygpath -m "$UNITY")"
mkdir -p "$TMPD/project/Assets/Editor" "$TMPD/project/Assets/Plugins" "$TMPD/project/Packages" "$TMPD/project/ProjectSettings" "$TMPD/work"
printf '%s\n' '{"dependencies":{}}' > "$TMPD/project/Packages/manifest.json"
printf '%s\n' 'm_EditorVersion: 2021.3.1f1' > "$TMPD/project/ProjectSettings/ProjectVersion.txt"
# the libraries the editor package's code is compiled against, beside its own schema DLL
cp "$ROOT/editor/Plugins/Haf.Schema.dll" "$TMPD/project/Assets/Plugins/" || exit 2
for name in BepInEx 0Harmony Mono.Cecil MonoMod.RuntimeDetour MonoMod.Utils Newtonsoft.Json; do cp "$ROOT/References/$name.dll" "$TMPD/project/Assets/Plugins/" || exit 2; done
WJSON="$(cygpath -m "$ROOT/References/Newtonsoft.Json.dll")"
sed -e "s|@UNITY@|$WUNITY|g" -e "s|@ROOT@|$WROOT|g" -e "s|@NEWTONSOFT@|$WJSON|g" -e "s|@OUT@|$WTMP/project/Assets/Editor/NationFlagWindowDrill.dll|g" "$ROOT/tools/editor_compile_check.rsp.in" > "$TMPD/compile.rsp"
for f in "$ROOT"/editor/*.cs; do printf '"%s/editor/%s"\n' "$WROOT" "${f##*/}" >> "$TMPD/compile.rsp"; done
printf '"%s/tools/nation-flags-drill/NationFlagWindowDrill.cs"\n' "$WROOT" >> "$TMPD/compile.rsp"
dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" "@$WTMP/compile.rsp" > "$TMPD/compile.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/compile.log"; echo 'FAIL — the window harness did not compile'; exit 1; }
# A graphics-enabled editor is needed to dispatch window events and to scale a picture. Start it hidden; it exits from
# the drill, with a bounded wait that terminates only this runner's process if initialization prevents the drill from starting.
HAF_NF_EDITOR="$(cygpath -m "$EDITOR")" HAF_NF_PROJECT="$WTMP/project" HAF_NF_OUTPUT="$WTMP/result.txt" HAF_NF_WORK="$WTMP/work" HAF_NF_LOG="$WTMP/unity.log" HAF_NF_PICTURE="$PICTURE" powershell -NoProfile -Command '
  $runArguments = @("-batchmode", "-projectPath", ("`"" + $env:HAF_NF_PROJECT + "`""), "-executeMethod", "NationFlagWindowDrill.Run", "-hafNationOutput", ("`"" + $env:HAF_NF_OUTPUT + "`""), "-hafNationWork", ("`"" + $env:HAF_NF_WORK + "`""), "-logFile", ("`"" + $env:HAF_NF_LOG + "`""))
  if ($env:HAF_NF_PICTURE) { $runArguments += @("-hafNationPicture", ("`"" + $env:HAF_NF_PICTURE + "`"")) }
  $runner = Start-Process -FilePath $env:HAF_NF_EDITOR -ArgumentList $runArguments -WindowStyle Hidden -PassThru
  if (!$runner.WaitForExit(240000)) { Stop-Process -Id $runner.Id -Force; Write-Error "Nation Flags window runner timed out"; exit 1 }
  exit $runner.ExitCode
'
rc=$?
[ -f "$TMPD/result.txt" ] || { tail -40 "$TMPD/unity.log"; echo 'FAIL — the window harness did not run'; exit 1; }
cat "$TMPD/result.txt"
[ "$rc" -eq 0 ] && grep -q "^TOTAL checks $EXPECT failed 0" "$TMPD/result.txt" || { echo "FAIL — Nation Flags window (rc=$rc; $EXPECT checks expected)"; exit 1; }
echo "PASS — Nation Flags window under Unity ($EXPECT checks)"
