#!/usr/bin/env bash
# deploy_drill.sh - replacing deploy_convert.py (2026-10-09), held to Blender part by part.
# PART 1, THE POSED STATE: everything deploy_convert.py decides and bakes starts from what `scene.frame_set(f)` makes of
# the imported file - every object's matrix_world at a frame. Blender dumps that for a sample of files at thirteen
# frames each (tools/deploy-drill/blender_posed_dump.py: before the first key, on it, after it, eight across the range,
# the last, beyond it); the C# side rebuilds the importer's action (BlenderPosedState.Import: one fcurve per component,
# frames as time x 24, antipodal quaternions negated, keys sorted and those closer than 0.01 frame merged) and
# Blender's evaluation of it (fcurve_eval_keyframes), composes the matrices as Blender does
# (VehicleProbe.BlenderWorldMatrices) and compares all sixteen floats of each, bit for bit. Also held: the action's
# frame range, and which objects the animation touches (deploy_convert.py takes those for its parts).
# The sample: the fixtures (with posed.glb, the branches no real file reaches) and the DEPLOY SOURCES - the model files
# the project's deploy conversions were made from (Assets/FactorySource/*/deploy_converted.args.txt), those over 40 MB
# only with FULL=1, which also takes every registry model and recipe source.
# A COVER row at zero fails the drill: equal output says nothing about a branch no file took.
# Both sides run as several processes (DEPLOY_JOBS, default 6), as prep_drill.sh does.
# Prerequisites and SKIP rules as prep_drill.sh. Edit this script only while no FULL run is executing it.
set -u
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
PROJECT="${HAF_UNITY_PROJECT:-C:/Repo/ENCReload}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
MONO_DLL="$UNITY/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll"
[ -f "$MONO_DLL" ] || { echo "SKIP — deploy drill: Mono not found at $MONO_DLL; the runtime conversion was NOT drilled"; exit 3; }
for f in "$CSC" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "FAIL — Unity prerequisite not found: $f   (set UNITY=<Unity 2021.3 .../Editor/Data>; the deploy conversion was NOT drilled)"; exit 2; }
done
command -v dotnet >/dev/null 2>&1 || { echo "FAIL — dotnet not on PATH (the deploy conversion was NOT drilled)"; exit 2; }
NEWTONSOFT=""
for cand in "$WROOT/References/Newtonsoft.Json.dll" "$PROJECT/Assets/Plugins/Json.Net 11.0.1/Newtonsoft.Json.dll"; do
  [ -f "$cand" ] && { NEWTONSOFT="$cand"; break; }
done
[ -n "$NEWTONSOFT" ] || { echo "FAIL — Newtonsoft.Json.dll not found (References/ via fetch-refs; the deploy conversion was NOT drilled)"; exit 2; }
. "$ROOT/tools/blender_oracle.sh"; oracle_init deploy "deploy drill"   # replay (the gate: no Blender), record (the refresh) or live

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-deploy.XXXXXXXXXX")"; trap 'rm -rf "$TMPD"' EXIT
cp "$NEWTONSOFT" "$TMPD/Newtonsoft.Json.dll"
cp "$ROOT/editor/Plugins/x86_64/hafkernels.dll" "$TMPD/hafkernels.dll"   # the native kernels beside the exe (HafNativeKernels.cs); absent, the managed twins run
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
E="$WROOT/editor"
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -optimize+ -out:"$WTMP/deploy.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" -r:"$WAPI/Facades/netstandard.dll" -r:"$WAPI/System.Numerics.dll" -r:"$WTMP/Newtonsoft.Json.dll" \
  "$WROOT/tools/deploy-drill/DeployDrill.cs" "$WROOT/tools/deploy-drill/DecisionsDrill.cs" "$WROOT/tools/deploy-drill/ExportDrill.cs" "$WROOT/tools/deploy-drill/GlbRowsCompare.cs" "$WROOT/tools/deploy-drill/MaterialDrill.cs" "$WROOT/tools/deploy-drill/BezierDrill.cs" "$WROOT/tools/deploy-drill/InProcessDrill.cs" "$E/BlenderDeployInProcess.cs" "$E/FbxDocument.cs" "$E/FbxScene.cs" "$E/FbxAnimation.cs" "$E/FbxTriangulate.cs" "$E/FbxImport.cs" "$E/FbxModel.cs" "$E/FbxMaterials.cs" "$E/PngCodec.cs" "$E/FbxArmature.cs" "$E/FbxActions.cs" "$E/HafModelLoader.cs" "$E/BlenderPolyfill.cs" "$E/BlenderWeld.cs" "$E/VehicleProbe.PolygonNormals.cs" "$E/BlenderDeploy.cs" "$E/BlenderDeployExport.cs" "$E/BlenderMaterialExport.cs" "$E/BlenderChannelExport.cs" "$E/BlenderGlbWriter.cs" "$E/PyFloatRepr.cs" "$E/BlenderFCurve.cs" "$E/BlenderExportTree.cs" \
  "$E/BlenderExport.cs" "$E/BlenderReduce.cs" "$E/BlenderDecimate.cs" \
  "$E/HafModel.cs" "$E/GlbReader.cs" "$E/HafTransforms.cs" "$E/BlenderNames.cs" "$E/BlenderPosedState.cs" "$E/BlenderTrig.cs" "$E/BlenderEigen.cs" "$E/BlenderMesh.cs" "$E/BMesh.cs" "$E/BlenderColor.cs" \
  "$E/VehicleProbe.cs" "$E/VehicleProbe.Visibility.cs" "$E/VehicleProbe.Islands.cs" "$E/VehicleProbe.InsideOut.cs" \
  "$E/VehicleProbe.BlenderWorld.cs" "$E/VehicleProbe.BlenderSkin.cs" "$E/VehicleProbe.CustomNormals.cs" "$E/HafNativeKernels.cs" "$E/HafNativeKernels.Png.cs" "$E/HafNativeKernels.Collapse.cs" "$E/HafNativeKernels.BMesh.cs" "$E/VehicleProbe.Merge.cs" "$E/VehicleProbe.BlenderArmature.cs" "$E/VehicleProbe.BlenderPose.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/deploy.exe" ]; then echo "$OUT" | grep -E "error" | head -20; echo "FAIL — the deploy drill did not compile (csc rc=$rc)"; exit 1; fi

OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -platform:x64 -out:"$WTMP/mono-host.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" "$WROOT/tools/deploy-drill/MonoHost.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/mono-host.exe" ]; then echo "$OUT"; echo "FAIL — the 64-bit Mono bootstrap did not compile (rc=$rc)"; exit 1; fi

mapfile -t FIXTURES < <(python "$ROOT/tools/glb-reader-drill/fixtures.py" "$WTMP/fixtures" --posed | tr -d '\r')
[ "${#FIXTURES[@]}" -gt 0 ] || { echo "FAIL — could not write the fixtures"; exit 1; }
PACK=$(ls "$PROJECT"/Assets/Pack/*/pack.json 2>/dev/null | head -1)
REGISTRY=(); RECIPE_SOURCES=(); DEPLOY_SOURCES=()
if [ -n "$PACK" ]; then
  python "$ROOT/tools/glb-reader-drill/registry_files.py" "$PACK" > "$TMPD/registry_files.txt" || { echo "FAIL — cannot read the registry at $PACK"; exit 1; }
  mapfile -t REGISTRY < <(tr -d '\r' < "$TMPD/registry_files.txt" | awk '!seen[tolower($0)]++')
  mapfile -t RECIPE_SOURCES < <(python "$ROOT/tools/vehicle-probe-drill/recipe_check.py" --list "$PROJECT" | tr -d '\r')
  # the model files the project's deploy conversions were made from: the first field of each recorded argument line
  mapfile -t DEPLOY_SOURCES < <(for a in "$PROJECT"/Assets/FactorySource/*/deploy_converted.args.txt; do [ -f "$a" ] && head -1 "$a" | cut -d'|' -f1; done | tr -d '\r' | awk '!seen[tolower($0)]++' | while IFS= read -r f; do [ -f "$f" ] && printf '%s\n' "$f"; done)
fi
NOTE_SOURCES="${#DEPLOY_SOURCES[@]} deploy sources"; [ -n "$PACK" ] || NOTE_SOURCES="NO modding project at $PROJECT (set HAF_UNITY_PROJECT): the fixtures alone"
if [ "${FULL:-0}" = "1" ]; then
  mapfile -t SAMPLE < <( { printf '%s\n' "${FIXTURES[@]}"; [ "${#DEPLOY_SOURCES[@]}" -eq 0 ] || printf '%s\n' "${DEPLOY_SOURCES[@]}"; [ "${#REGISTRY[@]}" -eq 0 ] || printf '%s\n' "${REGISTRY[@]}"; [ "${#RECIPE_SOURCES[@]}" -eq 0 ] || printf '%s\n' "${RECIPE_SOURCES[@]}"; } | grep -iE '\.(glb|gltf)$' | awk '!seen[tolower($0)]++' )
else
  mapfile -t SAMPLE < <( { printf '%s\n' "${FIXTURES[@]}" | grep -v '/big\.glb$'; [ "${#DEPLOY_SOURCES[@]}" -eq 0 ] || find "${DEPLOY_SOURCES[@]}" -size -40M; } | grep -iE '\.(glb|gltf)$' | awk '!seen[tolower($0)]++' )
fi

