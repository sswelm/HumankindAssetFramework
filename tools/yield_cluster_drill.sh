#!/usr/bin/env bash
# Small amounts as icons (Patches/YieldIconClusters.cs) against the installed game's own assemblies, without launching
# the game: the recode hook on the game's SetTileEncodedContent with tiles the game's own EncodeTileValue packed, our
# cell table through the game's FxComponentTextureAtlasManager, and the shapes the game side relies on. The one part
# that is not the game's code is ReadWriteBuffer1D.SetData (it ends in a GPU call): a stub keeps what it is handed.
# What it cannot run: the copy of the layer, its registration, the table swap, the materials. Those need the game.
#
#   bash tools/yield_cluster_drill.sh [<Humankind .../Humankind_Data/Managed>]
#
# The Managed dir is arg 1, else $HK_MANAGED, else the default Steam path (as tools/check-bindings.sh).
# HAF_DRILL_MONOHOST="<mono-host.exe> <Unity .../MonoBleedingEdge>" runs it a second time on Unity's 64-bit Mono, the
# runtime the game uses (the host is tools/deploy-drill/MonoHost.cs, built as tools/deploy_drill.sh builds it).
set -uo pipefail
cd "$(dirname "$0")/.." && ROOT="$(pwd)" || exit 2
MANAGED="${1:-${HK_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Humankind/Humankind_Data/Managed}}"
[ -d "$MANAGED" ] || { echo "SKIP — Managed dir not found: $MANAGED (the yield cluster hook was NOT drilled)"; exit 3; }
for dll in Assembly-CSharp.dll Amplitude.Mercury.Terrain.dll Amplitude.Graphics.dll Amplitude.Mercury.Animation.dll; do
  [ -f "$MANAGED/$dll" ] || { echo "FAIL — $MANAGED is not the game's Managed folder: no $dll in it (HK_MANAGED, or argument 1, takes <Humankind>/Humankind_Data/Managed)"; exit 1; }
done
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 || { echo 'FAIL — plugin build'; exit 1; }
dotnet build "$ROOT/tools/yield-cluster-drill/YieldClusterGameDrill.csproj" -c Release --nologo -v q || { echo 'FAIL — drill build'; exit 1; }
EXE="$ROOT/tools/yield-cluster-drill/bin/Release/HumankindAssetFramework.Tests.exe"
WMANAGED="$(cygpath -m "$MANAGED" 2>/dev/null || echo "$MANAGED")"
WEXE="$(cygpath -m "$EXE" 2>/dev/null || echo "$EXE")"
# The stage is this script's to set, never the shell's: HAF_DRILL_STAGE=load left exported from a hand run would end
# the drill after loading the assemblies, with exit 0 and no check run.
run() {   # $1 = label, the rest = the command
  local label="$1"; shift
  local output rc last
  output=$(HAF_DRILL_STAGE=full "$@" 2>&1); rc=$?
  printf '%s\n' "$output"
  last=$(printf '%s\n' "$output" | tr -d '\r' | grep -E '^DRILL (PASS|FAIL)' | tail -1)
  [ "$last" = "DRILL PASS" ] || { echo "FAIL — yield cluster drill, $label (rc=$rc, no DRILL PASS)"; exit 1; }
  [ "$rc" -eq 0 ] || { echo "FAIL — yield cluster drill, $label exited $rc after DRILL PASS"; exit 1; }
}
run ".NET Framework" "$EXE" "$WMANAGED"
if [ -n "${HAF_DRILL_MONOHOST:-}" ]; then
  # shellcheck disable=SC2086
  eval "set -- $HAF_DRILL_MONOHOST"
  run "Unity's Mono" "$1" "$2" "$WEXE" "$WMANAGED"
fi
echo 'PASS — yield cluster hook and cell table against the game assemblies'
