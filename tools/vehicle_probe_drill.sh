#!/usr/bin/env bash
# vehicle_probe_drill.sh - the Vehicle Lab's probe in C# against Blender's own (2026-10-02, step 3 of replacing
# Blender). editor/VehicleProbe.cs (with editor/BlenderNames.cs: the names Blender's importer gives a file's nodes)
# is compiled with Unity's Roslyn and run on Unity's Mono over
#   * the fixture library (tools/glb-reader-drill/fixtures.py) and the naming fixtures written here (duplicate and
#     missing names, creation order, an armature at the root, islands laid out against their index order),
#   * every .glb the modding project's registry names, the Khronos samples when fetched,
#   * and the SOURCES OF THE LAB'S SAVED RECIPES - the probe's real inputs: the unreduced originals (925 MB, one of
#     398 MB), each recipe holding the parts Blender's probe listed when it was saved; an .fbx source since step 6f of the
#     native FBX reader (2026-11-02): read here as the Lab reads it (HafModelLoader.ReadForVehicle - a skinned or animated
#     one, or one the reader leaves by name, is LEFT: the Lab's Blender route takes it, so there are no rows to hold), and put
#     to Blender's probe as Blender's OWN GLB export of the file (oracle_fbx_glb), the convention the native model is held to,
# then Blender runs the REAL probe (editor/Tools~/vehicle_rig.py probe, posed at the first clip's start) on a
# sample of them in one process, and the rows are compared per file: the part NAMES (the key every saved recipe
# holds) and their order, the vertex counts, the world boxes, the visibility verdicts, the dominant bones, the RIGBONE rows.
# The sample is every fixture, six rigged Khronos samples, the registry's three smallest files, and the source of
# every recipe whose stored parts DIFFER from the C# probe's (a recipe can be stale - saved before its source was
# re-cut - so Blender's probe of the source as it is today decides: only a C# row that differs from Blender's fails;
# a differing recipe over 100 MB is left to FULL=1). FULL=1 probes every file in Blender (about a minute in one
# process, against some 10 s for the C# side, reading 1.7 GB included).
# The visibility verdict (field 6) is compared since step 3b (2026-10-02). Not compared yet, said: the inside-out verdict (field 8) - step 3c.
# The naming fixtures hold one importer rule each - and the ones no real file of these populations has (review of
# PR #112: not one of 105 files had a second skin, a camera whose name clashes, a rotation that is not a unit
# quaternion, or a loose-part name already taken; each had a defect behind it that 105 PASSes could not show).
# Prerequisites and SKIP rules as glb_reader_drill.sh.
set -u
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
PROJECT="${HAF_UNITY_PROJECT:-C:/Repo/ENCReload}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; MONO="$UNITY/MonoBleedingEdge/bin/mono.exe"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
for f in "$CSC" "$MONO" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "FAIL — Unity prerequisite not found: $f   (set UNITY=<Unity 2021.3 .../Editor/Data>; the vehicle probe was NOT drilled)"; exit 2; }
done
command -v dotnet >/dev/null 2>&1 || { echo "FAIL — dotnet not on PATH (the vehicle probe was NOT drilled)"; exit 2; }
NEWTONSOFT=""
for cand in "$WROOT/References/Newtonsoft.Json.dll" "$PROJECT/Assets/Plugins/Json.Net 11.0.1/Newtonsoft.Json.dll"; do
  [ -f "$cand" ] && { NEWTONSOFT="$cand"; break; }
