#!/usr/bin/env bash
# The naval stealth hooks (Patches/NavalStealthPatch.cs) against the installed game's own code, without launching the
# game. The game's property engine is started for real, a small world is put in it through the game's own allocator
# (three empires, four territories, three tiles; destroyers, scouts, sonar buoys, a patrol plane; hidden submarines,
# spies and squadrons), and the game's own stealth methods are called: first unhooked, as the control (a submarine
# and a spy lose the same detection a turn), then with the hooks applied as the plugin applies them and
# haf_naval_stealth.json in place - the submarine loses the naval value, a stealth plane the air one, the spy the regular one, a submarine where
# only a scout watches regains stealth, a unit's own line beats its class, a mixed army gets the higher, another
# empire may lead the naval value, a protecting agreement and an inactive district count as the game counts them,
# missiles aboard a submarine are found like their ship, the screen's own data copy carries every change of the
# naval value in the frame it happens in, a wrong name in the file is said once, the two warnings of a new turn and
# the detection an infiltration is rated by follow the same value, so does the hint under the cursor for a move, a fixed value works where the regular one is 0,
# the infrastructure of a city adds its values in each of the city's territories, for the empire that has the city,
# and a failure reported after going live switches the whole feature off. A second run, in a process of its own,
# applies the hooks WITHOUT a file: all nine rewritten methods must give the unhooked numbers. A third run has a file
# whose diminishingFactor is above 0: every further unit in a territory counts for that part of the one before it. A fourth
# run has a file with security detection: spies are found by it alone, and a city's police gives it. A fifth has stealth
# thresholds. The last two have critical rolls, without and with the number of units counting: 600 turns each, in which every
# total the detectors' separate rolls can make must come and no other, while every screen stays the same.
# What is not the game's code: the drill's descriptors (a unit's detection and stealth pool, a copy of the game's
# formula for a territory's detection: the game's data bundles are not loaded), the unit, district and infrastructure definitions,
# the three-tile world, and five stubs (an entity registering with the sandbox, the refresh callback, the invisible
# status a stealth change sets, the question for it, and the formula that turns an infiltration's detection into
# experience). What it cannot show: the Intelligence screen's hooks are applied to the real widgets' methods but no
# widget is drawn.
#
#   bash tools/naval_stealth_game_drill.sh [<Humankind .../Humankind_Data/Managed>]
#
# The Managed dir is arg 1, else $HK_MANAGED, else the default Steam path (as tools/check-bindings.sh).
#
# ON UNITY'S 64-BIT MONO ONLY, the runtime the game uses: the engine scans every type of the game's simulation
# assembly when it starts, and .NET Framework cannot load one of them. The run enters the editor's own Mono through
# tools/deploy-drill/MonoHost.cs, as tools/tech_link_game_drill.sh does. Without the game or without a Unity editor
# ($UNITY, default below) the script exits 3: SKIP, the hooks were not drilled.
set -uo pipefail
cd "$(dirname "$0")/.." && ROOT="$(pwd)" || exit 2
EXPECT_FULL=92      # the drill's checks: a run that stops early, or a part that goes missing, is not a PASS
EXPECT_NOFILE=20
EXPECT_QUANTITY=49
EXPECT_SECURITY=31
EXPECT_THRESHOLD=41
EXPECT_CRITICAL=46
MANAGED="${1:-${HK_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Humankind/Humankind_Data/Managed}}"
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
[ -d "$MANAGED" ] || { echo "SKIP — Managed dir not found: $MANAGED (the naval stealth hooks were NOT drilled)"; exit 3; }
for dll in Assembly-CSharp.dll Amplitude.Mercury.Firstpass.dll Amplitude.Framework.dll Amplitude.Mercury.Data.dll; do
  [ -f "$MANAGED/$dll" ] || { echo "FAIL — $MANAGED is not the game's Managed folder: no $dll in it (HK_MANAGED, or argument 1, takes <Humankind>/Humankind_Data/Managed)"; exit 1; }
