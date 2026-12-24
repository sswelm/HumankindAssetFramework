#!/usr/bin/env bash
# fbx_model_drill.sh - the FBX path into the Factory against Blender's own (step 6a of the native FBX reader, 2026-11-01).
# For every FBX source and fixture, Blender (live) imports the file with io_scene_fbx's defaults and exports a GLB
# (tools/fbx-drill/fbx_to_glb.py); the C# side (editor/FbxImport.cs + editor/FbxModel.cs) builds the HafModel Blender's
# exporter would write and holds it to that GLB on what sub-step 6a models: the node tree (names, parents, children order,
# mesh references, every written translation / rotation / scale as bits), the meshes (names, the primitives' material names,
# vertex counts, positions, normals, UV sets and indices as bits), the materials, textures, samplers and images. A file the import names as a
# fallback (cameras, shape keys; a stack without its class, a curve without keys) is a SKIP row, not a failure. Sub-step 6b
# (2026-11-02) adds the materials with every field, the textures, samplers and images (bytes, or the pixels of an image the
# exporter composes anew: the metallic-roughness composition, an alpha read from a colour output) through
# editor/FbxMaterials.cs + editor/PngCodec.cs; sub-step 6c (2026-11-02) the armatures, bones, skins and colour layers through
# editor/FbxArmature.cs (the Ehrhardt and seven scenes); sub-step 6d (2026-11-02) the animation through editor/FbxActions.cs
# (the robo1A and seventeen scenes); a fixture named *_fallback must be a SKIP row (a named fallback).
# The C# side runs as a 64-bit process (BlenderTrig: the C runtime's float trig). Prerequisites as prep_drill.sh.
set -uo pipefail
UNITY="${UNITY:-C:/Program Files/Unity 2021.3.1f1/Editor/Data}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WROOT="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"
CSC="$UNITY/DotNetSdkRoslyn/csc.dll"; API="$UNITY/MonoBleedingEdge/lib/mono/4.7.1-api"
for f in "$CSC" "$API/mscorlib.dll"; do
  [ -f "$f" ] || { echo "FAIL — Unity prerequisite not found: $f   (set UNITY=<Unity 2021.3 .../Editor/Data>; the FBX model was NOT drilled)"; exit 2; }
done
command -v dotnet >/dev/null 2>&1 || { echo "FAIL — dotnet not on PATH (the FBX model was NOT drilled)"; exit 2; }
command -v python >/dev/null 2>&1 || { echo "FAIL — python not on PATH (the FBX model was NOT drilled)"; exit 2; }
BLENDER="${BLENDER:-}"
if [ -z "$BLENDER" ]; then for cand in "/c/Program Files/Blender Foundation/Blender 5.1/blender.exe" "/c/Program Files/Blender Foundation/Blender 4.2/blender.exe"; do [ -f "$cand" ] && { BLENDER="$cand"; break; }; done; fi
[ -n "$BLENDER" ] && [ -f "$BLENDER" ] || { echo "SKIP — Blender not found (set BLENDER=<blender.exe>): the FBX model was NOT drilled"; exit 3; }
NEWTONSOFT=""
for cand in "$WROOT/References/Newtonsoft.Json.dll" "${HAF_UNITY_PROJECT:-C:/Repo/ENCReload}/Assets/Plugins/Json.Net 11.0.1/Newtonsoft.Json.dll"; do [ -f "$cand" ] && { NEWTONSOFT="$cand"; break; }; done
[ -n "$NEWTONSOFT" ] || { echo "FAIL — Newtonsoft.Json.dll not found (References/ via fetch-refs; the FBX model was NOT drilled)"; exit 2; }

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-fbx-model.XXXXXXXXXX")"; trap 'rm -rf "$TMPD"' EXIT
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
cp "$NEWTONSOFT" "$TMPD/Newtonsoft.Json.dll"
cp "$ROOT/editor/Plugins/x86_64/hafkernels.dll" "$TMPD/hafkernels.dll" 2>/dev/null
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -optimize+ -platform:x64 -out:"$WTMP/fbxmodel.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" -r:"$WAPI/Facades/netstandard.dll" -r:"$WAPI/System.Numerics.dll" -r:"$WTMP/Newtonsoft.Json.dll" \
  "$WROOT/tools/fbx-drill/FbxModelDrill.cs" \
  "$WROOT/editor/FbxDocument.cs" "$WROOT/editor/FbxScene.cs" "$WROOT/editor/FbxAnimation.cs" "$WROOT/editor/FbxTriangulate.cs" "$WROOT/editor/FbxImport.cs" "$WROOT/editor/FbxModel.cs" "$WROOT/editor/FbxMaterials.cs" "$WROOT/editor/PngCodec.cs" "$WROOT/editor/FbxArmature.cs" "$WROOT/editor/FbxActions.cs" \
  "$WROOT/editor/HafModel.cs" "$WROOT/editor/GlbReader.cs" "$WROOT/editor/HafTransforms.cs" "$WROOT/editor/BlenderNames.cs" "$WROOT/editor/BlenderMesh.cs" "$WROOT/editor/BMesh.cs" \
  "$WROOT/editor/BlenderColor.cs" "$WROOT/editor/BlenderTrig.cs" "$WROOT/editor/BlenderDecimate.cs" "$WROOT/editor/BlenderReduce.cs" "$WROOT/editor/BlenderExport.cs" "$WROOT/editor/BlenderExportTree.cs" "$WROOT/editor/BlenderPolyfill.cs" "$WROOT/editor/BlenderWeld.cs" \
  "$WROOT/editor/VehicleProbe.cs" "$WROOT/editor/VehicleProbe.Visibility.cs" "$WROOT/editor/VehicleProbe.Islands.cs" "$WROOT/editor/VehicleProbe.InsideOut.cs" \
  "$WROOT/editor/VehicleProbe.BlenderWorld.cs" "$WROOT/editor/VehicleProbe.BlenderSkin.cs" "$WROOT/editor/VehicleProbe.CustomNormals.cs" "$WROOT/editor/VehicleProbe.PolygonNormals.cs" "$WROOT/editor/HafNativeKernels.cs" "$WROOT/editor/HafNativeKernels.Png.cs" "$WROOT/editor/HafNativeKernels.Collapse.cs" "$WROOT/editor/HafNativeKernels.BMesh.cs" "$WROOT/editor/VehicleProbe.Merge.cs" "$WROOT/editor/VehicleProbe.BlenderArmature.cs" "$WROOT/editor/VehicleProbe.BlenderPose.cs" "$WROOT/editor/BlenderPosedState.cs" "$WROOT/editor/BlenderEigen.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/fbxmodel.exe" ]; then echo "$OUT" | grep -E "error" | head -20; echo "FAIL — the FBX model drill did not compile (csc rc=$rc)"; exit 1; fi

