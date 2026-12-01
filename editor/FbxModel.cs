using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// FbxModel.cs - the HafModel Blender's glTF exporter would write of an FBX file it imported (step 6a of the native FBX
// reader, 2026-11-01): FbxImport's scene through the exporter's rules the earlier ports hold - the node tree
// (BlenderExportTree's order: the scene's objects without a parent in creation order, an object's children by name
// (BLI_strcasecmp, stable), the members of a node indexed before it: children, then mesh, then skin, then the node; a
// transform decomposed by VehicleProbe.ExporterTrs), the mesh layout (BlenderExport.MeshPrimitives: the dots per corner sorted
// and made unique per material slot) over the mesh TESSELLATED as Mesh.loop_triangles tessellates it (mesh_tessellate.cc: a
// triangle as is; a quad (0, 1, 2) + (0, 2, 3), or (0, 1, 3) + (1, 2, 3) when is_quad_flip_v3_first_third_fast says the 0-2
// split is folded; an n-gon projected by axis_dominant_v3_to_m3_negate of its Newell normal and ear-clipped by
// BLI_polyfill_calc without beautify), with the corner normals of the POLYGON mesh (VehicleProbe.PolygonCornerNormals)
// carried to the triangles' corners; a mesh datablock shared by objects with the same material slots is written once;
// materials by name in first-use order, each with its fields, textures, images and samplers as FbxMaterials.Export writes
// them (sub-step 6b, numbered at the material's first use as the exporter's traversal numbers them). A mesh object whose
// mesh has no triangle is written as a node without a mesh. Sub-step 6c (FbxArmature): an armature's children are its
// objects by name, then its root bones (joints: bone children in creation order, then the objects parented to the bone by
// name), then the neutral bone a skinned mesh may need; a joint's transform against its parent joint or the armature,
// without normalization or snapping; an object under a bone against the joint under the rest-position rule; a skinned
// mesh hangs from its armature without a transform, its positions, normals, joints and weights through
// BlenderExport.MeshPrimitives with a Skin; the skin (joints depth first, the inverse bind matrices, the neutral bone last)
// is numbered when the first skinned mesh is traversed, after its joints; an armature no mesh uses gets its skin at the
// end. Colour layers: the exporter's colour plan (BlenderExport.ColorPlan) over the mesh's layers as sRGB bytes.
// Proof: tools/fbx_model_drill.sh.
public static class FbxModel
{
    public static HafModel Read(string path) => Build(FbxImport.Read(path));

    /// <summary>The model, or null when the import named a fallback (then `why` says what).</summary>
    public static HafModel Build(FbxImport.Scene s) => Build(s, out _, out _);

    public static HafModel Build(FbxImport.Scene s, out string why) => Build(s, out why, out _);

    static readonly float[] AxisBasisChange = { 1, 0, 0, 0, 0, 0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1 };   // row-major items: (x, y, z) -> (x, z, -y)

    /// <summary>`composed` lists the images whose bytes Blender's exporter encodes anew (a composition, or a TGA saved as
    /// PNG): the drill compares their pixels.</summary>
    public static HafModel Build(FbxImport.Scene s, out string why, out HashSet<int> composed) => Build(s, out why, out composed, out _);

    /// <summary>`reEncoded`: those of `composed` the exporter writes on its happy path (one image saved as a new PNG - a TGA),
    /// not as a composition (tools/fbx-drill/FbxModelDrill.cs holds both to the exporter's own decision).</summary>
    public static HafModel Build(FbxImport.Scene s, out string why, out HashSet<int> composed, out HashSet<int> reEncoded)
        => Build(s, out why, out composed, out reEncoded, false);

    /// <summary>`acceptImportOnly`: build a file whose Scene.ImportOnly names a mesh Blender's glTF export writes otherwise
    /// (the model then holds Blender's IMPORT of it - the Cutter's .fbx door, which says so); else such a file is left to
    /// Blender by name like any other limit.</summary>
    public static HafModel Build(FbxImport.Scene s, out string why, out HashSet<int> composed, out HashSet<int> reEncoded, bool acceptImportOnly)
        => Build(s, out why, out composed, out reEncoded, acceptImportOnly, null);