JOBS="${DEPLOY_JOBS:-6}"; [ "$JOBS" -ge 1 ] 2>/dev/null || JOBS=1
[ "$JOBS" -le "${#SAMPLE[@]}" ] || JOBS="${#SAMPLE[@]}"
mapfile -t BYSIZE < <(ls -S "${SAMPLE[@]}")
[ "${#BYSIZE[@]}" -eq "${#SAMPLE[@]}" ] || { echo "FAIL — deploy drill: ${#BYSIZE[@]} of ${#SAMPLE[@]} sample files could be listed"; exit 1; }
for ((k = 0; k < JOBS; k++)); do : > "$TMPD/shard_$k.txt"; done
for ((i = 0; i < ${#BYSIZE[@]}; i++)); do printf '%s\n' "${BYSIZE[$i]}" >> "$TMPD/shard_$((i % JOBS)).txt"; done
t0=$(date +%s)
BPIDS=()
for ((k = 0; k < JOBS; k++)); do
  mapfile -t SHARD < "$TMPD/shard_$k.txt"
  oracle_blender "posed_$k" "$TMPD/blender_raw_$k.txt" --key "$ROOT/tools/deploy-drill/blender_posed_dump.py" "${SHARD[@]}" -- --background --python "$(cygpath -m "$ROOT/tools/deploy-drill/blender_posed_dump.py")" -- "${SHARD[@]}" &
  BPIDS+=($!)
done
brc=0; for pid in "${BPIDS[@]}"; do wait "$pid" || brc=$?; done
oracle_check
t1=$(date +%s)
n_b=0
for ((k = 0; k < JOBS; k++)); do
  tr -d '\r' < "$TMPD/blender_raw_$k.txt" | grep -E "^(FILE|SCENE|ACTION|OBJ|BONE|FRAMES|L|M|PB|DONE|FAIL)	" > "$TMPD/posed_$k.txt"
  n_b=$((n_b + $(grep -c "^DONE" "$TMPD/posed_$k.txt")))
done
if [ "$brc" -ne 0 ] || [ "$n_b" -ne "${#SAMPLE[@]}" ]; then
  cat "$TMPD"/blender_raw_*.txt | grep -E "^FAIL|Traceback|Error" | head -8
  echo "FAIL — deploy drill: Blender dumped $n_b of ${#SAMPLE[@]} files (exit $brc)"; exit 1
fi
CPIDS=()
for ((k = 0; k < JOBS; k++)); do
  "$TMPD/deploy.exe" "$WTMP/posed_$k.txt" > "$TMPD/csharp_raw_$k.txt" 2>&1 &
  CPIDS+=($!)
done
rc=0; for pid in "${CPIDS[@]}"; do wait "$pid" || rc=$?; done

t2=$(date +%s)
SHARDS=(); for ((k = 0; k < JOBS; k++)); do SHARDS+=("$WTMP/csharp_raw_$k.txt"); done
python "$ROOT/tools/prep-drill/merge_shards.py" "${SHARDS[@]}" > "$TMPD/csharp_merged.txt"; mergerc=$?
tr -d '\r' < "$TMPD/csharp_merged.txt" > "$TMPD/csharp.txt"
[ "$mergerc" -eq 0 ] || rc=1
grep -E "^FAIL|^LEFT|^NOTE|^COVER" "$TMPD/csharp.txt"
TOTAL=$(grep -E "^TOTAL" "$TMPD/csharp.txt" | tail -1)
echo "$TOTAL"
[ -n "$TOTAL" ] || { tail -5 "$TMPD/csharp.txt"; echo "FAIL — deploy drill: the C# side gave no total (rc=$rc)"; exit 1; }
[ "$rc" -eq 0 ] || { echo "FAIL — deploy drill: the posed state here differs from Blender's"; exit 1; }
n_files=$(echo "$TOTAL" | awk '{print $3}'); n_mat=$(echo "$TOTAL" | awk '{print $7}'); n_left=$(echo "$TOTAL" | awk '{print $11}')
[ "$n_mat" -gt 0 ] || { echo "FAIL — deploy drill: no matrix was compared at all"; exit 1; }
UNCOVERED=$(grep -E "^COVER 0 " "$TMPD/csharp.txt" | cut -d' ' -f3- | paste -sd';' -)
[ -z "$UNCOVERED" ] || { echo "FAIL — deploy drill: no compared file exercised: $UNCOVERED (a branch Blender did not judge; add it to fx_posed in tools/glb-reader-drill/fixtures.py)"; exit 1; }
# Negative guards use the REAL Blender dump: omitted evidence and an empty frame list must not pass as equality.
DUMPS=(); for ((k = 0; k < JOBS; k++)); do DUMPS+=("$WTMP/posed_$k.txt"); done
python "$ROOT/tools/deploy-drill/missing_rows.py" "$WTMP/missing_rows" "${DUMPS[@]}" || { echo "FAIL — could not construct missing posed-record regressions"; exit 1; }
for mode in matrix property all_properties frames short_matrix short_property; do
  "$TMPD/deploy.exe" "$WTMP/missing_rows/$mode.txt" > "$TMPD/missing_$mode.txt" 2>&1; badrc=$?
  if [ "$badrc" -ne 1 ] || ! grep -qE "^FAIL .*InvalidDataException: dump (is missing|has no frames|matrix row|property row)" "$TMPD/missing_$mode.txt"; then
    cat "$TMPD/missing_$mode.txt"
    echo "FAIL — deploy drill accepted missing or truncated posed evidence ($mode, rc=$badrc)"; exit 1
  fi
done
echo "PASS — deploy drill rejects missing matrices, one or all properties, empty frame lists, and truncated records"
python "$ROOT/tools/deploy-drill/missing_bones.py" "$WTMP/missing_bones" "${DUMPS[@]}" || { echo "FAIL — could not construct bone-record regressions"; exit 1; }
"$TMPD/deploy.exe" "$WTMP/missing_bones/intact.txt" > "$TMPD/bones_control.txt" 2>&1; controlrc=$?
if [ "$controlrc" -ne 0 ] || ! grep -qE "^PASS " "$TMPD/bones_control.txt"; then
  cat "$TMPD/bones_control.txt" | head -5
  echo "FAIL — deploy drill rejected the intact bone-record control (rc=$controlrc)"; exit 1
fi
for mode in missing_bone duplicate_bone short_bone long_bone missing_pose duplicate_pose short_pose long_pose unknown_pose all_poses; do
  case "$mode" in
    missing_bone) reason="dump is missing bone row";;
    duplicate_bone) reason="dump has a duplicate bone row";;
    short_bone|long_bone) reason="dump bone row has";;
    missing_pose|all_poses) reason="dump is missing pose row";;
    duplicate_pose) reason="dump has a duplicate pose row";;
    short_pose|long_pose) reason="dump pose row has";;
    unknown_pose) reason="dump has an unknown pose row";;
  esac
  "$TMPD/deploy.exe" "$WTMP/missing_bones/$mode.txt" > "$TMPD/missing_bones_$mode.txt" 2>&1; badrc=$?
  if [ "$badrc" -ne 1 ] || ! grep -E "^FAIL .*InvalidDataException:" "$TMPD/missing_bones_$mode.txt" | grep -qF "$reason"; then
    cat "$TMPD/missing_bones_$mode.txt" | head -5
    echo "FAIL — deploy drill accepted invalid bone evidence ($mode, rc=$badrc)"; exit 1
  fi
done
echo "PASS — deploy drill accepts intact bone evidence and rejects missing, duplicate, truncated, oversized or unknown bone and pose records"

n_prop=$(echo "$TOTAL" | awk '{print $13}')
n_pose=$(echo "$TOTAL" | awk '{print $15}')
echo "PASS — deploy drill, the posed state: $n_mat object matrices of $n_files files, at up to thirteen frames each, equal to Blender's bit for bit - the sign of a zero included - with $n_prop evaluated location/rotation/scale sets and $n_pose pose bones (location, rotation, scale, pose matrix); $n_left files left to Blender by name (Blender took $((t1 - t0)) s, the comparison $((t2 - t1)) s, in $JOBS processes each); ${#FIXTURES[@]} fixtures, $NOTE_SOURCES"

