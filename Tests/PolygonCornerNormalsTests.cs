using System;
using System.Linq;
using Xunit;

/// <summary>Mesh::corner_normals of a polygon mesh with NO sharp face, NO sharp edge and no custom normals (2026-12-07): Blender's
/// normals_domain() is POINT and every corner takes its vertex's normal (normals_calc_verts). The C# had walked the corner fans,
/// which differs where two sheets touch in one vertex - the Mk I heavy tank's rigid links have one per link, and the export split
/// each. Expected bits printed by Blender 5.1 (corner_normals, use_smooth on every face) for a triangle and a quad sharing only
/// vertex 0.</summary>
public class PolygonCornerNormalsTests
{
    static float H(uint bits) => BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
    static readonly float[] P = { 0, 0, 0, 1, 0.2f, 0.1f, 0.9f, 1, 0.3f, -1, 0.1f, 0.4f, -0.8f, -1, -0.2f, 0.3f, -0.7f, 0.9f };
    static readonly int[] Corners = { 0, 1, 2, 0, 3, 4, 5 }, Offsets = { 0, 3, 7 };

    [Fact]
    public void A_bow_tie_vertex_with_nothing_sharp_takes_its_vertex_normal_at_every_corner_as_Blender()
    {
        var cn = VehicleProbe.PolygonCornerNormals(P, Corners, Offsets, new bool[2], null, null);
        var expected = new[]
        {
            new[] { 0xbe7c5a08u, 0xbcc2bf7du, 0x3f7807aeu }, new[] { 0xbd4157b9u, 0xbe7dc31au, 0x3f77b85du }, new[] { 0xbd4157b9u, 0xbe7dc31au, 0x3f77b85du },
            new[] { 0xbe7c5a08u, 0xbcc2bf7du, 0x3f7807aeu }, new[] { 0xbea4852fu, 0x3d8b97cau, 0x3f71cb82u }, new[] { 0xbea48530u, 0x3d8b97cbu, 0x3f71cb82u },
            new[] { 0xbea48530u, 0x3d8b97cbu, 0x3f71cb82u },
        };
        for (int c = 0; c < 7; c++)
            for (int k = 0; k < 3; k++)
                Assert.Equal(H(expected[c][k]), cn[c * 3 + k]);
    }

    [Fact]
    public void With_a_sharp_face_the_fans_are_walked_and_the_bow_tie_keeps_one_normal_per_sheet()
    {
        var cn = VehicleProbe.PolygonCornerNormals(P, Corners, Offsets, new[] { true, false }, null, null);
        Assert.NotEqual(cn[0 * 3 + 2], cn[3 * 3 + 2]);   // vertex 0 in the triangle and in the quad: two fans, two normals
    }
}