    /// <summary>The Cutter's .fbx door (FbxConvert): the import's state where Blender's export would differ (Scene.ImportOnly),
    /// and a texture this code cannot write as Blender would LEFT OUT instead of leaving the file to Blender (`dropped`: the
    /// material, the socket and why) - the user picks a replacement. Never held to Blender: the drills use the overloads above.</summary>
    public static HafModel BuildForDoor(FbxImport.Scene s, out string why, out List<(string material, string socket, string why)> dropped)
    {
        dropped = new List<(string, string, string)>();
        return Build(s, out why, out _, out _, true, dropped);
    }

    /// <summary>The door's texture placements (FbxMaterials.Writer.BakePlacement) written into the UVs: every primitive of a
    /// placed material gets uv' = offset + scale * uv on UV set 0 (the colour texture's, and the one a picked texture reads:
    /// FbxConvert.ApplyPicks) and on any other set a written texture reads - what KHR_texture_transform would do at draw
    /// time, with the sampler repeating. `placed` names each material for the report.</summary>
    static void ApplyPlacements(HafModel o, Dictionary<string, double[]> placements, List<string> placed)
    {
        // a new array per primitive: one that another primitive shares - of this material, of another placement or of none -
        // is never moved under it (review of PR #329: the copy made for a shared array was taken AFTER the first move)
        float[] Moved(float[] uv, double[] t)
        {
            if (uv == null) return null;
            var m = (float[])uv.Clone();
            for (int v = 0; v + 1 < m.Length; v += 2) { m[v] = (float)(t[0] + t[2] * uv[v]); m[v + 1] = (float)(t[1] + t[3] * uv[v + 1]); }
            return m;
        }
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        for (int mi = 0; mi < o.Materials.Count; mi++)
        {
            var hm = o.Materials[mi];
            if (!placements.TryGetValue(hm.Name, out var t)) continue;
            // set 0 always: a placement is recorded for a material whose colour texture is not found too (the user's pick
            // reads set 0), and a texture kept in the extensions alone (the specular one) is not among the fields below
            var sets = new HashSet<int> { 0 };
            if (hm.BaseColorTexture >= 0) sets.Add(hm.BaseColorTexCoord);
            if (hm.MetallicRoughnessTexture >= 0) sets.Add(hm.MetallicRoughnessTexCoord);
            if (hm.NormalTexture >= 0) sets.Add(hm.NormalTexCoord);
            if (hm.OcclusionTexture >= 0) sets.Add(hm.OcclusionTexCoord);
            if (hm.EmissiveTexture >= 0) sets.Add(hm.EmissiveTexCoord);
            int prims = 0;
            foreach (var mesh in o.Meshes)
                foreach (var p in mesh.Primitives)
                {
                    if (p.Material != mi) continue;
                    if (sets.Contains(0)) p.Uv0 = Moved(p.Uv0, t);
                    if (sets.Contains(1)) p.Uv1 = Moved(p.Uv1, t);
                    prims++;
                }
            placed.Add(hm.Name + ": repeats " + t[2].ToString("0.###", inv) + " x " + t[3].ToString("0.###", inv)
                + (Math.Abs(t[0]) > 1e-6 || Math.Abs(t[1] - (1.0 - t[3])) > 1e-6 ? ", moved" : "") + " (" + prims + " mesh part(s))");
        }
    }

