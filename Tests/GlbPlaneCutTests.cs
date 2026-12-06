// Plane-cut coverage: CutNodeByPlane partitions WHOLE triangles of one node into _CutA/_CutB children by a
// world-space axis plane, with the island splitter's lossless mechanics (vertex bytes untouched, appended
// index accessors, triangle-preservation check). ExtractPart is the WYSIWYG preview feed — world-space
// positions/triangles — so its bounds are what a UI slider maps onto.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

public class GlbPlaneCutTests
{
    // A connected 4-triangle strip along X: quad (0..1) + quad (1..2) sharing the x=1 edge, all one island.
    static readonly float[] Strip = {
        0f, 0f, 0f,  1f, 0f, 0f,  0f, 1f, 0f,
        1f, 0f, 0f,  1f, 1f, 0f,  0f, 1f, 0f,
        1f, 0f, 0f,  2f, 0f, 0f,  1f, 1f, 0f,
        2f, 0f, 0f,  2f, 1f, 0f,  1f, 1f, 0f
    };

    [Fact]
    public void Cuts_a_connected_strip_into_two_children_by_centroid_side()
    {
        byte[] source = BuildGlb(Strip);
        Assert.False(GlbDisconnectedParts.Split(source).Changed);   // premise: one island, the splitter is helpless here

        var result = GlbDisconnectedParts.CutNodeByPlane(source, 0, 0, 1.0);

        Assert.True(result.Changed);
        Assert.Equal(1, result.NodesSplit);
        Assert.Equal(2, result.ChildPartsCreated);
        Assert.Equal(4, result.SourceTriangles);
        Assert.Equal(4, result.OutputTriangles);

        JObject root = ReadJson(result.Bytes);
        var nodes = (JArray)root["nodes"];
        var parent = (JObject)nodes[0];
        Assert.Null(parent["mesh"]);
        Assert.Equal("Hull_CutA", (string)nodes[1]["name"]);
        Assert.Equal("Hull_CutB", (string)nodes[2]["name"]);

        // Both strip quads have one triangle with centroid below x=1 and one at/above: 2 tris per side,
        // and every CutA triangle's centroid must actually sit at/above the plane.
        Assert.Equal(2, TriangleCount(root, (JObject)nodes[1]));
        Assert.Equal(2, TriangleCount(root, (JObject)nodes[2]));
        Assert.All(TriangleCentroids(root, result.Bytes, (JObject)nodes[1]), c => Assert.True(c >= 1.0));
        Assert.All(TriangleCentroids(root, result.Bytes, (JObject)nodes[2]), c => Assert.True(c < 1.0));

        // Material rides along on every side's primitive.
        var meshes = (JArray)root["meshes"];
        foreach (JObject child in new[] { (JObject)nodes[1], (JObject)nodes[2] })
            Assert.Equal(7, ((JObject)((JArray)((JObject)meshes[child.Value<int>("mesh")])["primitives"])[0]).Value<int>("material"));
    }

    [Fact]
    public void Cut_respects_the_node_world_transform()
    {
        // Same strip, but the node rotates +90 deg about Z: local +X becomes world +Y. A world-space Y plane
        // at 1 must therefore split it 2/2 — a local-space cut on Y would put ALL triangles below (y<=1).
        byte[] source = BuildGlb(Strip, rotationZ90: true);

        var result = GlbDisconnectedParts.CutNodeByPlane(source, 0, 1, 1.0);

        Assert.True(result.Changed);
        JObject root = ReadJson(result.Bytes);
        var nodes = (JArray)root["nodes"];
        Assert.Equal(2, TriangleCount(root, (JObject)nodes[1]));
        Assert.Equal(2, TriangleCount(root, (JObject)nodes[2]));
    }

    [Fact]
    public void A_plane_outside_the_part_changes_nothing()
    {
        byte[] source = BuildGlb(Strip);
        var result = GlbDisconnectedParts.CutNodeByPlane(source, 0, 0, 99.0);
        Assert.False(result.Changed);
        Assert.Equal(0, result.ChildPartsCreated);
        Assert.Contains(result.Warnings, w => w.Contains("every triangle on one side"));
    }

    [Fact]
    public void ExtractPart_reports_world_space_geometry()
    {
        var geo = GlbDisconnectedParts.ExtractPart(BuildGlb(Strip, rotationZ90: true), 0);
        Assert.Equal("Hull", geo.NodeName);
        Assert.Equal(12, geo.Triangles.Length);   // 4 triangles
        // Rotated +90 deg about Z, local X in [0,2] lands in world Y [0,2]; local Y in [0,1] lands in world X [-1,0].
        Assert.Equal(-1.0, geo.Min[0], 3);
        Assert.Equal(0.0, geo.Max[0], 3);
        Assert.Equal(0.0, geo.Min[1], 3);
        Assert.Equal(2.0, geo.Max[1], 3);
    }

