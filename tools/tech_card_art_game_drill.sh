#!/usr/bin/env bash
# The tech screen's card image hook (Patches/TechCardArtPatch.cs) against the installed game's own code, without
# launching the game: a TechnologyItem with its two images, given the numbers of the game's prefab, bound through the
# game's own TechnologyItem.Bind. First unhooked, as the control (the game's own layout puts the image's box 200 right
# of the card's left edge and 60 above its top, and an anchor written by hand moves it), then with the hook applied
# as the plugin applies it: a listed technology's image is moved through the game's own anchor setters and the
# game's own layout puts it where the Tech Tree window draws it (editor/TechCardArtRules.cs), a pooled card given
# another technology goes to that one's place or back where the game has it, a failure leaves the card as it was,
# and the switch turns it off. A mirrored entry turns both images' texture scale over through the game's own setter
# (UIAbstractImage.TextureScale) and a pooled card gets the game's scale back. A scaled entry makes the box itself
# larger or smaller about its centre through the game's own size setter (UITransform.WidthHeight). Seven more runs, each in a process of its own: no list file, a list file that is cut
# off, a list file another program holds, the switch off from the start, a card with two such images, a card with
# none, and a card class the hook does not know. In each of those every image must stay where the game has it, said once where something is wrong and not
# at all where nothing is.
# What is not the game's code: the body of Bind (a stand-in that writes the card's new technology name where the
# real body does; the hook is its postfix), most widgets' sorting range (set
# to Invalid, the state of a widget outside the hierarchy: the game's setter then stores the anchor and the drill
# calls the game's layout step itself; one block gives a box a valid range, as in the game, and there the setter
# alone moves it) and Unity's GetComponent (a seam). What it cannot show: the image and the card's tooltip on screen.
#
#   bash tools/tech_card_art_game_drill.sh [<Humankind .../Humankind_Data/Managed>]
#
# The Managed dir is arg 1, else $HK_MANAGED, else the default Steam path (as tools/check-bindings.sh).
#
# ON UNITY'S 64-BIT MONO ONLY, the runtime the game uses: the game's Bind names engine calls, and .NET Framework
# refuses to compile such a method at all, hooked or not. The run enters the editor's own Mono through
# tools/deploy-drill/MonoHost.cs, as tools/tech_link_game_drill.sh does. Without the game or without a Unity editor
# ($UNITY, default below) the script exits 3: SKIP, the hook was not drilled.
set -uo pipefail
cd "$(dirname "$0")/.." && ROOT="$(pwd)" || exit 2
# the drill's checks per run: a run that stops early, or a part that goes missing, is not a PASS
EXPECT_FULL=89
EXPECT_NOFILE=10
EXPECT_BROKEN=10
EXPECT_LOCKED=10
EXPECT_OFF=11
EXPECT_TWOBOXES=10
EXPECT_NOBOX=10
EXPECT_UNKNOWN=9
MANAGED="${1:-${HK_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Humankind/Humankind_Data/Managed}}"
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
[ -d "$MANAGED" ] || { echo "SKIP — Managed dir not found: $MANAGED (the tech card image hook was NOT drilled)"; exit 3; }
for dll in Assembly-CSharp.dll Amplitude.UI.dll; do
  [ -f "$MANAGED/$dll" ] || { echo "FAIL — $MANAGED is not the game's Managed folder: no $dll in it (HK_MANAGED, or argument 1, takes <Humankind>/Humankind_Data/Managed)"; exit 1; }