    static HafModel Build(FbxImport.Scene s, out string why, out HashSet<int> composed, out HashSet<int> reEncoded, bool acceptImportOnly, List<(string material, string socket, string why)> dropped)
    {
        why = s.Fallback; composed = null; reEncoded = null;
        if (why == null && !acceptImportOnly && s.ImportOnly.Count > 0) why = "Blender's glTF export differs from its import on " + string.Join("; ", s.ImportOnly);
        if (why != null) return null;
        var o = new HafModel { Generator = "HAF FbxModel" };
        var writer = new FbxMaterials.Writer(o) { DropUnsupported = dropped != null, BakePlacement = dropped != null };
        string materialWhy = null;
        // ---- the tree: an object's children by name (objects parented to a bone hang from the joint instead)
        var children = new Dictionary<FbxImport.Obj, List<FbxImport.Obj>>();
        foreach (var ob in s.Objects) children[ob] = new List<FbxImport.Obj>();
        foreach (var ob in s.Objects) if (ob.Parent != null && ob.ParentBone == null) children[ob.Parent].Add(ob);
        foreach (var list in children.Values) BlenderExportTree.StableSort(list, (a, b) => BlenderExportTree.StrCaseCmp(a.Name, b.Name));
        var boneObjects = new Dictionary<FbxArmature.Bone, List<FbxImport.Obj>>();
        foreach (var arm in s.Armatures) foreach (var b in arm.Bones) { var l = new List<FbxImport.Obj>(b.ObjectChildren); BlenderExportTree.StableSort(l, (x, y) => BlenderExportTree.StrCaseCmp(x.Name, y.Name)); boneObjects[b] = l; }
        var roots = s.Objects.Where(ob => ob.Parent == null).ToList();
        // ---- the exporter's matrix_world per node (column-major): an object's own (the scene at frame 0); a joint's armature @
        // matrix_local @ basis; an object under a bone moved to rest @ pose.inverted_safe() @ world (the rest-position rule, the
        // pose the frame-0 one) with its descendants
        var jointWorld = new Dictionary<FbxArmature.Bone, float[]>();
        var poseWorld = new Dictionary<FbxArmature.Bone, float[]>();
        var armatureOf = new Dictionary<FbxArmature.Bone, FbxArmature.Armature>();
        foreach (var arm in s.Armatures)
        {
            var armRow = VehicleProbe.ToRowMajor(arm.Obj.World);
            foreach (var b in arm.Bones)
            {
                jointWorld[b] = VehicleProbe.ToColumnMajor(FbxImport.MatMul(FbxImport.MatMul(armRow, VehicleProbe.ToRowMajor(b.MatrixLocal)), AxisBasisChange));
                var pose = s.ExportState != null && s.ExportState.Pose.TryGetValue(b, out var pm) ? pm : b.MatrixLocal;
                poseWorld[b] = VehicleProbe.ToColumnMajor(FbxImport.MatMul(FbxImport.MatMul(armRow, VehicleProbe.ToRowMajor(pose)), AxisBasisChange));
                armatureOf[b] = arm;
            }
        }
        var exportWorld = new Dictionary<FbxImport.Obj, float[]>();
        float[] ExportWorld(FbxImport.Obj ob)
        {
            if (exportWorld.TryGetValue(ob, out var w)) return w;
            float[] result;
            if (ob.ParentBone != null)
            {
                // rest @ (pose.inverted_safe() @ world): the pose the scene's at frame 0 (tree.py, export_rest_position_armature)
                var rest = VehicleProbe.ToRowMajor(jointWorld[ob.ParentBone]);
                var delta = FbxImport.MatMul(VehicleProbe.InvertedSafe(VehicleProbe.ToRowMajor(poseWorld[ob.ParentBone])), VehicleProbe.ToRowMajor(ob.World));
                result = VehicleProbe.ToColumnMajor(FbxImport.MatMul(rest, delta));
            }
            else if (ob.Parent != null && Moved(ob.Parent))
            {
                var parentRest = VehicleProbe.ToRowMajor(ExportWorld(ob.Parent));
                var delta = FbxImport.MatMul(VehicleProbe.InvertedSafe(VehicleProbe.ToRowMajor(ob.Parent.World)), VehicleProbe.ToRowMajor(ob.World));
                result = VehicleProbe.ToColumnMajor(FbxImport.MatMul(parentRest, delta));
            }
            else result = ob.World;
            exportWorld[ob] = result;
            return result;
        }
        bool Moved(FbxImport.Obj ob) => ob.ParentBone != null || (ob.Parent != null && Moved(ob.Parent));
        // ---- meshes, tessellated and laid out, cached per (datablock, material slots) - a skinned mesh per object
        var meshCache = new Dictionary<string, int>();
        var materialIndex = new Dictionary<string, int>();   // Blender material name -> glTF material index (first use)
        int MaterialOf(FbxObject mat)
        {
            if (mat == null) return -1;
            string name = s.MaterialName[mat];
            if (!materialIndex.TryGetValue(name, out int i))
            {
                // gather_material at the material's first use: its textures, images and samplers are numbered here (6b)
                i = o.Materials.Count; materialIndex[name] = i;
                var hm = FbxMaterials.Export(writer, s.MaterialData.Materials[mat], name, out string mw);
                if (hm == null) { if (materialWhy == null) materialWhy = "material '" + name + "': " + mw; hm = new HafMaterial { Name = name, NameAbsent = false }; }
                o.Materials.Add(hm);
            }
            return i;
        }
        // ---- joints, skins
        var jointIndex = new Dictionary<FbxArmature.Bone, int>();
        var skinIndex = new Dictionary<FbxArmature.Armature, int>();
        var neutralIndex = new Dictionary<FbxArmature.Armature, int>();
        var needNeutral = new HashSet<FbxArmature.Armature>();
        var skinUsed = new HashSet<FbxArmature.Armature>();
        int VisitJoint(FbxArmature.Bone b)
        {
            if (jointIndex.TryGetValue(b, out int done)) return done;
            var arm = armatureOf[b];
            var node = new HafNode { Name = b.Name };
            foreach (var c in b.Children) node.Children.Add(VisitJoint(c));
            foreach (var ob in boneObjects[b]) node.Children.Add(Visit(ob));
            var parentWorld = b.Parent != null ? jointWorld[b.Parent] : arm.Obj.World;
            VehicleProbe.ExporterTrs(parentWorld, jointWorld[b], out var t, out var r, out var sc, joint: true);
            if (t != null) node.Translation = new double[] { t[0], t[1], t[2] };
            if (r != null) node.Rotation = new double[] { r[0], r[1], r[2], r[3] };
            if (sc != null) node.Scale = new double[] { sc[0], sc[1], sc[2] };
            int idx = o.Nodes.Count; o.Nodes.Add(node); jointIndex[b] = idx;
            foreach (int c in node.Children) o.Nodes[c].Parent = idx;
            return idx;
        }
        int NeutralNode(FbxArmature.Armature arm)
        {
            if (neutralIndex.TryGetValue(arm, out int done)) return done;
            VehicleProbe.NeutralBone(arm.Obj.World, out var t, out var r, out var sc, out _);
            var node = new HafNode { Name = "neutral_bone" };
            if (t != null) node.Translation = new double[] { t[0], t[1], t[2] };
            if (r != null) node.Rotation = new double[] { r[0], r[1], r[2], r[3] };
            if (sc != null) node.Scale = new double[] { sc[0], sc[1], sc[2] };
            int idx = o.Nodes.Count; o.Nodes.Add(node); neutralIndex[arm] = idx;
            return idx;
        }
        int EnsureSkin(FbxArmature.Armature arm) => EnsureSkinWith(arm, arm.Obj.World);
        /// <summary>`armatureWorld`: the armature's matrix_world the skin is gathered with - at frame 0 for a skin a mesh uses, the
        /// state the sampler left for an unused one (gathered after the animations).</summary>
        int EnsureSkinWith(FbxArmature.Armature arm, float[] armatureWorld)
        {
            if (skinIndex.TryGetValue(arm, out int done)) return done;
            var skin = new HafSkin { Name = arm.Obj.Name, Skeleton = -1 };
            var joints = new List<int>(); var ibm = new List<double>();
            var armRow = VehicleProbe.ToRowMajor(armatureWorld);
            foreach (var b in arm.Bones)
            {
                joints.Add(VisitJoint(b));
                var inv = VehicleProbe.InvertedSafe(FbxImport.MatMul(AxisBasisChange, FbxImport.MatMul(armRow, VehicleProbe.ToRowMajor(b.MatrixLocal))));
                for (int col = 0; col < 4; col++) for (int row = 0; row < 4; row++) ibm.Add(inv[row * 4 + col]);
            }
            if (needNeutral.Contains(arm))
            {
                joints.Add(NeutralNode(arm));
                VehicleProbe.NeutralBone(arm.Obj.World, out _, out _, out _, out var nibm);
                foreach (float v in nibm) ibm.Add(v);
            }
            skin.Joints = joints.ToArray(); skin.InverseBindMatrices = ibm.ToArray();
            int idx = o.Skins.Count; o.Skins.Add(skin); skinIndex[arm] = idx;
            return idx;
        }
        // ---- objects (the exporter's traversal: children, mesh, skin, then the node)
        var indexOf = new Dictionary<FbxImport.Obj, int>();
        var visitOrder = new List<FbxImport.Obj>();   // the vtree's object order (preorder)
        int Visit(FbxImport.Obj ob)
        {
            visitOrder.Add(ob);
            var node = new HafNode { Name = ob.Name };
            foreach (var c in children[ob]) node.Children.Add(Visit(c));
            if (ob.Kind == FbxImport.ObjectKind.Armature) foreach (var b in ob.Armature.Roots) node.Children.Add(VisitJoint(b));
            bool skinned = false;
            if (ob.Mesh != null)
            {
                var tris = Tessellate(ob.Mesh);
                if (tris.Count > 0)
                {
                    var arm = ob.SkinArmature?.Armature;
                    string key = ob.Mesh.Name + "\0" + string.Join("\0", ob.Materials.Select(m => m == null ? "" : s.MaterialName[m])) + (arm != null ? "\0skin:" + ob.Name : "");
                    if (!meshCache.TryGetValue(key, out int mi))
                    {
                        mi = o.Meshes.Count; meshCache[key] = mi;
                        BlenderExport.Skin skin = null;
                        if (arm != null)
                        {
                            var groupJoint = new int[ob.VertexGroups.Count];
                            for (int g = 0; g < groupJoint.Length; g++) groupJoint[g] = arm.Bones.FindIndex(b => b.Name == ob.VertexGroups[g]);
                            skin = new BlenderExport.Skin { ObjectWorld = ob.World, ArmatureWorld = arm.Obj.World, GroupJoint = groupJoint, JointCount = arm.Bones.Count };
                        }
                        o.Meshes.Add(ExportMesh(ob, tris, MaterialOf, skin, out bool neutral));
                        if (arm != null && neutral) needNeutral.Add(arm);
                    }
                    node.Mesh = mi;
                    if (arm != null) { skinned = true; node.Skin = EnsureSkin(arm); skinUsed.Add(arm); }
                }
            }
            if (ob.Kind == FbxImport.ObjectKind.Armature && neutralIndex.TryGetValue(ob.Armature, out int ni)) node.Children.Add(ni);
            if (!skinned)
            {
                float[] parentWorld = ob.ParentBone != null ? jointWorld[ob.ParentBone] : ob.Parent != null ? ExportWorld(ob.Parent) : null;
                VehicleProbe.ExporterTrs(parentWorld, ExportWorld(ob), out var t, out var r, out var sc, joint: ob.ParentBone != null);
                if (t != null) node.Translation = new double[] { t[0], t[1], t[2] };
                if (r != null) node.Rotation = new double[] { r[0], r[1], r[2], r[3] };
                if (sc != null) node.Scale = new double[] { sc[0], sc[1], sc[2] };
            }
            int idx = o.Nodes.Count; o.Nodes.Add(node); indexOf[ob] = idx;
            foreach (int c in node.Children) o.Nodes[c].Parent = idx;
            return idx;
        }
        var scene = new HafScene { Name = "Scene" };
        foreach (var root in roots) scene.Nodes.Add(Visit(root));
        o.Scenes.Add(scene); o.Scene = 0;
        if (materialWhy != null) { why = materialWhy; return null; }
        // ---- animations (6d): the actions sampled as the exporter samples them
        var animations = FbxActions.Export(s, visitOrder, indexOf, jointIndex, out string animationWhy, out var finalState);
        if (animations == null) { why = animationWhy; return null; }
        o.Animations.AddRange(animations);
        // unused skins: armatures no written mesh is skinned to, in creation order, gathered after the animations from the
        // scene the sampler left (tree.py get_unused_skins)
        foreach (var arm in s.Armatures) if (!skinUsed.Contains(arm) && arm.Bones.Count > 0) EnsureSkinWith(arm, finalState != null ? finalState.World[arm.Obj] : arm.Obj.World);
        composed = writer.ComposedImages;
        reEncoded = writer.ReEncodedImages;
        dropped?.AddRange(writer.Dropped);
        s.Placed.Clear();
        if (writer.Placements.Count > 0) ApplyPlacements(o, writer.Placements, s.Placed);
        return o;
    }

