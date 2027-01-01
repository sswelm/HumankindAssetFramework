#!/usr/bin/env bash
# Formations of more pawns than the game has places for (Patches/FormationOverridePatch.cs) on the installed game's own
# formation pool and formation code, with a real prefab file, in a temporary Unity editor project: each pawn gets a place under its
# own unit, and Unity logs no error (it logged ten at every start of the game while HAF added the places to the prefab).
# What is not the game's is listed at the top of tools/formation-drill/FormationGameDrill.cs. The game is not started
# and its folders are only read.
#
#   bash tools/formation_game_drill.sh [<Humankind .../Humankind_Data/Managed>]
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
MANAGED="${1:-${HK_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Humankind/Humankind_Data/Managed}}"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
EXPECT=18   # the drill's checks: a run that stops early, or a check that goes missing, is not a PASS
[ -f "$MANAGED/Assembly-CSharp.dll" ] || { echo "SKIP — no game assemblies in $MANAGED; formations of more than nine pawns were NOT drilled"; exit 3; }
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; formations of more than nine pawns were NOT drilled'; exit 3; }
TASK_TEMP_ROOT="$(cd "${TMPDIR:-/tmp}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-formation.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  if [ "$result" -ne 0 ]; then echo "EVIDENCE retained $TMPD"; return 0; fi
  [ -d "$TMPD" ] || return 0
  local resolved="$(cd "$TMPD" && pwd -P)"
  case "$resolved" in
    "$TASK_TEMP_ROOT"/haf-formation.*)
      local attempt
      for ((attempt=0; attempt<30; attempt++)); do rm -rf -- "${resolved:?}" 2>/dev/null && return 0; sleep 1; done
      echo "FAIL — could not clean the runner project: $resolved" >&2; return 1;;
    *) echo "FAIL — refusing cleanup outside the runner temp root: $resolved"; return 1;;
  esac
}
trap cleanup EXIT
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 > "$TMPD/build.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/build.log"; echo 'FAIL — plugin build'; exit 1; }
WROOT="$(cygpath -m "$ROOT")"; WTMP="$(cygpath -m "$TMPD")"; WMANAGED="$(cygpath -m "$MANAGED")"; API="$(cygpath -m "$UNITY")/MonoBleedingEdge/lib/mono/4.7.1-api"
mkdir -p "$TMPD/bin" "$TMPD/project/Assets/Editor" "$TMPD/project/Packages" "$TMPD/project/ProjectSettings"
printf '%s\n' '{"dependencies":{}}' > "$TMPD/project/Packages/manifest.json"
printf '%s\n' 'm_EditorVersion: 2021.3.1f1' > "$TMPD/project/ProjectSettings/ProjectVersion.txt"
cp "$ROOT/tools/formation-drill/FormationDrillBoot.cs" "$TMPD/project/Assets/Editor/" || exit 2
cp "$ROOT/bin/Release/HumankindAssetFramework.dll" "$ROOT/bin/Release/Haf.Schema.dll" "$TMPD/bin/" || exit 2
# named as the plugin's InternalsVisibleTo grants: the drill applies the internal hook classes directly
dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -langversion:latest -target:library -out:"$WTMP/bin/HumankindAssetFramework.Tests.dll" \
  -r:"$API/mscorlib.dll" -r:"$API/System.dll" -r:"$API/System.Core.dll" -r:"$API/Facades/netstandard.dll" \
  -r:"$WMANAGED/UnityEngine.dll" -r:"$WMANAGED/UnityEngine.CoreModule.dll" -r:"$WMANAGED/Amplitude.Mercury.Data.dll" -r:"$WMANAGED/Amplitude.Framework.dll" -r:"$WMANAGED/Assembly-CSharp.dll" \
  -r:"$WTMP/bin/HumankindAssetFramework.dll" -r:"$WROOT/References/BepInEx.dll" -r:"$WROOT/References/0Harmony.dll" \
  "$WROOT/tools/formation-drill/FormationGameDrill.cs" > "$TMPD/compile.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/compile.log"; echo 'FAIL — the drill did not compile'; exit 1; }
HAF_FD_WORK="$WTMP" HAF_FD_REFS="$WROOT/References" HAF_FD_MANAGED="$WMANAGED" timeout 300 "$EDITOR" -batchmode -nographics \
  -projectPath "$WTMP/project" -executeMethod FormationDrillBoot.Run -logFile "$WTMP/unity.log" > /dev/null 2>&1
rc=$?
[ -f "$TMPD/crash.txt" ] && { cat "$TMPD/result.txt" 2>/dev/null; head -c 3000 "$TMPD/crash.txt"; echo; echo 'FAIL — the drill threw'; exit 1; }
[ -f "$TMPD/result.txt" ] || { tail -40 "$TMPD/unity.log"; echo 'FAIL — the drill did not run'; exit 1; }
cat "$TMPD/result.txt"
[ "$rc" -eq 0 ] && grep -q "^TOTAL checks $EXPECT failed 0" "$TMPD/result.txt" || { echo "FAIL — formations of more than nine pawns (rc=$rc; $EXPECT checks expected)"; exit 1; }
echo "PASS — formations of more than nine pawns on the game's own formation code ($EXPECT checks)"
