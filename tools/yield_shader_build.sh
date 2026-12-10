#!/usr/bin/env bash
# HAF's yield icon shader (shaders/HafYieldIcons.shader, .hlsl): built into its asset bundle by a Unity editor and drawn
# with, beside the game's own shader, in a temporary Unity project. No game is started. Not in the push gate (a Unity
# boot with graphics, about half a minute); the push holds the result through tools/check-yield-shader-stamp.sh.
#
#   bash tools/yield_shader_build.sh                 build from the source, draw with the bundle the plugin CARRIES
#   bash tools/yield_shader_build.sh --write         build, draw with the NEW bundle, and when every row passes put it
#                                                    in Patches/Resources and write tools/yield-shader-stamp.txt; then
#                                                    the first form runs: the plugin's own loader on what was written
#   bash tools/yield_shader_build.sh --try           build, draw with the NEW bundle, write nothing: for a source edit
#   ... --images <folder>                            also save what was drawn, as PNGs to look at
#   ... --icons <folder>                             draw the look pictures with these seven PNGs (Food.png ...)
#
# The rows (tools/yield-shader-drill/HafYieldShaderDrill.cs): the source compiles without a warning; the bundle loads from
# memory as the plugin loads it; the shader's exact variant draws what the game's own shader draws, pixel for pixel, from
# the same made-up particles (the game's shader is read from the installed game's bundle: $HK_GAME, default the Steam
# path; without it those rows are SKIPPED and --write refuses); flat, standing and in between; the number; and the
# plugin's own sheet and its own swap of the shader on a material.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
GAME="${HK_GAME:-/c/Program Files (x86)/Steam/steamapps/common/Humankind}"
EXPECT=38   # the drill's rows with the game present: a run that stops early, or a stage that goes missing, is not a PASS
WRITE=0; TRY=0; IMAGES=""; ICONS=""
while [ $# -gt 0 ]; do
  case "$1" in
    --write) WRITE=1;;
    --try) TRY=1;;
    --images|--icons)
      [ $# -ge 2 ] || { echo "usage: $0 [--write|--try] [--images <folder>] [--icons <folder>]"; exit 2; }
      if [ "$1" = --images ]; then IMAGES="$2"; else ICONS="$2"; fi
      shift;;
    *) echo "usage: $0 [--write|--try] [--images <folder>] [--icons <folder>]"; exit 2;;
  esac
  shift
