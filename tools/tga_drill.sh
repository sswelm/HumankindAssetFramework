#!/usr/bin/env bash
# tga_drill.sh - the FBX reader's TGA pixels (BlenderTga in editor/FbxMaterials.cs) against Blender 5.1's own (2026-11-28).
# Blender 5.1 reads a TGA through OpenImageIO; the FBX import holds those pixels and the glTF exporter saves them as a new
# PNG (its happy path for a format that is not PNG/JPEG). tools/fbx-drill/tga_fixtures.py writes TGA files of every shape
# (types 1/2/3/9/10/11; 8/15/16/24/32 bits; alpha declared or not, zero, a TGA 2.0 extension area's alpha types; the four
# origins; colour maps of 15/16/24/32-bit entries, one starting past entry 0, an index past the map; truncated files);
# tools/fbx-drill/tga_oracle.py has Blender load each one and save it with the exporter's own encoder; TgaDrill.cs holds the
# reader to that: refused where Blender holds no pixels, else size, planes, PNG colour type and every pixel equal.
# The end-to-end path (an FBX naming a TGA, through FbxModel to the GLB) is fbx_model_drill.sh's textures_tga fixtures.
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
  [ -f "$f" ] || { echo "FAIL — Unity prerequisite not found: $f   (set UNITY=<Unity 2021.3 .../Editor/Data>; the TGA pixels were NOT drilled)"; exit 2; }
done
command -v dotnet >/dev/null 2>&1 || { echo "FAIL — dotnet not on PATH (the TGA pixels were NOT drilled)"; exit 2; }
command -v python >/dev/null 2>&1 || { echo "FAIL — python not on PATH (the TGA pixels were NOT drilled)"; exit 2; }
BLENDER="${BLENDER:-}"
if [ -z "$BLENDER" ]; then for cand in "/c/Program Files/Blender Foundation/Blender 5.1/blender.exe" "/c/Program Files/Blender Foundation/Blender 4.2/blender.exe"; do [ -f "$cand" ] && { BLENDER="$cand"; break; }; done; fi
[ -n "$BLENDER" ] && [ -f "$BLENDER" ] || { echo "SKIP — Blender not found (set BLENDER=<blender.exe>): the TGA pixels were NOT drilled"; exit 3; }
NEWTONSOFT=""
for cand in "$WROOT/References/Newtonsoft.Json.dll" "${HAF_UNITY_PROJECT:-C:/Repo/ENCReload}/Assets/Plugins/Json.Net 11.0.1/Newtonsoft.Json.dll"; do [ -f "$cand" ] && { NEWTONSOFT="$cand"; break; }; done
[ -n "$NEWTONSOFT" ] || { echo "FAIL — Newtonsoft.Json.dll not found (References/ via fetch-refs; the TGA pixels were NOT drilled)"; exit 2; }

TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-tga.XXXXXXXXXX")"; trap 'rm -rf "$TMPD"' EXIT
WAPI="$(cygpath -m "$API" 2>/dev/null || echo "$API")"; WTMP="$(cygpath -m "$TMPD" 2>/dev/null || echo "$TMPD")"
cp "$NEWTONSOFT" "$TMPD/Newtonsoft.Json.dll"
cp "$ROOT/editor/Plugins/x86_64/hafkernels.dll" "$TMPD/hafkernels.dll" 2>/dev/null
OUT=$(dotnet "$CSC" -nologo -noconfig -nostdlib -optimize+ -platform:x64 -out:"$WTMP/tgadrill.exe" \
  -r:"$WAPI/mscorlib.dll" -r:"$WAPI/System.dll" -r:"$WAPI/System.Core.dll" -r:"$WAPI/Facades/netstandard.dll" -r:"$WAPI/System.Numerics.dll" -r:"$WTMP/Newtonsoft.Json.dll" \
  "$WROOT/tools/fbx-drill/TgaDrill.cs" \
  "$WROOT/editor/FbxDocument.cs" "$WROOT/editor/FbxScene.cs" "$WROOT/editor/FbxAnimation.cs" "$WROOT/editor/FbxTriangulate.cs" "$WROOT/editor/FbxImport.cs" "$WROOT/editor/FbxModel.cs" "$WROOT/editor/FbxMaterials.cs" "$WROOT/editor/PngCodec.cs" "$WROOT/editor/FbxArmature.cs" "$WROOT/editor/FbxActions.cs" \
  "$WROOT/editor/HafModel.cs" "$WROOT/editor/GlbReader.cs" "$WROOT/editor/HafTransforms.cs" "$WROOT/editor/BlenderNames.cs" "$WROOT/editor/BlenderMesh.cs" "$WROOT/editor/BMesh.cs" \
  "$WROOT/editor/BlenderColor.cs" "$WROOT/editor/BlenderTrig.cs" "$WROOT/editor/BlenderDecimate.cs" "$WROOT/editor/BlenderReduce.cs" "$WROOT/editor/BlenderExport.cs" "$WROOT/editor/BlenderExportTree.cs" "$WROOT/editor/BlenderPolyfill.cs" "$WROOT/editor/BlenderWeld.cs" \
  "$WROOT/editor/VehicleProbe.cs" "$WROOT/editor/VehicleProbe.Visibility.cs" "$WROOT/editor/VehicleProbe.Islands.cs" "$WROOT/editor/VehicleProbe.InsideOut.cs" \
  "$WROOT/editor/VehicleProbe.BlenderWorld.cs" "$WROOT/editor/VehicleProbe.BlenderSkin.cs" "$WROOT/editor/VehicleProbe.CustomNormals.cs" "$WROOT/editor/VehicleProbe.PolygonNormals.cs" "$WROOT/editor/HafNativeKernels.cs" "$WROOT/editor/HafNativeKernels.Png.cs" "$WROOT/editor/HafNativeKernels.Collapse.cs" "$WROOT/editor/HafNativeKernels.BMesh.cs" "$WROOT/editor/VehicleProbe.Merge.cs" "$WROOT/editor/VehicleProbe.BlenderArmature.cs" "$WROOT/editor/VehicleProbe.BlenderPose.cs" "$WROOT/editor/BlenderPosedState.cs" "$WROOT/editor/BlenderEigen.cs" 2>&1); rc=$?
if [ "$rc" -ne 0 ] || [ ! -s "$TMPD/tgadrill.exe" ]; then echo "$OUT" | grep -E "error" | head -20; echo "FAIL — the TGA drill did not compile (csc rc=$rc)"; exit 1; fi
mkdir -p "$TMPD/fixtures" "$TMPD/oracle"
python -I "$ROOT/tools/fbx-drill/tga_fixtures.py" "$WTMP/fixtures" > "$TMPD/fixtures.txt" || { echo "FAIL — TGA fixture generation failed"; exit 1; }
mapfile -t FIXTURES < <(tr -d '\r' < "$TMPD/fixtures.txt")
[ "${#FIXTURES[@]}" -gt 0 ] || { echo "FAIL — no TGA fixtures generated"; exit 1; }
"$BLENDER" -b --factory-startup --python-exit-code 1 --python "$ROOT/tools/fbx-drill/tga_oracle.py" -- "$WTMP/oracle" "${FIXTURES[@]}" > "$TMPD/blender.log" 2>&1   || { tail -5 "$TMPD/blender.log"; echo "FAIL — Blender's TGA oracle failed"; exit 1; }
n_oracle=$(grep -c . "$TMPD/oracle/oracle.jsonl" 2>/dev/null || echo 0)
[ "$n_oracle" = "${#FIXTURES[@]}" ] || { echo "FAIL — the oracle wrote $n_oracle rows for ${#FIXTURES[@]} fixtures"; exit 1; }
"$TMPD/tgadrill.exe" "$WTMP/oracle/oracle.jsonl"; rc=$?
case $rc in
  0) echo "PASS — ${#FIXTURES[@]} TGA fixtures: the reader holds Blender's pixels (or refuses as Blender does)";;
  3) echo "FAIL — no TGA fixture compared"; exit 1;;
  *) echo "FAIL — the reader's TGA pixels differ from Blender's (rows above)"; exit 1;;
esac
