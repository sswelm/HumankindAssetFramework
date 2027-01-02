#!/usr/bin/env bash
# Map view persistence (Patches/CameraPersistPatch.cs) on the installed game's own startup, camera and save descriptor code,
# with a real Camera, in a temporary Unity editor project: without the hooks the game opens on the capital; with them
# save, quit and load brings the camera back. Also free map rotation (Patches/CameraFreeRotate.cs) on the game's own
# mover: the control, a full circle, face north, switching off while turned, and a save's heading brought back by a load. What is not the game's is listed at the top of
# tools/camera-view-drill/CameraViewGameDrill.cs. The game is not started and its folders are only read. The last
# step of every push since 2027-01-01 (a Unity boot, 16 to 20 s on a quiet PC); until then by hand and in the Unity mode only.
# Also exercises the yield icon render hooks with registered command buffers and the game's matrix binders.
#
#   bash tools/camera_view_game_drill.sh [<Humankind .../Humankind_Data/Managed>]
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
MANAGED="${1:-${HK_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Humankind/Humankind_Data/Managed}}"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
EDITOR="${UNITY_EDITOR:-$UNITY/../Unity.exe}"
EXPECT=89   # the drill's checks: a run that stops early, or a check that goes missing, is not a PASS
[ -f "$MANAGED/Assembly-CSharp.dll" ] || { echo "SKIP — no game assemblies in $MANAGED; map view persistence and free map rotation were NOT drilled"; exit 3; }
[ -f "$EDITOR" ] || { echo 'SKIP — Unity missing; map view persistence and free map rotation were NOT drilled'; exit 3; }
TASK_TEMP_ROOT="$(cd "${TMPDIR:-/tmp}" && pwd -P)" || exit 2
TMPD="$(mktemp -d "$TASK_TEMP_ROOT/haf-camera-view.XXXXXXXXXX")" || exit 2
cleanup() {
  local result=$?
  if [ "$result" -ne 0 ]; then echo "EVIDENCE in $TMPD (kept in a run by hand; the gate removes its own temp folder)"; return 0; fi
  [ -d "$TMPD" ] || return 0
  local resolved="$(cd "$TMPD" && pwd -P)"
  case "$resolved" in
    "$TASK_TEMP_ROOT"/haf-camera-view.*)
      local attempt
      for ((attempt=0; attempt<30; attempt++)); do rm -rf -- "${resolved:?}" 2>/dev/null && return 0; sleep 1; done
      echo "NOTE — could not remove the runner project: $resolved" >&2; return 0;;
    *) echo "NOTE — not removed, outside the runner temp root: $resolved"; return 0;;
  esac
}
trap cleanup EXIT
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 > "$TMPD/build.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/build.log"; echo 'FAIL — plugin build'; exit 1; }
WROOT="$(cygpath -m "$ROOT")"; WTMP="$(cygpath -m "$TMPD")"; WMANAGED="$(cygpath -m "$MANAGED")"; API="$(cygpath -m "$UNITY")/MonoBleedingEdge/lib/mono/4.7.1-api"
mkdir -p "$TMPD/bin" "$TMPD/project/Assets/Editor" "$TMPD/project/Packages" "$TMPD/project/ProjectSettings"
printf '%s\n' '{"dependencies":{}}' > "$TMPD/project/Packages/manifest.json"
printf '%s\n' 'm_EditorVersion: 2021.3.1f1' > "$TMPD/project/ProjectSettings/ProjectVersion.txt"
cp "$ROOT/tools/camera-view-drill/CameraViewDrillBoot.cs" "$TMPD/project/Assets/Editor/" || exit 2
cp "$ROOT/bin/Release/HumankindAssetFramework.dll" "$ROOT/bin/Release/Haf.Schema.dll" "$TMPD/bin/" || exit 2
# named as the plugin's InternalsVisibleTo grants: the drill applies the internal hook classes directly
dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -langversion:latest -target:library -out:"$WTMP/bin/HumankindAssetFramework.Tests.dll" \
  -r:"$API/mscorlib.dll" -r:"$API/System.dll" -r:"$API/System.Core.dll" -r:"$API/Facades/netstandard.dll" \
  -r:"$WMANAGED/UnityEngine.CoreModule.dll" -r:"$WMANAGED/UnityEngine.PhysicsModule.dll" -r:"$WMANAGED/Assembly-CSharp.dll" \
  -r:"$WTMP/bin/HumankindAssetFramework.dll" -r:"$WROOT/References/BepInEx.dll" -r:"$WROOT/References/0Harmony.dll" \
  "$WROOT/tools/camera-view-drill/CameraViewGameDrill.cs" > "$TMPD/compile.log" 2>&1
rc=$?; [ "$rc" -eq 0 ] || { cat "$TMPD/compile.log"; echo 'FAIL — the drill did not compile'; exit 1; }
# Unity puts the temporary project at the head of the recent projects (Unity Hub's list): it is taken out again. Never a verdict.
recent_projects() { timeout -k 10 60 powershell -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$ROOT/tools/unity_recent_projects.ps1")" -Before "$(cygpath -w "$TMPD/recent.txt")" "$@" \
  || echo "NOTE — Unity's list of recent projects could not be read or tidied; a temporary project may be left in Unity Hub"; }
recent_projects
HAF_CV_WORK="$WTMP" HAF_CV_REFS="$WROOT/References" HAF_CV_MANAGED="$WMANAGED" timeout -k 30 300 "$EDITOR" -batchmode -force-d3d11 \
  -projectPath "$WTMP/project" -executeMethod CameraViewDrillBoot.Run -logFile "$WTMP/unity.log" > /dev/null 2>&1
rc=$?
recent_projects -Remove "$(cygpath -m -l "$TMPD/project")"
[ -f "$TMPD/crash.txt" ] && { cat "$TMPD/result.txt" 2>/dev/null; head -c 3000 "$TMPD/crash.txt"; echo; echo 'FAIL — the drill threw'; exit 1; }
[ -f "$TMPD/result.txt" ] || { tail -40 "$TMPD/unity.log"; echo 'FAIL — the drill did not run'; exit 1; }
cat "$TMPD/result.txt"
[ "$rc" -eq 0 ] && grep -q "^TOTAL checks $EXPECT failed 0" "$TMPD/result.txt" || { tail -40 "$TMPD/unity.log"; echo "FAIL — map view persistence (rc=$rc; $EXPECT checks expected)"; exit 1; }
echo "PASS — map view persistence on the game's own camera code ($EXPECT checks)"