done
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; the yield icon shader was NOT built or drawn with'; exit 3; }
BUNDLE="$ROOT/Patches/Resources/haf_yield_icons.bundle"
TASK_TEMP_ROOT="$(cd "${TMPDIR:-${TEMP:-/tmp}}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-yieldshader.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  if [ "$result" -ne 0 ] && [ "$result" -ne 3 ]; then echo "EVIDENCE retained $TMPD"; return 0; fi
  [ -d "$TMPD" ] || return 0
  local resolved="$(cd "$TMPD" && pwd -P)"
  case "$resolved" in
    "$TASK_TEMP_ROOT"/haf-yieldshader.*)
      local attempt
      for ((attempt=0; attempt<30; attempt++)); do rm -rf -- "${resolved:?}" 2>/dev/null && return 0; sleep 1; done
      echo "FAIL — could not clean the runner project: $resolved" >&2; return 1;;
    *) echo "FAIL — refusing cleanup outside the runner temp root: $resolved"; return 1;;
  esac
}
trap cleanup EXIT
echo "EVIDENCE $TMPD"
# the plugin: its rules paint the sheet the look rows draw, and its own code swaps the shader on a material
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 > "$TMPD/build.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/build.log"; echo 'FAIL — plugin build'; exit 1; }
WTMP="$(cygpath -m "$TMPD")"
P="$TMPD/project"
mkdir -p "$P/Assets/Editor" "$P/Assets/Plugins" "$P/Assets/HafYieldShader" "$P/Packages" "$P/ProjectSettings" "$TMPD/out"
# the engine modules the build and the plugin's DLL use: an empty manifest builds a bundle no runtime can read
printf '%s\n' '{"dependencies":{"com.unity.modules.assetbundle":"1.0.0","com.unity.modules.imageconversion":"1.0.0","com.unity.modules.imgui":"1.0.0","com.unity.modules.audio":"1.0.0","com.unity.modules.physics":"1.0.0","com.unity.modules.jsonserialize":"1.0.0"}}' > "$P/Packages/manifest.json"
printf '%s\n' 'm_EditorVersion: 2021.3.1f1' > "$P/ProjectSettings/ProjectVersion.txt"
# the source as it is copied: --write stamps THIS digest, and refuses when the files are others by the time it writes
SOURCE_BUILT="$(bash "$ROOT/tools/check-yield-shader-stamp.sh" --source-digest)" || { echo "FAIL — the shader's source: $SOURCE_BUILT"; exit 1; }
cp "$ROOT/shaders/HafYieldIcons.shader" "$ROOT/shaders/HafYieldIcons.hlsl" "$ROOT/tools/yield-shader-drill/HafFill.compute" "$P/Assets/HafYieldShader/" || exit 2
[ "$(bash "$ROOT/tools/check-yield-shader-stamp.sh" --source-digest)" = "$SOURCE_BUILT" ] || { echo "FAIL — the shader's source changed while it was copied: run again"; exit 1; }
cp "$ROOT/tools/yield-shader-drill/HafYieldShaderDrill.cs" "$P/Assets/Editor/" || exit 2
cp "$ROOT/bin/Release/HumankindAssetFramework.dll" "$ROOT/bin/Release/Haf.Schema.dll" "$P/Assets/Plugins/" || exit 2
for name in BepInEx 0Harmony Mono.Cecil MonoMod.RuntimeDetour MonoMod.Utils Newtonsoft.Json; do cp "$ROOT/References/$name.dll" "$P/Assets/Plugins/" || exit 2; done
USE=""
if [ "$WRITE" -eq 0 ] && [ "$TRY" -eq 0 ]; then
  [ -f "$BUNDLE" ] || { echo "FAIL — no $BUNDLE: bash tools/yield_shader_build.sh --write makes it"; exit 1; }
  USE="$(cygpath -m "$BUNDLE")"
fi
WGAME=""; [ -d "$GAME/AssetBundles" ] && WGAME="$(cygpath -m "$GAME")"
WIMAGES=""; [ -n "$IMAGES" ] && { mkdir -p "$IMAGES"; WIMAGES="$(cygpath -m "$IMAGES")"; }
WICONS=""; [ -n "$ICONS" ] && WICONS="$(cygpath -m "$ICONS")"
# A graphics-enabled editor draws; started hidden, with a bounded wait that ends only this runner's process.
HAF_YS_EDITOR="$(cygpath -m "$EDITOR")" HAF_YS_PROJECT="$WTMP/project" HAF_YS_OUTPUT="$WTMP/result.txt" HAF_YS_BUNDLE="$WTMP/out" HAF_YS_GAME="$WGAME" \
HAF_YS_IMAGES="$WIMAGES" HAF_YS_ICONS="$WICONS" HAF_YS_USE="$USE" HAF_YS_LOG="$WTMP/unity.log" powershell -NoProfile -Command '
  $runArguments = @("-batchmode", "-force-d3d11", "-projectPath", ("`"" + $env:HAF_YS_PROJECT + "`""), "-executeMethod", "HafYieldShaderDrill.Run",
    "-hafYieldShaderOutput", ("`"" + $env:HAF_YS_OUTPUT + "`""), "-hafYieldShaderBundle", ("`"" + $env:HAF_YS_BUNDLE + "`""),
    "-hafYieldShaderGame", ("`"" + $env:HAF_YS_GAME + "`""), "-hafYieldShaderImages", ("`"" + $env:HAF_YS_IMAGES + "`""),
    "-hafYieldShaderIcons", ("`"" + $env:HAF_YS_ICONS + "`""), "-hafYieldShaderUse", ("`"" + $env:HAF_YS_USE + "`""), "-logFile", ("`"" + $env:HAF_YS_LOG + "`""))
  $runner = Start-Process -FilePath $env:HAF_YS_EDITOR -ArgumentList $runArguments -WindowStyle Hidden -PassThru
  if (!$runner.WaitForExit(600000)) { Stop-Process -Id $runner.Id -Force; Write-Error "the yield shader runner timed out"; exit 1 }
  exit $runner.ExitCode
'
rc=$?
[ -f "$TMPD/result.txt" ] || { grep -nE "error|Error|Exception" "$TMPD/unity.log" | head -30; tail -20 "$TMPD/unity.log"; echo 'FAIL — the shader harness did not run'; exit 1; }
RESULT="$(tr -d '\r' < "$TMPD/result.txt")"
printf '%s\n' "$RESULT"
total="$(printf '%s\n' "$RESULT" | grep -E '^TOTAL ' | tail -1)"
case "$total" in
  "TOTAL passed "*" failed 0 skipped 0") ;;
  "TOTAL passed "*" failed 0 skipped "*)
    [ "$rc" -eq 0 ] || { echo "FAIL — yield icon shader (rc=$rc)"; exit 1; }
    [ "$WRITE" -eq 0 ] || { echo "FAIL — --write needs every row: the game's shader was not there to compare with ($GAME)"; exit 1; }
    echo "SKIP — yield icon shader: the rows above that need the installed game were NOT run"; exit 3;;
  *) echo "FAIL — yield icon shader (rc=$rc)"; exit 1;;
