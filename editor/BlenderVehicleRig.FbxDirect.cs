// BlenderVehicleRig.FbxDirect.cs - vehicle_rig.py's scene after bpy.ops.import_scene.fbx (2026-12-09, user: "port the direct
// import"). The Bake Tests' backend acceptance failed Bredley_Low, a static .fbx tank: the C# read the .fbx as Blender's glTF
// round trip (FbxModel: vertices split at every UV and normal seam, quads triangulated, two edge-only meshes turned into empty
// nodes), while the script imports the .fbx itself (control points welded, polygons kept) - the tread then subdivided 2,508
// vertices against 1,320 and the export held 53,007 triangles against 35,039. The vehicle drill never saw it: its Blender side
// ran on the round trip too (step 6f). FbxImport already holds the direct import (objects in creation order, every mesh as
// control points, polygons, the file's edges after mesh.validate, corner UVs, colours and custom normals, sharp faces and
// edges, the material slots): this builds the stage-1 scene from it, and the stages run on that scene as they run on a glTF's.
// Left by name: an armature (a skinned or animated .fbx is left before this), an object on a bone, a hidden node, a single
// mesh of polygons that the loose-part split would cut, a mesh whose edges
// mesh_calc_edges makes (no Edges list, or one lacking a face edge), incompatible UV layer names across meshes.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BlenderVehicleRig
{
    /// <summary>The import of an .fbx as the script's imp() leaves it, into `s`; null, or why it is Blender's.</summary>
    internal static string ImportFbxDirect(FbxImport.Scene fs, HafModel exported, BlenderRigAnim.Stage1 s)
    {
        if (fs.Fallback != null) return fs.Fallback;
        if (fs.Armatures.Count > 0) return "a direct FBX import with an armature: not modelled";
        // JoinMeshes models the glTF importer's UVMap, UVMap.001, ... by ordinal. A direct FBX import keeps the file's
        // layer names: HullUV on one part and TrimUV on another must become TWO layers at object.join, not one with
        // their corner data concatenated. Prefixes (or no UVs) still agree with an ordinal join; conflicting names or
        // order need Blender until MeshData carries names through every operation and the material export.
        var uvNames = new List<string>();
        foreach (var o in fs.Objects.Where(o => o.Mesh != null))
            for (int i = 0; i < o.Mesh.Uv.Count; i++)
            {
                string name = o.Mesh.Uv[i].name;
                if (i == uvNames.Count) uvNames.Add(name);
                else if (uvNames[i] != name) return "'" + o.Name + "': incompatible UV layer names across meshes in a direct FBX import: not modelled";
            }
        var names = new BlenderNames.Result
        {
            ObjectPool = new BlenderNames.NamePool(), MeshPool = new BlenderNames.NamePool(), ArmaturePool = new BlenderNames.NamePool(),
            CameraPool = new BlenderNames.NamePool(), MaterialPool = new BlenderNames.NamePool(),
        };
        foreach (var o in fs.Objects) names.ObjectPool.Unique(o.Name);
        foreach (var me in fs.Meshes) names.MeshPool.Unique(me.Name);
        foreach (var mt in fs.Materials) names.MaterialPool.Unique(fs.MaterialName[mt]);
        // the materials as the export reads them: Blender's glTF export of this same import (FbxModel), by name - each material
        // of a slot the export writes is one of them (BlenderMaterialExport then takes its images' names as written)
        for (int i = 0; i < exported.Materials.Count; i++) { names.MaterialOf[(-1, i, false)] = exported.Materials[i].Name; names.MaterialsInOrder.Add(exported.Materials[i].Name); }
        s.Names = names;
        var byObj = new Dictionary<FbxImport.Obj, BlenderRigAnim.SceneObject>();
        foreach (var o in fs.Objects)
        {
            if (o.Kind == FbxImport.ObjectKind.Armature) return "'" + o.Name + "': an armature in a direct FBX import: not modelled";
            if (o.ParentBone != null) return "'" + o.Name + "': an object parented to a bone in a direct FBX import: not modelled";
            // obj.hide_viewport = not Visibility (import_fbx.py): a hidden object cannot be selected, so the script's transform_apply,
            // join and split pass it by - not modelled (review of #355)
            var visibility = o.Model?.Props?.Find("Visibility");
            if (visibility != null && visibility.Reals != null && visibility.Reals.Length > 0 && visibility.Reals[0] == 0.0) return "'" + o.Name + "': a hidden node in a direct FBX import: not modelled";
            var so = new BlenderRigAnim.SceneObject { Name = o.Name, Type = o.Kind == FbxImport.ObjectKind.Mesh ? "MESH" : "EMPTY", DataName = o.Mesh?.Name };
            // matrix_world as the import evaluated it; the object's own matrix (BKE_object_to_mat4 of its location, XYZ Euler and
            // scale), its parent the object made before it (creation order is depth first), matrix_parent_inverse the identity
            so.World = (float[])o.World.Clone();
            so.Local = FbxImport.ObjectMatrixEuler(o.Loc, o.Eul, o.Size);
            if (o.ParentInverse != null) return "'" + o.Name + "': a parent inverse in a direct FBX import: not modelled";
            if (o.Parent != null) { if (!byObj.TryGetValue(o.Parent, out var p)) return "'" + o.Name + "': its parent is made after it"; so.Parent = p; }
            BlenderRigAnim.ApplyMat4(so.Local, null, out var loc, out var quat, out var scale);
            so.Props = new[] { loc, quat, scale }; so.EulerXYZ = true;   // the importer's objects rotate in XYZ Euler
            if (o.Mesh != null)
            {
                string why = MeshOfFbx(o, fs, out var d);
                if (why != null) return "'" + o.Name + "': " + why;
                so.Mesh = d;
            }
            byObj[o] = so;
        }
        // scene.objects: build_hierarchy links an object to the collection AFTER its children (post-order), the roots in
        // creation order - Bredley_Low's hull, the parent of every part, comes last
        void Link(FbxImport.Obj o) { foreach (var c in o.Children) Link(c); s.Objects.Add(byObj[o]); }
        foreach (var o in fs.Objects) if (o.Parent == null) Link(o);
        if (s.Objects.Count != fs.Objects.Count) return "an object outside the import's hierarchy";
        Note(s, "a direct FBX import");
        return null;
    }

    /// <summary>`o.matrix_world = m` on an object whose rotation_mode is XYZ (the FBX importer's): BKE_object_apply_mat4 - the
    /// location, the rotation through mat3_normalized_to_quat, the inverted identity delta and quat_to_eulO, the scale (FbxImport.
    /// ApplyMat4's chain) - and BKE_object_to_mat4 of the Euler; the world left as the last evaluation had it until the next update.</summary>
    internal static void SetWorldEuler(BlenderRigAnim.SceneObject o, float[] worldColumnMajor)
    {
        VehicleProbe.Mat4ToLocRotSize(worldColumnMajor, out var l, out var rot, out var sz);
        var quat = FbxImport.MulQtQt(new[] { 1f, -0f, -0f, -0f }, VehicleProbe.Mat3NormalizedToQuat(rot));
        var eul = FbxImport.QuatToEulXYZ(quat);
        var loc = new[] { (float)(l[0] - 0f), (float)(l[1] - 0f), (float)(l[2] - 0f) };
        var size = new[] { (float)(sz[0] / 1f), (float)(sz[1] / 1f), (float)(sz[2] / 1f) };
        o.Props = new[] { loc, quat, size }; o.Local = FbxImport.ObjectMatrixEuler(loc, eul, size);
        o.ParentInverse = null; o.EvalStale = false; o.Dirty = true;
    }

    static string MeshOfFbx(FbxImport.Obj o, FbxImport.Scene fs, out BlenderRigAnim.MeshData d)
    {
        var me = o.Mesh; d = null;
        if (me.Edges == null) return me.EdgesNotModelled;
        int nf = me.FaceCount, nc = me.CornerVerts.Length, nv = me.Positions.Length / 3;
        bool triangles = true;
        for (int f = 0; f < nf && triangles; f++) if (me.FaceOffsets[f + 1] - me.FaceOffsets[f] != 3) triangles = false;
        d = new BlenderRigAnim.MeshData
        {
            Vertices = nv, Positions = (float[])me.Positions.Clone(), Faces = (int[])me.CornerVerts.Clone(),
            PolyStart = triangles ? null : (int[])me.FaceOffsets.Clone(),
            FaceMaterial = me.FaceMaterial != null ? (int[])me.FaceMaterial.Clone() : new int[nf],
            FaceSharp = me.SharpFace != null ? (bool[])me.SharpFace.Clone() : new bool[nf],
            Edges = (int[])me.Edges.Clone(),
            CustomNormal = me.CustomNormal != null ? (short[])me.CustomNormal.Clone() : null,
        };
        foreach (var (_, uv) in me.Uv) d.UvAll.Add((float[])uv.Clone());
        d.Uv = d.UvAll.Count > 0 ? d.UvAll[0] : null;
        foreach (var (name, rgba) in me.Colors) d.Colors.Add((name, false, (byte[])rgba.Clone()));
        d.ActiveColor = d.Colors.Count > 0 ? 0 : -1;
        // sharp_edge: the smoothing layer's flags (ByEdge), with the edges normals_split_custom_set marked, by vertex pair; the
        // attribute exists whenever either wrote it - normals_split_custom_set ensures it even on a mesh of no corners (Bredley's
        // two edge-only curves: an empty sharp_edge beside an empty custom_normal)
        int ne = me.Edges.Length / 2;
        if (me.EdgeSharpFromFile != null || me.CustomNormal != null)
        {
            d.EdgeSharp = new bool[ne];
            for (int e = 0; e < ne; e++)
                d.EdgeSharp[e] = (me.EdgeSharpFromFile != null && me.EdgeSharpFromFile[e]) || (me.SharpEdges != null && me.SharpEdges.Contains(VehicleProbe.SharpEdgeKey(me.Edges[2 * e], me.Edges[2 * e + 1])));
        }
        foreach (var mt in o.Materials ?? me.Materials) d.Materials.Add(mt == null ? null : fs.MaterialName[mt]);
        return null;
    }
}
