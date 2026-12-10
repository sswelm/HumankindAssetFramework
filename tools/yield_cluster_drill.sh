#!/usr/bin/env bash
# Small amounts as icons (Patches/YieldIconClusters.cs) against the installed game's own assemblies, without launching
# the game: the recode hook on the game's SetTileEncodedContent, reached through reflection AND through the game's own
# compiled caller (PresentationFimsController.CopyToEncodedFims), with tiles the game's own EncodeTileValue packed; our
# cell table through the game's FxComponentTextureAtlasManager; the shapes the game side relies on; what painting our
# sheet costs. The one part that is not the game's code is ReadWriteBuffer1D.SetData (it ends in a GPU call): a stub
# keeps what it is handed.
# What it cannot run: the copy of the layer, its registration, the table swap, the materials. Those need the game.
#
#   bash tools/yield_cluster_drill.sh [<Humankind .../Humankind_Data/Managed>]
#
# The Managed dir is arg 1, else $HK_MANAGED, else the default Steam path (as tools/check-bindings.sh).
#
# TWO RUNS, and both are the claim: on .NET Framework, and on Unity's 64-bit Mono, the runtime the game uses (a hook that
# a JIT inlines past, or a struct array pinned differently, shows only there). The second run enters the editor's own
# Mono through tools/deploy-drill/MonoHost.cs, built here with Unity's compiler as tools/fbx_drill.sh builds it. Without
# a Unity editor ($UNITY, default below) the first run still judges, and the script then exits 3: SKIP, the Mono claim
# was not tested.
set -uo pipefail
cd "$(dirname "$0")/.." && ROOT="$(pwd)" || exit 2
EXPECT=47   # the drill's checks: a run that stops early, or a stage that goes missing, is not a PASS
MANAGED="${1:-${HK_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Humankind/Humankind_Data/Managed}}"
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
[ -d "$MANAGED" ] || { echo "SKIP — Managed dir not found: $MANAGED (the yield cluster hook was NOT drilled)"; exit 3; }
for dll in Assembly-CSharp.dll Amplitude.Mercury.Terrain.dll Amplitude.Graphics.dll Amplitude.Mercury.Animation.dll; do
  [ -f "$MANAGED/$dll" ] || { echo "FAIL — $MANAGED is not the game's Managed folder: no $dll in it (HK_MANAGED, or argument 1, takes <Humankind>/Humankind_Data/Managed)"; exit 1; }
done
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 || { echo 'FAIL — plugin build'; exit 1; }
dotnet build "$ROOT/tools/yield-cluster-drill/YieldClusterGameDrill.csproj" -c Release --nologo -v q || { echo 'FAIL — drill build'; exit 1; }
EXE="$ROOT/tools/yield-cluster-drill/bin/Release/HumankindAssetFramework.Tests.exe"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
WMANAGED="$(cygpath -m "$MANAGED" 2>/dev/null || echo "$MANAGED")"
WEXE="$(cygpath -m "$EXE" 2>/dev/null || echo "$EXE")"

judge() {   # judge <label> <rc> <output>: the drill's own last verdict line, its exit code and its count of checks
  local label="$1" rc="$2" output="$3" last counted
  printf '%s\n' "$output"
  output=$(printf '%s\n' "$output" | tr -d '\r')
  last=$(printf '%s\n' "$output" | grep -E '^DRILL (PASS|FAIL)' | tail -1)
  [ "$last" = "DRILL PASS" ] || { echo "FAIL — yield cluster drill, $label (rc=$rc, no DRILL PASS)"; exit 1; }
  [ "$rc" -eq 0 ] || { echo "FAIL — yield cluster drill, $label exited $rc after DRILL PASS"; exit 1; }
  counted=$(printf '%s\n' "$output" | sed -n 's/^\([0-9][0-9]*\) checks, 0 failed$/\1/p' | tail -1)
  [ "$counted" = "$EXPECT" ] || { echo "FAIL — yield cluster drill, $label ran ${counted:-no} checks, $EXPECT expected (a check was added or lost: EXPECT in tools/yield_cluster_drill.sh follows the drill)"; exit 1; }
}

OUT=$("$EXE" "$WMANAGED" 2>&1); rc=$?
judge ".NET Framework" "$rc" "$OUT"

CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
for f in "$CSC" "$UNITY/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "SKIP — Unity prerequisite not found: $f (set UNITY=<Unity 2021.3 .../Editor/Data>). The .NET Framework run above passed; the run on Unity's Mono, the game's runtime, was NOT made"; exit 3; }
done
TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-yieldcluster.XXXXXXXXXX")" || { echo "FAIL — no temp directory"; exit 1; }
trap 'rm -rf "$TMPD"' EXIT
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -platform:x64 -out:"$WTMP/mono-host.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" "$WROOT/tools/deploy-drill/MonoHost.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/mono-host.exe" ]; then echo "$OUT" | grep -E "error" | head -10; echo "FAIL — the 64-bit Mono bootstrap did not compile (csc rc=$rc)"; exit 1; fi
OUT=$("$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" 2>&1); rc=$?
# Matched in the shell, not with `grep -q` at the end of a pipe: grep leaves at its first match, the command before it
# dies of the closed pipe, and under pipefail that reads as "not found" (one run in a dozen on 2026-12-10).
case "$OUT" in
  *"runtime: Mono 64-bit"*) ;;
  *) printf '%s\n' "${OUT:0:2000}"; echo "FAIL — the second run did not report Unity's 64-bit Mono as its runtime"; exit 1 ;;
esac
judge "Unity's 64-bit Mono" "$rc" "$OUT"
echo "PASS — yield cluster hook and cell table against the game assemblies, $EXPECT checks on .NET Framework and on Unity's 64-bit Mono"