esac
[ "$rc" -eq 0 ] || { echo "FAIL — yield icon shader exited $rc after a clean total"; exit 1; }
passed="$(printf '%s\n' "$total" | sed -n 's/^TOTAL passed \([0-9][0-9]*\) failed 0 skipped 0$/\1/p')"
[ "$passed" = "$EXPECT" ] || { echo "FAIL — yield icon shader ran ${passed:-no} rows, $EXPECT expected (a row was added or lost: EXPECT in tools/yield_shader_build.sh follows the drill)"; exit 1; }
if [ "$WRITE" -eq 1 ]; then
  [ "$(bash "$ROOT/tools/check-yield-shader-stamp.sh" --source-digest)" = "$SOURCE_BUILT" ] || { echo "FAIL — the shader's source changed during the build: the bundle is of the source as it WAS, nothing was written. Run again"; exit 1; }
  built_with="$(printf '%s\n' "$RESULT" | sed -n 's/^graphics: .*; Unity \(.*\)$/\1/p' | head -1)"
  mkdir -p "$(dirname "$BUNDLE")"
  cp "$TMPD/out/haf_yield_icons.bundle" "$BUNDLE" || exit 1
  {
    echo "# Written by tools/yield_shader_build.sh --write: what HAF's yield icon shader bundle was built from, and the bundle."
    echo "# tools/check-yield-shader-stamp.sh compares both with the files as they are (a push step, and one of CI's)."
    echo "source $SOURCE_BUILT"
    echo "bundle $(sha256sum < "$BUNDLE" | cut -d' ' -f1)"
    echo "unity ${built_with:-unknown}"
  } > "$ROOT/tools/yield-shader-stamp.txt"
  echo "WROTE $BUNDLE ($(stat -c %s "$BUNDLE") bytes) and tools/yield-shader-stamp.txt"
  # What was drawn with above came from the file; the game gets it from inside the DLL, through the plugin's loader.
  # That path is the first form of this script: the plugin is built again, now carrying the bundle, and drawn with.
  echo "--- now through the plugin's own loader, from the bundle in the rebuilt DLL ---"
  bash "$0" || { echo "FAIL — the written bundle did not pass through the plugin's own loader"; exit 1; }
  echo "PASS — yield icon shader: built, written, and drawn with through the plugin's own loader"
  exit 0
elif [ "$TRY" -eq 1 ]; then
  echo "TRIED — the new build draws as it should; nothing was written (--write puts it in the plugin)"
else
  bash "$ROOT/tools/check-yield-shader-stamp.sh" || exit 1
fi
echo "PASS — yield icon shader: built, and drawn with beside the game's own ($passed rows)"