# the population: the recipe and model-drive sources (fbx_inputs.py RECIPE rows and every FBX under D:/3DModels that is not a Lab
# output), and the generated fixtures
PROJECT="${HAF_UNITY_PROJECT:-C:/Repo/ENCReload}"
SOURCES=()
# every path in one form (cygpath -m, case folded for the match), so a source the recipes name and the drive scan finds is drilled once
python "$ROOT/tools/fbx-drill/fbx_inputs.py" "$PROJECT" --recipes-only > "$TMPD/inputs.txt" || { echo "FAIL — FBX recipe enumeration failed"; exit 1; }
while IFS=$'\t' read -r kind path; do
  path="${path%$'\r'}"
  if [ "$kind" = RECIPE ]; then
    [ -f "$path" ] || { echo "FAIL — FBX recipe input disappeared: $path"; exit 1; }
    SOURCES+=("$(cygpath -m "$path")")
  elif [ "$kind" = NOTE ]; then echo "NOTE — $path"; fi
done < "$TMPD/inputs.txt"
if [ -d /d/3DModels ]; then
  find /d/3DModels -type f -iname '*.fbx' > "$TMPD/drive.txt" || { echo "FAIL — FBX model-drive enumeration failed"; exit 1; }
  while IFS= read -r f; do case "$f" in *_Spin*|*_preview*|*_probe*) continue;; esac; f="$(cygpath -m "$f")"; skip=0; for s in "${SOURCES[@]}"; do [ "${s,,}" = "${f,,}" ] && skip=1; done; [ $skip = 0 ] && SOURCES+=("$f"); done < "$TMPD/drive.txt"
fi
mkdir -p "$TMPD/fixtures"
python "$ROOT/tools/fbx-drill/fbx_model_fixtures.py" "$WTMP/fixtures" > "$TMPD/fixtures.txt" || { echo "FAIL — FBX model fixture generation failed"; exit 1; }
mapfile -t FIXTURES < <(tr -d '\r' < "$TMPD/fixtures.txt")
[ "${#FIXTURES[@]}" -gt 0 ] || { echo "FAIL — no FBX model fixtures generated"; exit 1; }
FILES=("${SOURCES[@]}" "${FIXTURES[@]}")
[ "${#FILES[@]}" -gt 0 ] || { echo "FAIL — no FBX file to drill"; exit 1; }

