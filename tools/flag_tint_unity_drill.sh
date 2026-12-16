#!/usr/bin/env bash
# Run the Unity side of "Flags in the owner's colour" (editor/EmpireFlagBake.cs) in a temporary Unity editor project:
# skinned meshes with bone weights, a readable atlas, and a mask texture saved and reloaded as an asset.
# It also runs static extraction selection through the Factory with SDK stand-ins. It starts a Unity editor.
#   bash tools/flag_tint_unity_drill.sh
# The static bake's step runs too (atlas cells from Unity's packer). To mark a real Vehicle Lab file on Unity's Mono:
#   HAF_FLAG_DRILL_GLB=<file.glb> [HAF_FLAG_DRILL_GLB_SHA256=<hash the marked file must have>] bash tools/flag_tint_unity_drill.sh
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
mkdir -p "$TMPD/project/Assets/Editor" "$TMPD/project/Assets/Plugins" "$TMPD/project/Packages" "$TMPD/project/ProjectSettings"
printf '%s\n' '{"dependencies":{}}' > "$TMPD/project/Packages/manifest.json"
printf '%s\n' 'm_EditorVersion: 2021.3.1f1' > "$TMPD/project/ProjectSettings/ProjectVersion.txt"
WJSON="$(cygpath -m "$ROOT/References/Newtonsoft.Json.dll")"
sed -e "s|@UNITY@|$WUNITY|g" -e "s|@ROOT@|$WROOT|g" -e "s|@NEWTONSOFT@|$WJSON|g" -e "s|@OUT@|$WTMP/project/Assets/Editor/FlagTintDrill.dll|g" "$ROOT/tools/editor_compile_check.rsp.in" > "$TMPD/compile.rsp"
# Keep the editor's automatic backup hooks and update checks out of the temporary project.
sed '/^\[InitializeOnLoad\]/d' "$ROOT/editor/BackupAuto.cs" > "$TMPD/BackupAuto.cs"
for f in "$ROOT"/editor/*.cs; do
  case "${f##*/}" in BackupAuto.cs|HafUpdateCheck.cs) continue;; esac
  printf '"%s/editor/%s"\n' "$WROOT" "${f##*/}" >> "$TMPD/compile.rsp"
done
printf '"%s/BackupAuto.cs"\n' "$WTMP" >> "$TMPD/compile.rsp"
printf '"%s/tools/flag-tint-drill/FlagTintBakeDrill.cs"\n' "$WROOT" >> "$TMPD/compile.rsp"
cp "$ROOT/References/Newtonsoft.Json.dll" "$ROOT/editor/Plugins/Haf.Schema.dll" "$TMPD/project/Assets/Plugins/" || exit 2
cp "$ROOT/editor/FlagPreview.shader" "$TMPD/project/Assets/FlagPreview.shader" || exit 2   # the preview's stand-in colour shader, compiled by this Unity
mkdir -p "$TMPD/project/Tools/glbconv" || exit 2
cp "$ROOT/editor/Tools~/glbconv/glbconv.exe" "$TMPD/project/Tools/glbconv/" || exit 2
dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" "@$WTMP/compile.rsp" > "$TMPD/compile.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/compile.log"; echo 'FAIL — the flag drill did not compile'; exit 1; }
# Unity can shift recent projects when it opens the temporary project. Undo the shift only if the list
# changed by the drill entry and, at capacity, the evicted last entry.
HAF_FLAG_EDITOR="$(cygpath -m "$EDITOR")" HAF_FLAG_PROJECT="$WTMP/project" HAF_FLAG_OUTPUT="$WTMP/result.txt" HAF_FLAG_LOG="$WTMP/unity.log" powershell -NoProfile -Command '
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
    $project = $env:HAF_FLAG_PROJECT.Replace("\", "/").TrimEnd("/")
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
  $runArguments = @("-batchmode", "-projectPath", ("`"" + $env:HAF_FLAG_PROJECT + "`""), "-executeMethod", "FlagTintBakeDrill.Run", "-hafFlagTintOutput", ("`"" + $env:HAF_FLAG_OUTPUT + "`""), "-logFile", ("`"" + $env:HAF_FLAG_LOG + "`""))
  try {
    $runner = Start-Process -FilePath $env:HAF_FLAG_EDITOR -ArgumentList ($runArguments + "-quit") -WindowStyle Hidden -PassThru
    if (!$runner.WaitForExit(1500000)) {
      if (!$runner.HasExited) { $runner.Kill() }
      $runner.WaitForExit()
      throw "The flag drill runner timed out."
    }
    $result = $runner.ExitCode
  }
  finally {
    Restore-RecentProjects $recent
  }
  exit $result
'
rc=$?
[ -f "$TMPD/result.txt" ] || { tail -40 "$TMPD/unity.log"; echo 'FAIL — the flag drill did not run'; exit 1; }
cat "$TMPD/result.txt"
[ "$rc" -eq 0 ] && grep -Eq '^TOTAL failed 0[[:space:]]*$' "$TMPD/result.txt" || { grep -n "flags in the owner" "$TMPD/unity.log" | head -20; echo "FAIL — flag bake step under Unity (rc=$rc)"; exit 1; }
grep -E "flags in the owner|nation flag" "$TMPD/unity.log" | sort -u | head -40
echo 'PASS — flag bake step under Unity'
