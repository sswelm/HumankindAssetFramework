#!/usr/bin/env bash
# vehiclerig_drill.sh - vehicle_rig.py held stage by stage, as Blender runs it, on the Vehicle Lab's saved recipes (step (a)
# of replacing it with C#, docs/Review-Backlog.md item (5); 2026-10-14). The script is the oracle: Blender runs ITS OWN
# SOURCE on every recipe's exact arguments (tools/vehiclerig-drill/VehicleRigJobs.cs, from the same builder the Lab uses),
# cut into five stages at four of its own top-level lines (tools/vehiclerig-drill/blender_vehiclerig_dump.py), the scene
# dumped after each (tools/riganim-drill/scene_rows.py: every object's matrices, every mesh's positions and weights hashed,
# every bone's rest and pose, every action's fcurves hashed) and the exported GLB read back (tools/deploy-drill/glb_rows.py).
# The C# side (VehicleRigDrill.cs) holds the EVIDENCE: every recipe's dump complete and consistent, every stage announced
# once, every row shaped and cross-referenced, a run to its end with its GLB rows, a stop named with the script's own
# exit; the census (COVER rows) says which branches the recipes take - a branch at zero is a fixture to write before its
# port. Damaged copies of the real dump (missing_vehiclerig.py) must each be refused.
#
# Needs Blender and the ENCReload project's recipes (HAF_UNITY_PROJECT, default C:/Repo/ENCReload): SKIP (exit 3) without
# them. EVERY saved recipe runs by default (2026-12-26, review 9: the 40 MB default left 14 of 68 recipes, the Galliot
# among them, out of every default parity run while the C# route baked them). VEHICLERIG_MAX_MB=<n> asks for a size cap
# (a quick local run; the recipes it leaves are named, and the stamp's population line records the cap); FULL=1 takes
# them all whatever the cap says, as it always did. The line `POPULATION vehicle_rig ...` before the closing PASS line is the
# gate's: tools/check.sh carries it into the parity stamp.
# VEHICLERIG_JOBS (default 4) Blender processes run the shards; VEHICLERIG_KEYS=1 adds every key as a K row.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
UNITY="${UNITY:-/c/Program Files/Unity 2021.3.1f1/Editor/Data}"
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"
API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
PROJECT="${HAF_UNITY_PROJECT:-C:/Repo/ENCReload}"
. "$ROOT/tools/blender_oracle.sh"; oracle_init vehiclerig "vehicle_rig drill"   # replay (the gate: no Blender), record (the refresh) or live
[ -f "$CSC" ] || { echo "FAIL — Unity compiler not found: $CSC (set UNITY)"; exit 2; }
command -v dotnet >/dev/null 2>&1 || { echo "FAIL — dotnet not on PATH"; exit 2; }
SCRIPT="$ROOT/editor/Tools~/vehicle_rig.py"
[ -f "$SCRIPT" ] || { echo "FAIL — vehicle_rig drill: $SCRIPT is missing"; exit 1; }
RECIPES="$PROJECT/Assets/FactorySource/VehicleLab/Recipes"
[ -d "$RECIPES" ] || { echo "SKIP — vehicle_rig drill: no saved recipes at $RECIPES (set HAF_UNITY_PROJECT); vehicle_rig was NOT drilled"; exit 3; }
NEWTONSOFT="$ROOT/References/Newtonsoft.Json.dll"
[ -f "$NEWTONSOFT" ] || NEWTONSOFT="$PROJECT/Assets/Plugins/Json.Net 11.0.1/Newtonsoft.Json.dll"
[ -f "$NEWTONSOFT" ] || { echo "FAIL — vehicle_rig drill: Newtonsoft.Json.dll not found (References/ or the project's Plugins)"; exit 2; }
# a SHORT temp root: a recipe's names files sit under <work>/<key>/<key>_<role>.txt, and Windows stops at 260 characters
TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-vehiclerig.XXXXXXXXXX")"; trap 'rm -rf "$TMPD"' EXIT
cp "$NEWTONSOFT" "$TMPD/Newtonsoft.Json.dll"
cp "$ROOT/editor/Plugins/x86_64/hafkernels.dll" "$TMPD/hafkernels.dll"   # the native kernels beside the exe (HafNativeKernels.cs); absent, the managed twins run
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
E="$WROOT/editor"
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -optimize+ -out:"$WTMP/VehicleRigJobs.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" -r:"$WAPI/Facades/netstandard.dll" -r:"$WAPI/System.Numerics.dll" -r:"$WTMP/Newtonsoft.Json.dll" \
  "$WROOT/tools/vehiclerig-drill/VehicleRigJobs.cs" "$E/VehicleRigArgs.cs" "$E/EditorRules.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/VehicleRigJobs.exe" ]; then echo "$OUT" | grep -E "error" | head -20; echo "FAIL — the vehicle_rig jobs writer did not compile (csc rc=$rc)"; exit 1; fi
# the drill with the stage models (editor/BlenderVehicleRig.cs) and the editor files they are built from - the rig_anim drill's list
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -optimize+ -out:"$WTMP/vehiclerig.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" -r:"$WAPI/Facades/netstandard.dll" -r:"$WAPI/System.Numerics.dll" -r:"$WTMP/Newtonsoft.Json.dll" \
  "$WROOT/tools/vehiclerig-drill/VehicleRigDrill.cs" "$WROOT/tools/deploy-drill/GlbRowsCompare.cs" "$WROOT/tools/deploy-drill/MaterialDrill.cs" "$E/BlenderVehicleRig.cs" "$E/FbxDocument.cs" "$E/FbxScene.cs" "$E/FbxAnimation.cs" "$E/FbxTriangulate.cs" "$E/FbxImport.cs" "$E/FbxModel.cs" "$E/FbxMaterials.cs" "$E/PngCodec.cs" "$E/FbxArmature.cs" "$E/FbxActions.cs" "$E/HafModelLoader.cs" "$E/VehicleProbe.PolygonNormals.cs" "$E/BlenderVehicleRig.Stage2.cs" "$E/BlenderVehicleRig.Stage3.cs" "$E/BlenderVehicleRig.Stage4.cs" "$E/BlenderVehicleRig.Stage5.cs" "$E/BlenderVehicleRig.TwoSided.cs" "$E/BlenderVehicleRig.Tread.cs" "$E/BlenderVehicleRig.Fast.cs" "$E/BlenderVehicleRig.FbxDirect.cs" "$E/BlenderBvh.cs" "$E/BlenderSubdivide.cs" "$E/BlenderVehicleRigInProcess.cs" "$E/BlenderNumpy.cs" "$E/BlenderWeld.cs" "$E/BlenderDissolve.cs" "$E/BlenderPolyfill.cs" "$E/VehicleRigArgs.cs" "$E/EditorRules.cs" \
  "$E/BlenderRigAnim.cs" "$E/BlenderRigExport.cs" "$E/BlenderRigAnimInProcess.cs" "$E/BlenderDeploy.cs" "$E/BlenderDeployExport.cs" "$E/BlenderMaterialExport.cs" "$E/BlenderChannelExport.cs" "$E/BlenderGlbWriter.cs" "$E/PyFloatRepr.cs" "$E/BlenderFCurve.cs" \
  "$E/BlenderExport.cs" "$E/BlenderReduce.cs" "$E/BlenderDecimate.cs" "$E/TextureReduce.cs" "$E/BlenderExportTree.cs" \
  "$E/HafModel.cs" "$E/GlbReader.cs" "$E/HafTransforms.cs" "$E/BlenderNames.cs" "$E/BlenderPosedState.cs" "$E/BlenderTrig.cs" "$E/BlenderEigen.cs" "$E/BlenderMesh.cs" "$E/BMesh.cs" "$E/BlenderColor.cs" \
  "$E/VehicleProbe.cs" "$E/VehicleProbe.Visibility.cs" "$E/VehicleProbe.Islands.cs" "$E/VehicleProbe.InsideOut.cs" \
  "$E/VehicleProbe.BlenderWorld.cs" "$E/VehicleProbe.BlenderSkin.cs" "$E/VehicleProbe.CustomNormals.cs" "$E/HafNativeKernels.cs" "$E/HafNativeKernels.Png.cs" "$E/HafNativeKernels.Collapse.cs" "$E/HafNativeKernels.BMesh.cs" "$E/VehicleProbe.Merge.cs" "$E/VehicleProbe.BlenderArmature.cs" "$E/VehicleProbe.BlenderPose.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/vehiclerig.exe" ]; then echo "$OUT" | grep -E "error" | head -20; echo "FAIL — the vehicle_rig drill did not compile (csc rc=$rc)"; exit 1; fi

# THE POPULATION: every saved recipe, unless a cap is asked for (VEHICLERIG_MAX_MB=<megabytes>) and FULL=1 does not override it.
# CAP_SAID is the cap as the POPULATION line and the stamp say it: `all`, or `<n>MB`.
CAP=(); CAP_SAID=all
bad_cap() { echo "FAIL — vehicle_rig drill: VEHICLERIG_MAX_MB must be a number of megabytes above 0, digits with at most one point (got '${VEHICLERIG_MAX_MB:-}'); unset it to run every recipe"; exit 2; }
if [ "${FULL:-0}" != "1" ] && [ -n "${VEHICLERIG_MAX_MB:-}" ]; then
  [[ "$VEHICLERIG_MAX_MB" =~ ^[0-9]+(\.[0-9]+)?$ ]] || bad_cap   # the shape the stamp's population line holds it in: known before Blender starts
  CAP=(--max-mb "$VEHICLERIG_MAX_MB"); CAP_SAID="${VEHICLERIG_MAX_MB}MB"