done
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
for f in "$CSC" "$UNITY/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "SKIP — Unity prerequisite not found: $f (set UNITY=<Unity 2021.3 .../Editor/Data>). The tech card image hook runs on Unity's Mono only and was NOT drilled"; exit 3; }
done
dotnet build "$ROOT/HumankindAssetFramework.csproj" -c Release --nologo -v q -p:WarningLevel=0 || { echo 'FAIL — plugin build'; exit 1; }
dotnet build "$ROOT/tools/tech-card-art-drill/TechCardArtGameDrill.csproj" -c Release --nologo -v q || { echo 'FAIL — drill build'; exit 1; }
EXE="$ROOT/tools/tech-card-art-drill/bin/Release/HumankindAssetFramework.Tests.exe"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
WMANAGED="$(cygpath -m "$MANAGED" 2>/dev/null || echo "$MANAGED")"
WEXE="$(cygpath -m "$EXE" 2>/dev/null || echo "$EXE")"

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-techart.XXXXXXXXXX")" || { echo "FAIL — no temp directory"; exit 1; }
trap 'rm -rf "$TMPD"' EXIT
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -platform:x64 -out:"$WTMP/mono-host.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" "$WROOT/tools/deploy-drill/MonoHost.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/mono-host.exe" ]; then echo "$OUT" | grep -E "error" | head -10; echo "FAIL — the 64-bit Mono bootstrap did not compile (csc rc=$rc)"; exit 1; fi

judge() {   # judge <label> <stage> <expected checks> <rc> <output>: the runtime, the stage, the drill's own verdict line, its exit code and its count of checks
  local label="$1" stage="$2" expect="$3" rc="$4" output="$5" last counted
  printf '%s\n' "$output"
  output=$(printf '%s\n' "$output" | tr -d '\r')
  # Matched in the shell, not with `grep -q` at the end of a pipe (under pipefail that reads as "not found" now and then).
  case "$output" in
    *"runtime: Mono 64-bit"*) ;;
    *) echo "FAIL — tech card image drill, $label: the run did not report Unity's 64-bit Mono as its runtime"; exit 1 ;;
  esac
  case "$output" in
    *"stage: $stage"$'\n'*) ;;
    *) echo "FAIL — tech card image drill, $label: the run did not report the stage '$stage' (it ran another one, or none)"; exit 1 ;;
  esac
  last=$(printf '%s\n' "$output" | grep -E '^DRILL (PASS|FAIL)' | tail -1)
  [ "$last" = "DRILL PASS" ] || { echo "FAIL — tech card image drill, $label (rc=$rc, no DRILL PASS)"; exit 1; }
  [ "$rc" -eq 0 ] || { echo "FAIL — tech card image drill, $label exited $rc after DRILL PASS"; exit 1; }
  counted=$(printf '%s\n' "$output" | sed -n 's/^\([0-9][0-9]*\) checks, 0 failed$/\1/p' | tail -1)
  [ "$counted" = "$expect" ] || { echo "FAIL — tech card image drill, $label ran ${counted:-no} checks, $expect expected (a check was added or lost: the EXPECT values in tools/tech_card_art_game_drill.sh follow the drill)"; exit 1; }
  RUNS=$((RUNS + 1)); TOTAL=$((TOTAL + counted)); COUNTS="${COUNTS:+$COUNTS + }$counted"
}
RUNS=0; TOTAL=0; COUNTS=""
EXPECT_RUNS=8   # a run that is taken out of the list below is not a PASS either (the final line printed the EXPECT values, whatever had run)

run() {   # run <label> <stage> <expected checks>. The stage is this script's to set, never the shell's.
  local out rc
  out=$(HAF_DRILL_STAGE="$2" "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WEXE" "$WMANAGED" "$WTMP" 2>&1); rc=$?
  judge "$1" "$2" "$3" "$rc" "$out"
}
run "the hook" full "$EXPECT_FULL"
run "no list file" nofile "$EXPECT_NOFILE"
run "a list file that is cut off" broken "$EXPECT_BROKEN"
run "a list file another program holds" locked "$EXPECT_LOCKED"
run "the switch off from the start" off "$EXPECT_OFF"
run "a card with two such images" twoboxes "$EXPECT_TWOBOXES"
run "a card with no such image" nobox "$EXPECT_NOBOX"
run "a card class of another shape" unknown "$EXPECT_UNKNOWN"
[ "$RUNS" -eq "$EXPECT_RUNS" ] || { echo "FAIL — tech card image drill: $RUNS runs, $EXPECT_RUNS expected (a run was taken out of this script)"; exit 1; }
echo "PASS — tech card image hook against the game assemblies on Unity's 64-bit Mono, $COUNTS = $TOTAL checks in $RUNS runs"