    [Fact]
    public void ExtractAll_returns_one_entry_per_mesh_node_matching_ExtractPart()
    {
        // The Workshop preview builds ONE object per mesh-carrying node and keys the row highlight on the node index:
        // the file that started this names all 113 of its nodes the same, so a name-keyed preview lit every part at once.
        byte[] source = BuildGlb(Strip, secondNodeSharesMesh: true);
        var all = GlbDisconnectedParts.ExtractAll(source);
        Assert.Equal(2, all.Count);
        Assert.Equal(new[] { 0, 1 }, all.Select(g => g.NodeIndex).ToArray());
        foreach (var g in all)
        {
            var one = GlbDisconnectedParts.ExtractPart(source, g.NodeIndex);
            Assert.Equal(one.Positions, g.Positions);
            Assert.Equal(one.Triangles, g.Triangles);
            Assert.Equal(one.NodeName, g.NodeName);
        }
        Assert.All(all, g => Assert.Single(g.PrimitiveStart));       // one primitive -> one preview submesh
        Assert.All(all, g => Assert.Equal(3, g.PrimitiveColour[0].Length));
    }

    [Fact]
    public void A_split_fragment_carries_only_its_own_vertices()
    {
        // A split writes its fragments as new INDEX accessors over the parent's untouched POSITION accessor, so a
        // fragment addresses a few vertices inside a buffer holding the whole part. The preview builds one Unity mesh
        // per part and lets RecalculateBounds size it, so uncompacted vertices both waste memory (measured 13x on a
        // real Khalandion split, one 8-vertex fragment holding 65,532) and frame the WHOLE parent when a fragment's
        // row is clicked. (PR 66 review.) The Facing fixture's 7 triangles form 4 disconnected islands.
        byte[] split = GlbDisconnectedParts.Split(BuildGlb(Facing)).Bytes;
        var frags = GlbDisconnectedParts.ExtractAll(split).Where(g => g.NodeName.Contains("_Part_")).ToList();
        Assert.Equal(4, frags.Count);
        Assert.Equal(21, frags.Sum(g => g.Triangles.Length / 3) * 3);   // every triangle of the parent, once
        foreach (var f in frags)
        {
            // the fixture shares no vertex between its triangles, so a compact fragment holds exactly its own corners
            Assert.Equal(f.Triangles.Length, f.Positions.Length / 3);
            Assert.All(f.Triangles, i => Assert.InRange(i, 0, f.Positions.Length / 3 - 1));
            for (int a = 0; a < 3; a++)
            {
                double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                for (int v = 0; v < f.Positions.Length / 3; v++) { lo = Math.Min(lo, f.Positions[v * 3 + a]); hi = Math.Max(hi, f.Positions[v * 3 + a]); }
                Assert.Equal(lo, f.Min[a], 4);   // the vertex buffer's own extent IS the fragment's extent, so what
                Assert.Equal(hi, f.Max[a], 4);   // Unity measures with RecalculateBounds agrees with PartGeometry
            }
        }
    }

    [Fact]
    public void Morph_weight_animation_retargets_to_both_cut_children()
    {
        byte[] source = BuildGlb(Strip, withWeightAnimation: true);
        JObject root = ReadJson(GlbDisconnectedParts.CutNodeByPlane(source, 0, 0, 1.0).Bytes);
        var channels = (JArray)root["animations"][0]["channels"];
        Assert.Equal(new[] { 1, 2 }, channels.Select(c => c["target"].Value<int>("node")).OrderBy(n => n).ToArray());
        Assert.All(channels, c => Assert.Equal("weights", (string)c["target"]["path"]));
    }

    [Fact]
    public void A_second_node_sharing_the_mesh_is_warned_about_and_keeps_the_original()
    {
        byte[] source = BuildGlb(Strip, secondNodeSharesMesh: true);
        var result = GlbDisconnectedParts.CutNodeByPlane(source, 0, 0, 1.0);
        Assert.True(result.Changed);
        Assert.Contains(result.Warnings, w => w.Contains("shares the cut mesh"));
        JObject root = ReadJson(result.Bytes);
        var nodes = (JArray)root["nodes"];
        var twin = nodes.OfType<JObject>().First(n => (string)n["name"] == "Twin");
        Assert.Equal(0, twin.Value<int>("mesh"));   // still the original, uncut mesh
    }