fi
"$TMPD/VehicleRigJobs.exe" "$(cygpath -m "$RECIPES")" "$WTMP/work" "${CAP[@]}" > "$TMPD/jobs_raw.txt"; jrc=$?
tr -d '\r' < "$TMPD/jobs_raw.txt" > "$TMPD/jobs.txt"
[ "$jrc" -ne 2 ] || bad_cap   # the jobs writer's own refusal (a cap of 0): its usage line, never a SKIP
grep -E '^(INVALID|UNAVAILABLE)[[:space:]]' "$TMPD/jobs.txt" || true
if [ "$jrc" -eq 1 ]; then echo "FAIL — vehicle_rig drill: a saved recipe cannot be read (INVALID above)"; exit 1; fi
if [ "$jrc" -eq 3 ]; then echo "SKIP — vehicle_rig drill: a recipe's source model is not on this machine (UNAVAILABLE above); vehicle_rig was NOT drilled"; exit 3; fi
n_reg=$(grep -cE "^(JOB|FAST)	" "$TMPD/jobs.txt"); n_left=$(grep -c "^LEFT	" "$TMPD/jobs.txt")
[ "$n_reg" -gt 0 ] || { echo "SKIP — vehicle_rig drill: no recipe with a readable source under $RECIPES; vehicle_rig was NOT drilled"; exit 3; }
grep "^LEFT	" "$TMPD/jobs.txt" | sed 's/^LEFT\t/LEFT /; s/\t/: /'
# the fixtures: the branches no saved recipe takes (vehiclerig_fixtures.py), recipes the jobs writer turns into jobs like the saved ones
python "$ROOT/tools/vehiclerig-drill/vehiclerig_fixtures.py" "$WTMP/fixtures" > "$TMPD/fixtures_raw.txt" || { echo "FAIL — could not write the vehicle_rig fixtures"; exit 1; }
"$TMPD/VehicleRigJobs.exe" "$WTMP/fixtures/recipes" "$WTMP/fxwork" --all > "$TMPD/fxjobs_raw.txt"; fjrc=$?
tr -d '\r' < "$TMPD/fxjobs_raw.txt" >> "$TMPD/jobs.txt"
[ "$fjrc" -eq 0 ] || { grep -E '^(INVALID|UNAVAILABLE)' "$TMPD/fxjobs_raw.txt"; echo "FAIL — vehicle_rig drill: a fixture recipe did not become a job (rc=$fjrc)"; exit 1; }
# Rigid links are a Blender-only path, so the native stage comparison cannot exercise their
# motion or enforce the real bone wall. Run pitched belts through the complete production script.
"$TMPD/VehicleRigJobs.exe" "$WTMP/fixtures/recipes_rigid" "$WTMP/rigidwork" --all > "$TMPD/rigid_jobs.txt"; rjrc=$?
[ "$rjrc" -eq 0 ] || { cat "$TMPD/rigid_jobs.txt"; echo "FAIL — rigid tread fixture arguments"; exit 1; }
oracle_blender rigid_treads "$TMPD/rigid_raw.txt" --dir rigid_exports --key "$SCRIPT" "$ROOT/tools/vehiclerig-drill/blender_rigid_tread_check.py" "$WTMP/rigid_jobs.txt" -- --background --python "$(cygpath -m "$ROOT/tools/vehiclerig-drill/blender_rigid_tread_check.py")" -- "$(cygpath -m "$SCRIPT")" "$WTMP/rigid_jobs.txt" "$WTMP/rigid_exports"
rrc=$?; oracle_check
tr -d '\r' < "$TMPD/rigid_raw.txt" > "$TMPD/rigid.txt"
if [ "$rrc" -ne 0 ] || [ "$(grep -c '^RIGID PASS' "$TMPD/rigid.txt")" -ne 5 ] || grep -q '^RIGID FAIL' "$TMPD/rigid.txt"; then
  tail -50 "$TMPD/rigid.txt"; echo "FAIL — rigid tread motion / bone budget"; exit 1
fi
grep '^RIGID PASS' "$TMPD/rigid.txt"
# The Two-sided role and group boxes, including reduction, both facing switches, Default's artifact purge, a Gun
# group's hollow tube under recoil (the breech clearance still measures it) and a Secondaries part cut by its own tier:
# run each fixture through the complete production script and hold the result to the INPUT (which
# faces a correct pass doubles - the contract, which no comparison of two implementations states). Since 2026-11-16 the
# C# models the pass (BlenderVehicleRig.TwoSided.cs, BlenderBvh.cs), so the same jobs also join the stage comparison
# below: every stage's rows and the exported GLB's bytes against Blender's.
"$TMPD/VehicleRigJobs.exe" "$WTMP/fixtures/recipes_twosided" "$WTMP/twosidedwork" --all > "$TMPD/twosided_jobs.txt"; tjrc=$?
[ "$tjrc" -eq 0 ] || { cat "$TMPD/twosided_jobs.txt"; echo "FAIL — two-sided fixture arguments"; exit 1; }
oracle_blender two_sided "$TMPD/twosided_raw.txt" --dir twosided_exports --key "$SCRIPT" "$ROOT/tools/vehiclerig-drill/blender_two_sided_check.py" "$WTMP/twosided_jobs.txt" -- --background --python "$(cygpath -m "$ROOT/tools/vehiclerig-drill/blender_two_sided_check.py")" -- "$(cygpath -m "$SCRIPT")" "$WTMP/twosided_jobs.txt" "$WTMP/twosided_exports"
trc=$?; oracle_check
tr -d '\r' < "$TMPD/twosided_raw.txt" > "$TMPD/twosided.txt"
if [ "$trc" -ne 0 ] || [ "$(grep -c '^TWOSIDED PASS' "$TMPD/twosided.txt")" -ne 13 ] || grep -q '^TWOSIDED FAIL' "$TMPD/twosided.txt"; then
  tail -50 "$TMPD/twosided.txt"; echo "FAIL — the Two-sided role's export pass"; exit 1
fi
grep '^TWOSIDED PASS' "$TMPD/twosided.txt"
tr -d '\r' < "$TMPD/twosided_jobs.txt" > "$TMPD/twosided_jobs_lf.txt"; cat "$TMPD/twosided_jobs_lf.txt" >> "$TMPD/jobs.txt"
[ "$(grep -cE "^JOB	" "$TMPD/twosided_jobs_lf.txt")" -eq 13 ] || { echo "FAIL — the Two-sided fixtures gave other than 13 jobs for the stage comparison"; exit 1; }
# THE RIGID-LINKS FIXTURES JOIN THE STAGE COMPARISON (d6, 2026-11-16): the C# models them (BlenderVehicleRig.Tread.cs), so the
# five jobs the Blender-only check above ran are also held stage by stage and file by file. Two of them are the script's own
# errors and carry the stage it dies in in their key: no four bones left for a track's links (stage 3), and a finished rig past
# the bone wall because one track kept its carriers (stage 5).
tr -d '\r' < "$TMPD/rigid_jobs.txt" | grep -E "^JOB	" | sed -E 's/^JOB\tfx_links_full\t/JOB\tDIES:3:fx_links_full\t/; s/^JOB\tfx_links_fallback\t/JOB\tDIES:5:fx_links_fallback\t/' > "$TMPD/rigid_stage_jobs.txt"
[ "$(grep -cE "^JOB	" "$TMPD/rigid_stage_jobs.txt")" -eq 5 ] && [ "$(grep -cE "^JOB	DIES:[35]:fx_links_(full|fallback)	" "$TMPD/rigid_stage_jobs.txt")" -eq 2 ] || { echo "FAIL — the rigid-links fixtures gave other than 5 jobs (2 of them the script's errors) for the stage comparison"; exit 1; }
cat "$TMPD/rigid_stage_jobs.txt" >> "$TMPD/jobs.txt"
# argument fixtures: post-edited (vehiclerig_fixtures.py --exits) into text the Lab's builder never writes. EXIT:/DIES:
# keys name a required stop; unprefixed keys are valid argument variants and must complete like every positive fixture.
"$TMPD/VehicleRigJobs.exe" "$WTMP/fixtures/recipes_exit" "$WTMP/fxwork" --all > "$TMPD/fxexit_raw.txt"; ferc=$?
[ "$ferc" -eq 0 ] || { grep -E '^(INVALID|UNAVAILABLE)' "$TMPD/fxexit_raw.txt"; echo "FAIL — vehicle_rig drill: an exit fixture recipe did not become a job (rc=$ferc)"; exit 1; }
tr -d '\r' < "$TMPD/fxexit_raw.txt" > "$TMPD/fxexit_jobs_in.txt"
python "$ROOT/tools/vehiclerig-drill/vehiclerig_fixtures.py" --exits "$TMPD/fxexit_jobs_in.txt" > "$TMPD/fxexit_jobs.txt" || { echo "FAIL — could not derive the vehicle_rig exit fixtures"; exit 1; }
cat "$TMPD/fxexit_jobs.txt" >> "$TMPD/jobs.txt"
n_fx=$(( $(grep -cE "^(JOB|FAST)	" "$TMPD/fxjobs_raw.txt") + $(grep -cE "^(JOB|FAST)	" "$TMPD/fxexit_jobs.txt") + $(grep -cE "^JOB	" "$TMPD/twosided_jobs_lf.txt") + $(grep -cE "^JOB	" "$TMPD/rigid_stage_jobs.txt") )); n_jobs=$((n_reg + n_fx)); n_fast=$(grep -E "^FAST	" "$TMPD/jobs.txt" | grep -vcE "^FAST	(EXIT|DIES):")
[ "$n_fx" -gt 0 ] || { echo "FAIL — the vehicle_rig fixtures gave no job"; exit 1; }
[ "$(grep -cE "^JOB	(EXIT|DIES):" "$TMPD/fxexit_jobs.txt")" -ge 8 ] || { echo "FAIL — the vehicle_rig exit fixtures gave fewer than 8 EXIT:/DIES: jobs"; exit 1; }

