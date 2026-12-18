#!/usr/bin/env bash
# Where the Vehicle Lab's Verify report opens, on the real windows of a temporary Unity editor: the report must be on
# the screen the Lab is on. It is put on the other screen, open and closed, and Verify is pressed; parked on the Lab's
# screen it must stay. The rows with another screen need TWO screens: on one screen they do not run and the script
# ends with SKIP (exit 3). Not in the push gate (a Unity boot with graphics, and it needs the screens of this machine).
# Small windows can show for a moment while it runs.
#   bash tools/vehiclelab_verify_place_unity_drill.sh
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
EXPECT=23      # the checks with two screens: a run that stops early, or a step that goes missing, is not a PASS
EXPECT_ONE=5   # the checks that run on one screen
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; the place of the Verify report was NOT tested'; exit 3; }
TASK_TEMP_ROOT="$(cd "${TMPDIR:-/tmp}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-verify-place.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  if [ "$result" -ne 0 ] && [ "$result" -ne 3 ]; then echo "EVIDENCE retained $TMPD"; return 0; fi
  [ -d "$TMPD" ] || return 0
  local resolved="$(cd "$TMPD" && pwd -P)"
  case "$resolved" in
    "$TASK_TEMP_ROOT"/haf-verify-place.*)
      local attempt
      for ((attempt=0; attempt<30; attempt++)); do rm -rf -- "${resolved:?}" 2>/dev/null && return 0; sleep 1; done
      echo "FAIL — could not clean the runner project: $resolved" >&2; return 1;;
    *) echo "FAIL — refusing cleanup outside the runner temp root: $resolved"; return 1;;
  esac
}
trap cleanup EXIT
echo "EVIDENCE $TMPD"
WROOT="$(cygpath -m "$ROOT")"; WTMP="$(cygpath -m "$TMPD")"; WUNITY="$(cygpath -m "$UNITY")"
mkdir -p "$TMPD/project/Assets/Editor" "$TMPD/project/Assets/Plugins" "$TMPD/project/Packages" "$TMPD/project/ProjectSettings"
printf '%s\n' '{"dependencies":{}}' > "$TMPD/project/Packages/manifest.json"
printf '%s\n' 'm_EditorVersion: 2021.3.1f1' > "$TMPD/project/ProjectSettings/ProjectVersion.txt"
NEWTONSOFT="$ROOT/References/Newtonsoft.Json.dll"
[ -f "$NEWTONSOFT" ] || { echo 'FAIL — Newtonsoft.Json missing'; exit 2; }
WJSON="$(cygpath -m "$NEWTONSOFT")"
sed -e "s|@UNITY@|$WUNITY|g" -e "s|@ROOT@|$WROOT|g" -e "s|@NEWTONSOFT@|$WJSON|g" -e "s|@OUT@|$WTMP/project/Assets/Editor/VerifyPlaceDrill.dll|g" "$ROOT/tools/editor_compile_check.rsp.in" > "$TMPD/compile.rsp"
# Keep the editor's automatic backup hooks and update checks out of the temporary project.
sed '/^\[InitializeOnLoad\]/d' "$ROOT/editor/BackupAuto.cs" > "$TMPD/BackupAuto.cs"
for f in "$ROOT"/editor/*.cs; do
  case "${f##*/}" in BackupAuto.cs|HafUpdateCheck.cs) continue;; esac
  printf '"%s/editor/%s"\n' "$WROOT" "${f##*/}" >> "$TMPD/compile.rsp"