    // Facing-cut fixture: 7 disconnected triangles — 2 horizontal at y=0 (hull bottom), 2 horizontal at y=2
    // (deck), 2 vertical at x=5 (bow plating), 1 tilted exactly 30 deg from level at y=5 (cambered deck edge).
    static readonly float[] Facing = {
        0f, 0f, 0f,  1f, 0f, 0f,  0f, 0f, 1f,
        1f, 0f, 0f,  1f, 0f, 1f,  0f, 0f, 1f,
        0f, 2f, 0f,  1f, 2f, 0f,  0f, 2f, 1f,
        1f, 2f, 0f,  1f, 2f, 1f,  0f, 2f, 1f,
        5f, 0f, 0f,  5f, 1f, 0f,  5f, 0f, 1f,
        5f, 1f, 0f,  5f, 1f, 1f,  5f, 0f, 1f,
        0f, 5f, 0f,  1f, 5f, 0f,  0f, 5.57735f, 1f
    };

    [Fact]
    public void Facing_cut_partitions_by_surface_orientation()
    {
        byte[] source = BuildGlb(Facing);

        // Tilt limit 45: both horizontal quads AND the 30-deg face are "level"; the vertical wall is not.
        var result = GlbDisconnectedParts.CutNodeByFacing(source, 0, 1, 45.0, -10.0);
        Assert.True(result.Changed);
        JObject root = ReadJson(result.Bytes);
        var nodes = (JArray)root["nodes"];
        Assert.Equal(5, TriangleCount(root, (JObject)nodes[1]));   // _CutA: 2 bottom + 2 top + tilted
        Assert.Equal(2, TriangleCount(root, (JObject)nodes[2]));   // _CutB: the vertical wall

        // Tilt limit 20: the 30-deg face now counts as steep.
        root = ReadJson(GlbDisconnectedParts.CutNodeByFacing(source, 0, 1, 20.0, -10.0).Bytes);
        nodes = (JArray)root["nodes"];
        Assert.Equal(4, TriangleCount(root, (JObject)nodes[1]));
        Assert.Equal(3, TriangleCount(root, (JObject)nodes[2]));
    }

    [Fact]
    public void Facing_floor_keeps_low_horizontal_surfaces_out_of_CutA()
    {
        // Floor at y=1: the equally-horizontal bottom (y=0) stays in _CutB — the hull-bottom case.
        byte[] source = BuildGlb(Facing);
        var result = GlbDisconnectedParts.CutNodeByFacing(source, 0, 1, 45.0, 1.0);
        JObject root = ReadJson(result.Bytes);
        var nodes = (JArray)root["nodes"];
        Assert.Equal(3, TriangleCount(root, (JObject)nodes[1]));   // top quad + tilted face
        Assert.Equal(4, TriangleCount(root, (JObject)nodes[2]));   // bottom quad + wall
    }

    // ---- boundary precision (review P2, 2026-09-13): the preview classifies ExtractPart's FLOAT positions;
    // the writer must judge the SAME rounding, or boundary faces flip sides between screen and file. A node
    // translation of double 0.1 is the trap: its float rounds ABOVE it (0.10000000149 > 0.1). ----

    [Fact]
    public void Writer_agrees_with_the_float_preview_at_an_exact_boundary_plane()
    {
        // Everything shows yellow in the preview (all float centroids >= the float minimum), so the cut must
        // REFUSE as one-sided. The unsnapped writer put the bottom face's double centroid (0.1) below the
        // float plane (0.10000000149) and split what the preview showed as uncuttable. The fixture must have
        // a FLAT face at the exact minimum (Facing's bottom quad) — the Strip's sloped centroids never touch
        // the boundary and would pass either way.
        byte[] source = BuildGlb(Facing, translationY: 0.1);
        var geo = GlbDisconnectedParts.ExtractPart(source, 0);
        var result = GlbDisconnectedParts.CutNodeByPlane(source, 0, 1, geo.Min[1]);
        Assert.False(result.Changed);
        Assert.Contains(result.Warnings, w => w.Contains("every triangle on one side"));
    }

    [Fact]
    public void Facing_floor_at_zero_percent_includes_the_bottom_face()
    {
        // "Only above: 0%" = floor at the part's float minimum — the WHOLE part must be judged by facing
        // alone. The unsnapped writer excluded the lowest horizontal face (double 0.1 < float min).
        byte[] source = BuildGlb(Facing, translationY: 0.1);
        var geo = GlbDisconnectedParts.ExtractPart(source, 0);
        var result = GlbDisconnectedParts.CutNodeByFacing(source, 0, 1, 45.0, geo.Min[1]);
        Assert.True(result.Changed);
        JObject root = ReadJson(result.Bytes);
        var nodes = (JArray)root["nodes"];
        Assert.Equal(5, TriangleCount(root, (JObject)nodes[1]));   // 2 bottom + 2 top + tilted — bottom INCLUDED
        Assert.Equal(2, TriangleCount(root, (JObject)nodes[2]));   // the vertical wall only
    }