# AN .FBX SOURCE: BLENDER IMPORTS THE FILE ITSELF, as the Lab's Blender route does (2026-12-09). Until then (step 6f, 2026-11-02)
# Blender's side ran on its own GLB export of the .fbx (oracle_fbx_glb) - the round trip the FBX reader models - and the C# was
# held to that: the Bake Tests' backend acceptance then found Bredley_Low's tread subdivided from 2,508 split vertices against
# the direct import's 1,320 welded ones (53,007 triangles exported against 35,039). The C# now builds the direct import's scene
# (BlenderVehicleRig.FbxDirect.cs), so both sides read the .fbx; a merge2= .fbx second model is left by name in C#.
# Blender: the shards, the largest sources first, round robin
JOBS="${VEHICLERIG_JOBS:-4}"; [ "$JOBS" -ge 1 ] 2>/dev/null || JOBS=1
[ "$JOBS" -le "$n_jobs" ] || JOBS="$n_jobs"
python - "$TMPD/jobs.txt" "$TMPD" "$JOBS" <<'PYEOF'
import os, sys
jobs = [l for l in open(sys.argv[1], encoding="utf-8").read().split("\n") if l.startswith("JOB\t") or l.startswith("FAST\t")]
jobs.sort(key=lambda l: -os.path.getsize(l.split("\t")[3]))
n = int(sys.argv[3])
for k in range(n):
    open(os.path.join(sys.argv[2], "shard_%d.txt" % k), "w", encoding="utf-8", newline="\n").write("\n".join(jobs[k::n]) + "\n")
PYEOF
t0=$(date +%s)
BPIDS=()
for ((k = 0; k < JOBS; k++)); do
  mkdir -p "$TMPD/work_$k"
  oracle_blender "dump_$k" "$TMPD/blender_raw_$k.txt" --dir "work_$k" --key "$ROOT/tools/vehiclerig-drill/blender_vehiclerig_dump.py" "$SCRIPT" "$WTMP/shard_$k.txt" "$WTMP/work_$k" -- --background --python "$(cygpath -m "$ROOT/tools/vehiclerig-drill/blender_vehiclerig_dump.py")" -- "$(cygpath -m "$SCRIPT")" "$WTMP/shard_$k.txt" "$WTMP/work_$k" &
  BPIDS+=($!)
done
brc=0; for pid in "${BPIDS[@]}"; do wait "$pid" || brc=$?; done
oracle_check
t1=$(date +%s)
n_b=0
for ((k = 0; k < JOBS; k++)); do
  tr -d '\r' < "$TMPD/blender_raw_$k.txt" | grep -E "^(JOB|WORK|STAGE|LOG|SCENE|OBJ|MESH|VG|BONE|PB|ACT|FC|K|EXIT|DIES|DONE|FAIL|X|XDIES|EVIDENCE)	" > "$TMPD/dump_$k.txt"
  n_b=$((n_b + $(grep -c "^DONE" "$TMPD/dump_$k.txt")))
done
if [ "$brc" -ne 0 ] || [ "$n_b" -ne "$n_jobs" ]; then
  cat "$TMPD"/blender_raw_*.txt | grep -E "^FAIL|Traceback|Error" | head -8
  echo "FAIL — vehicle_rig drill: Blender dumped $n_b of $n_jobs jobs (exit $brc)"; exit 1
fi
# THE TREAD FALLBACK IS THE SAME IN TWO BLENDER RUNS (2026-11-06, the d6 oracle): the carrier-blend fallback (modelled in C# since
# 2026-11-16; fx_r_tracks_fallback: live tracks, an 8-vertex belt with no link pitch) made its vertex groups from a SET, in Python's randomized
# string-hash order - the group indices, and every vertex's group order, changed from run to run (Blender ignores PYTHONHASHSEED).
# The fixture is dumped once more in a Blender run of its own and the two dumps held equal row for row, the WORK row, the seal
# and the work folder's name in the paths aside. A record made in another run replays here as every other dump does.
n_fb2=0
for key in fx_r_tracks_fallback fx_r_tracks_recoil; do
  [ "$(grep -cE "^JOB	$key	" "$TMPD/jobs.txt")" -eq 1 ] || { echo "FAIL — vehicle_rig drill: required tread fixture $key missing or duplicated"; exit 1; }
done
# Blender's own export measured directly, beside the stage comparison (written while the C# port left live tracks; kept as a
# second, independent reading). Measure the exported skin and joint independently;
# the old-centre/no-kick controls must export complete files and fail the movement assertion, never just crash.
grep -hE "^JOB	(fx_r_tracks_fallback|fx_r_tracks_recoil)	" "$TMPD"/shard_[0-9]*.txt > "$TMPD/shard_fb2.txt"
mkdir -p "$TMPD/work_fb2"
oracle_blender "dump_fb2" "$TMPD/blender_raw_fb2.txt" --dir "work_fb2" --key "$ROOT/tools/vehiclerig-drill/blender_tread_oracle.py" "$ROOT/tools/vehiclerig-drill/blender_vehiclerig_dump.py" "$SCRIPT" "$WTMP/shard_fb2.txt" "$WTMP/work_fb2" -- --background --python-exit-code 1 --python "$(cygpath -m "$ROOT/tools/vehiclerig-drill/blender_tread_oracle.py")" -- "$(cygpath -m "$SCRIPT")" "$WTMP/shard_fb2.txt" "$WTMP/work_fb2"
fb2rc=$?; oracle_check
tr -d '\r' < "$TMPD/blender_raw_fb2.txt" | grep -E "^(JOB|WORK|STAGE|LOG|SCENE|OBJ|MESH|VG|BONE|PB|ACT|FC|K|EXIT|DIES|DONE|FAIL|X|XDIES|EVIDENCE)	" > "$TMPD/dump_fb2.txt"
fb_block() { awk -F'\t' '$1 == "JOB" { on = ($2 == "fx_r_tracks_fallback") } on && $1 != "WORK" && $1 != "EVIDENCE"' "$1" | sed -E 's#/work_(fb2|[0-9]+)/#/work_X/#g'; }
cat "$TMPD"/dump_[0-9]*.txt > "$TMPD/dump_all.txt"; fb_block "$TMPD/dump_all.txt" > "$TMPD/fb_run1.txt"; fb_block "$TMPD/dump_fb2.txt" > "$TMPD/fb_run2.txt"
n_fb2=$(grep -c "^VG	" "$TMPD/fb_run2.txt")
if [ "$fb2rc" -ne 0 ] || ! grep -q "^DONE	fx_r_tracks_fallback" "$TMPD/dump_fb2.txt" || [ "$n_fb2" -lt 9 ]; then
  grep -E "^FAIL|Traceback|Error" "$TMPD/blender_raw_fb2.txt" | head -5
  echo "FAIL — vehicle_rig drill: the second Blender run of the tread fallback fixture did not complete (exit $fb2rc, $n_fb2 VG rows)"; exit 1
fi
if ! cmp -s "$TMPD/fb_run1.txt" "$TMPD/fb_run2.txt"; then
  diff "$TMPD/fb_run1.txt" "$TMPD/fb_run2.txt" | head -8 | cut -c1-200
  echo "FAIL — vehicle_rig drill: the tread fallback's dump differs between two Blender runs (the carrier-blend groups must be made in a fixed order: vehicle_rig.py sorted(_names))"; exit 1