done
printf '"%s/BackupAuto.cs"\n' "$WTMP" >> "$TMPD/compile.rsp"
printf '"%s/tools/vehiclelab-verify-place-drill/VehicleLabVerifyPlaceDrill.cs"\n' "$WROOT" >> "$TMPD/compile.rsp"
cp "$NEWTONSOFT" "$ROOT/editor/Plugins/Haf.Schema.dll" "$TMPD/project/Assets/Plugins/" || exit 2
dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" "@$WTMP/compile.rsp" > "$TMPD/compile.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/compile.log"; echo 'FAIL — the Verify place drill did not compile'; exit 1; }
# A graphics-enabled editor is needed for real windows. Start it hidden; it exits from the drill. Unity can shift the
# recent projects when it opens the temporary project: undo the shift only if the list changed by the drill entry and,
# at capacity, the evicted last entry.
HAF_VP_EDITOR="$(cygpath -m "$EDITOR")" HAF_VP_PROJECT="$WTMP/project" HAF_VP_OUTPUT="$WTMP/result.txt" HAF_VP_LOG="$WTMP/unity.log" powershell -NoProfile -Command '
  $ErrorActionPreference = "Stop"
  $key = "HKCU:\Software\Unity Technologies\Unity Editor 5.x"
  function Read-RecentProjects {
    $paths = [ordered]@{}
    if (Test-Path -LiteralPath $key) {
      $registry = Get-Item -LiteralPath $key
      $names = $registry.GetValueNames() | Where-Object { $_ -match "^RecentlyUsedProjectPaths-[0-9]+_h[0-9]+$" } |
        Sort-Object { [int]($_.Split("-")[1].Split("_")[0]) }
      foreach ($name in $names) {
        if ($registry.GetValueKind($name) -eq "Binary") {
          $paths[$name] = [Convert]::ToBase64String($registry.GetValue($name))
        }
      }
    }
    return ,$paths
  }

  function Restore-RecentProjects($before) {
    $after = Read-RecentProjects
    $project = $env:HAF_VP_PROJECT.Replace("\", "/").TrimEnd("/")
    $retained = @($after.Values | Where-Object {
      [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($_)).TrimEnd([char]0).Replace("\", "/").TrimEnd("/") -ne $project
    })
    if ($retained.Count -eq $after.Count) { return }
    $expected = @($before.Values)
    if ($after.Count -ne ($retained.Count + 1) -or
        ($retained.Count -ne $expected.Count -and !($expected.Count -eq 21 -and $retained.Count -eq 20))) {
      Write-Warning "Recent projects changed during the drill. The current list was kept."
      return
    }
    for ($i = 0; $i -lt $retained.Count; $i++) {
      if ($retained[$i] -cne $expected[$i]) {
        Write-Warning "Recent projects changed during the drill. The current list was kept."
        return
      }
    }
    foreach ($name in $before.Keys) {
      if ($before[$name] -cne $after[$name]) {
        New-ItemProperty -LiteralPath $key -Name $name -Value ([Convert]::FromBase64String($before[$name])) -PropertyType Binary -Force | Out-Null
      }
    }
    foreach ($name in $after.Keys) {
      if (!$before.Contains($name)) { Remove-ItemProperty -LiteralPath $key -Name $name }
    }
  }

  $recent = Read-RecentProjects
  $runArguments = @("-batchmode", "-projectPath", ("`"" + $env:HAF_VP_PROJECT + "`""), "-executeMethod", "VehicleLabVerifyPlaceDrill.Run", "-hafVerifyPlaceOutput", ("`"" + $env:HAF_VP_OUTPUT + "`""), "-logFile", ("`"" + $env:HAF_VP_LOG + "`""))
  try {
    $runner = Start-Process -FilePath $env:HAF_VP_EDITOR -ArgumentList $runArguments -WindowStyle Hidden -PassThru
    if (!$runner.WaitForExit(300000)) {
      if (!$runner.HasExited) { $runner.Kill() }
      $runner.WaitForExit()
      throw "The Verify place drill runner timed out."
    }
    $result = $runner.ExitCode
  }
  finally {
    Restore-RecentProjects $recent
  }
  exit $result
'
rc=$?
[ -f "$TMPD/result.txt" ] || { tail -40 "$TMPD/unity.log"; echo 'FAIL — the Verify place drill did not run'; exit 1; }
cat "$TMPD/result.txt"
if [ "$rc" -eq 0 ] && grep -Eq "^TOTAL checks $EXPECT_ONE failed 0 screens 1[[:space:]]*$" "$TMPD/result.txt"; then
  echo "SKIP — one screen: the $EXPECT_ONE same-screen checks passed, the rows with another screen did NOT run"; exit 3
fi
[ "$rc" -eq 0 ] && grep -Eq "^TOTAL checks $EXPECT failed 0 screens [0-9]+[[:space:]]*$" "$TMPD/result.txt" || { echo "FAIL — the place of the Verify report (rc=$rc; $EXPECT checks expected)"; exit 1; }
echo "PASS — the Verify report opens on the Lab's screen ($EXPECT checks)"