    /// <summary>One tessellated triangle: its three corners (indices into the mesh's corner arrays) and its polygon.</summary>
    public struct Tri { public int C0, C1, C2, Face; }

    /// <summary>Mesh.loop_triangles of a polygon mesh (mesh_tessellate.cc), in face order.</summary>
    public static List<Tri> Tessellate(FbxImport.Mesh m) => Tessellate(m.Positions, m.CornerVerts, m.FaceOffsets);

    /// <summary>... of any polygon mesh: its positions, its corners' vertices and each face's first corner (one more entry: the corner count).</summary>
    public static List<Tri> Tessellate(float[] P, int[] cornerVerts, int[] faceOffsets)
    {
        var tris = new List<Tri>();
        int nf = faceOffsets.Length - 1;
        var n1 = new float[3]; var n2 = new float[3];
        for (int f = 0; f < nf; f++)
        {
            int begin = faceOffsets[f], size = faceOffsets[f + 1] - begin;
            if (size == 3) { tris.Add(new Tri { C0 = begin, C1 = begin + 1, C2 = begin + 2, Face = f }); continue; }
            if (size == 4)
            {
                int v0 = cornerVerts[begin], v1 = cornerVerts[begin + 1], v2 = cornerVerts[begin + 2], v3 = cornerVerts[begin + 3];
                if (IsQuadFlipFirstThirdFast(P, v0, v1, v2, v3)) { tris.Add(new Tri { C0 = begin, C1 = begin + 1, C2 = begin + 3, Face = f }); tris.Add(new Tri { C0 = begin + 1, C1 = begin + 2, C2 = begin + 3, Face = f }); }
                else { tris.Add(new Tri { C0 = begin, C1 = begin + 1, C2 = begin + 2, Face = f }); tris.Add(new Tri { C0 = begin, C1 = begin + 2, C2 = begin + 3, Face = f }); }
                continue;
            }
            if (size < 3) continue;
            // the normal, flipped (a positive 2D cross product): Newell from the last corner, normalize_v3, (0, 0, 1) when zero
            float nx = 0f, ny = 0f, nz = 0f;
            int prev = cornerVerts[begin + size - 1] * 3;
            for (int j = 0; j < size; j++)
            {
                int curr = cornerVerts[begin + j] * 3;
                nx = (float)(nx + (float)((float)(P[prev + 1] - P[curr + 1]) * (float)(P[prev + 2] + P[curr + 2])));
                ny = (float)(ny + (float)((float)(P[prev + 2] - P[curr + 2]) * (float)(P[prev] + P[curr])));
                nz = (float)(nz + (float)((float)(P[prev] - P[curr]) * (float)(P[prev + 1] + P[curr + 1])));
                prev = curr;
            }
            VehicleProbe.NormalizeV3(ref nx, ref ny, ref nz);
            if (nx == 0f && ny == 0f && nz == 0f) nz = 1.0f;
            BlenderPolyfill.AxisDominantRows(-nx, -ny, -nz, n1, n2);   // axis_dominant_v3_to_m3_negate
            var proj = new float[2 * size];
            for (int j = 0; j < size; j++)
            {
                int v = cornerVerts[begin + j];
                BlenderPolyfill.ProjectV2(n1, n2, P[3 * v], P[3 * v + 1], P[3 * v + 2], out proj[2 * j], out proj[2 * j + 1]);
            }
            foreach (var t in BlenderPolyfill.Calc(proj, size, 1)) tris.Add(new Tri { C0 = begin + t[0], C1 = begin + t[1], C2 = begin + t[2], Face = f });
        }
        return tris;
    }