done
[ -n "$NEWTONSOFT" ] || { echo "FAIL — Newtonsoft.Json.dll not found (References/ via fetch-refs; the vehicle probe was NOT drilled)"; exit 2; }

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-vehicle-probe.XXXXXXXXXX")"; trap 'rm -rf "$TMPD"' EXIT
cp "$NEWTONSOFT" "$TMPD/Newtonsoft.Json.dll"
cp "$ROOT/editor/Plugins/x86_64/hafkernels.dll" "$TMPD/hafkernels.dll"   # the native kernels beside the exe (HafNativeKernels.cs); absent, the managed twins run
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -out:"$WTMP/probe.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" -r:"$WAPI/Facades/netstandard.dll" -r:"$WAPI/System.Numerics.dll" -r:"$WTMP/Newtonsoft.Json.dll" \
  "$WROOT/tools/vehicle-probe-drill/ProbeDrill.cs" "$WROOT/editor/HafModel.cs" "$WROOT/editor/GlbReader.cs" "$WROOT/editor/HafModelLoader.cs" "$WROOT/editor/FbxDocument.cs" "$WROOT/editor/FbxScene.cs" "$WROOT/editor/FbxAnimation.cs" "$WROOT/editor/FbxTriangulate.cs" "$WROOT/editor/FbxImport.cs" "$WROOT/editor/FbxModel.cs" "$WROOT/editor/FbxMaterials.cs" "$WROOT/editor/PngCodec.cs" "$WROOT/editor/FbxArmature.cs" "$WROOT/editor/FbxActions.cs" "$WROOT/editor/BlenderExport.cs" "$WROOT/editor/BlenderExportTree.cs" "$WROOT/editor/BlenderPolyfill.cs" "$WROOT/editor/BlenderWeld.cs" "$WROOT/editor/BlenderColor.cs" "$WROOT/editor/BlenderMesh.cs" "$WROOT/editor/BMesh.cs" "$WROOT/editor/BlenderDecimate.cs" "$WROOT/editor/BlenderReduce.cs" "$WROOT/editor/HafNativeKernels.Collapse.cs" "$WROOT/editor/HafNativeKernels.BMesh.cs" "$WROOT/editor/VehicleProbe.PolygonNormals.cs" "$WROOT/editor/HafTransforms.cs" "$WROOT/editor/BlenderNames.cs" "$WROOT/editor/VehicleProbe.cs" "$WROOT/editor/VehicleProbe.Visibility.cs" "$WROOT/editor/VehicleProbe.Islands.cs" "$WROOT/editor/VehicleProbe.InsideOut.cs" "$WROOT/editor/VehicleProbe.BlenderWorld.cs" "$WROOT/editor/VehicleProbe.BlenderSkin.cs" "$WROOT/editor/VehicleProbe.CustomNormals.cs" "$WROOT/editor/HafNativeKernels.cs" "$WROOT/editor/HafNativeKernels.Png.cs" "$WROOT/editor/VehicleProbe.Merge.cs" "$WROOT/editor/VehicleProbe.BlenderArmature.cs" "$WROOT/editor/VehicleProbe.BlenderPose.cs" "$WROOT/editor/BlenderPosedState.cs" "$WROOT/editor/BlenderEigen.cs" "$WROOT/editor/BlenderTrig.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/probe.exe" ]; then echo "$OUT" | grep -E "error" | head -20; echo "FAIL — the vehicle probe drill did not compile (csc rc=$rc)"; exit 1; fi

