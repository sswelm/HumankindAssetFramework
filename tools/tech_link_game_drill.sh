#!/usr/bin/env bash
# The tech screen's link hook (Patches/TechLinkPatch.cs) against the installed game's own code, without launching the
# game: TechnologyScreen_Links.Link.RebuildCurve on links between cards at chosen places. First unhooked, as the
# control (the game's elbow, its level line, and its slanted line from centre to centre for cards that are close
# together), then with the hook applied as the plugin applies it: the links the game routes itself come out piece for
# piece as before, the ones it gives up on get the elbow or the vertical line, a failure hands the link back to the
# game, and the switch turns it off. A second run, in a process of its own, gives the hook a link class it does not
# know: it must say so once and leave every link to the game. A third runs the game's real RefreshViewport before
# and after the visibility hook: mirrored routes crossing the viewport must stay visible.
# What is not the game's code: a card's rectangle (a table; the game reads the live widget) and the engine reads of
# the game's log line. The viewport stage supplies UITransform's managed position/size fields without stubbing its
# getters. What it cannot show: the line on screen, its colour and fade.
#
#   bash tools/tech_link_game_drill.sh [<Humankind .../Humankind_Data/Managed>]
#
# The Managed dir is arg 1, else $HK_MANAGED, else the default Steam path (as tools/check-bindings.sh).
#
# ON UNITY'S 64-BIT MONO ONLY, the runtime the game uses: the game's RebuildCurve names an engine call
# (gameObject), and .NET Framework refuses to compile such a method at all, hooked or not. The run enters the editor's
# own Mono through tools/deploy-drill/MonoHost.cs, as tools/yield_cluster_drill.sh does. Without the game or without a
# Unity editor ($UNITY, default below) the script exits 3: SKIP, the hook was not drilled.
set -uo pipefail
cd "$(dirname "$0")/.." && ROOT="$(pwd)" || exit 2
EXPECT_FULL=32      # the drill's checks: a run that stops early, or a part that goes missing, is not a PASS
EXPECT_UNKNOWN=9
EXPECT_VIEWPORT=24
MANAGED="${1:-${HK_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Humankind/Humankind_Data/Managed}}"
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
[ -d "$MANAGED" ] || { echo "SKIP — Managed dir not found: $MANAGED (the tech link hook was NOT drilled)"; exit 3; }
for dll in Assembly-CSharp.dll Amplitude.UI.dll; do
  [ -f "$MANAGED/$dll" ] || { echo "FAIL — $MANAGED is not the game's Managed folder: no $dll in it (HK_MANAGED, or argument 1, takes <Humankind>/Humankind_Data/Managed)"; exit 1; }
done
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
for f in "$CSC" "$UNITY/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "SKIP — Unity prerequisite not found: $f (set UNITY=<Unity 2021.3 .../Editor/Data>). The tech link hook runs on Unity's Mono only and was NOT drilled"; exit 3; }
done
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 || { echo 'FAIL — plugin build'; exit 1; }
dotnet build "$ROOT/tools/tech-link-drill/TechLinkGameDrill.csproj" -c Release --nologo -v q || { echo 'FAIL — drill build'; exit 1; }
EXE="$ROOT/tools/tech-link-drill/bin/Release/HumankindAssetFramework.Tests.exe"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
WMANAGED="$(cygpath -m "$MANAGED" 2>/dev/null || echo "$MANAGED")"
WEXE="$(cygpath -m "$EXE" 2>/dev/null || echo "$EXE")"

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-techlink.XXXXXXXXXX")" || { echo "FAIL — no temp directory"; exit 1; }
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
    *) echo "FAIL — tech link drill, $label: the run did not report Unity's 64-bit Mono as its runtime"; exit 1 ;;
  esac
  last=$(printf '%s\n' "$output" | grep -E '^DRILL (PASS|FAIL)' | tail -1)
  [ "$last" = "DRILL PASS" ] || { echo "FAIL — tech link drill, $label (rc=$rc, no DRILL PASS)"; exit 1; }
  [ "$rc" -eq 0 ] || { echo "FAIL — tech link drill, $label exited $rc after DRILL PASS"; exit 1; }
  counted=$(printf '%s\n' "$output" | sed -n 's/^\([0-9][0-9]*\) checks, 0 failed$/\1/p' | tail -1)
  [ "$counted" = "$expect" ] || { echo "FAIL — tech link drill, $label ran ${counted:-no} checks, $expect expected (a check was added or lost: the EXPECT values in tools/tech_link_game_drill.sh follow the drill)"; exit 1; }
}

# The stage is this script's to set, never the shell's (a stage left exported from a hand run would run twice and pass).
OUT=$(HAF_DRILL_STAGE=full "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP" 2>&1); rc=$?
judge "the hook" "$EXPECT_FULL" "$rc" "$OUT"
OUT=$(HAF_DRILL_STAGE=unknown "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP" 2>&1); rc=$?
judge "a link class of another shape" "$EXPECT_UNKNOWN" "$rc" "$OUT"
OUT=$(HAF_DRILL_STAGE=viewport "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP" 2>&1); rc=$?
judge "viewport culling" "$EXPECT_VIEWPORT" "$rc" "$OUT"
echo "PASS — tech link hooks against the game assemblies on Unity's 64-bit Mono, $EXPECT_FULL + $EXPECT_UNKNOWN + $EXPECT_VIEWPORT checks"