fi
grep -E '^PASS — (exported tracked recoil|tracked recoil control rejected)' "$TMPD/blender_raw_fb2.txt"
DUMPS=(); for ((k = 0; k < JOBS; k++)); do DUMPS+=("$WTMP/dump_$k.txt"); done
KEY_MODE=(); [ "${VEHICLERIG_KEYS:-0}" != "1" ] || KEY_MODE=(--keys)
"$TMPD/vehiclerig.exe" "${KEY_MODE[@]}" "$WTMP/jobs.txt" "${DUMPS[@]}" > "$TMPD/cs_raw.txt" 2>&1; rc=$?
t2=$(date +%s)
tr -d '\r' < "$TMPD/cs_raw.txt" > "$TMPD/cs.txt"
grep -E "^FAIL|^COVER" "$TMPD/cs.txt"
TOTAL=$(grep -E "^TOTAL" "$TMPD/cs.txt" | tail -1); echo "$TOTAL"
[ -n "$TOTAL" ] || { tail -5 "$TMPD/cs.txt"; echo "FAIL — vehicle_rig drill: the C# side gave no total (rc=$rc)"; exit 1; }
[ "$rc" -eq 0 ] || { echo "FAIL — vehicle_rig drill: the stage dump is incomplete or inconsistent"; exit 1; }
n_full=$(echo "$TOTAL" | awk '{print $5}'); n_fastrun=$(echo "$TOTAL" | awk '{print $7}'); n_stop=$(echo "$TOTAL" | awk '{print $9}')
n_stages=$(echo "$TOTAL" | awk '{print $13}'); n_logs=$(echo "$TOTAL" | awk '{print $15}'); n_bones=$(echo "$TOTAL" | awk '{print $23}'); n_fc=$(echo "$TOTAL" | awk '{print $25}'); n_glb=$(echo "$TOTAL" | awk '{print $29}')
n_exit=$(grep -cE "^(JOB|FAST)	(EXIT|DIES):" "$TMPD/jobs.txt")
[ "$n_full" -eq $((n_jobs - n_fast - n_exit)) ] && [ "$n_fastrun" -eq "$n_fast" ] && [ "$n_stop" -eq "$n_exit" ] || { echo "FAIL — vehicle_rig drill: not every recipe completed (full $n_full of $((n_jobs - n_fast - n_exit)), fast $n_fastrun of $n_fast, stopped $n_stop of $n_exit)"; exit 1; }
# STEPS (b) and (c), STAGES 1 and 2: the C# model of the first two stages (editor/BlenderVehicleRig.cs, .Stage2.cs) against every
# job's rows of those stages, as strings - the dump's own float32 bits and hashes. Every dumped job must be equal row for row,
# or left by name (a source the C# does not read: .obj/.blend; an .fbx the vehicle import leaves: skinned, animated, the reader's
# own limit; the source-skeleton fast path); any other decline is a FAIL.
"$TMPD/vehiclerig.exe" --inprocess "${KEY_MODE[@]}" "$WTMP/jobs.txt" "${DUMPS[@]}" > "$TMPD/s1_raw.txt" 2>&1; s1rc=$?
t3=$(date +%s)
tr -d '\r' < "$TMPD/s1_raw.txt" > "$TMPD/s1.txt"
grep -E "^FAIL|^MODEL" "$TMPD/s1.txt"
S1=$(grep -E "^STAGES 5 jobs" "$TMPD/s1.txt" | tail -1); echo "$S1"
[ -n "$S1" ] || { tail -5 "$TMPD/s1.txt"; echo "FAIL — vehicle_rig drill: the stage models gave no total (rc=$s1rc)"; exit 1; }
[ "$s1rc" -eq 0 ] || { echo "FAIL — vehicle_rig drill: a stage model differs from Blender, or leaves a dumped job to it"; exit 1; }
n_s1=$(echo "$S1" | awk '{print $4}'); n_s1eq=$(echo "$S1" | awk '{print $6}'); n_s1left=$(echo "$S1" | awk '{print $8}'); n_s1rows=$(echo "$S1" | awk '{print $10}'); n_s3left=$(echo "$S1" | awk '{print $12}'); n_s4left=$(echo "$S1" | awk '{print $14}')
[ "$n_s1" -eq "$n_jobs" ] && [ $((n_s1eq + n_s1left)) -eq "$n_jobs" ] || { echo "FAIL — vehicle_rig drill: the stage models compared $n_s1 of $n_jobs jobs ($n_s1eq equal, $n_s1left left)"; exit 1; }
# Each accepted deferral has one comparator record. Check the names and totals before trusting the coverage report.
awk -F '\t' -v total="$n_s1left" -v stage3="$n_s3left" -v stage4="$n_s4left" '
  FNR == NR { if ($1 == "JOB" || $1 == "FAST") job[$2] = 1; next }
  $1 == "LEFTJOB" {
    if (NF != 4 || $2 !~ /^[1345]$/ || !($3 in job) || $3 in seen || $4 == "") {
      print "FAIL — invalid or duplicate deferral record: " $0
      bad = 1
      next
    }
    seen[$3] = 1
    count[$2]++
    matched++
    printf "LEFTJOB stage %s %s: %s\n", $2, $3, $4
  }
  END {
    if (matched + 0 != total || count[3] + 0 != stage3 || count[4] + 0 != stage4) {
      printf "FAIL — deferral records: %d of %d total (%d of %d stage 3, %d of %d stage 4)\n", matched, total, count[3], stage3, count[4], stage4
      bad = 1
    }
    if (bad) exit 1
  }
' "$TMPD/jobs.txt" "$TMPD/s1.txt" || exit 1
X5=$(grep -E "^EXPORTS jobs " "$TMPD/s1.txt" | tail -1); echo "$X5"
n_export=$(echo "$X5" | awk '{print $3}'); n_bytes=$(echo "$X5" | awk '{print $7}'); n_inprocess=$(echo "$X5" | awk '{print $9}')
[ -n "$n_export" ] && [ "$n_export" -gt 0 ] && [ "$n_export" = "$n_inprocess" ] || { echo "FAIL — not every supported export was written by the Generate wrapper ($X5)"; exit 1; }
grep -qE '^EXPORT fx_two_sided_artifact: equal - .* byte-identical GLB' "$TMPD/s1.txt" ||
  { echo "FAIL — the Default Two-sided artifact fixture did not match Blender through export"; exit 1; }
# A named leave or a dropped job must not turn these timing regressions into a green gate.
for key in fx_fbx_24fps fx_fbx_30fps fx_fbx_2997fps; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || {
    grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300
    echo "FAIL — the direct FBX frame-rate fixture $key did not match Blender through export"; exit 1
  }
done
# THE GUN BOX AND THE SECONDARIES FIXTURES ARE COMPARED, NOT LEFT (review of the Gun box, 2026-12-03): a later leave by
# name would pass the counts above while the two-sided tube on the Barrel bone (RigState.TwoOnBarrel) and the
# SECONDARIES tier were no longer held to Blender; the turret floor likewise (fx_turret_floor, its absence without the Turret box in fx_turret_floor_off, and the Cupola's in fx_two_sided_many)
for key in fx_two_sided_gun fx_two_sided_secondaries fx_c_secondaries fx_turret_floor fx_turret_floor_off fx_two_sided_many; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the fixture $key is not equal to Blender through the export"; exit 1; }
done
# every compared export is the COMPLETE file, byte for byte (review of #187: the row comparison passed a GLB whose bytes were never equal)
[ "$n_bytes" = "$n_export" ] || { echo "FAIL — vehicle_rig drill: $n_bytes of $n_export exported GLBs are byte-identical to Blender's ($X5)"; exit 1; }
# THE TREAD FIXTURES ARE COMPARED, NOT LEFT (d6, 2026-11-16): the tread rig is modelled (BlenderVehicleRig.Tread.cs) - the carrier
# skinning, the link bones, the rigid links -, so each of its fixtures must come out equal through the export - a leave here,
# however well named, is coverage lost - and the two rigid-links errors must be the script's own deaths.
for key in fx_r_tracks_fallback fx_r_tracks_recoil fx_r_tracks_roads fx_r_tracks_hybrid fx_links fx_links_dense fx_links_tight \
           fx_links_pace fx_links_roller fx_r_tracks_hybrid_roller fx_links_pace_rock fx_links_road_short fx_links_pace_asymmetric \
           fx_r_tracks_double fx_r_tracks_insideout fx_r_tracks_inverted fx_r_tracks_twosided fx_r_tracks_roads_double; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the tread fixture $key is not equal to Blender through the export (d6)"; exit 1; }
