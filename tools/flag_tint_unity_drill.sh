#!/usr/bin/env bash
# Run the Unity side of "Flags in the owner's colour" (editor/EmpireFlagBake.cs) in a temporary Unity editor project:
# skinned meshes with bone weights, a readable atlas, block compression, a texture asset and its read-back.
# It does not run the Model Factory's bake and nothing of the game. Not a push-gate step: it starts a Unity editor.
#   bash tools/flag_tint_unity_drill.sh
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; the flag bake step was NOT run'; exit 3; }
TASK_TEMP_ROOT="$(cd "${TMPDIR:-/tmp}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-flag-tint.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  if [ "$result" -ne 0 ]; then echo "EVIDENCE retained $TMPD"; return 0; fi
  [ -d "$TMPD" ] || return 0
  local resolved="$(cd "$TMPD" && pwd -P)"
  case "$resolved" in
    "$TASK_TEMP_ROOT"/haf-flag-tint.*)
      local attempt
      for ((attempt=0; attempt<30; attempt++)); do rm -rf -- "$resolved" 2>/dev/null && return 0; sleep 1; done
      echo "FAIL — could not clean the runner project: $resolved" >&2; return 1;;
    *) echo "FAIL — refusing cleanup outside the runner temp root: $resolved"; return 1;;
  esac
}
trap cleanup EXIT
echo "EVIDENCE $TMPD"
WROOT="$(cygpath -m "$ROOT")"; WTMP="$(cygpath -m "$TMPD")"; WUNITY="$(cygpath -m "$UNITY")"
mkdir -p "$TMPD/project/Assets/Editor" "$TMPD/project/Packages" "$TMPD/project/ProjectSettings"
printf '%s\n' '{"dependencies":{}}' > "$TMPD/project/Packages/manifest.json"
printf '%s\n' 'm_EditorVersion: 2021.3.1f1' > "$TMPD/project/ProjectSettings/ProjectVersion.txt"
WJSON="$(cygpath -m "$ROOT/References/Newtonsoft.Json.dll")"
sed -e "s|@UNITY@|$WUNITY|g" -e "s|@ROOT@|$WROOT|g" -e "s|@NEWTONSOFT@|$WJSON|g" -e "s|@OUT@|$WTMP/project/Assets/Editor/FlagTintDrill.dll|g" "$ROOT/tools/editor_compile_check.rsp.in" > "$TMPD/compile.rsp"
# The two production sources and the drill, nothing else of the editor: the step must stand on these alone.
printf '"%s/editor/EmpireFlagMask.cs"\n"%s/editor/EmpireFlagBake.cs"\n"%s/tools/flag-tint-drill/FlagTintBakeDrill.cs"\n' "$WROOT" "$WROOT" "$WROOT" >> "$TMPD/compile.rsp"
dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" "@$WTMP/compile.rsp" > "$TMPD/compile.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/compile.log"; echo 'FAIL — the flag drill did not compile'; exit 1; }
# A temporary project takes one of Unity Hub's 21 "recent project" slots (registry values), pushing the user's real
# project off the list after enough drills. Remember the list before the run and put it back after.
HAF_FLAG_EDITOR="$(cygpath -m "$EDITOR")" HAF_FLAG_PROJECT="$WTMP/project" HAF_FLAG_OUTPUT="$WTMP/result.txt" HAF_FLAG_LOG="$WTMP/unity.log" powershell -NoProfile -Command '
  $key = "HKCU:\Software\Unity Technologies\Unity Editor 5.x"
  $recent = @{}
  if (Test-Path $key) { foreach ($n in (Get-Item $key).Property) { if ($n -like "RecentlyUsedProjectPaths-*") { $recent[$n] = (Get-ItemProperty -Path $key -Name $n).$n } } }
  $runArguments = @("-batchmode", "-projectPath", ("`"" + $env:HAF_FLAG_PROJECT + "`""), "-executeMethod", "FlagTintBakeDrill.Run", "-hafFlagTintOutput", ("`"" + $env:HAF_FLAG_OUTPUT + "`""), "-logFile", ("`"" + $env:HAF_FLAG_LOG + "`""))
  $runner = Start-Process -FilePath $env:HAF_FLAG_EDITOR -ArgumentList $runArguments -WindowStyle Hidden -PassThru
  $timedOut = !$runner.WaitForExit(180000)
  if ($timedOut) { Stop-Process -Id $runner.Id -Force }
  if (Test-Path $key) {
    foreach ($n in (Get-Item $key).Property) { if ($n -like "RecentlyUsedProjectPaths-*") { Remove-ItemProperty -Path $key -Name $n } }
    foreach ($n in $recent.Keys) { New-ItemProperty -Path $key -Name $n -Value $recent[$n] -PropertyType Binary -Force | Out-Null }
  }
  if ($timedOut) { Write-Error "the flag drill runner timed out"; exit 1 }
  exit $runner.ExitCode
'
rc=$?
[ -f "$TMPD/result.txt" ] || { tail -40 "$TMPD/unity.log"; echo 'FAIL — the flag drill did not run'; exit 1; }
cat "$TMPD/result.txt"
[ "$rc" -eq 0 ] && grep -q '^TOTAL failed 0' "$TMPD/result.txt" || { grep -n "flags in the owner" "$TMPD/unity.log" | head -20; echo "FAIL — flag bake step under Unity (rc=$rc)"; exit 1; }
grep "flags in the owner" "$TMPD/unity.log" | sort -u | head -20
echo 'PASS — flag bake step under Unity'