# PARTS 2 AND 3, THE DECISIONS AND THE ARMATURE (2026-10-10): what deploy_convert.py decides and builds before it BAKES
# (the dump runs the script up to `bpy.ops.nla.bake(`, shows the scene, and runs it on to its `# --- 5a.` for the
# baked action - PART 4, 2026-10-11): what it decides before it builds anything - the strip, the frame
# range, the unit normalization, the parts, the bone slimming, the path, the degenerate cull, the bone budget.
# tools/deploy-drill/blender_decisions_dump.py runs THE SCRIPT ITSELF, cut where it starts on the armature, for every
# job: the project's recorded conversions (Assets/FactorySource/*/deploy_converted.args.txt - the source and the
# arguments the Factory gave) and the fixtures of tools/deploy-drill/deploy_fixtures.py (each branch no recorded job
# takes). BlenderDeploy.Decide is then held to the script's own log lines, its decisions and the scene it left: every
# object's matrix, transform and bound box, as bits. A job the jobs file marks LEFT: must come out left to Blender, and
# no other may - a wrong decision that ends in a fallback is a failure. A recorded job whose source is gone is named.
KNOWN_BAKE_LEFT="DugoutCanoe"   # its strip list ("camera") leaves the importer's bone shape in: the bind folds the icosphere's vertices, which are Blender's (part 6)
KNOWN_LEFT=""   # none: the dugout canoe (objects under animated bones) is decided here since the pose is modelled (2b)
: > "$TMPD/jobs.txt"; n_rec=0; MISSING=""
if [ -n "$PACK" ]; then
  for a in "$PROJECT"/Assets/FactorySource/*/deploy_converted.args.txt; do
    [ -f "$a" ] || continue
    key=$(basename "$(dirname "$a")"); line=$(head -1 "$a" | tr -d '\r'); src=${line%%|*}
    if [ ! -f "$src" ]; then MISSING="$MISSING $key"; continue; fi
    rest=$(printf '%s' "$line" | cut -d'|' -f4-)
    case " $KNOWN_LEFT " in *" $key "*) key="LEFT:$key";; esac
    case " $KNOWN_BAKE_LEFT " in *" $key "*) key="BAKELEFT:$key";; esac
    printf '%s|%s|%s\n' "$key" "$src" "$rest" >> "$TMPD/jobs.txt"; n_rec=$((n_rec + 1))
  done
fi
python "$ROOT/tools/deploy-drill/deploy_fixtures.py" "$WTMP/deploy_fixtures" | tr -d '\r' > "$TMPD/jobs_fx.txt" || { echo "FAIL — could not write the deploy fixtures"; exit 1; }
n_fx=$(grep -c "" "$TMPD/jobs_fx.txt"); [ "$n_fx" -gt 0 ] || { echo "FAIL — the deploy fixtures gave no job"; exit 1; }
cat "$TMPD/jobs_fx.txt" >> "$TMPD/jobs.txt"
n_jobs=$(grep -c "" "$TMPD/jobs.txt")
# PART 8, THE EXPORT (2026-10-11): tools/deploy-drill/blender_export_dump.py runs THE WHOLE SCRIPT per job and reads the
# GLB it wrote back row by row. It runs here in EXPORT_JOBS Blender processes BESIDE the decisions dump (a job left to
# Blender before the export - LEFT:, BAKELEFT: - is not run: the port stops before it; nor is one whose role clips are
# Blender's - ROLELEFT: - since the whole script keys them for hours past 20,000 frames) and is judged after the decisions.
grep -vE "^(LEFT|BAKELEFT|ROLELEFT):" "$TMPD/jobs.txt" > "$TMPD/jobs_export.txt"
n_exp=$(grep -c "" "$TMPD/jobs_export.txt")
EXPORT_JOBS="${EXPORT_JOBS:-8}"; [ "$EXPORT_JOBS" -ge 1 ] 2>/dev/null || EXPORT_JOBS=1; [ "$EXPORT_JOBS" -le "$n_exp" ] || EXPORT_JOBS="$n_exp"
mkdir -p "$TMPD/export"
for ((k = 0; k < EXPORT_JOBS; k++)); do awk -v k="$k" -v n="$EXPORT_JOBS" 'NR % n == k' "$TMPD/jobs_export.txt" > "$TMPD/export/jobs_$k.txt"; done
# PART 8a-ii, THE MATERIALS (2026-10-11): tools/deploy-drill/blender_material_dump.py imports every file of part 1's sample
# into a fresh Blender and exports it again - the round trip every material takes through deploy_convert.py and
# prep_model.py -, reading the written materials, textures, samplers and images back. The same shards as part 1, beside
# the export dumps below (launched first, so the export launch stays one block: Tests/test_parallel_gate.py slices it); judged after the export.
mkdir -p "$TMPD/mat"
# ... plus the prep fixtures, where the material shapes live (fixtures.py --prep: the alpha modes, the flat colours,
# specular-glossiness, unlit, the JPEG read for its alpha), and the material round trip's own (--materials: the edges of
# part 8a-ii, a uri image typed by its extension - out of the prep drill, whose converter refuses a specularFactor over 1)
mapfile -t PREPFX < <(python "$ROOT/tools/glb-reader-drill/fixtures.py" "$WTMP/fixtures_prep" --prep --materials | tr -d '\r')
mapfile -t MSAMPLE < <( { printf '%s\n' "${SAMPLE[@]}"; printf '%s\n' "${PREPFX[@]}"; } | grep -iE '\.(glb|gltf)$' | awk '!seen[tolower($0)]++' )
printf '%s\n' "${MSAMPLE[@]}" > "$TMPD/material_sources.txt"
for ((k = 0; k < JOBS; k++)); do : > "$TMPD/mshard_$k.txt"; done
for ((i = 0; i < ${#MSAMPLE[@]}; i++)); do printf '%s\n' "${MSAMPLE[$i]}" >> "$TMPD/mshard_$((i % JOBS)).txt"; done
MPIDS=(); t_m0=$(date +%s)
for ((k = 0; k < JOBS; k++)); do
  (
    mapfile -t MSHARD < "$TMPD/mshard_$k.txt"
    : > "$TMPD/mat/err_$k.txt"   # stdout and stderr are one record now (the rows are filtered by prefix below)
    oracle_blender "material_$k" "$TMPD/mat/raw_$k.txt" --key "$ROOT/tools/deploy-drill/blender_material_dump.py" "${MSHARD[@]}" -- --background --python "$(cygpath -m "$ROOT/tools/deploy-drill/blender_material_dump.py")" -- "${MSHARD[@]}"
    shard_rc=$?
    date +%s > "$TMPD/mat/end_$k.txt"
    exit "$shard_rc"
  ) &
  MPIDS+=($!)
done
EPIDS=(); t_e0=$(date +%s)
for ((k = 0; k < EXPORT_JOBS; k++)); do
  (
    : > "$TMPD/export/err_$k.txt"
    oracle_blender "export_$k" "$TMPD/export/raw_$k.txt" --dir "export/glb_$k" --key "$ROOT/tools/deploy-drill/blender_export_dump.py" "$ROOT/editor/Tools~/deploy_convert.py" "$WTMP/export/jobs_$k.txt" "$WTMP/export/glb_$k" -- --background --python "$(cygpath -m "$ROOT/tools/deploy-drill/blender_export_dump.py")" -- "$WROOT/editor/Tools~/deploy_convert.py" "$WTMP/export/jobs_$k.txt" "$WTMP/export/glb_$k"
    shard_rc=$?
    date +%s > "$TMPD/export/end_$k.txt"
    exit "$shard_rc"
  ) &
  EPIDS+=($!)
done
t3=$(date +%s)
: > "$TMPD/decisions_err.txt"
oracle_blender decisions "$TMPD/decisions_raw.txt" --key "$ROOT/tools/deploy-drill/blender_decisions_dump.py" "$ROOT/editor/Tools~/deploy_convert.py" "$WTMP/jobs.txt" -- --background --python "$(cygpath -m "$ROOT/tools/deploy-drill/blender_decisions_dump.py")" -- "$WROOT/editor/Tools~/deploy_convert.py" "$WTMP/jobs.txt"; drc=$?
oracle_check
t4=$(date +%s)
tr -d '\r' < "$TMPD/decisions_raw.txt" | grep -E "^(JOB|LOG|LOG2|EXIT|RANGE|NORM|FLAG|PART|BAD|ALIAS|COMOVE|CMREJECT|ARM|BONEOF|RBONE|ANCHOR|HULL|PINV|OBJ|M|T|BOX|ACT|FC|FCA|PB2|PB3|M2|O2|O3|LOG3|SNAP|APB|O4|LOG4|FC4|APB4|O5|LOG5|EXIT5|DIES5|R5|RBONE5|FC5|APB5|PM5|O6|LOG6|DIES6|BIND|VG6|MOD6|V6|VX6|N6|DATA6|O7|LOG7|DIES7|OBJ7|ACT7|E7|O8|SKIP7C|LOG7C|DIES7C|ACT7C|FC7C|ACTIVE7|APB7|SW|DONE|FAIL)	" > "$TMPD/decisions.txt"
n_done=$(grep -c "^DONE" "$TMPD/decisions.txt")
if [ "$drc" -ne 0 ] || [ "$n_done" -ne "$n_jobs" ]; then
  grep -E "^FAIL|Traceback|Error" "$TMPD/decisions_raw.txt" "$TMPD/decisions_err.txt" | head -8
  echo "FAIL — deploy drill: Blender ran the script for $n_done of $n_jobs jobs (exit $drc)"; exit 1
fi
"$TMPD/deploy.exe" --decisions "$WTMP/jobs.txt" "$WTMP/decisions.txt" > "$TMPD/dec_raw.txt" 2>&1; rc2=$?
tr -d '\r' < "$TMPD/dec_raw.txt" > "$TMPD/dec.txt"
grep -E "^FAIL|^LEFT|^BAKELEFT|^COVER" "$TMPD/dec.txt"
TOTAL2=$(grep -E "^TOTAL" "$TMPD/dec.txt" | tail -1); echo "$TOTAL2"
[ -n "$TOTAL2" ] || { tail -5 "$TMPD/dec.txt"; echo "FAIL — deploy drill: the decisions gave no total (rc=$rc2)"; exit 1; }
[ "$rc2" -eq 0 ] || { echo "FAIL — deploy drill: the decisions here differ from deploy_convert.py's"; exit 1; }
UNCOVERED=$(grep -E "^COVER 0 " "$TMPD/dec.txt" | cut -d' ' -f3- | paste -sd';' -)
[ -z "$UNCOVERED" ] || { echo "FAIL — deploy drill: no compared job exercised: $UNCOVERED (a branch the script did not judge; add it to tools/deploy-drill/deploy_fixtures.py)"; exit 1; }
# negative guards on the REAL dump: evidence taken away must not pass as equality
python "$ROOT/tools/deploy-drill/missing_decisions.py" "$WTMP/missing_dec" "$WTMP/decisions.txt" "$WTMP/jobs.txt" || { echo "FAIL — could not construct the missing-decision regressions"; exit 1; }
# The tamper replays (one drill run per mutated single-job dump, ~160 of them, 2-6 s each) are independent: they run
# eight at a time here, each into $PAR/<dump name> with its exit code in .rc, and the loops below read those verdicts.
# THE LOOPS SPAWN AS LITTLE AS THEY CAN (2026-10-29): a trace of the replayed drill put a third of its 795 s in the
# verdict loops themselves - `$(basename ...)` twice and `$(cat ...)` per dump, each a fork that costs 0.2-0.3 s on
# Windows under the gate's load, times ~250 dumps. The name is `${f##*/}` and the exit code read_tamper_status (a shell builtin read)
# (no fork; the whole file with only trailing LF removed). Spaces, tabs, embedded lines and NUL cannot turn an invalid
# status into the expected code. A missing file yields 99; the copy and greps stay.
# A dump's jobs file is its group's (fire_, gun_, recoil_, bind_, role_, exit_), else the missing group's; a directory
# without group files (imported_pose) has one jobs.txt. In sequence this was the bulk of the gate's longest step.
PAR="$TMPD/par"; mkdir -p "$PAR"
read_tamper_status() {  # <rc file> <output variable>: exact digits; only trailing LF is ignored, as with $(cat).
  local _verdict_file="$1" _verdict_target="$2" _verdict_value="" _verdict_read=1
  if [ -f "$_verdict_file" ]; then
    IFS= read -r -d '' _verdict_value 2>/dev/null < "$_verdict_file"; _verdict_read=$?
    if [ "$_verdict_read" -ne 1 ]; then _verdict_value=99   # NUL delimiter or read error: malformed status
    else while [[ "$_verdict_value" == *$'\n' ]]; do _verdict_value=${_verdict_value%$'\n'}; done; fi
  else _verdict_value=99; fi
  printf -v "$_verdict_target" '%s' "$_verdict_value"
}

prerun_tampers() {  # <dir>
  local dir="$1" f n grp jobs
  for f in "$dir"/*.txt; do
    n=${f##*/}; case "$n" in *_jobs.txt|jobs.txt) continue;; esac
    case "$n" in fire_*) grp=fire;; gun_*) grp=gun;; recoil_*) grp=recoil;; bind_*) grp=bind;; role_*) grp=role;; exit_*) grp=exit;; *) grp=missing;; esac
    jobs="$dir/${grp}_jobs.txt"; [ -f "$jobs" ] || jobs="$dir/jobs.txt"
    printf '%s\0%s\0' "$jobs" "$f"
  done | PAR="$PAR" EXE="$TMPD/deploy.exe" MODE="${MODE:---decisions}" xargs -0 -P "${DEPLOY_PAR:-8}" -n 2 sh -c 'out="$PAR/$(basename "$1")"; "$EXE" "$MODE" "$0" "$1" > "$out" 2>&1; echo $? > "$out.rc"'
}
prerun_tampers "$WTMP/missing_dec"
# The same one-job lists must accept the intact controls before their mutations are judged.
for control in missing exit; do
  _t="$WTMP/missing_dec/${control}_intact.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/dec_control_$control.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" controlrc
  if [ "$controlrc" != "0" ] || ! grep -qE "^PASS " "$TMPD/dec_control_$control.txt"; then
    cat "$TMPD/dec_control_$control.txt" | head -5
    echo "FAIL — deploy drill rejected the intact $control control (rc=$controlrc)"; exit 1
  fi
done
for mode in log matrix transform box object part range done bone boneof anchor hull pinv curve key value log2 act index; do
  case "$mode" in
    log) reason="log line";;
    matrix|transform|box) reason="no complete $mode row";;
    object) reason="objects:";;
    part) reason="parts:";;
    range) reason="0 RANGE rows";;
    done) reason="no DONE row";;
    bone) reason="bones:";;
    boneof) reason="bone of each part:";;
    anchor) reason="0 ANCHOR rows";;
    hull) reason="0 HULL rows";;
    pinv) reason="0 PINV rows";;
    curve) reason="curves here";;
    key) reason="keys in Blender";;
    value) reason="baked keys";;
    log2) reason="bake log line";;
    act) reason="no single ACT and M2 row";;
    index) reason="a component its channel does not have";;
  esac
  _t="$WTMP/missing_dec/$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/missing_dec_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
  if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/missing_dec_$mode.txt" | grep -qF "$reason"; then
    cat "$TMPD/missing_dec_$mode.txt" | head -5
    echo "FAIL — deploy drill accepted a dump with a missing $mode row (rc=$badrc)"; exit 1
  fi
done
for mode in exit_zero exit_short exit_duplicate; do
  _t="$WTMP/missing_dec/$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/missing_dec_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
  if [ "$badrc" != "1" ] || ! grep -qE "^FAIL .*InvalidDataException: the dump has an invalid EXIT row" "$TMPD/missing_dec_$mode.txt"; then
    cat "$TMPD/missing_dec_$mode.txt" | head -5
    echo "FAIL — deploy drill accepted an invalid abort record ($mode, rc=$badrc)"; exit 1
  fi
done
python "$ROOT/tools/deploy-drill/missing_imported_pose.py" "$WTMP/imported_pose" "$WTMP/decisions.txt" "$WTMP/jobs.txt" || { echo "FAIL — could not construct the imported-pose regressions"; exit 1; }
prerun_tampers "$WTMP/imported_pose"
_t="$WTMP/imported_pose/intact.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/imported_pose_control.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" controlrc
if [ "$controlrc" != "0" ] || ! grep -qE "^PASS " "$TMPD/imported_pose_control.txt"; then
  head -5 "$TMPD/imported_pose_control.txt"
  echo "FAIL — deploy drill rejected the intact imported-pose control (rc=$controlrc)"; exit 1
fi
for kind in PB2 PB3; do
  for mode in missing all_missing duplicate unknown_armature unknown_bone all_unknown short long; do
    case "$mode" in
      missing|all_missing) reason="no $kind row for bone";;
      duplicate) reason="duplicate $kind bone";;
      unknown_armature|unknown_bone|all_unknown) reason="unknown $kind bone";;
      short|long) reason="$kind row has";;
    esac
    _t="$WTMP/imported_pose/${kind}_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/imported_pose_${kind}_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
    if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/imported_pose_${kind}_$mode.txt" | grep -qF "$reason"; then
      head -5 "$TMPD/imported_pose_${kind}_$mode.txt"
      echo "FAIL — deploy drill accepted invalid $kind evidence ($mode, rc=$badrc)"; exit 1
    fi
  done
done
echo "PASS — deploy drill accepts intact imported poses and rejects missing, duplicate, unknown, truncated or oversized PB2 and PB3 rows"
echo "PASS — deploy drill rejects a decisions dump without a log line, a matrix, a transform, a box, an object, a part, the range, the end row, a bone, a part's bone, the anchors, the parent inverse, a baked curve, a key, the bake's log line or the action row - and one with a baked value changed by one bit or a curve under a component its channel does not have"
echo "PASS — deploy drill accepts intact single-job controls and rejects a successful, truncated or duplicated abort record"
# ... and the fire-window snapshot (5a): against an intact control, a snapshot row, a pose row of the new armature and an
# object row after it - each missing, doubled in place of its neighbour, under an unknown name, cut short, or one bit off
_t="$WTMP/missing_dec/fire_intact.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/fire_control.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" controlrc
if [ "$controlrc" != "0" ] || ! grep -qE "^PASS " "$TMPD/fire_control.txt"; then
  head -5 "$TMPD/fire_control.txt"
  echo "FAIL — deploy drill rejected the intact fire-window control (rc=$controlrc)"; exit 1
fi
for kind in SNAP APB O4; do
  case "$kind" in SNAP) what="snapshot row";; APB) what="armature pose row";; O4) what="object row after the fire window";; esac
  for mode in missing duplicate unknown short value; do
    case "$mode" in
      missing) reason="has no $what";;
      duplicate) reason="twice";;
      unknown) reason="an unknown $what";;
      short) reason="fields, expected";;
      value) case "$kind" in SNAP) reason="snapshot rows differ";; APB) reason="hold other values after the fire window";; O4) reason="matrices after the fire window differ";; esac;;
    esac
    _t="$WTMP/missing_dec/fire_${kind}_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/fire_${kind}_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
    if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/fire_${kind}_$mode.txt" | grep -qF "$reason"; then
      head -5 "$TMPD/fire_${kind}_$mode.txt"
      echo "FAIL — deploy drill accepted invalid fire-window evidence ($kind $mode, rc=$badrc)"; exit 1
    fi
  done
done
_t="$WTMP/missing_dec/fire_LOG3_missing.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/fire_log3.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/fire_log3.txt" | grep -qF "the fire window's log"; then head -5 "$TMPD/fire_log3.txt"; echo "FAIL — deploy drill accepted a dump without the fire window's log line (rc=$badrc)"; exit 1; fi
echo "PASS — deploy drill accepts an intact fire-window snapshot and rejects missing, doubled, unknown, truncated or changed snapshot, pose and object rows, and a missing log line"
# ... and the barrel retarget and the leg scale (5b, 5c): against an intact control, one of the new Bezier curves, a pose
# row and an object row after them - each missing, doubled in place of its neighbour, renamed, or one bit off
_t="$WTMP/missing_dec/gun_intact.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/gun_control.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" controlrc
if [ "$controlrc" != "0" ] || ! grep -qE "^PASS " "$TMPD/gun_control.txt"; then
  head -5 "$TMPD/gun_control.txt"
  echo "FAIL — deploy drill rejected the intact retarget control (rc=$controlrc)"; exit 1
fi
for kind in FC4 APB4 O5; do
  for mode in missing duplicate unknown value; do
    case "$kind:$mode" in
      FC4:missing) reason="has no curve after the retarget";;
      FC4:unknown) reason="of an unknown bone";;
      FC4:value) reason="curves after the retarget differ";;
      APB4:missing) reason="has no armature pose row after the retarget";;
      APB4:unknown) reason="an unknown armature pose row after the retarget";;
      APB4:value) reason="hold other values after the retarget";;
      O5:missing) reason="has no object row after the retarget";;
      O5:unknown) reason="an unknown object row after the retarget";;
      O5:value) reason="matrices after the retarget differ";;
      *:duplicate) reason="twice";;
    esac
    _t="$WTMP/missing_dec/gun_${kind}_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/gun_${kind}_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
    if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/gun_${kind}_$mode.txt" | grep -qF "$reason"; then
      head -5 "$TMPD/gun_${kind}_$mode.txt"
      echo "FAIL — deploy drill accepted invalid retarget evidence ($kind $mode, rc=$badrc)"; exit 1
    fi
  done
done
_t="$WTMP/missing_dec/gun_LOG4_missing.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/gun_log4.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/gun_log4.txt" | grep -qF "the retarget's log"; then head -5 "$TMPD/gun_log4.txt"; echo "FAIL — deploy drill accepted a dump without the retarget's log line (rc=$badrc)"; exit 1; fi
echo "PASS — deploy drill accepts an intact barrel retarget and rejects missing, doubled, unknown or changed curve, pose and object rows, and a missing log line"
# ... and the frame sweep after it: a row missing, doubled, renamed, cut short, one bit off, and no sweep at all
for mode in missing duplicate unknown short value none frame tail; do
  case "$mode" in
    missing) reason="has no sweep row at frame";;
    duplicate) reason="twice";;
    unknown) reason="of an unknown bone";;
    short) reason="fields, expected 13";;
    value) reason="of the frame sweep hold other values";;
    none) reason="has no frame sweep";;
    frame|tail) reason="is not the sweep the dump script makes";;
  esac
  _t="$WTMP/missing_dec/gun_SW_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/gun_SW_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
  if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/gun_SW_$mode.txt" | grep -qF "$reason"; then
    head -5 "$TMPD/gun_SW_$mode.txt"
    echo "FAIL — deploy drill accepted an invalid frame sweep ($mode, rc=$badrc)"; exit 1
  fi
done
echo "PASS — deploy drill rejects a frame sweep with a missing, doubled, unknown, truncated or changed row, one with a frame taken out or its tail cut off, and a retarget without one"
# ... and the recoil tail (5d): against an intact control, a measurement row, a rebuilt bone, one of the arm's curves, a
# pose row, a pose matrix and an object row after it - each missing, doubled, renamed, cut short or one bit off; the
# log line missing; the script's exit or death claimed where the port went on
_t="$WTMP/missing_dec/recoil_intact.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/recoil_control.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" controlrc
if [ "$controlrc" != "0" ] || ! grep -qE "^PASS " "$TMPD/recoil_control.txt"; then
  head -5 "$TMPD/recoil_control.txt"
  echo "FAIL — deploy drill rejected the intact recoil control (rc=$controlrc)"; exit 1
fi
for kind in R5 RBONE5 FC5 APB5 PM5 O6; do
  for mode in missing duplicate unknown short value; do
    case "$kind" in
      R5) reason="the recoil step's measurements";;
      RBONE5) reason="bone";;
      FC5) reason="curve";;
      APB5) reason="pose row|pose bones of the new armature hold other values";;
      PM5|O6) reason="object row|matrices .*after the recoil";;
    esac
    _t="$WTMP/missing_dec/recoil_${kind}_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/recoil_${kind}_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
    if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/recoil_${kind}_$mode.txt" | grep -qE "$reason"; then
      head -5 "$TMPD/recoil_${kind}_$mode.txt"
      echo "FAIL — deploy drill accepted invalid recoil evidence ($kind $mode, rc=$badrc)"; exit 1
    fi
  done
done
for mode in LOG5_missing EXIT5_claimed DIES5_claimed; do
  case "$mode" in
    LOG5_missing) reason="the recoil step's log";;
    EXIT5_claimed) reason="exits in the recoil step";;
    DIES5_claimed) reason="died in the recoil step";;
  esac
  _t="$WTMP/missing_dec/recoil_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/recoil_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
  if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/recoil_$mode.txt" | grep -qE "$reason"; then
    head -5 "$TMPD/recoil_$mode.txt"; echo "FAIL — deploy drill accepted a recoil dump with $mode (rc=$badrc)"; exit 1
  fi
done
echo "PASS — deploy drill accepts an intact recoil tail and rejects missing, doubled, unknown, truncated or changed measurement, bone, curve, pose, pose-matrix and object rows, a missing log line, and a claimed exit or death of the script"
# ... and the bind (6): against an intact control, a bind row, a vertex-group row, a modifier row, a vertex hash, a sampled
# vertex, a custom-normal row, a datablock row and an object row after it - each missing, doubled, renamed, cut short or one
# bit off; the log line missing; the script's death claimed where the port went on
_t="$WTMP/missing_dec/bind_intact.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/bind_control.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" controlrc
if [ "$controlrc" != "0" ] || ! grep -qE "^PASS " "$TMPD/bind_control.txt"; then
  head -5 "$TMPD/bind_control.txt"
  echo "FAIL — deploy drill rejected the intact bind control (rc=$controlrc)"; exit 1
fi
for kind in BIND VG6 MOD6 V6 VX6 N6 DATA6 O7; do
  for mode in missing duplicate unknown short value; do
    case "$kind" in
      BIND) reason="bound meshes|bind row";;
      VG6) reason="vertex groups after the bind";;
      MOD6) reason="modifiers after the bind";;
      V6) reason="vertices after the bind";;
      VX6) reason="sampled vertices after the bind";;
      N6) reason="custom normals after the bind";;
      DATA6) reason="mesh datablocks after the bind";;
      O7) reason="object row|matrices .*after the bind";;
    esac
    _t="$WTMP/missing_dec/bind_${kind}_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/bind_${kind}_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
    if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/bind_${kind}_$mode.txt" | grep -qE "$reason"; then
      head -5 "$TMPD/bind_${kind}_$mode.txt"
      echo "FAIL — deploy drill accepted invalid bind evidence ($kind $mode, rc=$badrc)"; exit 1
    fi
  done
done
for mode in LOG6_missing DIES6_claimed; do
  case "$mode" in
    LOG6_missing) reason="the bind's log";;
    DIES6_claimed) reason="died in the bind";;
  esac
  _t="$WTMP/missing_dec/bind_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/bind_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
  if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/bind_$mode.txt" | grep -qE "$reason"; then
    head -5 "$TMPD/bind_$mode.txt"; echo "FAIL — deploy drill accepted a bind dump with $mode (rc=$badrc)"; exit 1
  fi
done
echo "PASS — deploy drill accepts an intact bind and rejects missing, doubled, unknown, truncated or changed bind, vertex-group, modifier, vertex-hash, sampled-vertex, custom-normal, datablock and object rows, a missing log line, and a claimed death of the script"
# ... and the purge and the role clips (7, 7b, 7c): against an intact control, an object row, an action, a transform row and
# an object matrix after the purge, a role action, a role curve and a pose row after the role clips - each missing, doubled,
# renamed, cut short or one bit off; the log lines missing; the active action wrong; a death or a skip claimed
_t="$WTMP/missing_dec/role_intact.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/role_control.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" controlrc
if [ "$controlrc" != "0" ] || ! grep -qE "^PASS " "$TMPD/role_control.txt"; then
  head -5 "$TMPD/role_control.txt"
  echo "FAIL — deploy drill rejected the intact role-clip control (rc=$controlrc)"; exit 1
fi
for kind in OBJ7 ACT7 E7 O8 ACT7C FC7C APB7; do
  for mode in missing duplicate unknown short value; do
    case "$kind" in
      OBJ7) reason="objects after the purge";;
      ACT7) reason="actions after the purge";;
      E7) reason="transforms after the purge|transform row after the purge";;
      O8) reason="object row|matrices .*after the purge";;
      ACT7C) reason="actions after the role clips";;
      FC7C) reason="role curve|deploy action.s curves after the role clips";;
      APB7) reason="pose row after the role clips|pose bones hold other values after the role clips";;
    esac
    _t="$WTMP/missing_dec/role_${kind}_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/role_${kind}_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
    if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/role_${kind}_$mode.txt" | grep -qE "$reason"; then
      head -5 "$TMPD/role_${kind}_$mode.txt"
      echo "FAIL — deploy drill accepted invalid role-clip evidence ($kind $mode, rc=$badrc)"; exit 1
    fi
  done
done
for mode in LOG7_missing LOG7C_missing ACTIVE7_wrong DIES7_claimed DIES7C_claimed SKIP7C_claimed; do
  case "$mode" in
    LOG7_missing) reason="the purge.s log";;
    LOG7C_missing) reason="the role clips. log";;
    ACTIVE7_wrong) reason="the active action after the role clips";;
    DIES7_claimed) reason="died removing the empties";;
    DIES7C_claimed) reason="died in the role clips";;
    SKIP7C_claimed) reason="skipped the role clips";;
  esac
  _t="$WTMP/missing_dec/role_$mode.txt"; _t=${_t##*/}; cp "$PAR/$_t" "$TMPD/role_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/$_t.rc" badrc
  if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/role_$mode.txt" | grep -qE "$reason"; then
    head -5 "$TMPD/role_$mode.txt"; echo "FAIL — deploy drill accepted a role-clip dump with $mode (rc=$badrc)"; exit 1
  fi
done
echo "PASS — deploy drill accepts intact purge and role-clip rows and rejects missing, doubled, unknown, truncated or changed object, action, transform, matrix, role-action, role-curve and pose rows, missing log lines, a wrong active action, and a claimed death or skip"

# ---- PART 8a, THE EXPORT (2026-10-11): the GLB the script writes against BlenderDeployExport - the export step's log
#      lines, the scenes, every node (order, name, children, mesh, skin, transform bits), the skin's joints and inverse
#      bind matrices, every mesh's primitives (material, mode, the bytes of the indices and of each attribute hashed),
#      the animations' names. NOT compared yet: the materials' contents, textures, images, the animation channels and the
#      file's bytes (parts 8b, 8c).
erc=0; for pid in "${EPIDS[@]}"; do wait "$pid" || erc=$?; done
t_e1=$t_e0
for ((k = 0; k < EXPORT_JOBS; k++)); do
  shard_end=$(cat "$TMPD/export/end_$k.txt" 2>/dev/null)
  if ! [[ "$shard_end" =~ ^[0-9]+$ ]] || [ "$shard_end" -lt "$t_e0" ]; then
    echo "FAIL — deploy drill: no valid completion time for export shard $k"; exit 1
  fi
  [ "$shard_end" -le "$t_e1" ] || t_e1=$shard_end
done
oracle_check
mkdir -p "$TMPD/export/glb"
for ((k = 0; k < EXPORT_JOBS; k++)); do if [ -d "$TMPD/export/glb_$k" ]; then cp -r "$TMPD/export/glb_$k"/. "$TMPD/export/glb"/; fi; done
: > "$TMPD/export.txt"
for ((k = 0; k < EXPORT_JOBS; k++)); do tr -d '\r' < "$TMPD/export/raw_$k.txt" | grep -E "^(JOB|LOG8|DIES8|EXIT8|GLB|SCENE|NODE|SKIN|IBM|MESH|PRIM|MAT|IMG|TEX|SAMP|ANIM|CHAN|DONE|FAIL)	" >> "$TMPD/export.txt"; done
n_edone=$(grep -c "^DONE" "$TMPD/export.txt")
if [ "$erc" -ne 0 ] || [ "$n_edone" -ne "$n_exp" ]; then
  cat "$TMPD"/export/raw_*.txt "$TMPD"/export/err_*.txt | grep -E "^FAIL|Traceback|Error" | head -8
  echo "FAIL — deploy drill: Blender exported $n_edone of $n_exp jobs (exit $erc)"; exit 1
fi
# Enter Unity's bundled 64-bit Mono via MonoHost (the standalone mono.exe is 32-bit and lacks the native float
# functions the deploy needs). Run the Factory's COMPLETE conversion: decisions, armature, bake, bind, role clips,
# export and file write. This is Mono without an editor; the registry's own jobs remain the Bake Tests row's claim.
# A named fallback, script exit or zero comparisons fails this check; the output must equal the actual Blender export above.
grep -E '^mono_translation\|' "$TMPD/jobs_fx.txt" > "$TMPD/mono_jobs.txt"
[ "$(wc -l < "$TMPD/mono_jobs.txt")" -eq 1 ] || { echo "FAIL — missing or duplicate Mono conversion fixture"; exit 1; }
"$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WTMP/deploy.exe" --in-process "$WTMP/mono_jobs.txt" "$WTMP/export/glb" "$WTMP/mono_output" > "$TMPD/mono_raw.txt" 2>&1; mrc=$?
LC_ALL=C sed 's/\xEF\xBB\xBF//g' "$TMPD/mono_raw.txt" | tr -d '\r' > "$TMPD/mono.txt"
cat "$TMPD/mono.txt"
if [ "$mrc" -ne 0 ] || ! awk '/^TOTAL in-process jobs 1 written 1 bytes [0-9]+ failed 0$/ && $8 > 0 {ok=1} END {exit !ok}' "$TMPD/mono.txt"; then
  echo "FAIL — complete deploy conversion under Unity's bundled Mono did not match Blender (rc=$mrc)"; exit 1
fi
# Damaged evidence must fail under the SAME runtime: no jobs, missing Blender file, changed Blender bytes, and
# an unreadable source (a named fallback is not a successful conversion). The intact control above must write first.
python "$ROOT/tools/deploy-drill/inprocess_regressions.py" "$WTMP/mono_bad" "$WTMP/mono_jobs.txt" "$WTMP/export/glb" || { echo "FAIL — could not prepare Mono conversion regressions"; exit 1; }
for mode in empty missing changed fallback; do
  "$WTMP/mono-host.exe" "$UNITY/MonoBleedingEdge" "$WTMP/deploy.exe" --in-process "$WTMP/mono_bad/$mode/jobs.txt" "$WTMP/mono_bad/$mode/oracle" "$WTMP/mono_bad/$mode/output" > "$TMPD/mono_$mode.txt" 2>&1; badrc=$?
  case "$mode" in
    empty) reason='no conversion jobs';; missing) reason="Blender's written GLB is missing";;
    changed) reason='written GLB bytes differ';; fallback) reason='conversion did not run to completion';;
  esac
  if [ "$badrc" -ne 1 ] || ! grep -Fq "$reason" "$TMPD/mono_$mode.txt"; then
    cat "$TMPD/mono_$mode.txt"; echo "FAIL — Mono conversion accepted damaged evidence ($mode, rc=$badrc)"; exit 1
  fi
done
echo "PASS — complete deploy conversion under Unity's bundled Mono (64-bit, without an editor): written GLB equal to Blender's; missing jobs, missing/changed oracle and fallback rejected"
t_e2=$(date +%s)
"$TMPD/deploy.exe" --export --glbdir "$WTMP/export/glb" "$WTMP/jobs_export.txt" "$WTMP/export.txt" > "$TMPD/exp_raw.txt" 2>&1; rc8=$?
t_e3=$(date +%s)
tr -d '\r' < "$TMPD/exp_raw.txt" > "$TMPD/exp.txt"
grep -E "^FAIL|^LEFT|^BAKELEFT|^ROLELEFT|^EXPORTLEFT|^COVER" "$TMPD/exp.txt"
TOTAL8=$(grep -E "^TOTAL" "$TMPD/exp.txt" | tail -1); echo "$TOTAL8"
[ -n "$TOTAL8" ] || { tail -5 "$TMPD/exp.txt"; echo "FAIL — deploy drill: the export comparison gave no total (rc=$rc8)"; exit 1; }
[ "$rc8" -eq 0 ] || { echo "FAIL — deploy drill: the exported file's structure here differs from deploy_convert.py's"; exit 1; }
UNCOVERED=$(grep -E "^COVER 0 " "$TMPD/exp.txt" | cut -d' ' -f3- | paste -sd';' -)
[ -z "$UNCOVERED" ] || { echo "FAIL — deploy drill: no compared export exercised: $UNCOVERED (add a fixture to tools/deploy-drill/deploy_fixtures.py)"; exit 1; }
# negative guards on the REAL export dump: against an intact one-job control, a row of each kind missing, doubled, changed
# or cut short; the log lines missing; the written line and the end row missing; a death or an exit of the script claimed
python "$ROOT/tools/deploy-drill/missing_export.py" "$WTMP/missing_exp" "$WTMP/export.txt" "$WTMP/jobs_export.txt" || { echo "FAIL — could not construct the missing-export regressions"; exit 1; }
MODE=--export prerun_tampers "$WTMP/missing_exp"
cp "$PAR/exp_intact.txt" "$TMPD/exp_control.txt" 2>/dev/null; read_tamper_status "$PAR/exp_intact.txt.rc" controlrc
if [ "$controlrc" != "0" ] || ! grep -qE "^PASS " "$TMPD/exp_control.txt"; then
  head -5 "$TMPD/exp_control.txt"
  echo "FAIL — deploy drill rejected the intact export control (rc=$controlrc)"; exit 1
fi
for kind in GLB SCENE NODE SKIN IBM MESH PRIM ANIM CHAN MAT TEX SAMP IMG; do
  for mode in missing duplicate value short; do
    case "$kind:$mode" in
      GLB:missing) reason="no single valid GLB";;
      GLB:duplicate) reason="no single valid GLB";;
      GLB:short) reason="no single valid GLB";;
      GLB:value) reason="the GLB \(bytes";;
      CHAN:short) reason="channel row has";;
      CHAN:*) reason="the channels \(animation";;
      MAT:short) reason="material row has";;
      MAT:*) reason="the materials \(index";;
      TEX:short) reason="texture row has";;
      TEX:*) reason="the textures \(index";;
      SAMP:short) reason="sampler row has";;
      SAMP:*) reason="the samplers \(index";;
      IMG:short) reason="image row has";;
      IMG:*) reason="the images \(index";;
      SCENE:missing) reason="no SCENE row|the scenes \(name";;
      SCENE:short) reason="SCENE row has";;
      SCENE:*) reason="the scenes \(name";;
      NODE:short) reason="node row .* is cut short|the nodes \(index";;   # a row with a transform keeps enough fields to be compared, and differs
      NODE:*) reason="the nodes \(index";;
      SKIN:short) reason="skin row has";;
      SKIN:*) reason="the skins \(index";;
      IBM:short) reason="inverse bind matrix row has";;
      IBM:*) reason="the inverse bind matrices";;
      MESH:short) reason="mesh row has";;
      MESH:*) reason="the meshes \(index";;
      PRIM:short) reason="primitive row is cut short|the primitives \(mesh";;
      PRIM:*) reason="the primitives \(mesh";;
      ANIM:short) reason="animation row has";;
      ANIM:*) reason="the animations \(name";;
    esac
    cp "$PAR/exp_${kind}_$mode.txt" "$TMPD/exp_${kind}_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/exp_${kind}_$mode.txt.rc" badrc
    if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/exp_${kind}_$mode.txt" | grep -qE "$reason"; then
      head -5 "$TMPD/exp_${kind}_$mode.txt"
      echo "FAIL — deploy drill accepted invalid export evidence ($kind $mode, rc=$badrc)"; exit 1
    fi
  done
done
for mode in LOG8_missing WROTE_missing DONE_missing DIES8_claimed EXIT8_claimed; do
  case "$mode" in
    LOG8_missing) reason="the export.s log";;
    WROTE_missing) reason="no 'DEPLOY wrote:' line";;
    DONE_missing) reason="no DONE row";;
    DIES8_claimed) reason="died in the export step|exported file rows after an exit or death";;
    EXIT8_claimed) reason="the script stops before the export, the port goes on";;
  esac
  cp "$PAR/exp_$mode.txt" "$TMPD/exp_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/exp_$mode.txt.rc" badrc
  if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/exp_$mode.txt" | grep -qE "$reason"; then
    head -5 "$TMPD/exp_$mode.txt"; echo "FAIL — deploy drill accepted an export dump with $mode (rc=$badrc)"; exit 1
  fi
done
for mode in DONE_wrong DONE_short DONE_extra DONE_duplicate DONE_trailing FAIL_claimed JOB_extra JOB_duplicate UNKNOWN_claimed GLB_missing GLB_duplicate GLB_invalid GLB_short ANIM_index; do
  case "$mode" in
    DONE_*) reason="exactly one matching DONE row";;
    FAIL_claimed) reason="Blender could not run it";;
    JOB_extra) reason="invalid JOB row";;
    JOB_duplicate) reason="repeats a job";;
    UNKNOWN_claimed) reason="unknown row kind";;
    GLB_*) reason="single valid GLB written-file row";;
    ANIM_index) reason="the animations \(name";;
  esac
  cp "$PAR/exp_$mode.txt" "$TMPD/exp_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/exp_$mode.txt.rc" badrc
  if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/exp_$mode.txt" | grep -qE "$reason"; then
    head -5 "$TMPD/exp_$mode.txt"; echo "FAIL — deploy drill accepted invalid export envelope ($mode, rc=$badrc)"; exit 1
  fi
done
# ---- PART 8a-ii, THE MATERIALS: every file of the sample through the round trip, its materials (the JSON, structurally),
#      textures (image, sampler), samplers and images (name, type, bytes) against BlenderMaterialExport
mrc=0; for pid in "${MPIDS[@]}"; do wait "$pid" || mrc=$?; done
t_m1=$t_m0
for ((k = 0; k < JOBS; k++)); do
  shard_end=$(cat "$TMPD/mat/end_$k.txt" 2>/dev/null)
  if ! [[ "$shard_end" =~ ^[0-9]+$ ]] || [ "$shard_end" -lt "$t_m0" ]; then echo "FAIL — deploy drill: no valid completion time for material shard $k"; exit 1; fi
  [ "$shard_end" -le "$t_m1" ] || t_m1=$shard_end
done
oracle_check
: > "$TMPD/materials.txt"
for ((k = 0; k < JOBS; k++)); do tr -d '\r' < "$TMPD/mat/raw_$k.txt" | grep -E "^(FILE|DIES|MAT|IMG|PIX|TEX|SAMP|MATS|DONE|FAIL)	" >> "$TMPD/materials.txt"; done
n_mdone=$(grep -c "^DONE" "$TMPD/materials.txt")
if [ "$mrc" -ne 0 ] || [ "$n_mdone" -ne "${#MSAMPLE[@]}" ]; then
  cat "$TMPD"/mat/raw_*.txt "$TMPD"/mat/err_*.txt | grep -E "^FAIL|Traceback|Error" | head -8
  echo "FAIL — deploy drill: Blender round-tripped $n_mdone of ${#MSAMPLE[@]} files' materials (exit $mrc)"; exit 1
fi
t_m2=$(date +%s)
"$TMPD/deploy.exe" --materials --expected "$WTMP/material_sources.txt" "$WTMP/materials.txt" > "$TMPD/mat_raw.txt" 2>&1; rcm=$?
t_m3=$(date +%s)
tr -d '\r' < "$TMPD/mat_raw.txt" > "$TMPD/mat.txt"
grep -E "^FAIL|^LEFT|^NOTE|^COVER" "$TMPD/mat.txt"
TOTALM=$(grep -E "^TOTAL" "$TMPD/mat.txt" | tail -1); echo "$TOTALM"
[ -n "$TOTALM" ] || { tail -5 "$TMPD/mat.txt"; echo "FAIL — deploy drill: the material comparison gave no total (rc=$rcm)"; exit 1; }
[ "$rcm" -eq 0 ] || { echo "FAIL — deploy drill: the materials here differ from the ones Blender writes"; exit 1; }
# a file left by name must be one KNOWN to be Blender's (a JPEG whose alpha is read, a material written twice for its UV
# sets): a port regression that turns a compared file into a fallback must not pass as "left" (the mime plant did, 2026-10-11)
KNOWN_MATERIAL_LEFT="spanish_battleship_espana_split_fused.glb export_jpeg_alpha.glb export_material_uv.glb export_uri_mime.gltf"
while IFS= read -r l; do
  f=${l#LEFT }; f=${f%%: *}; bn=$(basename "$f")   # the path ends at the first ": " (a drive letter's colon has no space after it)
  case " $KNOWN_MATERIAL_LEFT " in *" $bn "*) ;; *) echo "FAIL — deploy drill: '$bn' is left to Blender by the material port, which no known reason covers: $l"; exit 1;; esac
done < <(grep -E "^LEFT " "$TMPD/mat.txt")
UNCOVERED=$(grep -E "^COVER 0 " "$TMPD/mat.txt" | cut -d' ' -f3- | paste -sd';' -)
[ -z "$UNCOVERED" ] || { echo "FAIL — deploy drill: no compared file exercised: $UNCOVERED (add a fixture to tools/glb-reader-drill/fixtures.py --prep or --materials)"; exit 1; }
python "$ROOT/tools/deploy-drill/missing_materials.py" "$WTMP/missing_mat" "$WTMP/materials.txt" || { echo "FAIL — could not construct the missing-material regressions"; exit 1; }
: > "$TMPD/missing_mat/jobs.txt"   # the replay passes a jobs file first; the material drill reads only dumps
MODE=--materials prerun_tampers "$WTMP/missing_mat"
cp "$PAR/mat_intact.txt" "$TMPD/mat_control.txt" 2>/dev/null; read_tamper_status "$PAR/mat_intact.txt.rc" controlrc
if [ "$controlrc" != "0" ] || ! grep -qE "^PASS " "$TMPD/mat_control.txt"; then
  head -5 "$TMPD/mat_control.txt"
  echo "FAIL — deploy drill rejected the intact material control (rc=$controlrc)"; exit 1
fi
for kind in MAT TEX SAMP IMG; do
  for mode in missing duplicate value short; do
    case "$kind:$mode" in
      MAT:short) reason="material row|the materials \(index";;
      MAT:*) reason="the materials \(index";;
      TEX:short) reason="texture row|the textures \(index";;
      TEX:*) reason="the textures \(index";;
      SAMP:short) reason="sampler row|the samplers \(index";;
      SAMP:*) reason="the samplers \(index";;
      IMG:short) reason="image row|the images \(index";;
      IMG:*) reason="the images \(index";;
    esac
    cp "$PAR/mat_${kind}_$mode.txt" "$TMPD/mat_${kind}_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/mat_${kind}_$mode.txt.rc" badrc
    if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/mat_${kind}_$mode.txt" | grep -qE "$reason"; then
      head -5 "$TMPD/mat_${kind}_$mode.txt"
      echo "FAIL — deploy drill accepted invalid material evidence ($kind $mode, rc=$badrc)"; exit 1
    fi
  done
done
for mode in DONE_missing DIES_claimed DONE_wrong DONE_short DONE_extra DONE_duplicate DONE_trailing FAIL_claimed FILE_duplicate FILE_extra UNKNOWN MATS_missing DIES_rows DIES_duplicate; do
  case "$mode" in
    DONE_missing) reason="no DONE row";;
    DONE_*) reason="exactly one matching DONE row";;
    DIES_claimed) reason="could not import or export";;
    FAIL_claimed) reason="Blender could not run it";;
    FILE_duplicate) reason="repeats a file";;
    FILE_extra) reason="invalid FILE row";;
    UNKNOWN) reason="unknown row kind";;
    MATS_missing) reason="single MATS completion row";;
    DIES_rows) reason="exported material rows after a death";;
    DIES_duplicate) reason="invalid DIES row";;
  esac
  cp "$PAR/mat_$mode.txt" "$TMPD/mat_$mode.txt" 2>/dev/null; read_tamper_status "$PAR/mat_$mode.txt.rc" badrc
  if [ "$badrc" != "1" ] || ! grep -E "^FAIL " "$TMPD/mat_$mode.txt" | grep -qE "$reason"; then
    head -5 "$TMPD/mat_$mode.txt"; echo "FAIL — deploy drill accepted invalid material envelope ($mode, rc=$badrc)"; exit 1
  fi
done
nm_files=$(echo "$TOTALM" | awk '{print $3}'); nm_mats=$(echo "$TOTALM" | awk '{print $11}'); nm_tex=$(echo "$TOTALM" | awk '{print $13}'); nm_img=$(echo "$TOTALM" | awk '{print $17}')
echo "PASS — deploy drill, the materials (8a-ii): $nm_files files' materials through Blender's round trip - every material's JSON, every texture, sampler and image (name, type, bytes) - equal to what Blender writes ($nm_mats materials, $nm_tex textures, $nm_img images; Blender took $((t_m1 - t_m0)) s in $JOBS processes beside the other dumps, the comparison $((t_m3 - t_m2)) s); rejects a dump with a material, texture, sampler or image row missing, doubled, changed or cut short, and a missing end row"
n8_jobs=$(echo "$TOTAL8" | awk '{print $3}'); n8_nodes=$(echo "$TOTAL8" | awk '{print $15}'); n8_prims=$(echo "$TOTAL8" | awk '{print $23}'); n8_verts=$(echo "$TOTAL8" | awk '{print $25}'); n8_mats=$(echo "$TOTAL8" | awk '{print $29}'); n8_imgs=$(echo "$TOTAL8" | awk '{print $31}'); n8_chans=$(echo "$TOTAL8" | awk '{print $33}'); n8_glbs=$(echo "$TOTAL8" | awk '{print $35}'); n8_glbbytes=$(echo "$TOTAL8" | awk '{print $37}')
echo "PASS — deploy drill, the export (8a): $n8_jobs jobs' exported files - every node, skin, inverse bind matrix, mesh and primitive (its vertices, normals, UVs, colours, joints, weights and indices as bytes) the animations' names, every material, texture, sampler and image (8a-ii), and every animation channel's sampled keys (8b), and the file's bytes (8c: $n8_glbs files of $n8_glbbytes bytes, the JSON and the buffer) - equal to Blender's ($n8_nodes nodes, $n8_prims primitives, $n8_verts vertices, $n8_mats materials, $n8_imgs images, $n8_chans channels; Blender took $((t_e1 - t_e0)) s in $EXPORT_JOBS processes beside the decisions, the comparison $((t_e3 - t_e2)) s); rejects a dump with a file, scene, node, skin, inverse bind matrix, mesh, primitive, animation or channel row missing, doubled, changed or cut short, a missing log or written line, a missing end row, and a claimed death or exit of the script"

# ---- the handles of automatic keys: Blender's own calculation (FCurve.update(), keyframe_points.insert(), and
#      handles_recalc() on keys stored raw) on generated curves against BlenderFCurve.RecalcHandles, both handles of
#      every key to the bit. Every branch the generator can reach must be reached; a dump cut short, with a curve
#      replaced by its neighbour, one bit off, or of another smoothing fails.
HND_CURVES="${HND_CURVES:-6000}"
oracle_blender handles "$TMPD/handles_raw.txt" --key "$ROOT/tools/deploy-drill/blender_handles_dump.py" 1 "$HND_CURVES" -- --background --python "$(cygpath -m "$ROOT/tools/deploy-drill/blender_handles_dump.py")" -- 1 "$HND_CURVES"
oracle_check
: > "$TMPD/handles_err.txt"
tr -d '\r' < "$TMPD/handles_raw.txt" | grep -E "^(H|END)	" > "$TMPD/handles.txt"
"$TMPD/deploy.exe" --handles "$WTMP/handles.txt" > "$TMPD/handles_out.txt" 2>&1; hrc=$?
if [ "$hrc" -ne 0 ] || ! grep -q "^PASS " "$TMPD/handles_out.txt"; then
  tail -3 "$TMPD/handles_raw.txt"; grep -E "^(DIFF|FAIL|TOTAL)" "$TMPD/handles_out.txt" | head -8
  echo "FAIL — the handles of automatic keys differ from Blender's (rc=$hrc)"; exit 1
fi
# every curve is judged on its own, so a dump that holds fewer is still consistent: the count asked for is the floor
hnd_n=$(grep "^TOTAL" "$TMPD/handles_out.txt" | awk '{print $3}')
if [ "${hnd_n:-0}" -ne "$HND_CURVES" ]; then echo "FAIL — the handles dump holds $hnd_n curves, $HND_CURVES were asked for"; exit 1; fi
for branch in "a key that is an extreme of its neighbours (flat)" "the left handle stopped at the previous key's height" "the right handle stopped at the next key's height" \
    "an end held flat (CONSTANT extrapolation)" "two keys on one frame" "a run of keys smoothed" "a free first key (LINEAR extrapolation)" "a free last key (LINEAR extrapolation)" \
    "the system has no finite solution (the handles stay)" "an overshooting handle locked on the second look (at zero)" "an overshooting handle locked at its limit" \
    "a locked handle released" "two unknowns" "a locked handle released a second time" "a locked handle kept after two releases"; do
  hits=$(grep -F "	handles: $branch" "$TMPD/handles_out.txt" | grep "^BRANCH" | head -1 | cut -f2)
  if [ -z "$hits" ] || [ "$hits" -le 0 ]; then echo "FAIL — the generated curves never reach the handle branch '$branch'"; exit 1; fi
done
python - "$TMPD/handles.txt" "$TMPD" <<'PYEOF'
import pathlib, sys
lines = pathlib.Path(sys.argv[1]).read_text(encoding="ascii").splitlines()
out = pathlib.Path(sys.argv[2])
def write(name, changed): (out / ("handles_" + name + ".txt")).write_text("\n".join(changed) + "\n", encoding="ascii")
write("cut", lines[:-1])
write("short", lines[:len(lines) // 2] + lines[-1:])
write("replaced", lines[:1] + lines[:1] + lines[2:])
i = max(k for k, l in enumerate(lines) if l.startswith("H\t") and len(l.split("\t")) > 6)
changed = list(lines); changed[i] = lines[i][:-1] + ("0" if lines[i][-1] != "0" else "1"); write("bit", changed)
t = lines[0].split("\t"); t[3] = "NONE"; write("smoothing", ["\t".join(t)] + lines[1:])
t = lines[0].split("\t"); write("key", ["\t".join(t[:-1])] + lines[1:])
write("junk", lines[:3] + ["GARBAGE\tx"] + lines[3:])
write("after_end", lines + [lines[0]])
PYEOF
for mode in cut short replaced bit smoothing key junk after_end; do
  case "$mode" in
    cut) reason="no end row";; short) reason="cut short";; replaced) reason="ordinal";; bit) reason="have other handles";;
    smoothing) reason="smoothing is NONE";; key) reason="cut short";; junk) reason="does not know";; after_end) reason="follows the dump's end row";;
  esac
  "$TMPD/deploy.exe" --handles "$WTMP/handles_$mode.txt" > "$TMPD/handles_${mode}_out.txt" 2>&1; badrc=$?
  if [ "$badrc" -ne 1 ] || ! grep "^FAIL " "$TMPD/handles_${mode}_out.txt" | grep -qF "$reason"; then
    head -3 "$TMPD/handles_${mode}_out.txt"; echo "FAIL — the handles drill accepted malformed evidence ($mode, rc=$badrc)"; exit 1
  fi
done
echo "$(grep "^PASS " "$TMPD/handles_out.txt") - every key AUTO_CLAMPED, the default smoothing; keys stored and updated, inserted in and out of order, stored raw with doubled frames; a dump cut short, with a curve replaced or a key gone, one bit off, of another smoothing, or with an unknown row fails (never reached, ported from the source only: a fixed end handle scaled to fit)"

# ---- ... and the real thing: pose_bone.keyframe_insert on an armature, key after key the way the script's step 5d
#      keys its RecoilArm (holds, a turn whose first key lands on a hold, the turns back slower, a key again on a
#      frame that has one). Every curve is written after EVERY insert: each state of the handles must be the one
#      calculation from the keys alone. The dump writes no end row when a key is not BEZIER / AUTO_CLAMPED or a
#      replaced value is not old + (new - old).
KEY_TRIALS="${KEY_TRIALS:-40}"
oracle_blender keyins "$TMPD/keyins_raw.txt" --key "$ROOT/tools/deploy-drill/blender_keyframe_insert_dump.py" 1 "$KEY_TRIALS" -- --background --python "$(cygpath -m "$ROOT/tools/deploy-drill/blender_keyframe_insert_dump.py")" -- 1 "$KEY_TRIALS"
oracle_check
: > "$TMPD/keyins_err.txt"
tr -d '\r' < "$TMPD/keyins_raw.txt" | grep -E "^(H|END)	" > "$TMPD/keyins.txt"
"$TMPD/deploy.exe" --handles "$WTMP/keyins.txt" > "$TMPD/keyins_out.txt" 2>&1; krc=$?
key_n=$(grep "^TOTAL" "$TMPD/keyins_out.txt" | awk '{print $3}')
if [ "$krc" -ne 0 ] || ! grep -q "^PASS " "$TMPD/keyins_out.txt" || [ "${key_n:-0}" -lt $((KEY_TRIALS * 100)) ]; then
  tail -3 "$TMPD/keyins_raw.txt"; grep -E "^(DIFF|FAIL|TOTAL)" "$TMPD/keyins_out.txt" | head -8
  echo "FAIL — the handles keyframe_insert leaves on a pose bone differ from the port's (rc=$krc, ${key_n:-0} curves)"; exit 1
fi
echo "$(grep "^PASS " "$TMPD/keyins_out.txt") - pose_bone.keyframe_insert on an armature, $KEY_TRIALS recoil key sequences, every curve after every insert"

# ---- the Bezier evaluation on its own: Blender's FCurve.evaluate() on generated curves (free handles, cut-back
#      handles, flat ones, exactly quadratic and linear time curves, many keys) against BlenderFCurve.Evaluate, to the
#      bit. Every branch of the solver the generator can reach must be reached, and a dump cut short or one bit off fails.
BEZ_CURVES="${BEZ_CURVES:-6000}"
oracle_blender bezier "$TMPD/bezier_raw.txt" --key "$ROOT/tools/deploy-drill/blender_bezier_dump.py" 1 "$BEZ_CURVES" -- --background --python "$(cygpath -m "$ROOT/tools/deploy-drill/blender_bezier_dump.py")" -- 1 "$BEZ_CURVES"
oracle_check
: > "$TMPD/bezier_err.txt"
tr -d '\r' < "$TMPD/bezier_raw.txt" | grep -E "^(CURVE|TIMES|E|END)	" > "$TMPD/bezier.txt"
"$TMPD/deploy.exe" --bezier "$WTMP/bezier.txt" > "$TMPD/bezier_out.txt" 2>&1; brc=$?
if [ "$brc" -ne 0 ] || ! grep -q "^PASS " "$TMPD/bezier_out.txt"; then
  tail -3 "$TMPD/bezier_raw.txt"; grep -E "^(DIFF|FAIL|TOTAL)" "$TMPD/bezier_out.txt" | head -8
  echo "FAIL — the Bezier evaluation differs from Blender's FCurve.evaluate() (rc=$brc)"; exit 1
fi
for branch in "at or before the first key" "at or past the last key" "on a middle key (within 0.0001 frame)" "all at one height" "no root in range (0)" \
    "the first key's handle cut back" "the second key's handle cut back" "cubic, one real root" "cubic, zero discriminant: the first root" "cubic, zero discriminant: the second root" \
    "cubic, three real roots: the first" "cubic, three real roots: the second" "cubic, three real roots: the third" "quadratic: the first root" "quadratic: the second root" "linear"; do
  hits=$(grep -F "	$branch" "$TMPD/bezier_out.txt" | grep "^BRANCH" | head -1 | cut -f2)
  if [ -z "$hits" ] || [ "$hits" -le 0 ]; then echo "FAIL — the generated Bezier curves never reach the branch '$branch'"; exit 1; fi
done
sed '$d' "$TMPD/bezier.txt" > "$TMPD/bezier_cut.txt"
"$TMPD/deploy.exe" --bezier "$WTMP/bezier_cut.txt" > "$TMPD/bezier_cut_out.txt" 2>&1; badrc=$?
if [ "$badrc" -ne 1 ] || ! grep -q "cut short" "$TMPD/bezier_cut_out.txt"; then echo "FAIL — the Bezier drill accepted a dump without its end row (rc=$badrc)"; exit 1; fi
python - "$TMPD/bezier.txt" "$TMPD/bezier_bit.txt" <<'PYEOF'
import sys
lines = open(sys.argv[1], encoding="ascii").read().split("\n")
i = max(k for k, l in enumerate(lines) if l.startswith("E\t"))
lines[i] = lines[i][:-1] + ("0" if lines[i][-1] != "0" else "1")
open(sys.argv[2], "w", encoding="ascii", newline="\n").write("\n".join(lines))
PYEOF
"$TMPD/deploy.exe" --bezier "$WTMP/bezier_bit.txt" > "$TMPD/bezier_bit_out.txt" 2>&1; badrc=$?
if [ "$badrc" -ne 1 ] || ! grep -q "1 of .* values differ" "$TMPD/bezier_bit_out.txt"; then echo "FAIL — the Bezier drill accepted a value one bit off (rc=$badrc)"; exit 1; fi
# ... and one with most of its values gone (the end row counts them), or a row of another kind
awk -F'\t' '$1 != "E" || ++n % 50 == 0' "$TMPD/bezier.txt" > "$TMPD/bezier_few.txt"
"$TMPD/deploy.exe" --bezier "$WTMP/bezier_few.txt" > "$TMPD/bezier_few_out.txt" 2>&1; badrc=$?
if [ "$badrc" -ne 1 ] || ! grep -q "cut short" "$TMPD/bezier_few_out.txt"; then echo "FAIL — the Bezier drill accepted a dump with most of its values gone (rc=$badrc)"; exit 1; fi
{ head -3 "$TMPD/bezier.txt"; printf 'GARBAGE\tx\n'; tail -n +4 "$TMPD/bezier.txt"; } > "$TMPD/bezier_junk.txt"
"$TMPD/deploy.exe" --bezier "$WTMP/bezier_junk.txt" > "$TMPD/bezier_junk_out.txt" 2>&1; badrc=$?
if [ "$badrc" -eq 0 ] || ! grep -q "does not know" "$TMPD/bezier_junk_out.txt"; then echo "FAIL — the Bezier drill accepted a row of an unknown kind (rc=$badrc)"; exit 1; fi
# Counts alone cannot detect a lost evaluation replaced by a repeated constant value, or a curve replaced by
# another with the same number of evaluations. The request list and curve ordinal must catch both.
python - "$TMPD/bezier.txt" "$TMPD" <<'PYEOF'
import pathlib, sys
lines = pathlib.Path(sys.argv[1]).read_text(encoding="ascii").splitlines()
out = pathlib.Path(sys.argv[2])
def write(name, changed): (out / ("bezier_" + name + ".txt")).write_text("\n".join(changed) + "\n", encoding="ascii")
rows = []
for i, line in enumerate(lines):
    if line.startswith("CURVE\t"): rows = []
    elif line.startswith("E\t"):
        fields = line.split("\t")
        prior = next((j for j in rows if lines[j].split("\t")[2] == fields[2] and lines[j].split("\t")[1] != fields[1]), None)
        if prior is not None:
            changed = list(lines); changed[i] = lines[prior]; write("replaced_sample", changed); break
        rows.append(i)
else: raise RuntimeError("no two distinct evaluation times with an equal value for the negative control")
starts = [i for i, line in enumerate(lines) if line.startswith("CURVE\t")]
assert starts[1] - starts[0] == starts[2] - starts[1]
write("replaced_curve", lines[:starts[1]] + lines[starts[0]:starts[1]] + lines[starts[2]:])
write("missing_times", [line for i, line in enumerate(lines) if i != starts[0] + 1])
write("after_end", lines + [lines[0]])
write("double_end", lines + [lines[-1]])
PYEOF
for mode in replaced_sample replaced_curve missing_times after_end double_end; do
  "$TMPD/deploy.exe" --bezier "$WTMP/bezier_$mode.txt" > "$TMPD/bezier_${mode}_out.txt" 2>&1; badrc=$?
  if [ "$badrc" -ne 1 ] || ! grep -q "^FAIL " "$TMPD/bezier_${mode}_out.txt"; then
    echo "FAIL — the Bezier drill accepted malformed evidence ($mode, rc=$badrc)"; exit 1
  fi
done
echo "$(grep "^PASS " "$TMPD/bezier_out.txt") - keys stored raw: backward handles, keys out of order, doubled frames; missing or replaced requests/curves, cut dumps, changed values, unknown rows and rows after the end fail (never reached, ported from the source only: a quadratic's zero discriminant, the 1e-8 key test, the segment miss, no equation left)"
n_j=$(echo "$TOTAL2" | awk '{print $3}'); n_l=$(echo "$TOTAL2" | awk '{print $7}'); n_o=$(echo "$TOTAL2" | awk '{print $9}'); n_ln=$(echo "$TOTAL2" | awk '{print $13}'); n_bones=$(echo "$TOTAL2" | awk '{print $15}'); n_keys=$(echo "$TOTAL2" | awk '{print $19}'); n_after=$(echo "$TOTAL2" | awk '{print $21}'); n_bl=$(grep -c "^BAKELEFT " "$TMPD/dec.txt")
NOTE_MISSING=""; [ -z "$MISSING" ] || NOTE_MISSING="; recorded jobs whose source file is GONE, not judged:$MISSING"
RESULT="PASS — deploy drill, the decisions: $n_j jobs ($n_rec recorded conversions, $n_fx fixture jobs) decided as deploy_convert.py decides them - $n_ln log lines to the letter, the parts, the cull and the merges, the armature it builds ($n_bones bones at rest, StaticRoot's anchor, the root-motion anchor) $n_o objects with their matrices, transforms and bound boxes to the bit, and the BAKE - $n_keys keys of the action it holds at its step 5a, each to the bit, with $n_after object matrices of the scene it leaves ($n_bl jobs are Blender's from the bake on, as marked: the scene before it is held); $n_l jobs left to Blender as marked (Blender took $((t4 - t3)) s)$NOTE_MISSING"
[ "$n_rec" -gt 0 ] || { echo "SKIP — ${RESULT#PASS — } | recorded deploy conversions were NOT drilled: no usable deploy_converted.args.txt source at $PROJECT (set HAF_UNITY_PROJECT)"; exit 3; }
echo "$RESULT"