# ---- the sources: fixtures, naming fixtures, the registry, the Khronos samples
# every fixture, the bonechild one included: a mesh parented to a BONE reads the bone chain since 2026-11-08 (it was left out here)
mapfile -t FIXTURES < <(python "$ROOT/tools/glb-reader-drill/fixtures.py" "$WTMP/fixtures" | tr -d '\r')
mapfile -t NAMING < <(python "$ROOT/tools/vehicle-probe-drill/naming_fixtures.py" "$WTMP/naming" | tr -d '\r')
[ "${#FIXTURES[@]}" -gt 0 ] && [ "${#NAMING[@]}" -gt 0 ] || { echo "FAIL — could not write the fixtures"; exit 1; }
PACK=$(ls "$PROJECT"/Assets/Pack/*/pack.json 2>/dev/null | head -1)
REGISTRY=(); REGISTRY_NOTE="the registry"
if [ -n "$PACK" ]; then
  python "$ROOT/tools/glb-reader-drill/registry_files.py" "$PACK" > "$TMPD/registry_files.txt" || { echo "FAIL — cannot read the registry at $PACK"; exit 1; }
  mapfile -t REGISTRY < <(tr -d '\r' < "$TMPD/registry_files.txt" | awk '!seen[tolower($0)]++')
else REGISTRY_NOTE="NO registry (no modding project at $PROJECT; set HAF_UNITY_PROJECT)"; fi
SAMPLES_OK=()
mapfile -t SLINES < <(python "$ROOT/tools/glb-reader-drill/fetch_samples.py" "$ROOT/References/gltf-samples" --list 2>/dev/null | tr -d '\r')
for l in "${SLINES[@]}"; do IFS=$'\t' read -r sp st sx <<< "$l"; [ "$st" = "ok" ] && SAMPLES_OK+=("$sp"); done
# the sample cache, when it exists, must be COMPLETE: a sample that went missing would narrow the drill without a word
if [ -d "$ROOT/References/gltf-samples" ]; then
  n_listed=$(grep -cvE '^\s*(#|$)' "$ROOT/tools/glb-reader-drill/samples.txt")
  [ "${#SLINES[@]}" -eq "$n_listed" ] || { echo "FAIL — the Khronos sample cache has ${#SLINES[@]} of the $n_listed samples samples.txt names (fetch again: python tools/glb-reader-drill/fetch_samples.py References/gltf-samples)"; exit 1; }
fi
RECIPE_SOURCES=()
[ -z "$PACK" ] || mapfile -t RECIPE_SOURCES < <(python "$ROOT/tools/vehicle-probe-drill/recipe_check.py" --list-readable "$PROJECT" | tr -d '\r')   # the .fbx sources too (6f)
FILES=("${FIXTURES[@]}" "${NAMING[@]}"); [ "${#REGISTRY[@]}" -eq 0 ] || FILES+=("${REGISTRY[@]}"); [ "${#SAMPLES_OK[@]}" -eq 0 ] || FILES+=("${SAMPLES_OK[@]}"); [ "${#RECIPE_SOURCES[@]}" -eq 0 ] || FILES+=("${RECIPE_SOURCES[@]}")
mapfile -t FILES < <(printf '%s\n' "${FILES[@]}" | awk '!seen[tolower($0)]++')   # a recipe's source may also be a registry file
# ---- the JOBS (step 3d): probes with the Lab's other inputs - a second model, placements, an orientation - on the fixtures that
#      exercise each and on every saved recipe that sets one (its exact arguments); both sides run the same JSON (probe_jobs.py)
JOBPROJ="-"; [ -z "$PACK" ] || JOBPROJ="$PROJECT"   # the recipes live in the modding project; none without it
mapfile -t JOBS < <(python "$ROOT/tools/vehicle-probe-drill/probe_jobs.py" "$WTMP/naming" "$JOBPROJ" "$WTMP/jobs.json" | tr -d '\r')
[ "${#JOBS[@]}" -gt 0 ] || { echo "FAIL — could not write the probe jobs"; exit 1; }
N_FIXTURE_JOBS=$(printf '%s\n' "${JOBS[@]}" | grep -c "/naming/")

# ---- the C# probe on every file, as a 64-BIT process (the exe run directly: the .NET Framework's 64-bit runtime) since
# 2026-10-05: the custom-normal decode and Matrix.Rotation call cosf/sinf, which in Blender are the 64-bit C runtime's
# own and not the rounded double functions (BlenderTrig.cs); a 32-bit process has no cosf to call, so Unity's stand-alone
# Mono would drill the fallback, not the path Unity's 64-bit editor takes. PROBE_MONO=1 runs it under that Mono instead.
if [ "${PROBE_MONO:-0}" = "1" ]; then "$MONO" "$TMPD/probe.exe" "${FILES[@]}" "@$WTMP/jobs.json" > "$TMPD/csharp_raw.txt" 2>&1; rc=$?
else "$TMPD/probe.exe" "${FILES[@]}" "@$WTMP/jobs.json" > "$TMPD/csharp_raw.txt" 2>&1; rc=$?; fi
LC_ALL=C sed 's/\xEF\xBB\xBF//g' "$TMPD/csharp_raw.txt" | tr -d '\r' > "$TMPD/csharp.txt"
# a file the 32-bit Mono has no address space for (Unity ships its standalone Mono as a 32-bit process; the 398 MB
# recipe source with its visibility BVH is one): probe it on the 64-bit .NET runtime - the same exe, run natively -
# and splice its rows in; said in the summary. The timing line stays Mono's for the rest.
N_NATIVE=0
mapfile -t OOM < <(awk -F'\t' '$1 == "FAIL" && $3 ~ /^OutOfMemoryException/ { print $2 }' "$TMPD/csharp.txt")
for key in "${OOM[@]}"; do
  [ -n "$key" ] || continue
  src=""; for f in "${FILES[@]}"; do k=$(printf '%s' "$f" | tr '\\' '/' | tr 'A-Z' 'a-z'); [ "$k" = "$key" ] && { src="$f"; break; }; done
  if [ -z "$src" ] && [[ "$key" == *"#"* ]]; then   # a job: rerun it alone from its own jobs file
    python - "$WTMP/jobs.json" "$key" "$WTMP/job_$N_NATIVE.json" <<'PY'
import json, sys
jobs = [j for j in json.load(open(sys.argv[1], encoding="utf-8")) if j["key"] == sys.argv[2]]
json.dump(jobs, open(sys.argv[3], "w", encoding="utf-8"))
PY
    src="@$WTMP/job_$N_NATIVE.json"
  fi
  [ -n "$src" ] || continue
  "$TMPD/probe.exe" "$src" 2>&1 | LC_ALL=C sed 's/\xEF\xBB\xBF//g' | tr -d '\r' | grep -E '^(ROW|FILE|FAIL)' > "$TMPD/native_$N_NATIVE.txt"
  awk -F'\t' -v k="$key" '!($1 == "FAIL" && $2 == k)' "$TMPD/csharp.txt" > "$TMPD/csharp2.txt"; cat "$TMPD/native_$N_NATIVE.txt" >> "$TMPD/csharp2.txt"; mv "$TMPD/csharp2.txt" "$TMPD/csharp.txt"
  N_NATIVE=$((N_NATIVE + 1))
done
grep -E "^FAIL" "$TMPD/csharp.txt"
grep "^LEFT	" "$TMPD/csharp.txt" | sed 's/^LEFT\t/LEFT /; s/\t/: /'
n_ok=$(grep -c "^FILE" "$TMPD/csharp.txt"); n_rows=$(grep -c "^ROW" "$TMPD/csharp.txt"); n_leftfbx=$(grep -c "^LEFT	" "$TMPD/csharp.txt")
[ $(( n_ok + n_leftfbx )) -eq $(( ${#FILES[@]} + ${#JOBS[@]} )) ] || { echo "FAIL — vehicle probe drill: a file could not be probed ($n_ok of ${#FILES[@]} files + ${#JOBS[@]} jobs, $n_leftfbx left by name)"; exit 1; }
# a .glb LEFT for a REQUIRED EXTENSION (the reader's refusal, GlbReader.IsRequiredExtensionRefusal) is a registry or recipe
# file's affair: the user's own file, which the Lab takes to Blender. A fixture, a naming fixture, a Khronos sample or a
# job on one of them must be PROBED: LEFT, it would leave the drill without a word (review of PR #329; the count above
# takes a LEFT row from any file). A job's key is its file's key and "#tag".
: > "$TMPD/may_leave.txt"
for f in "${REGISTRY[@]:-}" "${RECIPE_SOURCES[@]:-}"; do [ -z "$f" ] || { k="$(cygpath -m "$f" 2>/dev/null || echo "$f")"; echo "${k,,}" >> "$TMPD/may_leave.txt"; }; done
# (the list is read in BEGIN: with `NR == FNR` an EMPTY list - no registry - would have taken every row for the list)
NARROWED=$(awk -F'\t' -v list="$TMPD/may_leave.txt" 'BEGIN { while ((getline l < list) > 0) ok[l] = 1 } $1 == "LEFT" && index($3, "the file requires the extension") == 1 { k = $2; sub(/#[^#]*$/, "", k); if (!(k in ok) && !($2 in ok)) print $2 }' "$TMPD/csharp.txt")
[ -z "$NARROWED" ] || { echo "FAIL — vehicle probe drill: a fixture or sample the probe must read was refused for a required extension: $(echo "$NARROWED" | head -3 | tr '\n' ' ')"; exit 1; }
echo "C# probe: $n_ok probes, $n_rows rows - ${#FIXTURES[@]} fixtures, ${#NAMING[@]} naming fixtures, $REGISTRY_NOTE (${#REGISTRY[@]}), ${#SAMPLES_OK[@]} Khronos samples, ${#RECIPE_SOURCES[@]} recipe sources, ${#JOBS[@]} jobs with a second model, placements or an orientation ($N_FIXTURE_JOBS on fixtures, $(( ${#JOBS[@]} - N_FIXTURE_JOBS )) recipes' own) ($(grep '^TOTAL' "$TMPD/csharp.txt"))"

# ---- the saved recipes: what Blender listed when each was saved, against the C# probe of its source today
DIFFERING=(); RECIPE_LINE=""
if [ "${#RECIPE_SOURCES[@]}" -gt 0 ]; then
  ROUT=$(python "$ROOT/tools/vehicle-probe-drill/recipe_check.py" "$PROJECT" "$TMPD/csharp.txt" "$TMPD/differing.txt" 2>&1 | tr -d '\r')
  echo "$ROUT" | grep -E "^DIFFERS" | cut -c1-260
  RECIPE_LINE=$(echo "$ROUT" | grep '^RECIPES')
  [ -n "$RECIPE_LINE" ] || { echo "$ROUT" | head -5; echo "FAIL — vehicle probe drill: the recipe check did not run"; exit 1; }
  mapfile -t DIFFERING < <(tr -d '\r' < "$TMPD/differing.txt")
  echo "recipes: $RECIPE_LINE"
fi

# ---- Blender's probe on a sample (FULL=1: every file)
. "$ROOT/tools/blender_oracle.sh"; oracle_init vehicle_probe "vehicle probe drill"   # replay (the gate: no Blender), record (the refresh) or live
if [ "${FULL:-0}" = "1" ]; then SAMPLE=("${FILES[@]}"); cp "$WTMP/jobs.json" "$WTMP/jobs_sample.json"
else
  python - "$WTMP/jobs.json" "$WTMP/jobs_sample.json" <<'PY'
import json, os, sys
jobs = json.load(open(sys.argv[1], encoding="utf-8"))
keep = [j for j in jobs if "/naming/" in j["key"] or (os.path.getsize(j["file"]) <= 100000000 and (not j.get("merge2") or os.path.getsize(j["merge2"].split("|")[0]) <= 100000000))]
json.dump(keep, open(sys.argv[2], "w", encoding="utf-8"))
PY
  # every fixture (the 72k-vertex grid aside: Blender's probe walks its faces in Python), the rigged Khronos samples, the registry's three smallest
  mapfile -t SAMPLE < <( { printf '%s\n' "${FIXTURES[@]}" | grep -v '/big\.glb$'; printf '%s\n' "${NAMING[@]}";
    for s in "${SAMPLES_OK[@]}"; do case "$(basename "$s")" in SimpleSkin.gltf|RiggedSimple.glb|RiggedFigure.glb|CesiumMan.glb|BrainStem.glb|MultipleScenes.gltf) echo "$s";; esac; done;
    [ "${#REGISTRY[@]}" -eq 0 ] || ls -S "${REGISTRY[@]}" | tail -3;
    for d in "${DIFFERING[@]}"; do [ -n "$d" ] && [ "$(stat -c %s "$d" 2>/dev/null || echo 0)" -le 100000000 ] && echo "$d"; done; } | awk '!seen[tolower($0)]++' )
fi
# step 6f: an .fbx in the sample goes to Blender's probe as Blender's own GLB export of it, behind the .fbx's key (a job of
# jobs_sample.json: blender_probe_many.py keys a job's rows by the key given); a merge2 second model likewise; a file or job the
# C# LEFT by name is not put to Blender (no rows to hold). SAMPLE_ALL keeps the sample as chosen, for the stale-recipe count.
SAMPLE_ALL=("${SAMPLE[@]}")
awk -F'\t' '$1 == "LEFT" { print $2 }' "$TMPD/csharp.txt" > "$TMPD/left_keys.txt"
printf '%s\n' "${SAMPLE[@]}" > "$TMPD/sample_in.txt"
python "$ROOT/tools/vehicle-probe-drill/oracle_inputs.py" plan "$TMPD/sample_in.txt" "$WTMP/jobs_sample.json" "$TMPD/left_keys.txt" "$TMPD/sample_out.txt" "$TMPD/fbx_needed.txt" || { echo "FAIL — vehicle probe drill: cannot plan FBX oracle inputs"; exit 1; }
N_FBX=0; : > "$TMPD/fbxglb.txt"
while IFS= read -r f; do
  [ -n "$f" ] || continue
  glb=$(oracle_fbx_glb "$N_FBX" "$f"); rc=$?
  [ "$rc" -eq 0 ] || { oracle_check; echo "FAIL — vehicle probe drill: Blender could not export $f as a GLB (exit $rc)"; exit 1; }
  printf '%s\t%s\n' "$f" "$glb" >> "$TMPD/fbxglb.txt"; N_FBX=$((N_FBX + 1))
done < "$TMPD/fbx_needed.txt"
python "$ROOT/tools/vehicle-probe-drill/oracle_inputs.py" apply "$TMPD/sample_out.txt" "$WTMP/jobs_sample.json" "$TMPD/fbxglb.txt" || { echo "FAIL — vehicle probe drill: cannot map FBX oracle inputs"; exit 1; }
mapfile -t SAMPLE < "$TMPD/sample_out.txt"
[ "$N_FBX" -eq 0 ] || echo "NOTE — vehicle probe drill: $N_FBX .fbx source(s) read by the FBX reader here, Blender's probe on Blender's own GLB export of each (step 6f)"
t0=$(date +%s)
N_JOBS_SAMPLE=$(python -c "import json,sys; print(len(json.load(open(sys.argv[1], encoding='utf-8'))))" "$WTMP/jobs_sample.json")
oracle_blender probe "$TMPD/blender_raw.txt" --key "$ROOT/tools/vehicle-probe-drill/blender_probe_many.py" "$ROOT/editor/Tools~/vehicle_rig.py" "${SAMPLE[@]}" "@$WTMP/jobs_sample.json" -- --background --python "$(cygpath -m "$ROOT/tools/vehicle-probe-drill/blender_probe_many.py")" -- "$(cygpath -m "$ROOT/editor/Tools~/vehicle_rig.py")" "${SAMPLE[@]}" "@$WTMP/jobs_sample.json"; brc=$?
oracle_check
t1=$(date +%s)
tr -d '\r' < "$TMPD/blender_raw.txt" | grep -E "^ROW|^FILE" > "$TMPD/blender.txt"
n_b=$(grep -c "^FILE" "$TMPD/blender.txt")
if [ "$brc" -ne 0 ] || [ "$n_b" -ne $(( ${#SAMPLE[@]} + N_JOBS_SAMPLE )) ]; then
  grep -E "VEHICLE ERROR|Traceback|Error" "$TMPD/blender_raw.txt" | head -8
  echo "FAIL — vehicle probe drill: Blender's probe ran on $n_b of ${#SAMPLE[@]} files + $N_JOBS_SAMPLE jobs (exit $brc)"; exit 1
fi
# the comparator's status FIRST, the filter afterwards: read after `| tr`, it was tr's - always 0 - and from PR #112 until
# 2026-10-02 this drill printed the comparator's FAIL lines and then PASS (tools/check-exit-status.sh guards the shape now)
CMP=$(python "$ROOT/tools/vehicle-probe-drill/compare_probe.py" "$TMPD/csharp.txt" "$TMPD/blender.txt" 2>&1); crc=$?
CMP=$(printf '%s' "$CMP" | tr -d '\r')
echo "$CMP" | grep -E "^FAIL"
echo "$CMP" | grep -E "^COMPARED"
[ "$crc" -eq 0 ] || { echo "FAIL — vehicle probe drill: the C# probe's rows differ from Blender's"; exit 1; }
# the parts hanging from a BONE: held to Blender's bits through the bone chain since 2026-11-08; counted when their pose is not modelled
n_bone_held=$(echo "$CMP" | grep -E "^COMPARED" | awk '{print $6}'); n_bone_counted=$(echo "$CMP" | grep -E "^COMPARED" | awk '{print $8}')
[[ "$n_bone_held" =~ ^[0-9]+$ ]] && [[ "$n_bone_counted" =~ ^[0-9]+$ ]] || { echo "FAIL — vehicle probe drill: the comparator gave no bone-hung counts"; exit 1; }
# the recipes that differ: Blender's probe of the source today agreed with the C# rows (or the compare above failed), so the recipe is stale
n_arb=0; n_left=0
for d in "${DIFFERING[@]}"; do [ -z "$d" ] && continue; if printf '%s\n' "${SAMPLE_ALL[@]}" | grep -qixF -- "$d"; then n_arb=$((n_arb + 1)); else n_left=$((n_left + 1)); echo "NOTE — a differing recipe's source was not put to Blender in this run (over 100 MB; FULL=1): $d"; fi; done
[ "${#DIFFERING[@]}" -eq 0 ] || echo "recipes that differ: $n_arb are STALE (Blender's probe of the source today gives the C# rows, not the recipe's), $n_left left for FULL=1"
NATIVE_NOTE=""; [ "$N_NATIVE" -eq 0 ] || NATIVE_NOTE=" ($N_NATIVE probed on the 64-bit .NET runtime: too large for Unity's 32-bit standalone Mono)"
FBX_NOTE=""; [ "$N_FBX" -eq 0 ] && [ "$n_leftfbx" -eq 0 ] || FBX_NOTE=" ($N_FBX .fbx read by the FBX reader, Blender's probe on its own GLB export; $n_leftfbx left to Blender by name)"
RESULT="PASS — vehicle probe drill: $n_ok probes in C# (${#FILES[@]} files, ${#JOBS[@]} jobs with a second model, placements or an orientation)$NATIVE_NOTE$FBX_NOTE; on ${#SAMPLE[@]} files and $N_JOBS_SAMPLE jobs the rows equal Blender's own probe (names, order, vertices, visibility, inside-out, boxes, bones, rig bones, matrices and vertex positions bit for bit, $n_bone_held part(s) hanging from a bone among them, $n_bone_counted bone-hung part(s) counted, not held, their pose not modelled; Blender took $((t1 - t0)) s for those)${RECIPE_LINE:+; $RECIPE_LINE}"
[ "${#REGISTRY[@]}" -gt 0 ] || { echo "SKIP — ${RESULT#PASS — } | the registry population was NOT drilled: no existing registry model files at $PROJECT (set HAF_UNITY_PROJECT)"; exit 3; }
echo "$RESULT"