done
grep -qE "^STAGE3 DIES:3:fx_links_full: equal - dies: RuntimeError: rigid links need at least 4 bones per track" "$TMPD/s1.txt" || { echo "FAIL — vehicle_rig drill: the rigid-links budget error (fx_links_full) is not held as the script's death in stage 3"; exit 1; }
grep -qE "^STAGE5 DIES:5:fx_links_fallback: equal - dies: RuntimeError: rigid links exceed the 126-bone budget" "$TMPD/s1.txt" || { echo "FAIL — vehicle_rig drill: the rigid-links bone-wall error (fx_links_fallback) is not held as the script's death in stage 5"; exit 1; }
# A MOVING TREAD RUNS ALONG X (2026-12-26, the Sd.Kfz. 251/22: a half-track whose hull imports along Y, its path laid round the
# band's cross-section and the rig written). The script refuses such a track by name and the C# dies on the same line
# (fx_d_tracks_along_y: fx_r_tracks_fallback turned onto Y by the Orientation dial); both sides must have taken the branch (the
# C#'s MODEL note, Blender's COVER row). A part wider than long whose wheels are spread along X is NOT refused and comes out equal
# through the export (fx_r_tracks_wide), on the C#'s own note that it met that shape.
grep -qE "^STAGE3 DIES:3:fx_d_tracks_along_y: equal - dies: RuntimeError: Track 'Belt' runs along Y\. Moving treads need the hull along X" "$TMPD/s1.txt" || { grep -E "fx_d_tracks_along_y" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the tread along Y (fx_d_tracks_along_y) is not held as the script's death in stage 3"; exit 1; }
grep -qE "^MODEL [0-9]+ a moving tread along Y: the script's own refusal$" "$TMPD/s1.txt" || { echo "FAIL — vehicle_rig drill: the C# never refused a tread along Y in this run"; exit 1; }
grep -F "a moving tread along Y refused by name" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+[1-9]" || { echo "FAIL — vehicle_rig drill: no fixture's Blender run shows the refusal of a tread along Y"; exit 1; }
grep -qE "^EXPORT fx_r_tracks_wide: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) fx_r_tracks_wide" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the tread wider than long (fx_r_tracks_wide) is not equal to Blender through the export"; exit 1; }
grep -qE "^MODEL [0-9]+ a tread part wider than long whose wheels are spread along X \(not refused\)$" "$TMPD/s1.txt" || { echo "FAIL — vehicle_rig drill: the C# never met a tread part wider than long that its wheels clear (fx_r_tracks_wide)"; exit 1; }
# THE WHEEL CENTRE FIXTURES ARE COMPARED, NOT LEFT (2026-11-23, wheelcentre=area): the screw, its forced axles (X and Z), the zero-area
# wheel and the three treads whose wheel bones leave their anchors' box centres must each come out equal through the export, and the
# C# must have taken the branch itself (its MODEL note) - a leave by name here would be the new rule unheld.
for key in fx_r_wheel_centre fx_r_wheel_centre_box fx_r_wheel_centre_x fx_r_wheel_centre_z fx_r_wheel_centre_flat fx_r_tracks_centre fx_r_tracks_hybrid_centre fx_links_centre; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the wheel centre fixture $key is not equal to Blender through the export"; exit 1; }
done
grep -qE "^MODEL [0-9]+ a wheel bone at its surface centroid \(wheelcentre=area\)" "$TMPD/s1.txt" && grep -qE "^MODEL [0-9]+ a wheel without surface area under wheelcentre=area" "$TMPD/s1.txt" \
  || { echo "FAIL — vehicle_rig drill: the C# never took the wheel centre branch (or its zero-area warning) on the fixtures"; exit 1; }
# THE WHEEL GROUPING FIXTURES ARE COMPARED, NOT LEFT (2026-12-14, wheelgroup=part): two axles within each other's reach, with the tag
# (a wheel each), without it (one hub), on the AUTO axle, with axles of unequal length (the diameter across a forced axle), beside
# wheelcentre=area and a Secondary wheel, and on live tracks must each come out equal through the export, the C# must have taken
# the branch itself (its MODEL note) and Blender's side must have printed the script's line (its COVER row). Equal LOG rows already
# mean the C# printed that line as Blender did.
for key in fx_r_wheel_group fx_r_wheel_group_off fx_r_wheel_group_auto fx_r_wheel_group_len fx_r_wheel_group_centre fx_r_wheel_group_z fx_r_tracks_wheel_group fx_links_wheel_group; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the wheel grouping fixture $key is not equal to Blender through the export"; exit 1; }
done
grep -qE "^MODEL [0-9]+ every wheel part its own wheel \(wheelgroup=part\)" "$TMPD/s1.txt" \
  || { echo "FAIL — vehicle_rig drill: the C# never took the wheel grouping branch on the fixtures"; exit 1; }
grep -qE "^MODEL [0-9]+ a wheel's diameter across the forced axle, smaller than its largest extent \(wheelgroup=part\)" "$TMPD/s1.txt" \
  || { echo "FAIL — vehicle_rig drill: the C# never read a wheel's diameter across a forced axle on the fixtures"; exit 1; }
grep -F "every wheel part its own wheel (wheelgroup=part)" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+[1-9]" || { echo "FAIL — vehicle_rig drill: no fixture's Blender run shows the wheel grouping line (wheelgroup=part)"; exit 1; }
# THE ROLL-BACK IS COMPARED, NOT LEFT (2026-12-28, rollback=<permille>|<frames>): the whole carriage rolls back and forward again in
# the Recoil clip - beside the barrel's recoil and alone, longer and shorter than it, with a lead-in, beside the wave rock, off the
# axes, with a Deploy clip held through it, on wheels Spin turns either way or not at all, from a cradle alone, on a turret beside a
# rotor, with a raised tube, with wheels off the ground, with no tube, a zero-span one and two upright ones (the two warnings), at
# the dial's ends, and on a tracked vehicle (static tracks and the conveyor). Each must come out
# equal through the export; the C# must have taken each branch itself (its MODEL note) and Blender's side must have printed the
# script's line (its COVER row). Equal LOG rows already mean the C# printed that line as Blender did.
for key in fx_roll_gun fx_roll_short fx_roll_only fx_roll_only_forward fx_roll_spin_off fx_roll_cradle fx_roll_point fx_roll_mortar fx_roll_lean fx_roll_turret \
           fx_roll_broadside fx_roll_fast fx_roll_tracks_roads fx_roll_tracks_roads_rock \
           fx_roll_deploy fx_roll_no_gun fx_roll_vertical fx_roll_airborne fx_roll_long fx_roll_tracks_static fx_roll_tracks; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the roll-back fixture $key is not equal to Blender through the export"; exit 1; }
done
for note in "the roll-back's RootRoll and RootRollBody bones" "the roll-back arm below the wheels' middle" "the roll-back arm below the gun's trunnion" \
            "roll-back: no tube to roll back from" "roll-back: a tube with no length along the ground" "the roll-back keyed beside the barrel's recoil" \
            "the roll-back alone in the Recoil clip" "the roll-back lead-in hold" "the deployed pose held through the roll-back" "the roll-back's wheels turned" \
            "the roll-back of a tracked vehicle" "the roll-back with no wheel on the ground" "the roll-back's too-fast wheel warning"; do
  grep -E "^MODEL [0-9]+ " "$TMPD/s1.txt" | grep -qF " $note" || { echo "FAIL — vehicle_rig drill: the C# never took the roll-back branch '$note' on the fixtures"; exit 1; }
done
for cover in "the roll-back arm (rollback=)" "the roll-back clip, wheels turned" "the roll-back clip, no wheel on the ground" "the roll-back clip of a tracked vehicle" \
             "the roll-back with no tube to roll back from" "the roll-back of a tube with no length along the ground" "the roll-back's too-fast wheel warning"; do
  grep -F "$cover" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+[1-9]" || { echo "FAIL — vehicle_rig drill: no fixture's Blender run shows the roll-back line '$cover'"; exit 1; }
done
# THE CATERPILLAR DIAL IS COMPARED, NOT LEFT (2026-12-24, caterpillarreduce=<percent>): on rigid links the template link is cut before
# it is copied - a molded link, the same belt as a file with seams and its own normals (the weld merges), the same belt with UVs,
# vertex colours and two materials, two cells per link, the
# plain belt's merged links and a ribbon at the target's floor (no collapse) -, static tracks are a weld tier, and the conveyor
# and a belt without a link pitch (the carrier fallback) say the dial is not applied. Each must come out equal through the export; the C# must have taken each branch itself (its MODEL
# note) and Blender's side must have printed the script's line (its COVER row). Equal LOG rows already mean the C# printed that
# line as Blender did.
for key in fx_links_cat fx_links_cat_seams fx_links_cat_textured fx_links_cat_cells fx_links_cat_flat fx_links_cat_ribbon fx_r_tracks_hybrid_cat fx_links_cat_nopitch fx_c_caterpillar_static fx_c_caterpillar_artifact; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the caterpillar dial fixture $key is not equal to Blender through the export"; exit 1; }
done
awk -F '\t' '
  $1 == "JOB" { selected = ($2 == "fx_c_caterpillar_artifact") }
  selected && $1 == "LOG" && $2 == 2 && $3 ~ /^VEHICLE CATERPILLAR .Icosphere.Marked.: [0-9]+ -> [0-9]+ verts/ { reduced = 1 }
  END { if (!reduced) exit 1 }
' "$TMPD/dump_all.txt" || { echo "FAIL — vehicle_rig drill: the marked static Caterpillar never reached the reduction tier"; exit 1; }
grep -qE "^STAGE1 EXIT:1:fx_x_caterpillarreduce: equal" "$TMPD/s1.txt" || { grep -E "fx_x_caterpillarreduce" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the malformed caterpillarreduce tag (fx_x_caterpillarreduce) is not held as the script's exit"; exit 1; }
for note in "the caterpillar dial: a rigid link's template link reduced" "the caterpillar dial not applied to a conveyor tread" "the caterpillar dial not applied to a tread without a link pitch" "the CATERPILLAR tier"; do
  grep -qE "^MODEL [0-9]+ $note" "$TMPD/s1.txt" || { echo "FAIL — vehicle_rig drill: the C# never took this branch on the fixtures: $note"; exit 1; }
done
for cover in "the caterpillar dial: a rigid link's template link reduced" "the caterpillar dial: static tracks cut as a tier" "the caterpillar dial not applied to a conveyor tread" "the caterpillar dial not applied to a tread without a link pitch"; do
  grep -F "$cover" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+[1-9]" || { echo "FAIL — vehicle_rig drill: no fixture's Blender run shows this line: $cover"; exit 1; }
done
# LINKS PER TRACK IS COMPARED, NOT LEFT (2026-12-25, treadlinks=<n>): a count cuts each track into that many rigid links whatever
# the band measures - over a measured link, above the bone wall (merged), at two cells per link, under the Caterpillar dial, on a
# belt of two smooth layers (nothing to measure, a vertex mean that zigzags: the centre line from the middle of the band's
# thickness, the template from the middle of the ground run, levelled by its own vertices), on the same belt at more links than
# it has faces to centre in them, and on the 8-vertex belt. Each must come out equal through the export; the C# must have taken
# each branch itself (its MODEL note) and Blender's side must have printed the script's line (its COVER row). The conveyor never
# sends the tag: VehicleRigArgsTests holds that, and no fixture could fail on it.
for key in fx_links_count fx_links_count_wall fx_links_count_cells fx_links_count_cat fx_links_count_layers fx_links_count_sparse fx_links_count_nopitch; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the Links per track fixture $key is not equal to Blender through the export"; exit 1; }
done
for note in "rigid links cut by a link count, over a measured link" "rigid links cut by a link count on a band without a link pitch" "rigid links asked of a tread without a link pitch: the Links per track hint"; do
  grep -qE "^MODEL [0-9]+ $note" "$TMPD/s1.txt" || { echo "FAIL — vehicle_rig drill: the C# never took this branch on the fixtures: $note"; exit 1; }
done
for cover in "links per track: a tread cut by a count over a measured link" "links per track: a tread without a link pitch cut by a count" "links per track: the count above the bone wall, reduced" "links per track: rigid links without a pitch or a count say what to set"; do
  grep -F "$cover" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+[1-9]" || { echo "FAIL — vehicle_rig drill: no fixture's Blender run shows this line: $cover"; exit 1; }
done
# THE UNTICKED SAIL AND RUDDER BOXES ARE COMPARED, NOT LEFT (2026-12-18, saildouble=off / rudderdouble=off): the canvas left as
# authored, the rudder left, both left, both left under the Double-sided switch, a model with nothing left to double, the curled
# sail (the fold on a canvas that is not doubled) and the part listed as sail AND rudder under each tag must each come out equal
# through the export; the C# must have taken the branch itself (its MODEL note) and Blender's side must have printed the script's
# line (its COVER row). Equal LOG rows already mean the C# printed that line, and the role lines' wording, as Blender did.
for key in fx_f_sail_single fx_f_rudder_single fx_f_both_single fx_f_global_single fx_f_alone_single fx_e2_sail_curl_single fx_r_sail_single fx_r_sail_rudder_single; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the unticked 2-sided box fixture $key is not equal to Blender through the export"; exit 1; }
done
grep -qE "^MODEL [0-9]+ a role's doubling switched off \(saildouble=off / rudderdouble=off\)" "$TMPD/s1.txt" \
  || { echo "FAIL — vehicle_rig drill: the C# never left a mesh as authored under saildouble=off / rudderdouble=off on the fixtures"; exit 1; }
grep -F "a role's doubling switched off (saildouble=off / rudderdouble=off)" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+[1-9]" || { echo "FAIL — vehicle_rig drill: no fixture's Blender run shows the line of a role's doubling switched off"; exit 1; }
# THE BANNER'S TWO PLACES ARE COMPARED, NOT LEFT (2026-12-26, bannerhide=on - the Deploy section's "Hide banners while moving"): the
# banner always shown (the Banner bone under the body bone, out of the flags' box, hinge and keys) beside a struck flag, beside a
# folding flag, alone, alone under Fold mode, beside a curled sail with and without a flag and under Fix inside-out; and the same
# banner hidden with the flags (a child of the Flag bone) flying, folding, alone and beside the sail must each come out equal
# through the export. The C# must have taken each branch itself (its MODEL note) and Blender's side must have printed the script's
# line for each (its COVER row); a run where every banner took one branch would compare half the rule.
for key in fx_e2_banner_flying fx_e2_banner_fold fx_e2_banner_alone fx_e2_banner_alone_fold fx_e2_banner_sail fx_e2_banner_insideout fx_e2_banner_stances \
           fx_e2_banner_flying_hide fx_e2_banner_fold_hide fx_e2_banner_alone_hide fx_e2_banner_stances_hide; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the banner fixture $key is not equal to Blender through the export"; exit 1; }
done
for note in "the banner bone \(always shown\)" "the banner bone \(hidden with the flags, bannerhide=on\)"; do
  grep -qE "^MODEL [0-9]+ $note" "$TMPD/s1.txt" || { echo "FAIL — vehicle_rig drill: the C# never made $note on the fixtures"; exit 1; }
done
for cover in "a banner always shown (the Banner bone under the body bone)" "a banner hidden with the flags (bannerhide=on)"; do
  grep -F "$cover" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+[1-9]" || { echo "FAIL — vehicle_rig drill: no fixture's Blender run shows this line: $cover"; exit 1; }
done
# THE TWO-SIDED CLOTH UNDER THE UNTICKED BOX (2026-12-18, the review): a cloth whose back lies on its front's own positions loses
# that back at a weld tier's weld (and at the ADD pass's) - with the box unticked the script says so. The nine cloth fixtures (the
# weld, the ADD pass, the dial at 0, the box ticked, a rudder, the back on the front's own vertices, a gap behind, on another material at a
# positive dial and under the ADD pass) and the part listed as sail AND flag must
# each come out equal through the export; the C# must have warned itself (its MODEL note) and Blender's side too (its COVER row).
for key in fx_f_twin_single fx_f_twin_single_add fx_f_twin_single_zero fx_f_twin_ticked fx_f_twin_rudder_single fx_f_twin_shared_single fx_f_twin_gap_single fx_f_twin_material_single fx_f_twin_material_single_add fx_f_twin_material_sliver fx_f_sail_flag_single; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the two-sided cloth fixture $key is not equal to Blender through the export"; exit 1; }
done
awk -F '\t' '
  $1 == "JOB" { on = ($2 == "fx_f_sail_flag_single") }
  on && /VEHICLE double-sided .Mesh_Flag.:/ { doubled = 1 }
  END { if (!doubled) exit 1 }
' "$TMPD/dump_all.txt" || { echo "FAIL — the sail/flag overlap fixture did not double the Flag mesh"; exit 1; }
grep -qE "^MODEL 4 an unticked role's weld removed coincident faces$" "$TMPD/s1.txt" \
  || { grep -E "^MODEL [0-9]+ an unticked role's weld" "$TMPD/s1.txt"; echo "FAIL — vehicle_rig drill: the C# did not warn on exactly the four two-sided cloth fixtures that lose their back"; exit 1; }
grep -F "an unticked role's weld removed coincident faces" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+4[[:space:]]" || { grep -F "an unticked role's weld removed" "$TMPD/cs.txt" | head -2; echo "FAIL — vehicle_rig drill: Blender's side did not warn on exactly the four two-sided cloth fixtures that lose their back"; exit 1; }
# THE ADD PASS FIXTURES ARE COMPARED, NOT LEFT (2026-12-02, a weld tier at a negative dial adds vertices): the dome, the six tiers,
# the dial too small for an even step, the rope tiers and the clamp, the edge of three faces, the extra layers, the scaled node,
# Preserve, the oars and the wheel, the sail with a window and a Flip part, the needle face and the doubled sheet must each come out equal through the export - every added vertex's float32 bits are in the stage rows and the GLB; a leave
# by name here would be the pass unheld. Equal LOG rows already mean the C# printed Blender's own "vertices added" lines; the MODEL
# notes below are a second reading over the whole run (not per fixture), and the COVER rows say Blender's side took each outcome.
for key in fx_a_dome fx_a_tiers fx_a_budget fx_a_rope fx_a_book fx_a_attributes fx_a_scaled fx_a_preserve fx_a_rowing fx_a_canvas fx_a_needle fx_a_sheet; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the ADD pass fixture $key is not equal to Blender through the export"; exit 1; }
done
grep -qE "^MODEL [0-9]+ a weld tier at a negative dial: the ADD pass" "$TMPD/s1.txt" && grep -qE "^MODEL [0-9]+ the ADD pass added vertices" "$TMPD/s1.txt"   || { echo "FAIL — vehicle_rig drill: the C# never took the ADD pass (or never added a vertex in it) in this run"; exit 1; }
for what in "the ADD pass adding vertices (a weld tier at a negative dial)" "the ADD pass with a dial too small for the smallest step" "the ADD pass with nothing to round"; do
  grep -F "$what" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+[1-9]" || { grep -F "$what" "$TMPD/cs.txt" | head -2; echo "FAIL — vehicle_rig drill: no fixture's Blender run shows '$what'"; exit 1; }
done
# THE OARS FOLLOW THE HULL'S LENGTH AXIS (2026-12-23, the Galliot: "the oars start to fly in the air"). The oar block read Y as
# the beam in the script and in its port alike, so the stage comparison passed a wrong rig: a defect both sides share is equal
# rows. Three readings hold the rule now. (1) Every oar fixture comes out equal through the export - a leave by name here would
# be the rule unheld. (2) Both sides took the Y branch on the five fixtures written for it (the C#'s MODEL note, Blender's COVER
# row), and the one fixture where the oars and the wave rock read the Auto dial apart printed both lines. (3) THE RULE ITSELF,
# which equal rows cannot hold: a hull along Y is its twin along X turned a quarter turn, measured on the exported files
# (oar_twins.py: every Oar_ joint's place, its axis at rest and at every key; the same pair unturned must be far off). The X side
# of three pairs differs only in WHY the hull is read along X: measured, forced by the dial, and no hull at all.
for key in fx_r_oars fx_r_oars_roll fx_r_oars_odd fx_r_oars_split fx_r_oars_yhull fx_r_oars_yhull_roll fx_r_oars_yhull_odd fx_r_oars_forced_y fx_r_oars_forced_x fx_r_oars_alone fx_r_oars_centre fx_r_oars_yhull_centre fx_r_oars_roll_keyed fx_r_oars_roll_wave; do
  grep -qE "^EXPORT $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE[0-9]) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the oar fixture $key is not equal to Blender through the export"; exit 1; }
done
n_ynote=$(grep -E "^MODEL [0-9]+ the oars of a hull along Y \(the banks split along X\)$" "$TMPD/s1.txt" | awk '{print $2}')
[ "${n_ynote:-0}" -ge 5 ] || { echo "FAIL — vehicle_rig drill: the C# took the hull-along-Y oar branch on ${n_ynote:-0} job(s), not on the five fixtures written for it"; exit 1; }
n_ycover=$(grep -F "the oars of a hull along Y (the banks split along X)" "$TMPD/cs.txt" | awk '$1 == "COVER" {print $2}')
[ "${n_ycover:-0}" -ge 5 ] || { echo "FAIL — vehicle_rig drill: Blender's side printed the hull-along-Y line on ${n_ycover:-0} job(s), not on the five fixtures written for it"; exit 1; }
grep -F "the oars along X beside a wave rock that measures Y longer" "$TMPD/cs.txt" | grep -qE "^COVER[[:space:]]+[1-9]" || { echo "FAIL — vehicle_rig drill: no fixture's Blender run shows the oars read along X beside a rock that measured Y longer (fx_r_oars_roll_wave)"; exit 1; }
python "$ROOT/tools/vehiclerig-drill/oar_twins.py" "$WTMP" fx_r_oars:fx_r_oars_yhull fx_r_oars_forced_x:fx_r_oars_yhull fx_r_oars_alone:fx_r_oars_yhull \
  fx_r_oars_odd:fx_r_oars_yhull_odd fx_r_oars_centre:fx_r_oars_yhull_centre fx_r_oars_roll_keyed:fx_r_oars_yhull_roll > "$TMPD/twins_raw.txt"; twrc=$?
tr -d '\r' < "$TMPD/twins_raw.txt" > "$TMPD/twins.txt"; grep -E "^(FAIL|PASS) " "$TMPD/twins.txt"
[ "$twrc" -eq 0 ] && [ "$(grep -c '^TWIN ' "$TMPD/twins.txt")" -eq 6 ] && grep -q "^PASS — 6 oar twin pair" "$TMPD/twins.txt" || { cat "$TMPD/twins.txt" | cut -c1-300; echo "FAIL — vehicle_rig drill: the oars of a hull along Y are not their twins along X turned (oar_twins.py rc=$twrc)"; exit 1; }
# the check must be able to fail: fx_r_oars_roll is NOT fx_r_oars_yhull_roll's twin (another stroke), and a rig is not its own turn
python "$ROOT/tools/vehiclerig-drill/oar_twins.py" "$WTMP" fx_r_oars_roll:fx_r_oars_yhull_roll > "$TMPD/twins_no1.txt"; no1=$?
python "$ROOT/tools/vehiclerig-drill/oar_twins.py" "$WTMP" fx_r_oars:fx_r_oars_alone > "$TMPD/twins_no2.txt"; no2=$?
[ "$no1" -eq 1 ] && grep -q "is not its twin turned" "$TMPD/twins_no1.txt" && [ "$no2" -eq 1 ] && grep -q "^FAIL " "$TMPD/twins_no2.txt" || { cat "$TMPD/twins_no1.txt" "$TMPD/twins_no2.txt" | cut -c1-300; echo "FAIL — vehicle_rig drill: oar_twins.py passed a pair that is not a twin pair (rc $no1, $no2)"; exit 1; }
# THE FAST PATH IS COMPARED, NOT LEFT (2026-11-16): the source-skeleton fast path is modelled (BlenderVehicleRig.Fast.cs), so its
# four export fixtures must come out equal - every VEHICLE line and the file's bytes - and its three refusals the script's exit.
for key in fx_fast_wall_126 fx_fast_wall_127 fx_fast_two_x fx_fast_missing_placement; do
  grep -qE "^FAST $key: equal - .* byte-identical GLB" "$TMPD/s1.txt" || { grep -E "^(FAIL|STAGE1) $key" "$TMPD/s1.txt" | head -3 | cut -c1-300; echo "FAIL — vehicle_rig drill: the fast-path fixture $key is not equal to Blender through the export"; exit 1; }
done
for key in fx_x_fast_bone fx_x_fast_flip fx_x_fast_second; do
  grep -qE "^STAGE1 EXIT:1:$key: equal - the script's exit in stage 1" "$TMPD/s1.txt" || { echo "FAIL — vehicle_rig drill: the fast path's refusal $key is not held as the script's exit"; exit 1; }
done
# Negative guards on the REAL dump: a missing or inconsistent record must never pass as evidence.
VEHICLERIG_STAGES_OUT="$WTMP/s1.txt" python "$ROOT/tools/vehiclerig-drill/missing_vehiclerig.py" "$WTMP/missing" "$WTMP/jobs.txt" "${DUMPS[@]}" > "$TMPD/tampers_raw.txt" || { echo "FAIL — could not construct the damaged dumps"; exit 1; }
tr -d '\r' < "$TMPD/tampers_raw.txt" > "$TMPD/tampers.txt"
"$TMPD/vehiclerig.exe" "$WTMP/missing/jobs.txt" "$WTMP/missing/intact.txt" > "$TMPD/intact_out.txt" 2>&1; controlrc=$?
if [ "$controlrc" -ne 0 ] || ! grep -qE "^PASS " "$TMPD/intact_out.txt"; then head -5 "$TMPD/intact_out.txt"; echo "FAIL — vehicle_rig drill rejected the intact control (rc=$controlrc)"; exit 1; fi
# A named decline is a success in --stages 3 mode. Require the intact stage-three seed to be fully compared,
# so a tamper cannot appear covered just because its recipe takes an unsupported branch.
"$TMPD/vehiclerig.exe" --stages 3 "${KEY_MODE[@]}" "$WTMP/missing/jobs_s3.txt" "$WTMP/missing/intact_s3.txt" > "$TMPD/intact_s3_out.txt" 2>&1; control3rc=$?
if [ "$control3rc" -ne 0 ] || ! grep -qE "^STAGES 3 jobs 1 equal 1 left 0 " "$TMPD/intact_s3_out.txt"; then head -5 "$TMPD/intact_s3_out.txt"; echo "FAIL — vehicle_rig drill did not compare the intact stage 3 control"; exit 1; fi
"$TMPD/vehiclerig.exe" --stages 4 "${KEY_MODE[@]}" "$WTMP/missing/jobs_s3.txt" "$WTMP/missing/intact_s3.txt" > "$TMPD/intact_s4_out.txt" 2>&1; control4rc=$?
if [ "$control4rc" -ne 0 ] || ! grep -qE "^STAGES 4 jobs 1 equal 1 left 0 " "$TMPD/intact_s4_out.txt"; then head -5 "$TMPD/intact_s4_out.txt"; echo "FAIL — vehicle_rig drill did not compare the intact stage 4 control"; exit 1; fi
for e2 in row furl; do
  "$TMPD/vehiclerig.exe" --stages 4 "${KEY_MODE[@]}" "$WTMP/missing/jobs_e2_$e2.txt" "$WTMP/missing/intact_e2_$e2.txt" > "$TMPD/intact_e2_${e2}_out.txt" 2>&1; e2rc=$?
  if [ "$e2rc" -ne 0 ] || ! grep -qE "^STAGES 4 jobs 1 equal 1 left 0 " "$TMPD/intact_e2_${e2}_out.txt"; then head -5 "$TMPD/intact_e2_${e2}_out.txt"; echo "FAIL — vehicle_rig drill did not compare the intact e2 $e2 control"; exit 1; fi
done
for e3 in deploy warning; do
  "$TMPD/vehiclerig.exe" --stages 4 "${KEY_MODE[@]}" "$WTMP/missing/jobs_e3_$e3.txt" "$WTMP/missing/intact_e3_$e3.txt" > "$TMPD/intact_e3_${e3}_out.txt" 2>&1; e3rc=$?
  if [ "$e3rc" -ne 0 ] || ! grep -qE "^STAGES 4 jobs 1 equal 1 left 0 " "$TMPD/intact_e3_${e3}_out.txt"; then head -5 "$TMPD/intact_e3_${e3}_out.txt"; echo "FAIL — vehicle_rig drill did not compare the intact e3 $e3 control"; exit 1; fi
done
for s5 in layers merge; do
  "$TMPD/vehiclerig.exe" --stages 5 "${KEY_MODE[@]}" "$WTMP/missing/jobs_s5_$s5.txt" "$WTMP/missing/intact_s5_$s5.txt" > "$TMPD/intact_s5_${s5}_out.txt" 2>&1; s5rc=$?
  if [ "$s5rc" -ne 0 ] || ! grep -qE "^STAGES 5 jobs 1 equal 1 left 0 " "$TMPD/intact_s5_${s5}_out.txt"; then head -5 "$TMPD/intact_s5_${s5}_out.txt"; echo "FAIL — vehicle_rig drill did not compare the intact stage 5 $s5 control"; exit 1; fi
done
n_t=0; n_s1t=0; n_s2t=0; n_s3t=0; n_s4t=0; n_e2t=0; n_e3t=0; n_s5t=0
while IFS= read -r mode; do
  [ -n "$mode" ] || continue
  case "$mode" in
    DONE_missing) reason="no DONE row";;
    DONE_duplicate) reason="exactly one matching DONE row";;
    JOB_duplicate) reason="repeats a job";;
    JOB_unknown) reason="a job the jobs file does not";;
    UNKNOWN_kind) reason="unknown row kind";;
    FAIL_claimed) reason="Blender could not run it";;
    STAGE_gap|STAGE_duplicate) reason="not 1\.\.k in order";;
    EXIT_after_full) reason="a stop after all five stages";;
    EXIT_wrong_stage) reason="other than the one after the last dumped";;
    EXIT_code) reason="exits with 0 .* or 1";;
    EXIT_zero_not_fast) reason="an exit 0 belongs to the fast path alone";;
    STOP_missing) reason="no EXIT or DIES row";;
    STOP_valid) reason="stopped at stage 3";;
    STOP_with_export) reason="export rows on a run that stopped";;
    EXIT_ran_full) reason="expected to stop";;
    EXIT_marked_wrong_stage) reason="expected to stop at stage 1";;
    FAST_mode_mismatch) reason="a FAST line must run rigfast";;
    LOG_not_vehicle) reason="not a VEHICLE line";;
    LOG_timing) reason="a timing line";;
    LOG_misplaced) reason="out of place";;
    SCENE_missing) reason="no SCENE row";;
    SCENE_short|OBJ_short|BONE_short|FC_short) reason="fields, .* expected";;
    OBJ_bits) reason="not float32 bits";;
    OBJ_duplicate) reason="two objects named";;
    MESH_missing) reason="mesh objects, .* MESH rows";;
    MESH_hash|MESH_edges_hash|MESH_sharp_hash|MESH_normals_hash|MESH_edges_absent|MESH_colours_hash) reason="fields, .* expected|not SHA-256";;
    MESH_orphan) reason="names no mesh object";;
    VG_missing) reason="vertex groups listed, .* VG rows";;
    VG_orphan) reason="a group its mesh does not list";;
    BONE_missing|BONE_duplicate) reason="not indexed 0\.\.n-1|two bones named|pose bones";;
    PB_missing) reason="bones, .* pose bones";;
    PB_orphan) reason="names no bone";;
    ACT_missing) reason="an action the stage does not list";;
    FC_missing|FC_duplicate) reason="fcurves, .* FC rows|two FC rows";;
    X_missing|X_no_glb_row) reason="no GLB rows for a run that completed";;
    X_unknown_kind) reason="unknown row kind";;
    X_after_done) reason="follows DONE";;
    X_died_and_rows) reason="an X row after the export died|both died and has GLB rows";;
    S1_*) reason="stage 1 (model|LOG|SCENE|OBJ|MESH|ACT|FC)";;   # a valid dump that says something else about the scene than the stage 1 model: refused BY THE MODEL in --stages 1 mode
    S2_*) reason="stage 2 (model|LOG|SCENE|OBJ|MESH|ACT|FC)";;   # likewise for stage 2, in --stages 2 mode
    S3_*) reason="stage 3 (model|LOG|SCENE|OBJ|MESH|VG|BONE|PB|ACT|FC)";;
    S4_*) reason="stage 4 (model|LOG|SCENE|OBJ|MESH|VG|BONE|PB|ACT|FC)";;
    S5_*) reason="stage 5 (model|LOG|SCENE|OBJ|MESH|VG|BONE|PB|ACT|FC|export)";;
    K_missing) reason="K rows";;
    K_bits|K_meta) reason="K rows do not match FC hashes";;
    K_orphan) reason="K row names no FC row";;
    EVIDENCE_missing) reason="matching EVIDENCE row";;
    EVIDENCE_count|EVIDENCE_hash|LOG_lost|OBJ_changed) reason="evidence row count or checksum";;
    X_short_PRIM) reason="the export:|evidence row count or checksum";;
    X_header_only|X_short_*|X_duplicate_*) reason="the export:|export (NODE|IBM|CHAN)|JsonReaderException";;
    *) echo "FAIL — vehicle_rig drill: the tamper '$mode' has no expected reason here (add it)"; exit 1;;
  esac
  jf="$WTMP/missing/jobs.txt"
  case "$mode" in EXIT_ran_full|EXIT_marked_wrong_stage) jf="$WTMP/missing/jobs_exit.txt";; FAST_mode_mismatch) jf="$WTMP/missing/jobs_fast.txt";; S4_E2ROW_*) jf="$WTMP/missing/jobs_e2_row.txt";; S4_E2FURL_*) jf="$WTMP/missing/jobs_e2_furl.txt";; S4_E3DEPLOY_*) jf="$WTMP/missing/jobs_e3_deploy.txt";; S4_E3WARNING_*) jf="$WTMP/missing/jobs_e3_warning.txt";; S5_LAYERS_*) jf="$WTMP/missing/jobs_s5_layers.txt";; S5_MERGE_*) jf="$WTMP/missing/jobs_s5_merge.txt";; S3_*|S4_*) jf="$WTMP/missing/jobs_s3.txt";; esac
  S1_MODE=(); case "$mode" in S1_*) S1_MODE=(--stages 1); n_s1t=$((n_s1t + 1));; S2_*) S1_MODE=(--stages 2); n_s2t=$((n_s2t + 1));; S3_*) S1_MODE=(--stages 3); n_s3t=$((n_s3t + 1));; S4_*) S1_MODE=(--stages 4); n_s4t=$((n_s4t + 1));; S5_*) S1_MODE=(--stages 5); n_s5t=$((n_s5t + 1));; esac
  case "$mode" in S4_E2*) n_e2t=$((n_e2t + 1));; S4_E3*) n_e3t=$((n_e3t + 1));; esac
  "$TMPD/vehiclerig.exe" "${S1_MODE[@]}" "${KEY_MODE[@]}" "$jf" "$WTMP/missing/$mode.txt" > "$TMPD/t_$mode.txt" 2>&1; badrc=$?
  if [ "$badrc" -ne 1 ] || ! grep -E "^FAIL " "$TMPD/t_$mode.txt" | grep -qE "$reason"; then
    head -3 "$TMPD/t_$mode.txt"; echo "FAIL — vehicle_rig drill accepted a damaged dump ($mode, rc=$badrc)"; exit 1
  fi
  n_t=$((n_t + 1))