    /// <summary>is_quad_flip_v3_first_third_fast: the 0-2 split is folded when the triangles (0, 1, 2) and (0, 3, 2) face the same way.</summary>
    static bool IsQuadFlipFirstThirdFast(float[] P, int v1, int v2, int v3, int v4)
    {
        float d12x = (float)(P[3 * v2] - P[3 * v1]), d12y = (float)(P[3 * v2 + 1] - P[3 * v1 + 1]), d12z = (float)(P[3 * v2 + 2] - P[3 * v1 + 2]);
        float d13x = (float)(P[3 * v3] - P[3 * v1]), d13y = (float)(P[3 * v3 + 1] - P[3 * v1 + 1]), d13z = (float)(P[3 * v3 + 2] - P[3 * v1 + 2]);
        float d14x = (float)(P[3 * v4] - P[3 * v1]), d14y = (float)(P[3 * v4 + 1] - P[3 * v1 + 1]), d14z = (float)(P[3 * v4 + 2] - P[3 * v1 + 2]);
        float ax = (float)((float)(d12y * d13z) - (float)(d12z * d13y)), ay = (float)((float)(d12z * d13x) - (float)(d12x * d13z)), az = (float)((float)(d12x * d13y) - (float)(d12y * d13x));
        float bx = (float)((float)(d14y * d13z) - (float)(d14z * d13y)), by = (float)((float)(d14z * d13x) - (float)(d14x * d13z)), bz = (float)((float)(d14x * d13y) - (float)(d14y * d13x));
        float dot = (float)((float)((float)(ax * bx) + (float)(ay * by)) + (float)(az * bz));
        return dot > 0.0f;
    }

