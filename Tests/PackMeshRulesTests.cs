using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // The attribute half of "Pack mesh for the game" (editor/PackMeshRules.cs, ninth review 2026-12-26): the row of
    // floats that says two vertices are the same, the arrays of the rebuilt mesh, and the two guards of
    // UniversalBaker.PackForGame. The review planted `u[i].y -> u[i].x` in the row and `cu[i] = u[i]` in the rebuild and
    // nothing failed: only positions were compared by value. Here every component of every attribute has a number of
    // its own, so a line that reads the wrong one, or the wrong vertex, changes a number a test names.
    public class PackMeshRulesTests
    {
        // ---- the row --------------------------------------------------------------------------------------------

        [Fact]
        public void The_row_of_a_vertex_is_every_component_of_every_attribute_in_one_fixed_order()
        {
            // two vertices, forty different numbers, written out by hand on both sides
            var a = new PackMeshRules.Attributes(
                new[] { new Vector3(1f, 2f, 3f), new Vector3(21f, 22f, 23f) },
                new[] { new Vector3(4f, 5f, 6f), new Vector3(24f, 25f, 26f) },
                new[] { new Vector2(7f, 8f), new Vector2(27f, 28f) },
                new[] { new Vector4(9f, 10f, 11f, 12f), new Vector4(29f, 30f, 31f, 32f) },
                new[]
                {
                    new BoneWeight { weight0 = 0.5f, weight1 = 0.25f, weight2 = 0.125f, weight3 = 0.0625f, boneIndex0 = 13, boneIndex1 = 14, boneIndex2 = 15, boneIndex3 = 16 },
                    new BoneWeight { weight0 = 0.75f, weight1 = 0.375f, weight2 = 0.1875f, weight3 = 0.09375f, boneIndex0 = 33, boneIndex1 = 34, boneIndex2 = 35, boneIndex3 = 36 },
                });
            Assert.Equal(20, a.Stride);
            Assert.Equal(new[]
            {
                1f, 2f, 3f,   4f, 5f, 6f,   7f, 8f,   9f, 10f, 11f, 12f,   0.5f, 0.25f, 0.125f, 0.0625f,   13f, 14f, 15f, 16f,
                21f, 22f, 23f,   24f, 25f, 26f,   27f, 28f,   29f, 30f, 31f, 32f,   0.75f, 0.375f, 0.1875f, 0.09375f,   33f, 34f, 35f, 36f,
            }, a.Records());
        }

        // The twenty components of a vertex, in the order of the row above. One vertex and a second that is the same
        // in nineteen of them: the two are NOT copies, whichever the twentieth is. A row that leaves a component out
        // (or reads another in its place) merges them - a dropped uv.y welds the two sides of an atlas tile edge.
        [Theory]
        [InlineData(0, "position.x")] [InlineData(1, "position.y")] [InlineData(2, "position.z")]
        [InlineData(3, "normal.x")] [InlineData(4, "normal.y")] [InlineData(5, "normal.z")]
        [InlineData(6, "uv.x")] [InlineData(7, "uv.y")]
        [InlineData(8, "tangent.x")] [InlineData(9, "tangent.y")] [InlineData(10, "tangent.z")] [InlineData(11, "tangent.w")]
        [InlineData(12, "weight0")] [InlineData(13, "weight1")] [InlineData(14, "weight2")] [InlineData(15, "weight3")]
        [InlineData(16, "boneIndex0")] [InlineData(17, "boneIndex1")] [InlineData(18, "boneIndex2")] [InlineData(19, "boneIndex3")]
        public void Two_vertices_that_differ_in_one_component_only_are_not_copies(int component, string name)
        {
            float[] first = { 1f, 2f, 3f,   4f, 5f, 6f,   7f, 8f,   9f, 10f, 11f, 12f,   0.5f, 0.25f, 0.125f, 0.0625f,   13f, 14f, 15f, 16f };
            float[] second = (float[])first.Clone();
            second[component] = first[component] + 64f;      // a value no other component of the vertex has
            var mesh = Vertices(first, second, first);
            float[] records = mesh.Records();
            // the helper and the row agree on where the component stands (the order is the Fact above)
            var differing = Enumerable.Range(0, 20).Where(i => records[i] != records[20 + i]).ToArray();
            Assert.True(differing.Length == 1 && differing[0] == component, $"{name}: the second row differs from the first at [{string.Join(",", differing)}], expected only at {component}");
            var map = QuadPairing.WeldRecords(records, mesh.Stride, out var kept);
            Assert.True(kept.Length == 2, $"{name}: two vertices that differ only in {name} were merged");
            Assert.Equal(new[] { 0, 1, 0 }, map);            // and the third, equal to the first in all twenty, IS its copy
            Assert.Equal(new[] { 0, 1 }, kept);
        }

        [Fact]
        public void A_channel_that_does_not_cover_the_vertices_is_left_out_of_the_row()
        {
            var v = new[] { new Vector3(1f, 2f, 3f), new Vector3(4f, 5f, 6f) };
            var n = new[] { new Vector3(7f, 8f, 9f), new Vector3(10f, 11f, 12f) };
            var u = new[] { new Vector2(13f, 14f), new Vector2(15f, 16f) };
            var t = new[] { new Vector4(17f, 18f, 19f, 20f), new Vector4(21f, 22f, 23f, 24f) };
            var w = new[] { new BoneWeight { weight0 = 1f, boneIndex0 = 25 }, new BoneWeight { weight0 = 0.5f, weight1 = 0.5f, boneIndex1 = 26 } };

            // Unity answers an EMPTY array for a channel the mesh does not carry
            var bare = new PackMeshRules.Attributes(v, new Vector3[0], new Vector2[0], new Vector4[0], new BoneWeight[0]);
            Assert.Equal(3, bare.Stride);
            Assert.Null(bare.Normals); Assert.Null(bare.Uv); Assert.Null(bare.Tangents); Assert.Null(bare.Weights);
            Assert.Equal(new[] { 1f, 2f, 3f,   4f, 5f, 6f }, bare.Records());

            Assert.Equal(6, new PackMeshRules.Attributes(v, n, null, null, null).Stride);
            Assert.Equal(new[] { 1f, 2f, 3f, 7f, 8f, 9f,   4f, 5f, 6f, 10f, 11f, 12f }, new PackMeshRules.Attributes(v, n, null, null, null).Records());
            Assert.Equal(5, new PackMeshRules.Attributes(v, null, u, null, null).Stride);
            Assert.Equal(new[] { 1f, 2f, 3f, 13f, 14f,   4f, 5f, 6f, 15f, 16f }, new PackMeshRules.Attributes(v, null, u, null, null).Records());
            Assert.Equal(7, new PackMeshRules.Attributes(v, null, null, t, null).Stride);
            Assert.Equal(new[] { 1f, 2f, 3f, 17f, 18f, 19f, 20f,   4f, 5f, 6f, 21f, 22f, 23f, 24f }, new PackMeshRules.Attributes(v, null, null, t, null).Records());
            Assert.Equal(11, new PackMeshRules.Attributes(v, null, null, null, w).Stride);
            Assert.Equal(new[] { 1f, 2f, 3f, 1f, 0f, 0f, 0f, 25f, 0f, 0f, 0f,   4f, 5f, 6f, 0.5f, 0.5f, 0f, 0f, 0f, 26f, 0f, 0f }, new PackMeshRules.Attributes(v, null, null, null, w).Records());

            // a channel of another length than the vertices is not the mesh's: left out, never read past its end
            var odd = new PackMeshRules.Attributes(v, new[] { new Vector3(7f, 8f, 9f) }, u, new Vector4[3], w);
            Assert.Null(odd.Normals); Assert.Null(odd.Tangents);
            Assert.Equal(13, odd.Stride);                    // 3 + the UV's 2 + the weights' 8
            Assert.Equal(26, odd.Records().Length);
            Assert.Throws<ArgumentNullException>(() => new PackMeshRules.Attributes(null, n, u, t, w));
        }

        // ---- the rebuild ----------------------------------------------------------------------------------------

        // Six vertices; attribute k of vertex i is a number no other attribute and no other vertex has. Kept is not
        // the identity and does not start at 0, so "the attribute of vertex i" and "of vertex Kept[i]" always differ.
        [Theory]
        [InlineData("position")] [InlineData("normal")] [InlineData("uv")] [InlineData("tangent")] [InlineData("weights")]
        public void Vertex_i_of_the_rebuilt_mesh_carries_the_attribute_of_vertex_Kept_i(string attribute)
        {
            var source = Numbered(6);
            int[] kept = { 4, 0, 5, 2 };
            var made = source.Rebuild(kept);
            Assert.Equal(4, made.Vertices.Length);
            switch (attribute)
            {
                case "position":
                    Assert.Equal(new[] { "104,204,304", "100,200,300", "105,205,305", "102,202,302" }, Show(made.Vertices));
                    break;
                case "normal":
                    Assert.Equal(new[] { "404,504,604", "400,500,600", "405,505,605", "402,502,602" }, Show(made.Normals));
                    break;
                case "uv":
                    Assert.Equal(new[] { "704,804", "700,800", "705,805", "702,802" }, Show(made.Uv));
                    break;
                case "tangent":
                    Assert.Equal(new[] { "904,1004,1104,1204", "900,1000,1100,1200", "905,1005,1105,1205", "902,1002,1102,1202" }, Show(made.Tangents));
                    break;
                default:
                    Assert.Equal(new[] { "1304/1404/1504/1604 1704/1804/1904/2004", "1300/1400/1500/1600 1700/1800/1900/2000", "1305/1405/1505/1605 1705/1805/1905/2005", "1302/1402/1502/1602 1702/1802/1902/2002" },
                                 made.Weights.Select(Text).ToArray());
                    break;
            }
        }

        [Fact]
        public void The_rebuilt_mesh_carries_the_channels_of_the_source_and_no_other()
        {
            var full = Numbered(3);
            var onlyUv = new PackMeshRules.Attributes(full.Vertices, null, full.Uv, null, null).Rebuild(new[] { 2, 1 });
            Assert.Null(onlyUv.Normals); Assert.Null(onlyUv.Tangents); Assert.Null(onlyUv.Weights);
            Assert.Equal(new[] { "702,802", "701,801" }, Show(onlyUv.Uv));
            Assert.Equal(new[] { "102,202,302", "101,201,301" }, Show(onlyUv.Vertices));
            var noUv = new PackMeshRules.Attributes(full.Vertices, full.Normals, null, full.Tangents, full.Weights).Rebuild(new[] { 1 });
            Assert.Null(noUv.Uv);
            Assert.Equal(new[] { "401,501,601" }, Show(noUv.Normals));
            Assert.Equal(new[] { "901,1001,1101,1201" }, Show(noUv.Tangents));
            Assert.Equal("1301/1401/1501/1601 1701/1801/1901/2001", Text(noUv.Weights[0]));
            Assert.Empty(full.Rebuild(new int[0]).Vertices);
            Assert.Throws<ArgumentNullException>(() => full.Rebuild(null));
        }

        // ---- the row, the kernel and the rebuild together -------------------------------------------------------

        // The two meshes of the Bake Tests row (editor/BakeFeatureTest.cs, "pack rebuilds a mesh of copied vertices" and
        // "pack keeps two vertices in one place apart ..."), built from the same numbers: four flat cells, every
        // triangle on three vertices of its own, each of the ten places with a normal, a UV, a tangent and weights of
        // its own. All copies: 24 vertices become 10, 8 lone triangles become 4 quads. With ONE stored corner whose UV
        // has another V - what the atlas fold (PR #395) writes for a face on a tile edge - that vertex is no copy: 11.
        [Theory]
        [InlineData(false, 10)]
        [InlineData(true, 11)]
        public void Copies_merge_a_corner_with_another_V_does_not_and_every_corner_keeps_all_its_attributes(bool fold, int vertices)
        {
            var source = Cells(fold, out int[] tris);
            Assert.Equal(24, source.Vertices.Length);
            Assert.Equal(8, QuadPairing.GameQuads(24, tris));

            var p = QuadPairing.Pack(24, tris, source.Records(), source.Stride);
            Assert.True(p.Changed);
            Assert.NotNull(p.Kept);
            Assert.Equal(vertices, p.VerticesAfter);
            Assert.Equal(4, p.QuadsAfter);
            Assert.Equal(0, p.NotDrawnAfter);
            if (fold)
            {
                // vertices 1, 4 and 6 stand at (1,0,0); 6 has the other V: 4 is merged into 1, 6 stays
                Assert.Contains(6, p.Kept);
                Assert.DoesNotContain(4, p.Kept);
                Assert.Equal(source.Uv[1].x, source.Uv[6].x);
                Assert.Equal(source.Uv[1].y + 0.25f, source.Uv[6].y);
            }
            else Assert.DoesNotContain(6, p.Kept);

            var made = source.Rebuild(p.Kept);
            Assert.Equal(vertices, made.Vertices.Length);
            // every triangle of the packed mesh has, corner by corner, all five attributes the stored one had
            Assert.Equal(Corners(tris, source), Corners(p.Triangles, made));
            // and the ten places really are told apart by each attribute alone (a mesh of constants would prove nothing)
            Assert.Equal(10, source.Vertices.Distinct().Count());
            Assert.Equal(10, source.Normals.Distinct().Count());
            Assert.Equal(fold ? 11 : 10, source.Uv.Distinct().Count());
            Assert.Equal(10, source.Tangents.Distinct().Count());
            Assert.Equal(10, source.Weights.Select(Text).Distinct().Count());
        }

        // ---- the guards -----------------------------------------------------------------------------------------

        static readonly VertexAttribute[] SkinnedMesh =
            { VertexAttribute.Position, VertexAttribute.Normal, VertexAttribute.Tangent, VertexAttribute.TexCoord0, VertexAttribute.BlendWeight, VertexAttribute.BlendIndices };

        static bool Plain(int blendShapes, IEnumerable<VertexAttribute> carried, int uvSize = 2, int weights = 4, int indices = 4)
        {
            var has = new HashSet<VertexAttribute>(carried);
            return PackMeshRules.Plain(blendShapes, a => has.Contains(a),
                a => !has.Contains(a) ? 0 : a == VertexAttribute.TexCoord0 ? uvSize : a == VertexAttribute.BlendWeight ? weights : a == VertexAttribute.BlendIndices ? indices : 3);
        }

        [Fact]
        public void A_mesh_of_the_channels_the_pack_copies_may_have_its_copies_merged()
        {
            Assert.True(Plain(0, SkinnedMesh));
            Assert.True(Plain(0, new[] { VertexAttribute.Position }));                    // a bare mesh: an absent channel has dimension 0
            Assert.True(Plain(0, SkinnedMesh, uvSize: 2, weights: 4, indices: 4));        // at the limits exactly
            Assert.True(Plain(0, SkinnedMesh, uvSize: 1, weights: 1, indices: 1));
        }

        // (the channel travels as its number and a name: the test runner prints a theory's arguments, and printing a Unity
        // enum asks for an assembly of Unity's that the test project does not carry - the whole test assembly is then skipped)
        [Theory]
        [InlineData((int)VertexAttribute.TexCoord1, "UV set 2")] [InlineData((int)VertexAttribute.TexCoord2, "UV set 3")] [InlineData((int)VertexAttribute.TexCoord3, "UV set 4")]
        [InlineData((int)VertexAttribute.TexCoord4, "UV set 5")] [InlineData((int)VertexAttribute.TexCoord5, "UV set 6")] [InlineData((int)VertexAttribute.TexCoord6, "UV set 7")]
        [InlineData((int)VertexAttribute.TexCoord7, "UV set 8")] [InlineData((int)VertexAttribute.Color, "vertex colours")]
        public void A_mesh_with_a_channel_the_pack_does_not_copy_keeps_its_vertices(int channel, string name)
        {
            var extra = (VertexAttribute)channel;
            Assert.True(!Plain(0, SkinnedMesh.Concat(new[] { extra })), name + " on a skinned mesh: its copies would be merged");
            Assert.True(!Plain(0, new[] { VertexAttribute.Position, extra }), name + " on a bare mesh: its copies would be merged");
        }

        [Fact]
        public void Blend_shapes_a_wide_UV_or_more_than_four_bone_influences_keep_the_vertices_too()
        {
            Assert.False(Plain(1, SkinnedMesh));                                          // blend shapes are not copied
            Assert.False(Plain(0, SkinnedMesh, uvSize: 3));                               // Mesh.uv reads two components of a UV
            Assert.False(Plain(0, SkinnedMesh, uvSize: 4));
            Assert.False(Plain(0, SkinnedMesh, weights: 5));                              // Mesh.boneWeights reads four influences
            Assert.False(Plain(0, SkinnedMesh, indices: 5));
            Assert.False(Plain(0, SkinnedMesh, weights: 8, indices: 8));
        }

        [Fact]
        public void A_piece_the_pack_would_change_but_that_stays_over_the_draw_ceiling_is_left_as_it_is()
        {
            const int ceiling = 16320;                                                    // 255 blocks of 64 quads
            Assert.True(PackMeshRules.StillOverCeiling(true, 16321, ceiling));            // one quad over: the SDK clips, so the stored order stays
            Assert.False(PackMeshRules.StillOverCeiling(true, 16320, ceiling));           // at the ceiling nothing is clipped: the pack is used
            Assert.False(PackMeshRules.StillOverCeiling(true, 1, ceiling));
            Assert.False(PackMeshRules.StillOverCeiling(false, 20000, ceiling));          // a piece the pack leaves alone is not "refused"
            Assert.True(PackMeshRules.StillOverCeiling(true, 11, 10));                    // the ceiling is the caller's number
        }

        // ---- helpers --------------------------------------------------------------------------------------------

        // a mesh from rows of twenty floats, in the order of the row
        static PackMeshRules.Attributes Vertices(params float[][] rows) => new PackMeshRules.Attributes(
            rows.Select(r => new Vector3(r[0], r[1], r[2])).ToArray(),
            rows.Select(r => new Vector3(r[3], r[4], r[5])).ToArray(),
            rows.Select(r => new Vector2(r[6], r[7])).ToArray(),
            rows.Select(r => new Vector4(r[8], r[9], r[10], r[11])).ToArray(),
            rows.Select(r => new BoneWeight { weight0 = r[12], weight1 = r[13], weight2 = r[14], weight3 = r[15],
                                              boneIndex0 = (int)r[16], boneIndex1 = (int)r[17], boneIndex2 = (int)r[18], boneIndex3 = (int)r[19] }).ToArray());

        // `count` vertices; component c (0..19, the order of the row) of vertex i is 100 * (c + 1) + i
        static PackMeshRules.Attributes Numbered(int count) =>
            Vertices(Enumerable.Range(0, count).Select(i => Enumerable.Range(0, 20).Select(c => 100f * (c + 1) + i).ToArray()).ToArray());

        // a vector by its numbers: a failed comparison then prints them (Unity's own ToString asks for an assembly of Unity's
        // that the test project does not carry, and the message would be that exception instead of the values)
        static string N(float f) => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        static string[] Show(Vector3[] a) => a.Select(v => N(v.x) + "," + N(v.y) + "," + N(v.z)).ToArray();
        static string[] Show(Vector2[] a) => a.Select(v => N(v.x) + "," + N(v.y)).ToArray();
        static string[] Show(Vector4[] a) => a.Select(v => N(v.x) + "," + N(v.y) + "," + N(v.z) + "," + N(v.w)).ToArray();

        static string Text(BoneWeight w) => $"{w.weight0:R}/{w.weight1:R}/{w.weight2:R}/{w.weight3:R} {w.boneIndex0}/{w.boneIndex1}/{w.boneIndex2}/{w.boneIndex3}";

        // the Bake Tests row's mesh: the same corners, the same numbers (BakeFeatureTest.cs, Cells)
        static PackMeshRules.Attributes Cells(bool fold, out int[] tris)
        {
            var pv = new List<Vector3>();
            for (int x = 0; x < 4; x++)
                pv.AddRange(new[] { new Vector3(x, 0, 0), new Vector3(x + 1, 0, 0), new Vector3(x, 1, 0), new Vector3(x, 1, 0), new Vector3(x + 1, 0, 0), new Vector3(x + 1, 1, 0) });
            tris = Enumerable.Range(0, pv.Count).ToArray();
            var uvs = pv.Select(p => new Vector2((int)p.x * 3 % 5 * 0.125f, p.y * 0.5f + p.x * 0.03125f)).ToArray();
            if (fold) uvs[6] = new Vector2(uvs[6].x, uvs[6].y + 0.25f);
            return new PackMeshRules.Attributes(pv.ToArray(),
                pv.Select(p => new Vector3(p.y * 0.5f, p.x * 0.125f, 1f)).ToArray(),
                uvs,
                pv.Select(p => new Vector4(1f, p.x * 0.0625f, p.y * 0.25f, (int)p.x % 2 == 0 ? 1f : -1f)).ToArray(),
                pv.Select(p => new BoneWeight { weight0 = 1f - p.x * 0.0625f, weight1 = p.x * 0.0625f, boneIndex0 = (int)p.y, boneIndex1 = p.x > 0f ? 1 - (int)p.y : 0 }).ToArray());
        }

        // the triangles by ALL the attributes of their corners, whatever the order of the triangles and whichever corner leads
        static List<string> Corners(int[] tris, PackMeshRules.Attributes a)
        {
            string At(int v) => $"{a.Vertices[v].x:R},{a.Vertices[v].y:R},{a.Vertices[v].z:R} n{a.Normals[v].x:R},{a.Normals[v].y:R},{a.Normals[v].z:R} u{a.Uv[v].x:R},{a.Uv[v].y:R} " +
                                $"t{a.Tangents[v].x:R},{a.Tangents[v].y:R},{a.Tangents[v].z:R},{a.Tangents[v].w:R} w{Text(a.Weights[v])}";
            var rows = new List<string>();
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                var c = new[] { At(tris[t]), At(tris[t + 1]), At(tris[t + 2]) };
                int low = Array.IndexOf(c, c.OrderBy(x => x, StringComparer.Ordinal).First());
                rows.Add(c[low] + " | " + c[(low + 1) % 3] + " | " + c[(low + 2) % 3]);
            }
            rows.Sort(StringComparer.Ordinal);
            return rows;
        }
    }
}
