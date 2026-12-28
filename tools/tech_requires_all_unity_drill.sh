#!/usr/bin/env bash
# Drive the real Tech Requires All window in a temporary Unity editor project: add, save, reload, remove, and read
# every deployed file back with the PLUGIN's parser. The game's config folder is a temp folder (the registry's seam);
# nothing under the Steam install or the modding project is touched. Not in the push gate (a Unity boot).
#
#   bash tools/tech_requires_all_unity_drill.sh
#   bash tools/tech_requires_all_unity_drill.sh --picture <prefix>   also save the Tech Tree window as the editor drew
#                                                                    it, to look at: <prefix>-offset.png (a card's image
#                                                                    moved, the Offset row), <prefix>-scale.png (the image
#                                                                    at 150 percent) and <prefix>-broken.png (the
#                                                                    card image list's banner in the side strip)
set -uo pipefail
EXPECT=418   # the drill's checks: see the count at the end of this script
PICTURE=""
[ "${1:-}" = "--picture" ] && { PICTURE="$(cygpath -m "$(cd "$(dirname "$2")" && pwd)/$(basename "$2")")" || exit 2; }
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; the Tech Requires All window was NOT tested'; exit 3; }
TASK_TEMP_ROOT="$(cd "${TMPDIR:-/tmp}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-tech-all.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  winlock_free
  if [ "$result" -ne 0 ]; then echo "EVIDENCE retained $TMPD"; return 0; fi
  [ -d "$TMPD" ] || return 0
  local resolved="$(cd "$TMPD" && pwd -P)"
  case "$resolved" in
    "$TASK_TEMP_ROOT"/haf-tech-all.*)
      local attempt
      for ((attempt=0; attempt<30; attempt++)); do rm -rf -- "$resolved" 2>/dev/null && return 0; sleep 1; done
      echo "FAIL — could not clean the runner project: $resolved" >&2; return 1;;
    *) echo "FAIL — refusing cleanup outside the runner temp root: $resolved"; return 1;;
  esac
}
. "$ROOT/tools/unity_window_lock.sh"
trap cleanup EXIT
echo "EVIDENCE $TMPD"
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 > "$TMPD/build.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/build.log"; exit 1; }
WROOT="$(cygpath -m "$ROOT")"; WTMP="$(cygpath -m "$TMPD")"; WUNITY="$(cygpath -m "$UNITY")"
mkdir -p "$TMPD/project/Assets/Editor" "$TMPD/project/Assets/Plugins" "$TMPD/project/Packages" "$TMPD/project/ProjectSettings" "$TMPD/config"
printf '%s\n' '{"dependencies":{}}' > "$TMPD/project/Packages/manifest.json"
printf '%s\n' 'm_EditorVersion: 2021.3.1f1' > "$TMPD/project/ProjectSettings/ProjectVersion.txt"
# the plugin DLL (its parser reads the deployed file back) beside the editor package's own schema DLL
cp "$ROOT/bin/Release/HumankindAssetFramework.dll" "$ROOT/editor/Plugins/Haf.Schema.dll" "$TMPD/project/Assets/Plugins/"
for name in BepInEx 0Harmony Mono.Cecil MonoMod.RuntimeDetour MonoMod.Utils Newtonsoft.Json; do cp "$ROOT/References/$name.dll" "$TMPD/project/Assets/Plugins/" || exit 2; done
WJSON="$(cygpath -m "$ROOT/References/Newtonsoft.Json.dll")"
sed -e "s|@UNITY@|$WUNITY|g" -e "s|@ROOT@|$WROOT|g" -e "s|@NEWTONSOFT@|$WJSON|g" -e "s|@OUT@|$WTMP/project/Assets/Editor/TechRequireAllDrill.dll|g" "$ROOT/tools/editor_compile_check.rsp.in" > "$TMPD/compile.rsp"
for f in "$ROOT"/editor/*.cs; do printf '"%s/editor/%s"\n' "$WROOT" "${f##*/}" >> "$TMPD/compile.rsp"; done
printf '"%s/tools/tech-requires-all-drill/TechRequireAllWindowDrill.cs"\n' "$WROOT" >> "$TMPD/compile.rsp"
dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" "@$WTMP/compile.rsp" > "$TMPD/compile.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/compile.log"; echo 'FAIL — the window harness did not compile'; exit 1; }
# A graphics-enabled editor is needed to dispatch window events. Start it hidden; it exits from the drill, with a
# bounded wait that terminates only this runner's process if initialization prevents the drill from starting.
# The drill SHOWS the two windows, and Unity keeps a floating window's place in preferences every project on the
# machine shares (the user's own Tech Tree window among them): the drill puts back what it found (in Finish), and
# this launcher keeps a second copy, because a timeout or a crash can interrupt that (written back byte for byte:
# see Restore-WindowPreferences). Unity also puts the temporary project at the head of the recent projects (the
# Hub's list): it is taken out again afterwards. Both as tools/vehiclelab_verify_place_unity_drill.sh does it
# (2026-12-20; until then every run of this drill left its window places and one more temporary project behind).
# What this does NOT cover: a window the user moves in their own editor while the drill runs is put back to where
# it was when the drill started.
# One Unity window drill at a time: see tools/unity_window_lock.sh.
winlock_take || exit 1
HAF_TA_EDITOR="$(cygpath -m "$EDITOR")" HAF_TA_PROJECT="$WTMP/project" HAF_TA_OUTPUT="$WTMP/result.txt" HAF_TA_CONFIG="$WTMP/config" HAF_TA_LOG="$WTMP/unity.log" HAF_TA_PICTURE="$PICTURE" powershell -NoProfile -Command '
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
        if ($name -cmatch "^(TechTreeWindow|TechRequireAllWindow)[xywhz]_h[0-9]+$") {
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
    $project = $env:HAF_TA_PROJECT.Replace("\", "/").TrimEnd("/")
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
  $runArguments = @("-batchmode", "-projectPath", ("`"" + $env:HAF_TA_PROJECT + "`""), "-executeMethod", "TechRequireAllWindowDrill.Run", "-hafTechAllOutput", ("`"" + $env:HAF_TA_OUTPUT + "`""), "-hafTechAllConfig", ("`"" + $env:HAF_TA_CONFIG + "`""), "-logFile", ("`"" + $env:HAF_TA_LOG + "`""))
  if ($env:HAF_TA_PICTURE) { $runArguments += @("-hafTechAllPicture", ("`"" + $env:HAF_TA_PICTURE + "`"")) }
  $result = 1
  try {
    $runner = Start-Process -FilePath $env:HAF_TA_EDITOR -ArgumentList $runArguments -WindowStyle Hidden -PassThru
    if (!$runner.WaitForExit(240000)) {
      if (!$runner.HasExited) { $runner.Kill() }
      $runner.WaitForExit()
      throw "Tech Requires All window runner timed out"
    }
    $result = $runner.ExitCode
  }
  finally {
    try { Restore-WindowPreferences $windowPreferences }
    finally { Remove-DrillProject $recent }
  }
  exit $result
'
rc=$?
[ -f "$TMPD/result.txt" ] || { tail -40 "$TMPD/unity.log"; echo 'FAIL — the window harness did not run'; exit 1; }
cat "$TMPD/result.txt"
[ "$rc" -eq 0 ] && grep -q '^TOTAL failed 0' "$TMPD/result.txt" || { echo "FAIL — Tech Requires All window (rc=$rc)"; exit 1; }
# The drill's own checks, counted in its result file (this script's last line is not one of them): a step that stops
# early or goes missing is not a PASS. The number follows the drill.
counted=$(grep -c '^PASS ' "$TMPD/result.txt")
[ "$counted" = "$EXPECT" ] || { echo "FAIL — Tech Requires All window ran $counted checks, $EXPECT expected (a check was added or lost: EXPECT in tools/tech_requires_all_unity_drill.sh follows the drill)"; exit 1; }
echo "PASS — Tech Requires All window and Tech Tree viewer under Unity, $counted checks"