    // ---- NESTED PARENT (2026-09-14): the transform lives on the PARENT, the cut node is its child ----

    [Fact]
    public void Cut_composes_the_parent_chain_not_just_the_node()
    {
        // Root: translation (0,0,5) + rotation Z90; Hull (node 1) untransformed. Local +X becomes world +Y through
        // the PARENT, so a world-space Y plane at 1 splits the strip 2/2 — a cut that read only the node's own
        // (identity) transform would put every triangle below y=1 and change nothing.
        byte[] source = BuildGlb(Strip, underParent: true);

        var result = GlbDisconnectedParts.CutNodeByPlane(source, 1, 1, 1.0);

        Assert.True(result.Changed);
        JObject root = ReadJson(result.Bytes);
        var nodes = (JArray)root["nodes"];
        Assert.Equal("Root", (string)nodes[0]["name"]);
        Assert.Equal(2, TriangleCount(root, (JObject)nodes[2]));   // Hull_CutA
        Assert.Equal(2, TriangleCount(root, (JObject)nodes[3]));   // Hull_CutB
    }

    [Fact]
    public void ExtractPart_bounds_include_the_parent_translation_and_rotation()
    {
        var geo = GlbDisconnectedParts.ExtractPart(BuildGlb(Strip, underParent: true), 1);
        Assert.Equal("Hull", geo.NodeName);
        // rotated by the parent: local X [0,2] -> world Y [0,2], local Y [0,1] -> world X [-1,0]; translated: Z = 5
        Assert.Equal(-1.0, geo.Min[0], 3);
        Assert.Equal(0.0, geo.Max[0], 3);
        Assert.Equal(0.0, geo.Min[1], 3);
        Assert.Equal(2.0, geo.Max[1], 3);
        Assert.Equal(5.0, geo.Min[2], 3);
        Assert.Equal(5.0, geo.Max[2], 3);
    }

    // ---- ANY-ANGLE PLANE (2026-12-05, the angled propeller shaft: "I can currently only cut on a X, Y or Z axis") ----

    [Fact]
    public void A_diagonal_plane_takes_what_no_axis_plane_at_that_place_takes()
    {
        // Strip centroids (x,y): (1/3,1/3) (2/3,2/3) (4/3,1/3) (5/3,2/3). Along (1,1)/sqrt2 they sit at 0.47 0.94 1.18 1.65,
        // so a diagonal plane at 0.8 takes three; the X plane at 0.8 takes the two right-hand ones.
        byte[] source = BuildGlb(Strip);
        double r = Math.Sqrt(0.5);
        var diag = GlbDisconnectedParts.CutNodeByPlane(source, 0, new[] { 1.0, 1.0, 0.0 }, 0.8);   // not unit on purpose: the cut normalises
        JObject root = ReadJson(diag.Bytes); var nodes = (JArray)root["nodes"];
        Assert.Equal(3, TriangleCount(root, (JObject)nodes[1]));
        Assert.Equal(1, TriangleCount(root, (JObject)nodes[2]));
        root = ReadJson(GlbDisconnectedParts.CutNodeByPlane(source, 0, 0, 0.8).Bytes); nodes = (JArray)root["nodes"];
        Assert.Equal(2, TriangleCount(root, (JObject)nodes[1]));   // premise: the axis plane at the same value differs
        Assert.Contains("(0.707, 0.707, 0)", diag.Details[0]);
        Assert.Equal(r, GlbDisconnectedParts.UnitVector(new[] { 3.0, 3.0, 0.0 })[0], 15);
        Assert.Throws<ArgumentException>(() => GlbDisconnectedParts.CutNodeByPlane(source, 0, new[] { 0.0, 0.0, 0.0 }, 0.8));
    }

    [Fact]
    public void A_normal_along_a_world_axis_writes_the_axis_cut_byte_for_byte()
    {
        byte[] source = BuildGlb(Facing, translationY: 0.1);
        for (int axis = 0; axis < 3; axis++)
        {
            var geo = GlbDisconnectedParts.ExtractPart(source, 0);
            var n = new double[3]; n[axis] = 1;
            foreach (double plane in new[] { geo.Min[axis], (geo.Min[axis] + geo.Max[axis]) / 2, 1.0, 2.0 })
            {
                var byAxis = GlbDisconnectedParts.CutNodeByPlane(source, 0, axis, plane);
                var byNormal = GlbDisconnectedParts.CutNodeByPlane(source, 0, n, plane);
                Assert.Equal(byAxis.Changed, byNormal.Changed);
                if (byAxis.Changed) Assert.Equal(byAxis.Bytes, byNormal.Bytes);
            }
        }
    }

