#!/usr/bin/env bash
# glb_writer_drill.sh - the GLB writer against the real registry, and against Blender (2026-10-01, step 2 of replacing
# Blender). Every model the registry names (and the two-target fixture) is read by the real GlbReader and written by
# the real GlbWriter to disk; then
#  00. every extensions/extras object in the sources sits at a path the model carries (carried_paths.py), else FAIL;
#   0. the written file is read back and compared with its source FIELD BY FIELD inside the writer drill (every
#      vertex, index, material field, sampler, image byte, skin matrix, animation key); the first difference is named;
#   1. the reader drill reads the WRITTEN files and every value (counts, world box, area, centroid, winding, bones,
#      spans) must equal the original's - the round trip, on real models, through the drill's own view;
#   2. Blender imports the WRITTEN sample and every value must equal what the C# side read from the ORIGINAL - the
#      written file means to Blender what the original meant. FULL=1 for every file.
# Prerequisites and SKIP rules as glb_reader_drill.sh.
# THE WRITER RUNS ON UNITY'S 64-BIT MONO (2026-11-06): the stand-alone mono.exe is a 32-bit process; writing the 121 MB
# salegs_revenge_split_fused.glb in it ran out of memory ("Insufficient memory to continue the execution of the program",
# 116 of 117 written) while the parity gate's thirteen drills ran at once, and passed alone minutes later. The C# side now
# runs through tools/deploy-drill/MonoHost.cs, the editor's own 64-bit runtime (as the FBX scene drill does), where a whole
# model twice over and the file's bytes fit; the record-tree bits are the same bits.
set -u
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
PROJECT="${HAF_UNITY_PROJECT:-C:/Repo/ENCReload}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; MONOLIB="$UNITY/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
for f in "$CSC" "$MONOLIB" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "FAIL — Unity prerequisite not found: $f   (set UNITY=<Unity 2021.3 .../Editor/Data>; GLB writer NOT drilled)"; exit 2; }
done
command -v dotnet >/dev/null 2>&1 || { echo "FAIL — dotnet not on PATH (GLB writer NOT drilled)"; exit 2; }
PACK=$(ls "$PROJECT"/Assets/Pack/*/pack.json 2>/dev/null | head -1)
REGISTRY_NOTE="the registry"
[ -n "$PACK" ] || REGISTRY_NOTE="NO registry (no modding project at $PROJECT; set HAF_UNITY_PROJECT)"   # the fixtures and samples are drilled all the same
NEWTONSOFT=""
for cand in "$WROOT/References/Newtonsoft.Json.dll" "$PROJECT/Assets/Plugins/Json.Net 11.0.1/Newtonsoft.Json.dll"; do
  [ -f "$cand" ] && { NEWTONSOFT="$cand"; break; }
done
[ -n "$NEWTONSOFT" ] || { echo "FAIL — Newtonsoft.Json.dll not found (References/ via fetch-refs; GLB writer NOT drilled)"; exit 2; }

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-glb-writer.XXXXXXXXXX")"; trap 'rm -rf "$TMPD"' EXIT
cp "$NEWTONSOFT" "$TMPD/Newtonsoft.Json.dll"
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
REFS=(-r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" -r:"$WAPI/Facades/netstandard.dll" -r:"$WAPI/System.Numerics.dll" -r:"$WTMP/Newtonsoft.Json.dll")
SRC=("$WROOT/editor/HafModel.cs" "$WROOT/editor/GlbReader.cs" "$WROOT/editor/HafTransforms.cs" "$WROOT/editor/GlbWriter.cs" "$WROOT/editor/HafModelDiff.cs")
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -out:"$WTMP/write.exe" "${REFS[@]}" "$WROOT/tools/glb-reader-drill/WriteDrill.cs" "${SRC[@]}" 2>&1); rc=$?
[ "$rc" -eq 0 ] && [ -s "$TMPD/write.exe" ] || { echo "$OUT" | grep -E "error" | head -20; echo "FAIL — the GLB writer drill did not compile (csc rc=$rc)"; exit 1; }
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -out:"$WTMP/read.exe" "${REFS[@]}" "$WROOT/tools/glb-reader-drill/Drill.cs" "${SRC[@]}" 2>&1); rc=$?
[ "$rc" -eq 0 ] && [ -s "$TMPD/read.exe" ] || { echo "$OUT" | grep -E "error" | head -20; echo "FAIL — the GLB reader drill did not compile (csc rc=$rc)"; exit 1; }
# the 64-bit host (see the header): a .NET Framework bootstrap that enters Unity's embedded Mono; MonoPosixHelper.dll
# (Mono's zlib) beside it, resolved by the process's own directory as in tools/fbx_drill.sh
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -platform:x64 -out:"$WTMP/mono-host.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" "$WROOT/tools/deploy-drill/MonoHost.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/mono-host.exe" ]; then echo "$OUT" | grep -E "error" | head -10; echo "FAIL — the 64-bit Mono bootstrap did not compile (csc rc=$rc)"; exit 1; fi
cp "$UNITY/MonoBleedingEdge/EmbedRuntime/MonoPosixHelper.dll" "$TMPD/" || { echo "FAIL — MonoPosixHelper.dll not found under $UNITY/MonoBleedingEdge/EmbedRuntime"; exit 2; }
HOST=("$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge")

FILES=()
if [ -n "$PACK" ]; then
  python "$ROOT/tools/glb-reader-drill/registry_files.py" "$PACK" > "$TMPD/registry_files.txt" || { echo "FAIL — cannot read the registry at $PACK"; exit 1; }
  mapfile -t FILES < <(tr -d '\r' < "$TMPD/registry_files.txt")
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
# two registry entries may share a file; the written copies are keyed by basename, so write each file once
mapfile -t UNIQUE < <(printf '%s\n' "${FILES[@]}" | awk '!seen[tolower($0)]++')
# a source over 200 MB is read by the other drills but not ROUND-TRIPPED here: two whole models and the file's bytes at once
# ran Unity's 32-bit Mono out of large-object space (the 398 MB Workshop fuse, three quarters of it meshes no node uses);
# on the 64-bit host the bound is time, and it stays (2026-12-23: one source is over it, the Cog's 268 MB _Spin.glb - not
# written, not read back and not shown to Blender here; the count is in the verdict line). Named, not hidden.
KEPT=(); N_TOO_BIG=0
for f in "${UNIQUE[@]}"; do if [ "$(stat -c %s "$f" 2>/dev/null || echo 0)" -gt 200000000 ]; then N_TOO_BIG=$((N_TOO_BIG + 1)); echo "NOTE — not written in this drill (over 200 MB): $f"; else KEPT+=("$f"); fi; done
UNIQUE=("${KEPT[@]}")
# a registry or recipe file the reader refuses for a REQUIRED EXTENSION is LEFT to Blender by name (the reader drill counts
# it and says why): the model never holds it, so there is nothing to write. Asked of each file's JSON alone. A fixture or a
# readable Khronos sample must not be among them.
# The question itself must be seen to run: a query that fails is NOT "nothing is left" (the first gate run of this step
# came back empty without a word, and the source guard below then called the registry broken).
LOUT=$("${HOST[@]}" "$WTMP/read.exe" --left "${UNIQUE[@]}" 2>&1); lrc=$?
LOUT=$(printf '%s' "$LOUT" | LC_ALL=C sed 's/\xEF\xBB\xBF//g' | tr -d '\r')
if [ "$lrc" -ne 0 ] || ! printf '%s\n' "$LOUT" | grep -q "^ASKED	${#UNIQUE[@]}$"; then
  printf '%s\n' "$LOUT" | grep -v "^LEFT	" | tail -5 | cut -c1-400
  echo "FAIL — GLB writer drill: the reader did not say which of the ${#UNIQUE[@]} files it leaves by name (exit $lrc)"; exit 1
fi
mapfile -t LEFT_FILES < <(printf '%s\n' "$LOUT" | awk -F'\t' '$1 == "LEFT" { print $2 }')
N_LEFT=${#LEFT_FILES[@]}
if [ "$N_LEFT" -gt 0 ]; then
  for l in "${LEFT_FILES[@]}"; do
    for f in "${FIXTURES[@]}" "${SAMPLES_OK[@]}"; do [ "$f" != "$l" ] || { echo "FAIL — GLB writer drill: $(basename "$f") is a fixture or sample the reader must read, and it refuses it for a required extension"; exit 1; }; done
    echo "NOTE — not written in this drill (the reader leaves it to Blender by name, a required extension): $l"
  done
  KEPT=(); for f in "${UNIQUE[@]}"; do keep=1; for l in "${LEFT_FILES[@]}"; do [ "$f" != "$l" ] || keep=0; done; [ "$keep" = 0 ] || KEPT+=("$f"); done
  UNIQUE=("${KEPT[@]}")
  KEPT=(); for f in "${REGISTRY_ONLY[@]}"; do keep=1; for l in "${LEFT_FILES[@]}"; do [ "$f" != "$l" ] || keep=0; done; [ "$keep" = 0 ] || KEPT+=("$f"); done
  REGISTRY_ONLY=("${KEPT[@]}")
fi

# ---- 00. every extensions/extras object in the SOURCES sits where the model carries it (the reader does not model the
# rest, so the writer would drop it without a word and the reader-vs-reader compare below could not tell)
COUT=$(python "$ROOT/tools/glb-reader-drill/carried_paths.py" "${UNIQUE[@]}" 2>&1); rc=$?   # rc BEFORE any pipe: a pipe would report tr's
COUT=$(printf '%s' "$COUT" | tr -d '\r')
echo "$COUT" | grep -E "^FAIL"
[ "$rc" -eq 0 ] || { echo "FAIL — GLB writer drill: a source carries an extensions/extras object at a path the model does not (it would be dropped on write)"; exit 1; }
echo "sources: $(echo "$COUT" | grep '^CARRIED' | cut -f2-)"

# ---- write, and read the originals for step 1
# A SOURCE MAY CHANGE UNDER THE DRILL (2026-11-30: the user fused ship_ee_split_fused.glb again between the write and the
# read of the originals, and the drill blamed the writer: "tris 907121 vs 907264"; alone, minutes later, it passed). Every
# source's size and write time are taken before the write and after the read of the originals. When one differs, both
# are done again, three times at most, and the files are named. A difference with every stamp the same is the writer's.
WRITTEN="$WTMP/written"
source_stamps() { stat -c '%n	%s	%y' "${UNIQUE[@]}" 2>&1; }
attempt=0; CHANGED_NOTE=""
while :; do
  attempt=$((attempt + 1)); rm -rf "$WRITTEN"
  STAMPS_BEFORE=$(source_stamps)
  WOUT=$("${HOST[@]}" "$WTMP/write.exe" "$WRITTEN" "${UNIQUE[@]}" 2>&1); rc=$?
  WOUT=$(printf '%s' "$WOUT" | LC_ALL=C sed 's/\xEF\xBB\xBF//g')
  ORIG=$("${HOST[@]}" "$WTMP/read.exe" "${UNIQUE[@]}" 2>&1); ORIG=$(printf '%s' "$ORIG" | LC_ALL=C sed 's/\xEF\xBB\xBF//g')
  STAMPS_AFTER=$(source_stamps)
  [ "$STAMPS_BEFORE" != "$STAMPS_AFTER" ] || break
  CHANGED=$(printf '%s\n' "$STAMPS_AFTER" | grep -vxFf <(printf '%s\n' "$STAMPS_BEFORE") | cut -f1 | tr '\n' ' ')
  [ -n "$CHANGED" ] || CHANGED="(a source is gone) "
  [ "$attempt" -lt 3 ] || { echo "FAIL — GLB writer drill: source(s) changed under the drill in each of three attempts, so the writer was NOT judged: ${CHANGED}- run it again when nothing writes them"; exit 1; }
  echo "NOTE — changed while the drill wrote and read it (attempt $attempt of 3; written and read again): $CHANGED"
  CHANGED_NOTE="; a source changed under the drill in $attempt attempt(s), written and read again"
done
echo "$WOUT" | grep -E "^FAIL|^DIFF"
n_wrote=$(echo "$WOUT" | grep -c "^WROTE")
[ "$rc" -eq 0 ] || { echo "FAIL — GLB writer drill: a file could not be written, or read back differently from its source ($n_wrote of ${#UNIQUE[@]} written)"; exit 1; }
echo "C# writer: $n_wrote files written to disk and read back equal to their source field by field - $REGISTRY_NOTE, ${#FIXTURES[@]} fixtures, $SAMPLES_NOTE ($(echo "$WOUT" | grep '^TOTAL'))"
# the samples a stage must REFUSE, by name: the source guard (a path the model does not carry) or the writer (what it cannot write as it is)
for l in "${SAMPLES_EXPECT[@]}"; do
  IFS=$'\t' read -r sp st sx <<< "$l"
  case "$st" in
    guard)  o=$(python "$ROOT/tools/glb-reader-drill/carried_paths.py" "$sp" 2>&1); erc=$?;;
    writer) o=$("${HOST[@]}" "$WTMP/write.exe" "$WTMP/refused" "$sp" 2>&1); erc=$?;;
    *) continue;;
  esac
  if [ "$erc" -ne 0 ] && printf '%s' "$o" | grep -qF -- "$sx"; then echo "PASS refused: $(basename "$sp") - the $st says '$sx'"; else echo "FAIL — the $st was to refuse $(basename "$sp") saying '$sx' (rc=$erc)"; exit 1; fi
done

# ---- 1. the reader's view of the originals and of the written copies must agree on every value
mapfile -t WFILES < <(ls "$WRITTEN"/*.glb)
BACK=$("${HOST[@]}" "$WTMP/read.exe" "${WFILES[@]}" 2>&1); rc=$?; BACK=$(printf '%s' "$BACK" | LC_ALL=C sed 's/\xEF\xBB\xBF//g')
echo "$BACK" | grep -E "^FAIL"
[ "$rc" -eq 0 ] || { echo "FAIL — GLB writer drill: a written file did not read back"; exit 1; }
printf '%s\n' "$ORIG" > "$TMPD/orig.txt"; printf '%s\n' "$BACK" > "$TMPD/back.txt"
python "$ROOT/tools/glb-reader-drill/compare.py" "$TMPD/orig.txt" "$TMPD/back.txt" --right-tag FILE --basename | grep -E "^FAIL|^COMPARED"
python "$ROOT/tools/glb-reader-drill/compare.py" "$TMPD/orig.txt" "$TMPD/back.txt" --right-tag FILE --basename > /dev/null || { echo "FAIL — GLB writer drill: a written file reads back different from its original"; exit 1; }

# ---- 2. Blender reads the written sample as it read the originals
. "$ROOT/tools/blender_oracle.sh"; oracle_init glb_writer "GLB writer drill"   # replay (the gate: no Blender), record (the refresh) or live
# the registry files the sample is taken from are the WRITTEN ones (2026-12-23: the Cog's 268 MB _Spin.glb entered the registry;
# over 200 MB it is not written here, yet as the largest registry file it was named to Blender - "Please select a file", and the
# parity run was red with no code change). The count that fell out is said, in a NOTE and in the verdict line; a registry
# with files of which NONE was written is a FAIL - the registry's share of the sample would be empty under a PASS that
# names the registry.
REGISTRY_SAMPLED=(); n_unwritten=0
for f in "${REGISTRY_ONLY[@]}"; do if [ -s "$WRITTEN/$(basename "${f%.*}").glb" ]; then REGISTRY_SAMPLED+=("$f"); else n_unwritten=$((n_unwritten + 1)); fi; done
[ "$n_unwritten" -eq 0 ] || echo "NOTE — the Blender sample's registry files are the largest and smallest WRITTEN ones: $n_unwritten registry file(s) not written here (over 200 MB) cannot be among them"
[ "${#REGISTRY_ONLY[@]}" -eq 0 ] || [ "${#REGISTRY_SAMPLED[@]}" -gt 0 ] || { echo "FAIL — GLB writer drill: none of the ${#REGISTRY_ONLY[@]} registry file(s) was written, so Blender would be shown no registry file at all"; exit 1; }
if [ "${FULL:-0}" = "1" ]; then SAMPLE=("${WFILES[@]}")
else
  # the written fixtures and Khronos samples (every one), the largest and smallest two written registry files
  mapfile -t SAMPLE < <( { for f in "${FIXTURES[@]}" "${SAMPLES_OK[@]}"; do [ -n "$f" ] && echo "$WRITTEN/$(basename "${f%.*}").glb"; done; [ "${#REGISTRY_SAMPLED[@]}" -eq 0 ] || { ls -S "${REGISTRY_SAMPLED[@]}" | head -2; ls -S "${REGISTRY_SAMPLED[@]}" | tail -2; } | while IFS= read -r f; do echo "$WRITTEN/$(basename "${f%.*}").glb"; done; } | sort -u )
fi
oracle_blender counts "$TMPD/blender_raw.txt" --key "$ROOT/tools/glb-reader-drill/blender_counts.py" "${SAMPLE[@]}" -- --background --python-exit-code 1 --python "$(cygpath -m "$ROOT/tools/glb-reader-drill/blender_counts.py")" -- "${SAMPLE[@]}"; brc=$?
oracle_check
BOUT=$(LC_ALL=C sed 's/\xEF\xBB\xBF//g' "$TMPD/blender_raw.txt")
[ "$brc" -eq 0 ] || { echo "$BOUT" | tail -5; echo "FAIL — Blender could not import a written file (exit $brc)"; exit 1; }
printf '%s\n' "$BOUT" > "$TMPD/blender.txt"
python "$ROOT/tools/glb-reader-drill/compare.py" "$TMPD/orig.txt" "$TMPD/blender.txt" --basename | grep -E "^FAIL|^PASS |^COMPARED"
python "$ROOT/tools/glb-reader-drill/compare.py" "$TMPD/orig.txt" "$TMPD/blender.txt" --basename > /dev/null || { echo "FAIL — GLB writer drill: Blender reads a written file differently from its original"; exit 1; }
RESULT="PASS — GLB writer drill: $n_wrote files written and read back equal to their originals field by field ($REGISTRY_NOTE, ${#FIXTURES[@]} fixtures, $SAMPLES_NOTE); Blender reads ${#SAMPLE[@]} written file(s) as it read the originals$( [ "$N_TOO_BIG" -eq 0 ] || echo "; $N_TOO_BIG file(s) over 200 MB NOT written, read back or shown to Blender" )$( [ "$N_LEFT" -eq 0 ] || echo "; $N_LEFT file(s) LEFT to Blender by name (a required extension), not written" )$CHANGED_NOTE"
[ "$N_REGISTRY" -gt 0 ] || { echo "SKIP — ${RESULT#PASS — } | the registry population was NOT drilled: no existing registry model files at $PROJECT (set HAF_UNITY_PROJECT)"; exit 3; }
echo "$RESULT"