done
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
for f in "$CSC" "$UNITY/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "SKIP — Unity prerequisite not found: $f (set UNITY=<Unity 2021.3 .../Editor/Data>). The naval stealth hooks run on Unity's Mono only and were NOT drilled"; exit 3; }
done
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 || { echo 'FAIL — plugin build'; exit 1; }
dotnet build "$ROOT/tools/naval-stealth-drill/NavalStealthGameDrill.csproj" -c Release --nologo -v q || { echo 'FAIL — drill build'; exit 1; }
EXE="$ROOT/tools/naval-stealth-drill/bin/Release/HumankindAssetFramework.Tests.exe"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
WMANAGED="$(cygpath -m "$MANAGED" 2>/dev/null || echo "$MANAGED")"
WEXE="$(cygpath -m "$EXE" 2>/dev/null || echo "$EXE")"

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-navalstealth.XXXXXXXXXX")" || { echo "FAIL — no temp directory"; exit 1; }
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
    *) echo "FAIL — naval stealth drill, $label: the run did not report Unity's 64-bit Mono as its runtime"; exit 1 ;;
  esac
  last=$(printf '%s\n' "$output" | grep -E '^DRILL (PASS|FAIL)' | tail -1)
  [ "$last" = "DRILL PASS" ] || { echo "FAIL — naval stealth drill, $label (rc=$rc, no DRILL PASS)"; exit 1; }
  [ "$rc" -eq 0 ] || { echo "FAIL — naval stealth drill, $label exited $rc after DRILL PASS"; exit 1; }
  counted=$(printf '%s\n' "$output" | sed -n 's/^\([0-9][0-9]*\) checks, 0 failed$/\1/p' | tail -1)
  [ "$counted" = "$expect" ] || { echo "FAIL — naval stealth drill, $label ran ${counted:-no} checks, $expect expected (a check was added or lost: the EXPECT values in tools/naval_stealth_game_drill.sh follow the drill)"; exit 1; }
}

# The stage is this script's to set, never the shell's (a stage left exported from a hand run would run twice and pass).
# A scratch folder per stage: the plugin reads haf_naval_stealth.json from it, and the second stage must find none.
mkdir -p "$TMPD/full" "$TMPD/nofile" "$TMPD/quantity" "$TMPD/security" "$TMPD/threshold" "$TMPD/critical" "$TMPD/critical-quantity"
OUT=$(HAF_DRILL_STAGE=full "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP/full" 2>&1); rc=$?
judge "the hooks with a file" "$EXPECT_FULL" "$rc" "$OUT"
OUT=$(HAF_DRILL_STAGE=nofile "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP/nofile" 2>&1); rc=$?
judge "the hooks without a file" "$EXPECT_NOFILE" "$rc" "$OUT"
OUT=$(HAF_DRILL_STAGE=quantity "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP/quantity" 2>&1); rc=$?
judge "the number of units counts" "$EXPECT_QUANTITY" "$rc" "$OUT"
OUT=$(HAF_DRILL_STAGE=security "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP/security" 2>&1); rc=$?
judge "spies are found by security" "$EXPECT_SECURITY" "$rc" "$OUT"
OUT=$(HAF_DRILL_STAGE=threshold "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP/threshold" 2>&1); rc=$?
judge "some hidden units are harder to find" "$EXPECT_THRESHOLD" "$rc" "$OUT"
for stage in critical critical-quantity; do
  OUT=$(HAF_DRILL_STAGE=$stage "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP/$stage" 2>&1); rc=$?
  judge "every detector rolls ($stage)" "$EXPECT_CRITICAL" "$rc" "$OUT"
done
echo "PASS — naval stealth hooks against the game assemblies on Unity's 64-bit Mono, $EXPECT_FULL + $EXPECT_NOFILE + $EXPECT_QUANTITY + $EXPECT_SECURITY + $EXPECT_THRESHOLD + 2 x $EXPECT_CRITICAL checks"