    [Fact]
    public void The_preview_rule_and_the_writer_agree_on_a_tilted_plane_including_its_ends()
    {
        // ExtractPart's float positions through PlaneSideA (the preview) against the written _CutA, for tilted normals, a
        // parent chain and the 0.1 translation whose float rounds above its double; at 0 % every face shows yellow and
        // the writer must refuse, as it does for the axis cut.
        foreach (byte[] source in new[] { BuildGlb(Facing, translationY: 0.1), BuildGlb(Strip, underParent: true) })
        {
            int node = ((JArray)ReadJson(source)["nodes"]).Count - 1;
            var geo = GlbDisconnectedParts.ExtractPart(source, node);
            foreach (double[] baseDir in new[] { new[] { 0.0, 1.0, 0.0 }, new[] { 1.0, 0.0, 0.0 }, new[] { 0.3, 0.8, -0.5 } })
                foreach (var (leanA, leanB) in new[] { (0.0, 0.0), (30.0, 0.0), (-17.5, 41.0), (90.0, 0.0) })
                {
                    double[] n = WorkshopRules.LeanNormal(baseDir, leanA, leanB, out _, out _);
                    GlbDisconnectedParts.ProjectedRange(geo.Positions, geo.Triangles, n, out double lo, out double hi);
                    foreach (double pct in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
                    {
                        double plane = lo + (hi - lo) * pct;
                        int shown = 0;
                        for (int t = 0; t < geo.Triangles.Length; t += 3)
                        {
                            int a = geo.Triangles[t] * 3, b = geo.Triangles[t + 1] * 3, c = geo.Triangles[t + 2] * 3;
                            float[] p = geo.Positions;
                            if (GlbDisconnectedParts.PlaneSideA(p[a], p[a + 1], p[a + 2], p[b], p[b + 1], p[b + 2], p[c], p[c + 1], p[c + 2], n, plane)) shown++;
                        }
                        var result = GlbDisconnectedParts.CutNodeByPlane(source, node, n, plane);
                        int total = geo.Triangles.Length / 3;
                        if (pct == 0.0) Assert.Equal(total, shown);   // 0 % sits ON the lowest centroid, by the same arithmetic: every face shows yellow
                        if (shown == 0 || shown == total) { Assert.False(result.Changed); continue; }
                        Assert.True(result.Changed);
                        JObject root = ReadJson(result.Bytes); var nodes = (JArray)root["nodes"];
                        var cutA = nodes.OfType<JObject>().Single(x => ((string)x["name"]).EndsWith("_CutA"));
                        Assert.Equal(shown, TriangleCount(root, cutA));
                    }
                }
        }
    }

    [Fact]
    public void The_lowest_preview_centroid_stays_yellow_in_the_writer()
    {
        byte[] source = BuildGlb(Strip);
        var geo = GlbDisconnectedParts.ExtractPart(source, 0);
        // A unit direction rounded slightly long, as can happen after LeanNormal.
        double[] normal = { 0.6000000000000001, 0.8000000000000002, 0.0 };
        GlbDisconnectedParts.ProjectedRange(geo.Positions, geo.Triangles, normal, out double lo, out _);
        Assert.False(GlbDisconnectedParts.CutNodeByPlane(source, 0, normal, lo).Changed);
    }

    [Fact]
    public void The_long_axis_depends_on_the_surface_even_with_only_one_or_two_triangles()
    {
        float[] positions = { 0f, 0f, 0f, 4f, 0f, 0f, 0f, 1f, 0f, 4f, 1f, 0f };
        foreach (int[] triangles in new[] { new[] { 0, 1, 2, 1, 3, 2 }, new[] { 0, 1, 3, 0, 3, 2 } })
        {
            double[] axis = GlbDisconnectedParts.LongAxis(positions, triangles);
            Assert.Equal(1.0, axis[0], 12);
            Assert.Equal(0.0, axis[1], 12);
        }
        double[] single = GlbDisconnectedParts.LongAxis(positions, new[] { 0, 1, 2 });
        Assert.NotNull(single);
        Assert.InRange(single[0], 0.99, 1.0);
    }

    [Fact]
    public void The_long_axis_follows_a_part_lying_at_an_angle()
    {
        // a 20 x 1 strip of 20 quads, turned 30 degrees about Z and lifted: the long axis is (cos30, sin30, 0), sign positive
        var pos = new List<float>(); var tris = new List<int>();
        double ang = 30 * Math.PI / 180, ca = Math.Cos(ang), sa = Math.Sin(ang);
        void V(double x, double y) { pos.Add((float)(x * ca - y * sa + 4)); pos.Add((float)(x * sa + y * ca - 2)); pos.Add(7f); }
        for (int i = 0; i <= 20; i++) { V(i, 0); V(i, 1); }
        for (int i = 0; i < 20; i++) { int a = i * 2; tris.AddRange(new[] { a, a + 2, a + 1, a + 2, a + 3, a + 1 }); }
        double[] axis = GlbDisconnectedParts.LongAxis(pos.ToArray(), tris.ToArray());
        double angle = Math.Acos(Math.Min(1, axis[0] * ca + axis[1] * sa)) * 180 / Math.PI;
        Assert.InRange(angle, 0, 0.5);
        Assert.Equal(1.0, axis[0] * axis[0] + axis[1] * axis[1] + axis[2] * axis[2], 12);
        // the same strip listed backwards gives the same direction, not its opposite
        var rev = new List<int>(); for (int t = tris.Count - 3; t >= 0; t -= 3) rev.AddRange(new[] { tris[t], tris[t + 1], tris[t + 2] });
        double[] again = GlbDisconnectedParts.LongAxis(pos.ToArray(), rev.ToArray());
        Assert.True(axis[0] * again[0] + axis[1] * again[1] + axis[2] * again[2] > 0.999999);
        Assert.Null(GlbDisconnectedParts.LongAxis(new[] { 0f, 0f, 0f, 1f, 0f, 0f, 2f, 0f, 0f }, new[] { 0, 1, 2 }));   // no area, no axis
    }

    [Fact]
    public void Lean_tips_the_normal_toward_the_named_directions()
    {
        double r = Math.Sqrt(0.5);
        double[] n = WorkshopRules.LeanNormal(new[] { 1.0, 0, 0 }, 45, 0, out string a, out string b);
        Assert.Equal(("toward Y", "toward Z"), (a, b));
        Assert.Equal(r, n[0], 12); Assert.Equal(r, n[1], 12); Assert.Equal(0, n[2], 12);
        n = WorkshopRules.LeanNormal(new[] { 0, 1.0, 0 }, 0, 90, out a, out b);
        Assert.Equal(("toward X", "toward Z"), (a, b));
        Assert.Equal(0, n[0], 12); Assert.Equal(0, n[1], 12); Assert.Equal(1, n[2], 12);
        Assert.Equal(new[] { 0.0, 0, 1 }, WorkshopRules.LeanNormal(new[] { 0, 0, 1.0 }, 0, 0, out a, out b));
        Assert.Equal(("toward X", "toward Y"), (a, b));
        // a long axis lying level: leaning A tips it up, the base comes back at 0/0, and every result is a unit vector
        double[] shaft = { 0.8, 0, 0.6 };
        n = WorkshopRules.LeanNormal(shaft, 0, 0, out a, out b);
        Assert.Equal(("up / down", "sideways"), (a, b));
        for (int i = 0; i < 3; i++) Assert.Equal(shaft[i], n[i], 12);
        n = WorkshopRules.LeanNormal(shaft, 30, 0, out _, out _);
        Assert.Equal(0.5, n[1], 12);
        foreach (var (x, y) in new[] { (12.0, -80.0), (-90.0, 33.0), (61.0, 61.0) })
        {
            n = WorkshopRules.LeanNormal(new[] { 0.1, 0.99, 0.2 }, x, y, out a, out _);
            Assert.Equal("toward Z", a);   // nearly vertical: up is no lean direction
            Assert.Equal(1.0, n[0] * n[0] + n[1] * n[1] + n[2] * n[2], 12);
        }
    }

    [Fact]
    public void A_tilted_cut_has_its_own_identity_and_an_axis_cut_keeps_the_old_one()
    {
        string old = WorkshopRules.CutSettings(28, 0, 1, 0.3, 45);
        Assert.Equal(old, WorkshopRules.CutSettings(28, 0, 1, 0.3, 45, null));
        string tilted = WorkshopRules.CutSettings(28, 0, 3, 0.3, 45, new[] { 0.6, 0.8, 0.0 });
        Assert.StartsWith("cut;node=28;rule=0;axis=3;", tilted);
        Assert.EndsWith(";n=0.6,0.8,0", tilted);
        Assert.NotEqual(tilted, WorkshopRules.CutSettings(28, 0, 3, 0.3, 45, new[] { 0.6, 0.8, 1e-17 }));
    }

    // ---- helpers (the GlbDisconnectedPartsTests builder, plus rotation / shared-node options) ----

    // `underParent` (2026-09-14): the mesh node becomes the CHILD of a root carrying translation (0,0,5) + rotation
    // Z90, so the cut/extract must compose the parent chain. Every earlier fixture was a root node — reversing
    // `Mul(world, local)` or dropping the chain walk passed all of them (the project's own "drill hierarchy features
    // with NESTED sources" lesson, Bare .parent= drops roots, 2026-09-03).
    static byte[] BuildGlb(float[] positions, bool withWeightAnimation = false, bool rotationZ90 = false, bool secondNodeSharesMesh = false, double translationY = 0, bool underParent = false)
    {
        var bin = new List<byte>();
        foreach (float f in positions) bin.AddRange(BitConverter.GetBytes(f));
        int vertexCount = positions.Length / 3;
        int indexOffset = bin.Count;
        for (ushort i = 0; i < vertexCount; i++) bin.AddRange(BitConverter.GetBytes(i));
        while ((bin.Count & 3) != 0) bin.Add(0);

        double[] mins = { double.MaxValue, double.MaxValue, double.MaxValue };
        double[] maxs = { double.MinValue, double.MinValue, double.MinValue };
        for (int i = 0; i < vertexCount; i++)
            for (int a = 0; a < 3; a++)
            { mins[a] = Math.Min(mins[a], positions[i * 3 + a]); maxs[a] = Math.Max(maxs[a], positions[i * 3 + a]); }

        var hull = new JObject { ["name"] = "Hull", ["mesh"] = 0 };
        if (rotationZ90)   // +90 deg about Z: quaternion (0, 0, sin45, cos45)
            hull["rotation"] = new JArray(0.0, 0.0, Math.Sqrt(0.5), Math.Sqrt(0.5));
        if (translationY != 0)
            hull["translation"] = new JArray(0.0, translationY, 0.0);
        var nodes = new JArray { hull };
        var sceneNodes = new JArray(0);
        if (underParent)
        {
            // root at index 0, hull becomes index 1; the root carries the transform, the hull stays untransformed
            var root0 = new JObject { ["name"] = "Root", ["translation"] = new JArray(0.0, 0.0, 5.0),
                                      ["rotation"] = new JArray(0.0, 0.0, Math.Sqrt(0.5), Math.Sqrt(0.5)), ["children"] = new JArray(1) };
            nodes = new JArray { root0, hull };
        }
        if (secondNodeSharesMesh)
        {
            nodes.Add(new JObject { ["name"] = "Twin", ["mesh"] = 0, ["translation"] = new JArray(0.0, 0.0, 5.0) });
            sceneNodes.Add(1);
        }

        var root = new JObject
        {
            ["asset"] = new JObject { ["version"] = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new JArray { new JObject { ["nodes"] = sceneNodes } },
            ["nodes"] = nodes,
            ["meshes"] = new JArray {
                new JObject {
                    ["name"] = "HullMesh",
                    ["primitives"] = new JArray {
                        new JObject {
                            ["attributes"] = new JObject { ["POSITION"] = 0 },
                            ["indices"] = 1,
                            ["material"] = 7
                        }
                    }
                }
            },
            ["accessors"] = new JArray {
                new JObject { ["bufferView"] = 0, ["componentType"] = 5126, ["count"] = vertexCount, ["type"] = "VEC3",
                              ["min"] = new JArray(mins[0], mins[1], mins[2]), ["max"] = new JArray(maxs[0], maxs[1], maxs[2]) },
                new JObject { ["bufferView"] = 1, ["componentType"] = 5123, ["count"] = vertexCount, ["type"] = "SCALAR" }
            },
            ["bufferViews"] = new JArray {
                new JObject { ["buffer"] = 0, ["byteOffset"] = 0, ["byteLength"] = indexOffset },
                new JObject { ["buffer"] = 0, ["byteOffset"] = indexOffset, ["byteLength"] = vertexCount * 2 }
            },
            ["buffers"] = new JArray { new JObject { ["byteLength"] = bin.Count } }
        };

        if (withWeightAnimation)
        {
            int timeOffset = bin.Count;
            bin.AddRange(BitConverter.GetBytes(0f)); bin.AddRange(BitConverter.GetBytes(1f));
            ((JArray)root["bufferViews"]).Add(new JObject { ["buffer"] = 0, ["byteOffset"] = timeOffset, ["byteLength"] = 8 });
            ((JArray)root["accessors"]).Add(new JObject { ["bufferView"] = 2, ["componentType"] = 5126, ["count"] = 2, ["type"] = "SCALAR", ["min"] = new JArray(0f), ["max"] = new JArray(1f) });
            ((JArray)root["accessors"]).Add(new JObject { ["bufferView"] = 2, ["componentType"] = 5126, ["count"] = 2, ["type"] = "SCALAR" });
            root["animations"] = new JArray {
                new JObject {
                    ["samplers"] = new JArray { new JObject { ["input"] = 2, ["output"] = 3, ["interpolation"] = "LINEAR" } },
                    ["channels"] = new JArray { new JObject { ["sampler"] = 0, ["target"] = new JObject { ["node"] = 0, ["path"] = "weights" } } }
                }
            };
            ((JObject)root["buffers"][0])["byteLength"] = bin.Count;
        }

        return WriteGlb(root, bin.ToArray());
    }

    static int TriangleCount(JObject root, JObject node)
    {
        var mesh = (JObject)((JArray)root["meshes"])[node.Value<int>("mesh")];
        int count = 0;
        foreach (JObject primitive in ((JArray)mesh["primitives"]).OfType<JObject>())
            count += ((JArray)root["accessors"])[primitive.Value<int>("indices")].Value<int>("count") / 3;
        return count;
    }

    // X-axis centroids of a cut child's triangles, read back from the OUTPUT bytes — proof the partition is real.
    static List<double> TriangleCentroids(JObject root, byte[] glb, JObject node)
    {
        byte[] bin = BinChunk(glb);
        var mesh = (JObject)((JArray)root["meshes"])[node.Value<int>("mesh")];
        var centroids = new List<double>();
        foreach (JObject primitive in ((JArray)mesh["primitives"]).OfType<JObject>())
        {
            var accessors = (JArray)root["accessors"];
            var views = (JArray)root["bufferViews"];
            var indexAcc = (JObject)accessors[primitive.Value<int>("indices")];
            var indexView = (JObject)views[indexAcc.Value<int>("bufferView")];
            int indexBase = (indexView.Value<int?>("byteOffset") ?? 0) + (indexAcc.Value<int?>("byteOffset") ?? 0);
            var posAcc = (JObject)accessors[((JObject)primitive["attributes"]).Value<int>("POSITION")];
            var posView = (JObject)views[posAcc.Value<int>("bufferView")];
            int posBase = (posView.Value<int?>("byteOffset") ?? 0) + (posAcc.Value<int?>("byteOffset") ?? 0);
            int n = indexAcc.Value<int>("count");
            for (int t = 0; t < n; t += 3)
            {
                double c = 0;
                for (int k = 0; k < 3; k++)
                {
                    int idx = BitConverter.ToUInt16(bin, indexBase + (t + k) * 2);
                    c += BitConverter.ToSingle(bin, posBase + idx * 12);
                }
                centroids.Add(c / 3.0);
            }
        }
        return centroids;
    }

    static byte[] BinChunk(byte[] glb)
    {
        int offset = 12;
        while (offset < glb.Length)
        {
            int length = BitConverter.ToInt32(glb, offset);
            uint type = BitConverter.ToUInt32(glb, offset + 4);
            offset += 8;
            if (type == 0x004E4942) return glb.Skip(offset).Take(length).ToArray();
            offset += length;
        }
        throw new InvalidOperationException("No BIN chunk.");
    }

    static JObject ReadJson(byte[] glb)
    {
        int jsonLength = BitConverter.ToInt32(glb, 12);
        return JObject.Parse(Encoding.UTF8.GetString(glb, 20, jsonLength));
    }

    static byte[] WriteGlb(JObject root, byte[] bin)
    {
        byte[] json = Encoding.UTF8.GetBytes(root.ToString(Formatting.None));
        int jsonPadded = (json.Length + 3) & ~3;
        int binPadded = (bin.Length + 3) & ~3;
        var output = new byte[12 + 8 + jsonPadded + 8 + binPadded];
        WriteUInt(output, 0, 0x46546C67);
        WriteUInt(output, 4, 2);
        WriteUInt(output, 8, (uint)output.Length);
        WriteUInt(output, 12, (uint)jsonPadded);
        WriteUInt(output, 16, 0x4E4F534A);
        Buffer.BlockCopy(json, 0, output, 20, json.Length);
        for (int i = json.Length; i < jsonPadded; i++) output[20 + i] = 0x20;
        int binHeader = 20 + jsonPadded;
        WriteUInt(output, binHeader, (uint)binPadded);
        WriteUInt(output, binHeader + 4, 0x004E4942);
        Buffer.BlockCopy(bin, 0, output, binHeader + 8, bin.Length);
        return output;
    }

    static void WriteUInt(byte[] bytes, int offset, uint value)
    {
        bytes[offset] = (byte)value; bytes[offset + 1] = (byte)(value >> 8);
        bytes[offset + 2] = (byte)(value >> 16); bytes[offset + 3] = (byte)(value >> 24);
    }
}
