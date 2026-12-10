using System.Collections.Generic;
using System.Linq;
using Xunit;

public class VehicleRigFbxDirectTests
{
    static float[] Identity() => new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

    static FbxImport.Obj Add(FbxImport.Scene scene, string name, params string[] uvNames)
    {
        var mesh = new FbxImport.Mesh
        {
            Name = name, Positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 },
            CornerVerts = new[] { 0, 1, 2 }, FaceOffsets = new[] { 0, 3 },
            Edges = new[] { 0, 1, 1, 2, 2, 0 },
        };
        foreach (string uv in uvNames) mesh.Uv.Add((uv, new float[] { 0, 0, 1, 0, 0, 1 }));
        var obj = new FbxImport.Obj
        {
            Name = name, Kind = FbxImport.ObjectKind.Mesh, Mesh = mesh,
            World = Identity(), Loc = new float[3], Eul = new float[3], Size = new[] { 1f, 1f, 1f },
        };
        scene.Meshes.Add(mesh); scene.Objects.Add(obj);
        return obj;
    }

    // Blender 5.1 direct FBX import + object.join: HullUV and TrimUV become TWO layers,
    // with zero UVs for the member lacking each layer. Joining by ordinal would silently collapse them.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Differently_named_or_reordered_UV_layers_decline_before_the_ordinal_join(bool reorder)
    {
        var scene = new FbxImport.Scene();
        Add(scene, "Hull", reorder ? new[] { "HullUV", "TrimUV" } : new[] { "HullUV" });
        Add(scene, "Trim", reorder ? new[] { "TrimUV", "HullUV" } : new[] { "TrimUV" });
        string why = BlenderVehicleRig.ImportFbxDirect(scene, new HafModel(), new BlenderRigAnim.Stage1());
        Assert.NotNull(why);
        Assert.Contains("UV layer names", why);
        Assert.Contains("direct FBX import", why);
    }

    [Fact]
    public void Matching_UV_prefixes_and_a_mesh_without_UVs_remain_supported()
    {
        var scene = new FbxImport.Scene();
        Add(scene, "Hull", "HullUV");
        Add(scene, "Trim", "HullUV", "DetailUV");
        Add(scene, "Bare");
        var stage = new BlenderRigAnim.Stage1();
        Assert.Null(BlenderVehicleRig.ImportFbxDirect(scene, new HafModel(), stage));
        Assert.Equal(new[] { 1, 2, 0 }, stage.Objects.Select(o => o.Mesh.UvAll.Count));
    }

    [Fact]
    public void Direct_import_links_children_before_parents_and_preserves_polygon_corner_data()
    {
        var scene = new FbxImport.Scene();
        var parent = Add(scene, "Hull");
        var child = Add(scene, "Panel", "HullUV");
        child.Parent = parent; parent.Children.Add(child);
        var mesh = child.Mesh;
        mesh.Positions = new float[] { 0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0 };
        mesh.CornerVerts = new[] { 0, 1, 2, 3 }; mesh.FaceOffsets = new[] { 0, 4 };
        mesh.Edges = new[] { 0, 1, 1, 2, 2, 3, 3, 0 };
        mesh.EdgeSharpFromFile = new[] { true, false, false, false };
        mesh.CustomNormal = new short[8];
        mesh.Uv[0] = ("HullUV", new float[] { 0, 0, 1, 0, 1, 1, 0, 1 });
        var stage = new BlenderRigAnim.Stage1();
        Assert.Null(BlenderVehicleRig.ImportFbxDirect(scene, new HafModel(), stage));
        Assert.Equal(new[] { "Panel", "Hull" }, stage.Objects.Select(o => o.Name));
        Assert.Same(stage.Objects[1], stage.Objects[0].Parent);
        var imported = stage.Objects[0].Mesh;
        Assert.Equal(new[] { 0, 4 }, imported.PolyStart);
        Assert.Equal(mesh.CornerVerts, imported.Faces);
        Assert.Equal(mesh.Edges, imported.Edges);
        Assert.Equal(mesh.EdgeSharpFromFile, imported.EdgeSharp);
        Assert.Equal(mesh.Uv[0].uv, imported.Uv);
        Assert.NotSame(mesh.Positions, imported.Positions);
        Assert.NotSame(mesh.CornerVerts, imported.Faces);
        Assert.NotSame(mesh.Uv[0].uv, imported.Uv);
        Assert.All(stage.Objects, o => Assert.True(o.EulerXYZ));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_single_mesh_loose_split_preserves_marked_sharp_edges(bool loose)
    {
        var scene = new FbxImport.Scene();
        var obj = Add(scene, "Hull");
        if (loose)
        {
            obj.Mesh.Positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0, 3, 0, 0, 4, 0, 0, 3, 1, 0 };
            obj.Mesh.CornerVerts = new[] { 0, 1, 2, 3, 4, 5 };
            obj.Mesh.FaceOffsets = new[] { 0, 3, 6 };
            obj.Mesh.Edges = new[] { 0, 1, 1, 2, 2, 0, 3, 4, 4, 5, 5, 3 };
        }
        obj.Mesh.EdgeSharpFromFile = Enumerable.Range(0, obj.Mesh.Edges.Length / 2).Select(e => e % 3 == 0).ToArray();
        var argv = Enumerable.Repeat("", 76).ToList();
        argv[0] = "rig"; argv[1] = "tank.fbx"; argv[2] = "tank_Spin.glb";
        argv[6] = "AUTO"; argv[7] = "15"; argv[8] = "-360";
        var stage = BlenderVehicleRig.RunStage1(new HafModel { FbxSource = scene }, BlenderVehicleRig.ParseArgs(argv));
        Assert.Null(stage.Fallback);
        Assert.Equal(loose ? 2 : 1, stage.Objects.Count);
        Assert.All(stage.Objects, o =>
        {
            Assert.NotNull(o.Mesh.EdgeSharp);
            var marked = Enumerable.Range(0, o.Mesh.Edges.Length / 2).Where(e => o.Mesh.EdgeSharp[e]).ToList();
            Assert.Single(marked);
            int e = marked[0], a = o.Mesh.Edges[2 * e], b = o.Mesh.Edges[2 * e + 1];
            Assert.Equal(0f, o.Mesh.Positions[3 * a + 1]);
            Assert.Equal(0f, o.Mesh.Positions[3 * b + 1]);
        });
    }

    [Fact]
    public void Sharp_edges_bound_the_custom_normal_fans_during_loose_separation()
    {
        var positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1 };
        var faces = new[] { 0, 1, 2, 1, 0, 3 }; // normals +Z and +Y, sharing sharp edge 0--1
        var sharp = new HashSet<long> { VehicleProbe.SharpEdgeKey(0, 1) };
        var normals = VehicleProbe.DecodeBMeshCustomNormals(positions, faces, new bool[2], new short[12], sharpEdges: sharp);
        for (int c = 0; c < 6; c++)
        {
            Assert.InRange(normals[3 * c], -1e-6f, 1e-6f);
            Assert.InRange(normals[3 * c + 1], (c < 3 ? 0f : 1f) - 1e-6f, (c < 3 ? 0f : 1f) + 1e-6f);
            Assert.InRange(normals[3 * c + 2], (c < 3 ? 1f : 0f) - 1e-6f, (c < 3 ? 1f : 0f) + 1e-6f);
        }
        var encoded = VehicleProbe.EncodeBMeshCustomNormals(positions, faces, new bool[2], normals, sharpEdges: sharp);
        Assert.Equal(new short[12], encoded); // each corner still agrees with its own face's automatic normal
    }
}
