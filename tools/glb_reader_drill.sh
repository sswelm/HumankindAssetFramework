#!/usr/bin/env bash
# glb_reader_drill.sh - the GLB reader against the real registry, and against Blender (2026-09-30, step 1 of
# replacing Blender: docs/Review-Backlog.md "Replace Blender with our own code").
#
# 1. The real editor/GlbReader.cs (compiled with Unity's Roslyn, run on Unity's Mono) reads every .glb the registry
#    of the modding project names; a file that does not read, or whose skinned vertices do not weigh to 1 over the
#    skin's joints, fails the drill. The total read time is printed: the number PR #108's plan rests on.
# 2. Blender imports the same files (one process; SKIP with a note when Blender is absent) and the counts a file
#    cannot disagree about are compared per file: triangles, materials, images, bones = skin joints. Animation
#    counts are printed from both sides but not compared (Blender makes one action per animated object).
#    The comparison covers a SAMPLE (the largest, the smallest, and every animated file) unless FULL=1: Blender's
#    import of 784 MB is minutes, the gate is not.
# Prerequisites as registry_engine_drill.sh; the modding project from HAF_UNITY_PROJECT (default C:/Repo/ENCReload),
# SKIP when it is not there (hosted CI).
set -u
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
PROJECT="${HAF_UNITY_PROJECT:-C:/Repo/ENCReload}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; MONO="$UNITY/MonoBleedingEdge/bin/mono.exe"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
for f in "$CSC" "$MONO" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "FAIL — Unity prerequisite not found: $f   (set UNITY=<Unity 2021.3 .../Editor/Data>; GLB reader NOT drilled)"; exit 2; }
done
command -v dotnet >/dev/null 2>&1 || { echo "FAIL — dotnet not on PATH (GLB reader NOT drilled)"; exit 2; }
PACK=$(ls "$PROJECT"/Assets/Pack/*/pack.json 2>/dev/null | head -1)
REGISTRY_NOTE="the registry"
[ -n "$PACK" ] || REGISTRY_NOTE="NO registry (no modding project at $PROJECT; set HAF_UNITY_PROJECT)"   # the fixtures and samples are drilled all the same
NEWTONSOFT=""
for cand in "$WROOT/References/Newtonsoft.Json.dll" "$PROJECT/Assets/Plugins/Json.Net 11.0.1/Newtonsoft.Json.dll"; do
  [ -f "$cand" ] && { NEWTONSOFT="$cand"; break; }
done
[ -n "$NEWTONSOFT" ] || { echo "FAIL — Newtonsoft.Json.dll not found (References/ via fetch-refs; GLB reader NOT drilled)"; exit 2; }

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-glb-reader.XXXXXXXXXX")"; trap 'rm -rf "$TMPD"' EXIT
cp "$NEWTONSOFT" "$TMPD/Newtonsoft.Json.dll"
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -out:"$WTMP/drill.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" -r:"$WAPI/Facades/netstandard.dll" -r:"$WAPI/System.Numerics.dll" -r:"$WTMP/Newtonsoft.Json.dll" \
  "$WROOT/tools/glb-reader-drill/Drill.cs" "$WROOT/editor/HafModel.cs" "$WROOT/editor/GlbReader.cs" "$WROOT/editor/HafTransforms.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/drill.exe" ]; then echo "$OUT" | grep -E "error" | head -20; echo "FAIL — the GLB reader drill did not compile (csc rc=$rc)"; exit 1; fi

# the registry's .glb model files (the recipes' sources), as the editor resolves them
FILES=()
if [ -n "$PACK" ]; then
  python "$ROOT/tools/glb-reader-drill/registry_files.py" "$PACK" > "$TMPD/registry_files.txt" || { echo "FAIL — cannot read the registry at $PACK"; exit 1; }
  mapfile -t FILES < <(tr -d '\r' < "$TMPD/registry_files.txt")   # Python on Windows ends lines with CR LF; Mono refuses a path with a CR.
fi
N_REGISTRY=${#FILES[@]}
[ -n "$PACK" ] && [ "${#FILES[@]}" -eq 0 ] && REGISTRY_NOTE="NO registry (it names no .glb that exists on disk)"
# plus the SOURCES of the Lab's saved recipes: the registry holds the Lab's outputs, these are its inputs - the unreduced
# originals every later step reads (review of PR #112: they found shared vertex accessors and a required material
# extension that no registry file has). Read (and written) always; put to Blender under FULL=1.
RECIPE_SOURCES=()
[ -z "$PACK" ] || mapfile -t RECIPE_SOURCES < <(python "$ROOT/tools/vehicle-probe-drill/recipe_check.py" --list "$PROJECT" | tr -d '\r')
if [ "${#RECIPE_SOURCES[@]}" -gt 0 ]; then FILES+=("${RECIPE_SOURCES[@]}"); mapfile -t FILES < <(printf '%s\n' "${FILES[@]}" | awk '!seen[tolower($0)]++'); REGISTRY_NOTE="$REGISTRY_NOTE and ${#RECIPE_SOURCES[@]} recipe sources"; fi
# the registry's own files: the gate's Blender sample takes its largest and smallest from these (a 398 MB recipe source in every push is 20 s)
REGISTRY_ONLY=()
for f in "${FILES[@]}"; do keep=1; for r in "${RECIPE_SOURCES[@]}"; do [ "${f,,}" = "${r,,}" ] && { keep=0; break; }; done; [ "$keep" = 1 ] && REGISTRY_ONLY+=("$f"); done
# plus the shapes the registry does not have: the fixture library (fixtures.py, one small file per shape) and the
# Khronos sample assets when they are fetched (fetch_samples.py; other exporters' output). A sample line may carry an
# expectation - a stage that must refuse the file by name - checked below instead of round-tripped.
FIXDIR="$WTMP/fixtures"
mapfile -t FIXTURES < <(python "$ROOT/tools/glb-reader-drill/fixtures.py" "$FIXDIR" | tr -d '\r')
[ "${#FIXTURES[@]}" -gt 0 ] || { echo "FAIL — could not write the fixtures (tools/glb-reader-drill/fixtures.py)"; exit 1; }
FILES+=("${FIXTURES[@]}")
SAMPLES_OK=(); SAMPLES_EXPECT=()
mapfile -t SLINES < <(python "$ROOT/tools/glb-reader-drill/fetch_samples.py" "$ROOT/References/gltf-samples" --list 2>/dev/null | tr -d '\r')
for l in "${SLINES[@]}"; do IFS=$'\t' read -r sp st sx <<< "$l"; if [ "$st" = "ok" ]; then SAMPLES_OK+=("$sp"); else SAMPLES_EXPECT+=("$l"); fi; done
[ "${#SAMPLES_OK[@]}" -eq 0 ] || FILES+=("${SAMPLES_OK[@]}")
SAMPLES_NOTE="${#SAMPLES_OK[@]} Khronos samples"
[ "${#SLINES[@]}" -gt 0 ] || SAMPLES_NOTE="no Khronos samples (fetch them once: python tools/glb-reader-drill/fetch_samples.py References/gltf-samples)"
# the sample cache, when it exists, must be COMPLETE: a sample that went missing would narrow the drill without a word
if [ -d "$ROOT/References/gltf-samples" ]; then
  n_listed=$(grep -cvE '^\s*(#|$)' "$ROOT/tools/glb-reader-drill/samples.txt")
  [ "${#SLINES[@]}" -eq "$n_listed" ] || { echo "FAIL — the Khronos sample cache has ${#SLINES[@]} of the $n_listed samples samples.txt names (fetch again: python tools/glb-reader-drill/fetch_samples.py References/gltf-samples)"; exit 1; }
fi

RESULT=$("$MONO" "$TMPD/drill.exe" "${FILES[@]}" 2>&1); rc=$?
RESULT=$(printf '%s' "$RESULT" | LC_ALL=C sed 's/\xEF\xBB\xBF//g')
echo "$RESULT" | grep -E "^FAIL"
n_ok=$(echo "$RESULT" | grep -c "^FILE")
total=$(echo "$RESULT" | grep "^TOTAL")
if [ "$rc" -ne 0 ]; then echo "FAIL — GLB reader drill: a registry file did not read ($n_ok of ${#FILES[@]} read)"; exit 1; fi
# LEFT: a registry or recipe file the reader refuses for a REQUIRED EXTENSION it does not implement (2026-11-30, the user's
# Barbaros copy as Blender wrote it: KHR_texture_transform). The file is not damaged and not read wrong; the Lab and the
# Factory take Blender for it, so there is nothing of the reader's to hold. A fixture or a Khronos sample listed as readable
# must READ: a LEFT one would narrow the drill without a word.
echo "$RESULT" | awk -F'\t' '$1 == "LEFT" { print "LEFT " $2 ": " $3 } $1 == "NOTE" { print "NOTE — " $2 ": " $3 }'
mapfile -t LEFT_KEYS < <(echo "$RESULT" | awk -F'\t' '$1 == "LEFT" { print $2 }')
key_of() { local k; k="$(cygpath -m "$1" 2>/dev/null || echo "$1")"; echo "${k,,}"; }
for f in "${FIXTURES[@]}" "${SAMPLES_OK[@]}"; do
  [ -n "$f" ] || continue; fk="$(key_of "$f")"
  for k in "${LEFT_KEYS[@]}"; do [ "$k" != "$fk" ] || { echo "FAIL — GLB reader drill: $(basename "$f") is a fixture or sample the reader must read, and it refused it for a required extension"; exit 1; }; done
done
n_left=${#LEFT_KEYS[@]}
[ $(( n_ok + n_left )) -eq "${#FILES[@]}" ] || { echo "FAIL — GLB reader drill: $n_ok read and $n_left left by name do not make the ${#FILES[@]} files given"; exit 1; }
LEFT_NOTE=""; [ "$n_left" -eq 0 ] || LEFT_NOTE="; $n_left registry/recipe file(s) LEFT to Blender by name (a required extension), not read"
if [ "$n_left" -gt 0 ]; then
  KEPT_FILES=(); for f in "${FILES[@]}"; do fk="$(key_of "$f")"; keep=1; for k in "${LEFT_KEYS[@]}"; do [ "$k" != "$fk" ] || keep=0; done; [ "$keep" = 0 ] || KEPT_FILES+=("$f"); done
  FILES=("${KEPT_FILES[@]}")   # FULL=1 must compare only the files the C# reader actually read
  KEPT_REG=(); for f in "${REGISTRY_ONLY[@]}"; do fk="$(key_of "$f")"; keep=1; for k in "${LEFT_KEYS[@]}"; do [ "$k" != "$fk" ] || keep=0; done; [ "$keep" = 0 ] || KEPT_REG+=("$f"); done
  REGISTRY_ONLY=("${KEPT_REG[@]}")
fi
echo "C# reader: $n_ok files read and checked - $REGISTRY_NOTE, ${#FIXTURES[@]} fixtures, $SAMPLES_NOTE ($total)$LEFT_NOTE"
# the samples a stage must REFUSE, by name: the contract's "no" cases drilled like the "yes" cases
for l in "${SAMPLES_EXPECT[@]}"; do
  IFS=$'\t' read -r sp st sx <<< "$l"; [ "$st" = "reader" ] || continue
  o=$("$MONO" "$TMPD/drill.exe" "$sp" 2>&1); erc=$?
  if [ "$erc" -ne 0 ] && printf '%s' "$o" | grep -qF -- "$sx"; then echo "PASS refused: $(basename "$sp") - the reader says '$sx'"; else echo "FAIL — the reader was to refuse $(basename "$sp") saying '$sx' (rc=$erc)"; exit 1; fi
done

# ---- Blender parity on a sample (FULL=1 for every file) ----
. "$ROOT/tools/blender_oracle.sh"; oracle_init glb_reader "GLB reader drill"   # replay (the gate: no Blender), record (the refresh) or live
if [ "${FULL:-0}" = "1" ]; then
  # every file the reader READ: a LEFT one has no row of the reader's, and Blender's row for it would stand alone (review of PR #329)
  SAMPLE=(); for f in "${FILES[@]}"; do fk="$(key_of "$f")"; keep=1; [ "$n_left" -eq 0 ] || for k in "${LEFT_KEYS[@]}"; do [ "$k" != "$fk" ] || keep=0; done; [ "$keep" = 0 ] || SAMPLE+=("$f"); done
else
  # every fixture and every Khronos sample (small, and the diversity is the point), the registry's largest and smallest two, four animated ones
  mapfile -t SAMPLE < <( { printf '%s\n' "${FIXTURES[@]}"; [ "${#SAMPLES_OK[@]}" -eq 0 ] || printf '%s\n' "${SAMPLES_OK[@]}"; [ "${#REGISTRY_ONLY[@]}" -eq 0 ] || { ls -S "${REGISTRY_ONLY[@]}" | head -2; ls -S "${REGISTRY_ONLY[@]}" | tail -2; }; echo "$RESULT" | awk -F'\t' '/^FILE/ { for (i=2;i<=NF;i++) if ($i ~ /^animations=/ && $i != "animations=0") print $2 }' | head -4 | while read -r n; do for f in "${FILES[@]}"; do case "$f" in */"$n"/*) echo "$f";; esac; done; done; } | sort -u )
fi
oracle_blender counts "$TMPD/blender_raw.txt" --key "$ROOT/tools/glb-reader-drill/blender_counts.py" "${SAMPLE[@]}" -- --background --python-exit-code 1 --python "$(cygpath -m "$ROOT/tools/glb-reader-drill/blender_counts.py")" -- "${SAMPLE[@]}"; brc=$?
oracle_check
BOUT=$(LC_ALL=C sed 's/\xEF\xBB\xBF//g' "$TMPD/blender_raw.txt")
if [ "$brc" -ne 0 ]; then echo "$BOUT" | tail -5; echo "FAIL — Blender could not import the sample (exit $brc)"; exit 1; fi
printf '%s
' "$RESULT" > "$TMPD/csharp.txt"; printf '%s
' "$BOUT" > "$TMPD/blender.txt"
python "$ROOT/tools/glb-reader-drill/compare.py" "$TMPD/csharp.txt" "$TMPD/blender.txt"; crc=$?
if [ "$crc" -ne 0 ]; then echo "FAIL — GLB reader drill: a sampled file disagrees with Blender (or none compared)"; exit 1; fi
RESULT="PASS — GLB reader drill: $n_ok files read and checked ($REGISTRY_NOTE, ${#FIXTURES[@]} fixtures, $SAMPLES_NOTE); ${#SAMPLE[@]} of them agree with Blender on counts, box, area, centroid, winding, bones and durations$LEFT_NOTE"
[ "$N_REGISTRY" -gt 0 ] || { echo "SKIP — ${RESULT#PASS — } | the registry population was NOT drilled: no existing registry model files at $PROJECT (set HAF_UNITY_PROJECT)"; exit 3; }
echo "$RESULT"
