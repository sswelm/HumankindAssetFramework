#!/usr/bin/env bash
# [Buffers] LoadOnFirstUse (Patches/LazyMeshes.cs) against the installed game's own code, without launching the game:
# AnimationManager.RegisterMeshCollection / FxLoad / FxUnload, Skeleton.Load, GetMeshIndex and ContentLayer.Apply. First
# unhooked, as the control (a registered skeleton's meshes are stored at once; the game's unload leaves their numbers),
# then with the hooks applied as the plugin applies them: a held skeleton gets its number and no mesh, the game's own
# skeletons and props are untouched, the unit's appearance stores the meshes under the same number, a second game in one
# run and a registration before the effects are ready keep what waits waiting.
# What is not the game's code: the layer knows every mesh beforehand (nothing is encoded) and its buffers are empty
# (nothing is sent). It shows neither the picture nor the time a first use takes; those need the game.
#
#   bash tools/lazy_meshes_game_drill.sh [<Humankind .../Humankind_Data/Managed>]
#
# The Managed dir is arg 1, else $HK_MANAGED, else the default Steam path. Runs in the Unity editor's own 64-bit Mono
# through tools/deploy-drill/MonoHost.cs; without the game or a Unity editor ($UNITY) it exits 3: SKIP, not drilled.
set -uo pipefail
cd "$(dirname "$0")/.." && ROOT="$(pwd)" || exit 2
EXPECT=26      # the drill's checks: a run that stops early, or a part that goes missing, is not a PASS
MANAGED="${1:-${HK_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Humankind/Humankind_Data/Managed}}"
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
[ -d "$MANAGED" ] || { echo "SKIP — Managed dir not found: $MANAGED (the load-on-first-use hooks were NOT drilled)"; exit 3; }
for dll in Assembly-CSharp.dll; do
  [ -f "$MANAGED/$dll" ] || { echo "FAIL — $MANAGED is not the game's Managed folder: no $dll in it (HK_MANAGED, or argument 1, takes <Humankind>/Humankind_Data/Managed)"; exit 1; }
done
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
for f in "$CSC" "$UNITY/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "SKIP — Unity prerequisite not found: $f (set UNITY=<Unity 2021.3 .../Editor/Data>). The load-on-first-use hooks run on Unity's Mono only and were NOT drilled"; exit 3; }
done
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 || { echo 'FAIL — plugin build'; exit 1; }
dotnet build "$ROOT/tools/lazy-meshes-drill/LazyMeshesGameDrill.csproj" -c Release --nologo -v q || { echo 'FAIL — drill build'; exit 1; }
EXE="$ROOT/tools/lazy-meshes-drill/bin/Release/HumankindAssetFramework.Tests.exe"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
WMANAGED="$(cygpath -m "$MANAGED" 2>/dev/null || echo "$MANAGED")"
WEXE="$(cygpath -m "$EXE" 2>/dev/null || echo "$EXE")"

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-lazymeshes.XXXXXXXXXX")" || { echo "FAIL — no temp directory"; exit 1; }
trap 'rm -rf "$TMPD"' EXIT
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -platform:x64 -out:"$WTMP/mono-host.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" "$WROOT/tools/deploy-drill/MonoHost.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/mono-host.exe" ]; then echo "$OUT" | grep -E "error" | head -10; echo "FAIL — the 64-bit Mono bootstrap did not compile (csc rc=$rc)"; exit 1; fi

judge() {   # judge <label> <expected checks> <rc> <output>: the runtime, the drill's own verdict line, its exit code and its count of checks
  local label="$1" expect="$2" rc="$3" output="$4" last counted
  printf '%s\n' "$output"
  output=$(printf '%s\n' "$output" | tr -d '\r')
  # Matched in the shell, not with `grep -q` at the end of a pipe (under pipefail that reads as "not found" now and then).
  case "$output" in
    *"runtime: Mono 64-bit"*) ;;
    *) echo "FAIL — load-on-first-use drill, $label: the run did not report Unity's 64-bit Mono as its runtime"; exit 1 ;;
  esac
  last=$(printf '%s\n' "$output" | grep -E '^DRILL (PASS|FAIL)' | tail -1)
  [ "$last" = "DRILL PASS" ] || { echo "FAIL — load-on-first-use drill, $label (rc=$rc, no DRILL PASS)"; exit 1; }
  [ "$rc" -eq 0 ] || { echo "FAIL — load-on-first-use drill, $label exited $rc after DRILL PASS"; exit 1; }
  counted=$(printf '%s\n' "$output" | sed -n 's/^\([0-9][0-9]*\) checks, 0 failed$/\1/p' | tail -1)
  [ "$counted" = "$expect" ] || { echo "FAIL — load-on-first-use drill, $label ran ${counted:-no} checks, $expect expected (a check was added or lost: EXPECT in tools/lazy_meshes_game_drill.sh follows the drill)"; exit 1; }
}

OUT=$("$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP" 2>&1); rc=$?
judge "the hooks" "$EXPECT" "$rc" "$OUT"
echo "PASS — load-on-first-use hooks against the game assemblies on Unity's 64-bit Mono, $EXPECT checks"
