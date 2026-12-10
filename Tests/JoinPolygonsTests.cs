using System.Collections.Generic;
using System.Linq;
using Xunit;

// BlenderRigAnim.JoinMeshes on polygons (2026-12-09): a direct FBX import keeps its quads, and vehicle_rig's join per bone
// unites them with triangle meshes. Until then the join refused any mesh of polygons by name (it read Faces three by three).
public class JoinPolygonsTests
{
    static float[] Identity() => new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

    static BlenderRigAnim.SceneObject Obj(string name, BlenderRigAnim.MeshData d) => new BlenderRigAnim.SceneObject
    {
        Name = name, Type = "MESH", DataName = name, World = Identity(), Local = Identity(), Mesh = d,
        Props = new[] { new float[3], new[] { 1f, 0f, 0f, 0f }, new[] { 1f, 1f, 1f } },
    };

    [Fact]
    public void A_quad_and_a_triangle_join_with_each_face_keeping_its_corners()
    {
        var quad = new BlenderRigAnim.MeshData
        {
            Vertices = 4, Positions = new float[] { 0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0 }, Faces = new[] { 0, 1, 2, 3 }, PolyStart = new[] { 0, 4 },
            FaceMaterial = new[] { 0 }, FaceSharp = new[] { true }, Edges = new[] { 0, 1, 1, 2, 2, 3, 3, 0 }, Materials = new List<string> { "Steel" },
        };
        quad.UvAll.Add(new float[] { 0, 0, 1, 0, 1, 1, 0, 1 }); quad.Uv = quad.UvAll[0];
        var tri = new BlenderRigAnim.MeshData
        {
            Vertices = 3, Positions = new float[] { 5, 0, 0, 6, 0, 0, 5, 1, 0 }, Faces = new[] { 0, 1, 2 },
            FaceMaterial = new[] { 0 }, FaceSharp = new[] { false }, Edges = new[] { 0, 1, 1, 2, 2, 0 }, Materials = new List<string> { "Paint" },
        };
        tri.UvAll.Add(new float[] { .5f, .5f, .6f, .5f, .5f, .6f }); tri.Uv = tri.UvAll[0];
        var a = Obj("A", quad); var b = Obj("B", tri);
        var s = new BlenderRigAnim.Stage1();
        s.Objects.Add(a); s.Objects.Add(b);

        Assert.Null(BlenderRigAnim.JoinMeshes(s, a, new List<BlenderRigAnim.SceneObject> { a, b }));

        var d = a.Mesh;
        Assert.Equal(7, d.Vertices);
        Assert.Equal(2, d.FaceCount);
        Assert.Equal(new[] { 0, 4, 7 }, d.PolyStart);
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6 }, d.Faces);
        Assert.Equal(new[] { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 4 }, d.Edges);
        Assert.Equal(new[] { 0f, 0f, 1f, 0f, 1f, 1f, 0f, 1f, .5f, .5f, .6f, .5f, .5f, .6f }, d.UvAll[0]);
        Assert.Equal(new[] { "Steel", "Paint" }, d.Materials);
        Assert.Equal(new[] { 0, 1 }, d.FaceMaterial);
        Assert.Equal(new[] { true, false }, d.FaceSharp);
        Assert.Equal(5f, d.Positions[12]);
        Assert.Equal(new[] { "A" }, s.Objects.Select(o => o.Name));
    }

    // mesh_flip_faces (a mirrored object at transform_apply): each face keeps its first corner, the rest run backwards - a quad
    // [0,1,2,3] becomes [0,3,2,1], a triangle [4,5,6] becomes [4,6,5]; the corner data move with their corners (review of #355:
    // the triangle-only flip turned two quads into [0,2,1,3,5,4,6,7])
    [Fact]
    public void A_flip_reverses_each_polygon_after_its_first_corner()
    {
        var d = new BlenderRigAnim.MeshData
        {
            Vertices = 7, Positions = new float[21], Faces = new[] { 0, 1, 2, 3, 4, 5, 6 }, PolyStart = new[] { 0, 4, 7 },
            FaceMaterial = new int[2], CustomNormal = new short[] { 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6 },
        };
        d.UvAll.Add(new float[] { 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6 }); d.Uv = d.UvAll[0];
        Assert.Equal(new[] { 0, 3, 2, 1, 4, 6, 5 }, BlenderRigAnim.FlipFaces(d));
        Assert.Equal(new[] { 0f, 0f, 3f, 3f, 2f, 2f, 1f, 1f, 4f, 4f, 6f, 6f, 5f, 5f }, d.UvAll[0]);
        Assert.Equal(new short[] { 0, 0, 3, 3, 2, 2, 1, 1, 4, 4, 6, 6, 5, 5 }, d.CustomNormal);
    }

    [Fact]
    public void Triangles_alone_stay_a_mesh_of_triangles()
    {
        BlenderRigAnim.MeshData Tri(float x) => new BlenderRigAnim.MeshData
        {
            Vertices = 3, Positions = new float[] { x, 0, 0, x + 1, 0, 0, x, 1, 0 }, Faces = new[] { 0, 1, 2 },
            FaceMaterial = new[] { 0 }, FaceSharp = new[] { false }, Edges = new[] { 0, 1, 1, 2, 2, 0 }, Materials = new List<string> { "Paint" },
        };
        var a = Obj("A", Tri(0)); var b = Obj("B", Tri(5));
        var s = new BlenderRigAnim.Stage1();
        s.Objects.Add(a); s.Objects.Add(b);
        Assert.Null(BlenderRigAnim.JoinMeshes(s, a, new List<BlenderRigAnim.SceneObject> { a, b }));
        Assert.Null(a.Mesh.PolyStart);
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, a.Mesh.Faces);
    }
}