done < "$TMPD/tampers.txt"
[ "$n_t" -ge 40 ] || { echo "FAIL — vehicle_rig drill: only $n_t tampers were run (missing_vehiclerig.py writes more)"; exit 1; }
[ "$n_s1t" -ge 10 ] || { echo "FAIL — vehicle_rig drill: only $n_s1t stage 1 tampers were run (missing_vehiclerig.py writes S1_* copies)"; exit 1; }
[ "$n_s2t" -ge 6 ] || { echo "FAIL — vehicle_rig drill: only $n_s2t stage 2 tampers were run (missing_vehiclerig.py writes S2_* copies)"; exit 1; }
[ "$n_s3t" -ge 15 ] || { echo "FAIL — vehicle_rig drill: only $n_s3t stage 3 tampers were run (missing_vehiclerig.py writes S3_* copies)"; exit 1; }
[ "$n_s4t" -ge 26 ] || { echo "FAIL — vehicle_rig drill: only $n_s4t stage 4 tampers were run (including nine e2 and ten e3 controls)"; exit 1; }
[ "$n_e2t" -ge 9 ] || { echo "FAIL — vehicle_rig drill: only $n_e2t e2 tampers were run"; exit 1; }
[ "$n_s5t" -ge 12 ] || { echo "FAIL — vehicle_rig drill: only $n_s5t stage-five tampers were run"; exit 1; }
echo "PASS — vehicle_rig drill refuses $n_t kinds of damaged evidence (a missing, doubled, short or misplaced row of every kind; an early stop; a stop with export rows; a completed run without its GLB rows; an unknown job, row kind or mode; $n_s1t changed values of stage 1 rows and $n_s2t of stage 2 rows and $n_s3t of stage 3 rows and $n_s4t of stage 4 rows and $n_s5t of stage 5/export rows, each caught by the model of that stage)"
n_size=$(grep -c "^LEFT	.*	over .* MB" "$TMPD/jobs.txt")
# WHAT RAN, SAID (2026-12-26, review 9): the recipes a cap left out by name, and one machine-readable line the parity gate
# carries into the stamp (tools/check.sh reads `POPULATION <drill> ...` lines of the parity steps' logs) - a run on a smaller
# project or under a cap no longer writes the stamp of a full one. It is printed here, after every check above has passed,
# and before the PASS line, which stays the drill's last.
capped=$(grep "^LEFT	.*	over .* MB" "$TMPD/jobs.txt" | cut -f2 | paste -sd, -); capped="${capped//,/, }"
if [ "$CAP_SAID" = all ]; then cap_words="no cap asked: every recipe is the default"; else cap_words="the cap VEHICLERIG_MAX_MB=${VEHICLERIG_MAX_MB:-} was asked for${capped:+: $capped}"; fi
echo "POPULATION vehicle_rig recipes $n_reg/$((n_reg + n_left)) capped $n_size fixtures $n_fx cap $CAP_SAID"
echo "PASS — vehicle_rig drill, step (a) the stage dump: $n_reg of $((n_reg + n_left)) saved recipes and $n_fx fixture jobs run by Blender through vehicle_rig.py cut at its five stages (Blender took $((t1 - t0)) s, $JOBS at a time), $n_full through all five and $n_fastrun on the source-skeleton fast path, $n_stop stopped by the script's own exit; $n_stages scene dumps with $n_logs VEHICLE lines, $n_bones bones and $n_fc fcurves on record and $n_glb rows of the exported GLBs read back, every block complete and consistent; $n_left recipe(s) left: $n_size over a size cap ($cap_words), $((n_left - n_size)) whose source only Blender's own importer reads (.obj/.blend); the tread fallback fixture equal in two Blender runs ($n_fb2 VG rows). Steps (b) to (g), stages 1 to 5 and the Generate wrapper in C# (stage 5 - BlenderVehicleRig.Stage5.cs: inside-out islands, marked flips, inset back shells, merged materials and GLB rows/bytes; stage 4 its parts e1 to e3 - BlenderVehicleRig.Stage4.cs: the Spin action, the wheels' rolling contact and spoke snap, the rotors keyed every frame, the wave rock, the rowing stroke, the Furl stance and the sail/flag holds, Deploy and Recoil with deployed-stance holds, the LINEAR keys, the leftover strip and the clip purge; stage 3 its parts d1 to d5 - BlenderVehicleRig.Stage3.cs: the wheel clusters, the armature with Root, the rock's RootHull and the wheel bones, the sail with its fold chain, rigging on the sail, the flag, the turret, the gun with its muzzle, pivot and recoil, the trails, the main and tail rotors (BlenderNumpy.cs: np.cov and np.linalg.eigh), the oar bones (islands, PC1, the eps-grid clustering, the roll and length rewrites), the rudder/preserve/flip sets, the rigid skinning and the join per bone; editor/BlenderVehicleRig.cs: the import, the bone-shape purge, the brightness line, the second-model merge, the flatten, the loose split, the placements, the ignored parts, the orientation, transform_apply; BlenderVehicleRig.Stage2.cs + BlenderWeld.cs + BlenderDissolve.cs + BlenderPolyfill.cs: the reduction tiers - the weld within each material and the sharp edges over 40 degrees on the weld tiers, the limited dissolve (plain or per BSP cell past 4,000 faces) and the BEAUTY triangulation on the soup tiers, the dial's target and the decimate): $n_s1eq of $n_jobs jobs equal to Blender row for row through stage 5 and its GLB export ($n_s1rows rows of objects, meshes, bones and actions, as bits and hashes; $((t3 - t2)) s), $n_s1left left by name (a source the C# does not read, the rigfast fast path, $n_s3left a stage 3 branch left (the tread rig, d6), or a named stage 4/5 limit, including pixel-edited brightness and FBX preview)"