    static HafMesh ExportMesh(FbxImport.Obj ob, List<Tri> tris, Func<FbxObject, int> materialOf, BlenderExport.Skin skin, out bool neutral)
    {
        var m = ob.Mesh; var slots = ob.Materials;
        neutral = false;
        int nt = tris.Count;
        // the polygon mesh's corner normals, then the triangle mesh the layout takes
        var cn = m.CustomNormal != null || m.SharpEdges != null || m.SharpFace.Any(x => x)
            ? VehicleProbe.PolygonCornerNormals(m.Positions, m.CornerVerts, m.FaceOffsets, m.SharpFace, m.SharpEdges, m.CustomNormal)
            : VehicleProbe.PolygonCornerNormals(m.Positions, m.CornerVerts, m.FaceOffsets, m.SharpFace, null, null);
        int nv = m.Positions.Length / 3;
        var r = new BlenderReduce.Result { VertexCount = nv, FaceCount = nt, Positions = m.Positions, Faces = new int[3 * nt], FaceMaterial = new int[nt], FaceSharp = new bool[nt], Edges = new int[0] };
        var triNormals = new float[9 * nt];
        for (int u = 0; u < m.Uv.Count; u++) r.Uv.Add(new float[6 * nt]);
        var colorBytes = new List<byte[]>(); foreach (var _ in m.Colors) colorBytes.Add(new byte[12 * nt]);
        for (int t = 0; t < nt; t++)
        {
            var tri = tris[t];
            int[] corners = { tri.C0, tri.C1, tri.C2 };
            for (int k = 0; k < 3; k++)
            {
                int c = corners[k];
                r.Faces[3 * t + k] = m.CornerVerts[c];
                for (int i = 0; i < 3; i++) triNormals[9 * t + 3 * k + i] = cn[3 * c + i];
                for (int u = 0; u < m.Uv.Count; u++) { r.Uv[u][6 * t + 2 * k] = m.Uv[u].uv[2 * c]; r.Uv[u][6 * t + 2 * k + 1] = m.Uv[u].uv[2 * c + 1]; }
                for (int l = 0; l < m.Colors.Count; l++) for (int i = 0; i < 4; i++) colorBytes[l][12 * t + 4 * k + i] = m.Colors[l].rgba[4 * c + i];
            }
            r.FaceMaterial[t] = m.FaceMaterial != null ? m.FaceMaterial[tri.Face] : 0;
            r.FaceSharp[t] = m.SharpFace[tri.Face];
        }
        for (int l = 0; l < m.Colors.Count; l++) r.Colors.Add((m.Colors[l].name, false, colorBytes[l]));
        r.ActiveColor = m.Colors.Count > 0 ? 0 : -1;
        // the slots the exporter sees: the object's materials (none: every face in slot 0 without a material)
        for (int i = 0; i < Math.Max(1, slots.Count); i++) { r.Slots.Add((i < slots.Count && slots[i] != null ? i : -1, false)); r.SlotAlpha.Add(("OPAQUE", 0.5, 1.0)); }
        if (skin != null && ob.DefNr != null) { r.DefNr = ob.DefNr; r.DefWeight = ob.DefWeight; }
        else if (skin != null) { r.DefNr = new List<int>[nv]; r.DefWeight = new List<float>[nv]; }
        var prims = BlenderExport.MeshPrimitives(r, skin, triNormals);
        var mesh = new HafMesh { Name = m.Name };
        foreach (var p in prims)
        {
            var hp = new HafPrimitive { Mode = 4, VertexCount = p.VertexCount, Positions = p.Positions, Normals = p.Normals, Indices = p.Indices };
            hp.Material = p.MaterialSlot < slots.Count ? materialOf(slots[p.MaterialSlot]) : -1;
            if (p.Uv.Count > 0) hp.Uv0 = p.Uv[0];
            if (p.Uv.Count > 1) hp.Uv1 = p.Uv[1];
            if (p.Uv.Count > 2) hp.UvMore = p.Uv.Skip(2).ToList();
            if (p.Colors.Count > 0) hp.Colors = Rgba(p.Colors[0], p.VertexCount);
            if (p.Colors.Count > 1) hp.ColorMore = p.Colors.Skip(1).Select(c => Rgba(c, p.VertexCount)).ToList();
            if (skin != null) { hp.Joints = p.Joints; hp.Weights = p.Weights; if (p.NeutralBone) neutral = true; }
            mesh.Primitives.Add(hp);
        }
        return mesh;
    }

    /// <summary>A written colour set as the GLB reader gives it back: floats, a normalized short / 65535, a forced set 1.</summary>
    static float[] Rgba(BlenderExport.ColorSet c, int vertices)
    {
        var a = new float[4 * vertices];
        for (int v = 0; v < vertices; v++)
            for (int k = 0; k < 4; k++)
                a[4 * v + k] = c.Forced ? 1f : c.Alpha ? (float)(c.Shorts[4 * v + k] / 65535.0) : k < 3 ? c.Data[3 * v + k] : 1f;
        return a;
    }
}