# Blender: import + export, one process per file (3-7 s each)
PAIRS=(); t0=$(date +%s); n_blender=0; evidence_oracle=""
mkdir -p "$TMPD/oracle"
# a file whose texture search the reader stops is NOT sent to Blender: its importer has no budget and would walk a whole
# drive for every such texture (2026-11-30, a destroyer naming nine procedural maps five folders up: hours). Its row is a SKIP.
# The question is SEEN to run: a row per file and the count it was asked for, the exit status read before any pipe.
COUT=$("$TMPD/fbxmodel.exe" --search-cut "${FILES[@]}" 2>&1) && crc=0 || crc=$?
printf '%s\n' "$COUT" | tr -d '\r' > "$TMPD/cut.txt"
n_answered=$(grep -c -E '^(CUT|CLEAR|UNREAD)	' "$TMPD/cut.txt")
{ [ "$crc" -eq 0 ] && grep -qxF "ASKED	${#FILES[@]}" "$TMPD/cut.txt" && [ "$n_answered" -eq "${#FILES[@]}" ]; } || { head -5 "$TMPD/cut.txt"; echo "FAIL — FBX model drill: which files stop a texture search was not answered (exit $crc, $n_answered of ${#FILES[@]} files)"; exit 1; }
for f in "${FILES[@]}"; do
  if grep -qxF "CUT	$f" "$TMPD/cut.txt"; then echo "NOTE — not sent to Blender (a stopped texture search): $f"; PAIRS+=("$f" "cut"); continue; fi
  out="$TMPD/oracle/$(basename "${f%.*}")_$n_blender.glb"
  "$BLENDER" -b --python-exit-code 1 --python "$ROOT/tools/fbx-drill/fbx_to_glb.py" -- "$f" "$out" > "$TMPD/blender_$n_blender.log" 2>&1; rc=$?
  if [ "$rc" -eq 1 ] && [ ! -e "$out" ] &&
     grep -q '^RuntimeError: Error: ASCII FBX files are not supported ' "$TMPD/blender_$n_blender.log"; then
    out="ascii"
  elif [ "$rc" -ne 0 ] || [ ! -s "$out" ]; then
    # Blender's importer asserts on some property shapes: the reader must decline such a file (a SKIP row), else it is a DIFF
    echo "NOTE — Blender import/export failed for $f (exit $rc): $(grep -E 'Error|error' "$TMPD/blender_$n_blender.log" | tail -1 | cut -c1-200)"; out="-"
  fi
  PAIRS+=("$f" "$out"); n_blender=$((n_blender + 1))
  [ "$(basename "$f")" != unused_equal_image.fbx ] || evidence_oracle="$out"
done
t1=$(date +%s)
"$TMPD/fbxmodel.exe" "${PAIRS[@]}" > "$TMPD/result.txt" 2>&1; rc=$?
t2=$(date +%s)
grep -E '^(DIFF|ERROR|SKIP) ' "$TMPD/result.txt" | cut -c1-400
python "$ROOT/tools/fbx-drill/model_verdict.py" "$TMPD/result.txt" "$rc" "${#SOURCES[@]}" "${FILES[@]}"; verdict=$?
[ "$verdict" -eq 0 ] || { tail -5 "$TMPD/result.txt"; exit "$verdict"; }
[ -n "$evidence_oracle" ] && [ "$evidence_oracle" != - ] || { echo "FAIL — image evidence regression fixture missing"; exit 1; }
python "$ROOT/tools/fbx-drill/test_model_evidence.py" "$WTMP/fbxmodel.exe" "$WTMP/fixtures/unused_equal_image.fbx" "$(cygpath -m "$evidence_oracle")" || exit 1
n_pass=$(grep -c '^PASS ' "$TMPD/result.txt"); n_notdrilled=$(grep -c '^SKIP .* : NOT DRILLED against Blender' "$TMPD/result.txt"); n_text=$(grep -c '^SKIP .* : an ASCII FBX' "$TMPD/result.txt"); n_skip=$(( $(grep -c '^SKIP ' "$TMPD/result.txt") - n_notdrilled - n_text ))
TEXT_FORM=""; [ "$n_text" -eq 0 ] || TEXT_FORM="; $n_text in the text form, read by NEITHER side (the reader refuses it by name, Blender's importer too)"
NOT_DRILLED=""; [ "$n_notdrilled" -eq 0 ] || NOT_DRILLED="; $n_notdrilled read by the reader and NOT held to Blender (a stopped texture search: Blender's importer would walk the drive)"
echo "PASS — FBX model drill: $n_pass FBX files read by editor/FbxImport.cs + FbxModel.cs equal to Blender 5.1's import + glTF export on every node (name, parent, order, transform bits), mesh (every primitive's positions, normals, UVs, indices, material name), material (every field, the extensions), texture, sampler and image (bytes, or the pixels of a composition), skin (joints, inverse bind matrices), joints and weights, colour sets, animation (every channel's node, path, interpolation, times and values); $n_skip left to Blender by name (cameras, shape keys; a stack without its class, a curve without keys; a texture transform, an image the exporter encodes again, a composition over pixels this code cannot decode)$TEXT_FORM$NOT_DRILLED (Blender $((t1 - t0)) s for ${#FILES[@]} files, C# $((t2 - t1)) s)"
