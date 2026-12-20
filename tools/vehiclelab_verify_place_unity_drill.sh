#!/usr/bin/env bash
# Where the Vehicle Lab's Verify report opens, on the real windows of a temporary Unity editor: the report must be on
# the screen the Lab is on. It is put on the other screen, open and closed, and Verify is pressed; parked on the Lab's
# screen it must stay. The rows with another screen need TWO screens: on one screen they do not run and the script
# ends with SKIP (exit 3). Before that the editor is started once without a graphics device, where Verify must open no
# window at all. Not in the push gate (a Unity boot with graphics, and it needs the screens of this machine).
# Small windows can show for a moment while it runs.
#   bash tools/vehiclelab_verify_place_unity_drill.sh
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
EXPECT=55      # the checks with two screens: a run that stops early, or a step that goes missing, is not a PASS
EXPECT_NOGFX=5   # the checks of the start without a graphics device
EXPECT_ONE=7   # the checks that run on one screen
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; the place of the Verify report was NOT tested'; exit 3; }
TASK_TEMP_ROOT="$(cd "${TMPDIR:-/tmp}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-verify-place.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  winlock_free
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
. "$ROOT/tools/unity_window_lock.sh"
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
# Two starts of the editor. FIRST without a graphics device, as the batch drills that press Verify start it: no report
# window may open there (Unity would save its empty rect in the preferences every project shares); -quit, the method
# is done when it returns. THEN with graphics, which real windows need. Start it hidden; it exits from the drill. Unity puts the
# temporary project at the head of the recent projects (the Hub's list): it is taken out again afterwards.
# One Unity window drill at a time: see tools/unity_window_lock.sh.
winlock_take || exit 1
HAF_VP_EDITOR="$(cygpath -m "$EDITOR")" HAF_VP_PROJECT="$WTMP/project" HAF_VP_OUTPUT="$WTMP/result.txt" HAF_VP_LOG="$WTMP/unity.log" HAF_VP_OUTPUT_FIRST="$WTMP/nographics.txt" HAF_VP_LOG_FIRST="$WTMP/unity-nographics.log" powershell -NoProfile -Command '
  $ErrorActionPreference = "Stop"
  $key = "HKCU:\Software\Unity Technologies\Unity Editor 5.x"
  Add-Type -TypeDefinition "using System; using System.Runtime.InteropServices; public static class HafRegistry { [DllImport(""advapi32.dll"", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(UIntPtr hKey, string subKey, int options, int sam, out IntPtr result); [DllImport(""advapi32.dll"", CharSet = CharSet.Unicode)] static extern int RegSetValueEx(IntPtr hKey, string name, int reserved, int type, byte[] data, int size); [DllImport(""advapi32.dll"")] static extern int RegCloseKey(IntPtr hKey); public static int Set(string subKey, string name, int type, byte[] data) { IntPtr h; int rc = RegOpenKeyEx(new UIntPtr(0x80000001u), subKey, 0, 0x0002, out h); if (rc != 0) return rc; try { return RegSetValueEx(h, name, 0, type, data, data.Length); } finally { RegCloseKey(h); } } }"
  # Unity normally restores these window preferences before exiting. Keep a second copy in the
  # launcher because a timeout or crash can interrupt that cleanup.
  function Read-WindowPreferences {
    $values = @{}
    if (Test-Path -LiteralPath $key) {
      $registry = Get-Item -LiteralPath $key
      foreach ($name in $registry.GetValueNames()) {
        if ($name -cmatch "^VehicleLabWindow(\+VerifyReportWindow)?[xywhz]_h[0-9]+$") {
          $values[$name] = @{ Value = $registry.GetValue($name); Kind = $registry.GetValueKind($name) }
        }
      }
    }
    return ,$values
  }

  function Restore-WindowPreferences($before) {
    $after = Read-WindowPreferences
    foreach ($name in $after.Keys) {
      if (!$before.ContainsKey($name)) { Remove-ItemProperty -LiteralPath $key -Name $name }
    }
    foreach ($name in $before.Keys) {
      $saved = $before[$name]
      $current = $after[$name]
      if ($null -eq $current -or $saved.Kind -ne $current.Kind -or
          ![Collections.StructuralComparisons]::StructuralEqualityComparer.Equals($saved.Value, $current.Value)) {
        if ($saved.Kind -eq "DWord") {
          # Unity keeps a float preference as 8 bytes of type REG_DWORD. .NET reads that as a long, and
          # New-ItemProperty cannot write it back ("Cannot convert value ... to type System.UInt32": this restore
          # threw exactly when it was needed; the review of PR #396). The bytes go back as they were.
          $bytes = if ($saved.Value -is [long]) { [BitConverter]::GetBytes([long]$saved.Value) } else { [BitConverter]::GetBytes([int]$saved.Value) }
          $code = [HafRegistry]::Set("Software\Unity Technologies\Unity Editor 5.x", $name, 4, $bytes)
          if ($code -ne 0) { throw ("The window preference " + $name + " could not be put back (error " + $code + ").") }
        } else {
          New-ItemProperty -LiteralPath $key -Name $name -Value $saved.Value -PropertyType $saved.Kind -Force | Out-Null
        }
      }
    }
  }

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

  # Take the project of this drill out of the list and close the gap. Nothing else is judged or rewritten: Unity drops
  # dead paths from the list by itself, and a drill of another session can add to it meanwhile (a restore that refused
  # on any other change left this project in the list, 2026-12-18). On a full list (21) the entry Unity pushed off
  # comes back. No apostrophe in this block: it sits inside single quotes of the shell.
  function Remove-DrillProject($before) {
    $after = Read-RecentProjects
    $names = @($after.Keys); $values = @($after.Values)
    $project = $env:HAF_VP_PROJECT.Replace("\", "/").TrimEnd("/")
    $keep = @($values | Where-Object {
      [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($_)).TrimEnd([char]0).Replace("\", "/").TrimEnd("/") -ne $project
    })
    if ($keep.Count -eq $values.Count) { return }
    if ($before.Count -eq 21 -and $keep.Count -eq 20) {
      $last = @($before.Values)[20]
      if ($keep -cnotcontains $last) { $keep += $last }
    }
    for ($i = 0; $i -lt $keep.Count; $i++) {
      if ($keep[$i] -cne $values[$i]) {
        New-ItemProperty -LiteralPath $key -Name $names[$i] -Value ([Convert]::FromBase64String($keep[$i])) -PropertyType Binary -Force | Out-Null
      }
    }
    for ($i = $keep.Count; $i -lt $names.Count; $i++) { Remove-ItemProperty -LiteralPath $key -Name $names[$i] }
  }

  $recent = Read-RecentProjects
  $windowPreferences = Read-WindowPreferences
  $firstArguments = @("-batchmode", "-nographics", "-quit", "-projectPath", ("`"" + $env:HAF_VP_PROJECT + "`""), "-executeMethod", "VehicleLabVerifyPlaceDrill.RunNoGraphics", "-hafVerifyPlaceOutput", ("`"" + $env:HAF_VP_OUTPUT_FIRST + "`""), "-logFile", ("`"" + $env:HAF_VP_LOG_FIRST + "`""))
  $runArguments = @("-batchmode", "-projectPath", ("`"" + $env:HAF_VP_PROJECT + "`""), "-executeMethod", "VehicleLabVerifyPlaceDrill.Run", "-hafVerifyPlaceOutput", ("`"" + $env:HAF_VP_OUTPUT + "`""), "-logFile", ("`"" + $env:HAF_VP_LOG + "`""))
  try {
    $first = Start-Process -FilePath $env:HAF_VP_EDITOR -ArgumentList $firstArguments -WindowStyle Hidden -PassThru
    if (!$first.WaitForExit(300000)) {
      if (!$first.HasExited) { $first.Kill() }
      $first.WaitForExit()
      throw "The start without a graphics device timed out."
    }
    $result = $first.ExitCode
    if ($result -eq 0) {
      $runner = Start-Process -FilePath $env:HAF_VP_EDITOR -ArgumentList $runArguments -WindowStyle Hidden -PassThru
      if (!$runner.WaitForExit(300000)) {
        if (!$runner.HasExited) { $runner.Kill() }
        $runner.WaitForExit()
        throw "The Verify place drill runner timed out."
      }
      $result = $runner.ExitCode
    }
  }
  finally {
    try { Restore-WindowPreferences $windowPreferences }
    finally { Remove-DrillProject $recent }
  }
  exit $result
'
rc=$?
[ -f "$TMPD/nographics.txt" ] || { tail -40 "$TMPD/unity-nographics.log"; echo 'FAIL — the start without a graphics device did not run'; exit 1; }
cat "$TMPD/nographics.txt"
grep -Eq "^TOTAL checks $EXPECT_NOGFX failed 0 screens 0[[:space:]]*$" "$TMPD/nographics.txt" || { echo "FAIL — Verify without a graphics device (rc=$rc; $EXPECT_NOGFX checks expected)"; exit 1; }
[ -f "$TMPD/result.txt" ] || { tail -40 "$TMPD/unity.log"; echo 'FAIL — the Verify place drill did not run'; exit 1; }
cat "$TMPD/result.txt"
if [ "$rc" -eq 0 ] && grep -Eq "^TOTAL checks $EXPECT_ONE failed 0 screens 1[[:space:]]*$" "$TMPD/result.txt"; then
  echo "SKIP — one screen: the $EXPECT_ONE same-screen checks and the $EXPECT_NOGFX without a graphics device passed, the rows with another screen did NOT run"; exit 3
fi
[ "$rc" -eq 0 ] && grep -Eq "^TOTAL checks $EXPECT failed 0 screens [0-9]+[[:space:]]*$" "$TMPD/result.txt" || { echo "FAIL — the place of the Verify report (rc=$rc; $EXPECT checks expected)"; exit 1; }
echo "PASS — the Verify report opens on the Lab's screen ($EXPECT checks), and not at all without a graphics device ($EXPECT_NOGFX checks)"
