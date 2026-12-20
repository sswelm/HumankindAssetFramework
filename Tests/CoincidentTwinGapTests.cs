using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>CoincidentTwinGap (2026-12-04): a reversed copy lying exactly on a face is moved a hair off it, because the game
/// misdraws two faces in one place. The place belongs to the FIRST triangle drawn on it; every later one wound the other way
/// is a copy and moves `gap` along its own facing direction. What every test asks: each copy ends at least half the gap
/// off its face at every corner (all of it where its vertices are its own or its neighbours look its way), and every
/// triangle that is no copy keeps its vertex numbers and its positions to the bit. The shapes are built here; several are
/// the ones a review of the first cut found it failing on (a welded box and its reverse, a cone's tip, a third triangle
/// on one place, a pair without area).</summary>
public class CoincidentTwinGapTests
{
    const float G = 0.01f;

    sealed class Model
    {
        public List<float> P = new List<float>(); public List<int> T = new List<int>();
        public int Vert(double[] p) { P.Add((float)p[0]); P.Add((float)p[1]); P.Add((float)p[2]); return P.Count / 3 - 1; }
        /// <summary>A triangle on vertices of its own; returns its number.</summary>
        public int Tri(double[] a, double[] b, double[] c) { T.Add(Vert(a)); T.Add(Vert(b)); T.Add(Vert(c)); return T.Count / 3 - 1; }
        /// <summary>A triangle on given vertices.</summary>
        public int TriOn(int a, int b, int c) { T.Add(a); T.Add(b); T.Add(c); return T.Count / 3 - 1; }
        public int Count => T.Count / 3;
        public CoincidentTwinGap.Result Run() => CoincidentTwinGap.Apply(P.ToArray(), T.ToArray(), G);
    }

    static double[] V(double x, double y, double z) => new[] { x, y, z };

    static double[] Corner(float[] p, int[] t, int tri, int k) { int v = t[3 * tri + k]; return new double[] { p[3 * v], p[3 * v + 1], p[3 * v + 2] }; }

    static double[] Facing(float[] p, int[] t, int tri)
    {
        var a = Corner(p, t, tri, 0); var b = Corner(p, t, tri, 1); var c = Corner(p, t, tri, 2);
        double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
        double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx, l = Math.Sqrt(x * x + y * y + z * z);
        return new[] { x / l, y / l, z / l };
    }

    /// <summary>How far the copy ended off the place it lay on, along its own facing direction as it was: the least of its three corners.</summary>
    static double Off(Model m, CoincidentTwinGap.Result r, int copy)
    {
        var p0 = m.P.ToArray(); var t0 = m.T.ToArray(); var g = Facing(p0, t0, copy); double least = double.MaxValue;
        for (int k = 0; k < 3; k++)
        {
            var was = Corner(p0, t0, copy, k); var now = Corner(r.Positions, r.Triangles, copy, k);
            least = Math.Min(least, (now[0] - was[0]) * g[0] + (now[1] - was[1]) * g[1] + (now[2] - was[2]) * g[2]);
        }
        return least;
    }

    /// <summary>The triangle kept its vertex numbers and their positions, to the bit.</summary>
    static void AssertUntouched(Model m, CoincidentTwinGap.Result r, int tri)
    {
        for (int k = 0; k < 3; k++)
        {
            int v = m.T[3 * tri + k];
            Assert.True(r.Triangles[3 * tri + k] == v, $"triangle {tri} corner {k} moved to another vertex");
            for (int ax = 0; ax < 3; ax++) Assert.True(BitConverter.ToInt32(BitConverter.GetBytes(m.P[3 * v + ax]), 0) == BitConverter.ToInt32(BitConverter.GetBytes(r.Positions[3 * v + ax]), 0), $"triangle {tri} corner {k} moved");
        }
    }

    static readonly double[] Apex = V(0, 0, 2);
    static readonly double[][] Foot = { V(1, 1, 0), V(-1, 1, 0), V(-1, -1, 0), V(1, -1, 0) };

    /// <summary>The tent's four faces wound to look out, then a copy of each the other way; every face on vertices of its own.</summary>
    static (int[] first, int[] copy) Tent(Model m)
    {
        var first = new int[4]; var copy = new int[4];
        for (int i = 0; i < 4; i++) first[i] = m.Tri(Foot[i], Foot[(i + 1) % 4], Apex);
        for (int i = 0; i < 4; i++) copy[i] = m.Tri(Foot[(i + 1) % 4], Foot[i], Apex);
        return (first, copy);
    }

    [Fact]
    public void A_copy_moves_the_gap_along_its_own_direction_and_the_face_it_lay_on_stays()
    {
        var m = new Model(); var (first, copy) = Tent(m);
        var r = m.Run();
        Assert.Equal((4, 4, 0), (r.Pairs, r.Moved, r.Flat));
        Assert.Equal((12, 0), (r.VerticesMoved, r.AddedFrom.Length));     // the copies' own vertices, where they were
        Assert.Equal(m.T, r.Triangles); Assert.Equal(G, r.GapUsed);
        var p0 = m.P.ToArray(); var t0 = m.T.ToArray();
        foreach (int t in first) AssertUntouched(m, r, t);
        foreach (int t in copy)
        {
            var g = Facing(p0, t0, t);
            for (int k = 0; k < 3; k++)
            {
                var was = Corner(p0, t0, t, k); var now = Corner(r.Positions, r.Triangles, t, k);
                for (int ax = 0; ax < 3; ax++) Assert.Equal(was[ax] + G * g[ax], now[ax], 5);
            }
            Assert.True(g[2] < 0, "the fixture's copies do not look into the tent");
        }
        var again = CoincidentTwinGap.Apply(r.Positions, r.Triangles, G);  // nothing left on its face
        Assert.Equal(0, again.Pairs); Assert.False(again.Changed);
    }

    [Fact]
    public void A_smooth_sheet_of_copies_moves_as_one_and_nothing_else_moves()
    {
        // a flat wall of two triangles on four shared vertices looking +x, a neighbour hanging on its upper edge, and the
        // wall's copies on four shared vertices of their own: the copies go -x together, on their own vertices
        var m = new Model();
        int a = m.Vert(V(0, -1, 0)), b = m.Vert(V(0, 1, 0)), c = m.Vert(V(0, 1, 2)), d = m.Vert(V(0, -1, 2));
        int w1 = m.TriOn(a, b, c), w2 = m.TriOn(a, c, d);
        int roof = m.TriOn(d, c, m.Vert(V(-3, 0, 3)));
        int ca = m.Vert(V(0, -1, 0)), cb = m.Vert(V(0, 1, 0)), cc = m.Vert(V(0, 1, 2)), cd = m.Vert(V(0, -1, 2));
        int c1 = m.TriOn(cb, ca, cc), c2 = m.TriOn(cc, ca, cd);
        var r = m.Run();
        Assert.Equal((2, 4, 0), (r.Pairs, r.VerticesMoved, r.AddedFrom.Length));
        foreach (int v in new[] { ca, cb, cc, cd }) Assert.Equal(-G, r.Positions[3 * v], 6);
        foreach (int t in new[] { w1, w2, roof }) AssertUntouched(m, r, t);
        Assert.Equal(G, Off(m, r, c1), 5); Assert.Equal(G, Off(m, r, c2), 5);
    }

    [Theory]
    [InlineData(0.25, false)]
    [InlineData(0.25, true)]
    [InlineData(1.0, true)]
    public void Atlas_seams_preserve_the_geometry_and_smoothing_groups_of_parted_copies(double height, bool welded)
    {
        var m = new Model();
        int a = m.Vert(V(0, 0, 0)), b = m.Vert(V(0, 1, 0));
        int c = m.Vert(V(-1, 0, 0)), d = m.Vert(V(1, 0, height));
        int copyBase = welded ? 0 : 4;
        if (!welded) m.P.AddRange(m.P.ToArray());
        m.TriOn(a, b, c);
        m.TriOn(a, d, b);
        m.TriOn(a + copyBase, c + copyBase, b + copyBase);
        m.TriOn(a + copyBase, b + copyBase, d + copyBase);

        float[] uv = { 1f, 0.2f, 1f, 0.8f, 0.5f, 0.5f, 1.5f, 0.5f };
        if (!welded)
        {
            // This original face shares a vertex with the first reversed copy and is listed after it.
            m.TriOn(a + copyBase, m.Vert(V(-2, 2, 2)), m.Vert(V(-2, -2, 2)));
            uv = uv.Concat(uv).Concat(new[] { 0.5f, 0f, 0.5f, 1f }).ToArray();
        }
        var beforeFold = m.Run();
        var corners = new List<AtlasFoldRules.Corner>();
        int[] triangles = AtlasFoldRules.Corners(uv, m.T.ToArray(), true, false, corners);
        float[] positions = corners.SelectMany(corner => m.P.Skip(3 * corner.Vertex).Take(3)).ToArray();
        Assert.True(corners.Count > m.P.Count / 3);

        var parted = CoincidentTwinGap.ApplyAcrossSeams(positions, triangles, AtlasFoldRules.SeamOf(corners), G);
        Assert.Equal(2, parted.Moved);
        if (!welded) Assert.Equal(triangles.Skip(12), parted.Triangles.Skip(12));
        for (int i = 0; i < triangles.Length; i++)
        {
            Assert.Equal(Corner(beforeFold.Positions, beforeFold.Triangles, i / 3, i % 3),
                         Corner(parted.Positions, parted.Triangles, i / 3, i % 3));
            int renderVertex = parted.Triangles[i];
            int original = renderVertex < corners.Count ? renderVertex : parted.AddedFrom[renderVertex - corners.Count];
            Assert.Equal(triangles[i], original);
            for (int j = 0; j < i; j++)
                Assert.Equal(beforeFold.Triangles[i] == beforeFold.Triangles[j],
                             parted.SeamOf[renderVertex] == parted.SeamOf[parted.Triangles[j]]);
        }
    }

    [Fact]
    public void A_copy_on_the_SAME_vertices_as_its_face_gets_vertices_of_its_own()
    {
        // one triangle and its reverse on the same three vertices (a welded export), and a face outside any pair on one of them
        var m = new Model();
        int a = m.Vert(V(0, -1, 0)), b = m.Vert(V(0, 1, 0)), c = m.Vert(V(0, 0, 2));
        int f = m.TriOn(a, b, c), copy = m.TriOn(b, a, c);
        int other = m.TriOn(a, m.Vert(V(-2, -1, 0)), m.Vert(V(-2, -1, 2)));
        var r = m.Run();
        Assert.Equal((1, 0), (r.Pairs, r.VerticesMoved));
        Assert.Equal(new[] { a, b, c }, r.AddedFrom.OrderBy(x => x));
        AssertUntouched(m, r, f); AssertUntouched(m, r, other);
        Assert.All(r.Triangles.Skip(3 * copy).Take(3), v => Assert.True(v >= m.P.Count / 3));
        Assert.Equal(3 * (m.P.Count / 3 + 3), r.Positions.Length);
        Assert.Equal(G, Off(m, r, copy), 5);
    }

    /// <summary>A box on eight shared corners, twelve triangles looking out, and the twelve reverses.</summary>
    static (List<int> first, List<int> copy) WeldedBox(Model m, bool copiesOnTheSameVertices)
    {
        var v = new int[8]; for (int i = 0; i < 8; i++) v[i] = m.Vert(V(i & 1, (i >> 1) & 1, (i >> 2) & 1));
        var w = v; if (!copiesOnTheSameVertices) { w = new int[8]; for (int i = 0; i < 8; i++) w[i] = m.Vert(V(i & 1, (i >> 1) & 1, (i >> 2) & 1)); }
        int[][] quads = { new[] { 0, 2, 3, 1 }, new[] { 4, 5, 7, 6 }, new[] { 0, 1, 5, 4 }, new[] { 2, 6, 7, 3 }, new[] { 0, 4, 6, 2 }, new[] { 1, 3, 7, 5 } };
        var first = new List<int>(); var copy = new List<int>();
        foreach (var q in quads) { first.Add(m.TriOn(v[q[0]], v[q[1]], v[q[2]])); first.Add(m.TriOn(v[q[0]], v[q[2]], v[q[3]])); }
        foreach (var q in quads) { copy.Add(m.TriOn(w[q[1]], w[q[0]], w[q[2]])); copy.Add(m.TriOn(w[q[2]], w[q[0]], w[q[3]])); }
        return (first, copy);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_welded_box_and_its_reverse_part_on_every_face(bool copiesOnTheSameVertices)
    {
        // three faces meet at exact right angles on every corner. (The first cut sorted faces by the SIGN of a dot product:
        // a face square to the first one and its reverse both gave zero, shared a group and stayed in one place - 8 of 12.)
        var m = new Model(); var (first, copy) = WeldedBox(m, copiesOnTheSameVertices);
        var p0 = m.P.ToArray(); var t0 = m.T.ToArray();
        Assert.All(first, t => { var c = Corner(p0, t0, t, 0); var b = Corner(p0, t0, t, 1); var a = Corner(p0, t0, t, 2); var g = Facing(p0, t0, t); Assert.True(g[0] * ((a[0] + b[0] + c[0]) / 3 - 0.5) + g[1] * ((a[1] + b[1] + c[1]) / 3 - 0.5) + g[2] * ((a[2] + b[2] + c[2]) / 3 - 0.5) > 0, "the fixture's first faces do not look out of the box"); });
        var r = m.Run();
        Assert.Equal((12, 12), (r.Pairs, r.Moved));
        foreach (int t in first) AssertUntouched(m, r, t);
        foreach (int t in copy) Assert.Equal(G, Off(m, r, t), 5);          // each corner's three copies look three ways: a vertex each, the whole gap
        Assert.Equal(copiesOnTheSameVertices ? 0 : 8, r.VerticesMoved);
        Assert.Equal(copiesOnTheSameVertices ? 24 : 16, r.AddedFrom.Length);   // three directions per corner; one may keep a vertex only copies use
        Assert.Equal(0, CoincidentTwinGap.Apply(r.Positions, r.Triangles, G).Pairs);
    }

    /// <summary>A cone of n faces round the z axis, welded (one apex, n ring vertices), and its reverse welded on vertices of its own.</summary>
    static (List<int> first, List<int> copy) Cone(Model m, int n, double radius, double height)
    {
        int[] Ring() => Enumerable.Range(0, n).Select(i => m.Vert(V(radius * Math.Cos(2 * Math.PI * i / n), radius * Math.Sin(2 * Math.PI * i / n), 0))).ToArray();
        var ring = Ring(); int apex = m.Vert(V(0, 0, height)); var first = new List<int>(); var copy = new List<int>();
        for (int i = 0; i < n; i++) first.Add(m.TriOn(ring[i], ring[(i + 1) % n], apex));
        var ring2 = Ring(); int apex2 = m.Vert(V(0, 0, height));
        for (int i = 0; i < n; i++) copy.Add(m.TriOn(ring2[(i + 1) % n], ring2[i], apex2));
        return (first, copy);
    }

    [Fact]
    public void Round_a_cones_tip_every_copy_still_ends_off_its_face()
    {
        // a steep cone of eight faces: its copies look 45 degrees apart round the axis, and their mean at the tip is the
        // axis itself, square to every one of them. (The first cut moved the tip along that mean: the faces a quarter turn
        // from the first ended 0.00007 off their twins there.) Each copy gets the tip to itself; on the ring, two
        // neighbours 45 degrees apart do not move together either.
        var m = new Model(); var (first, copy) = Cone(m, 8, 0.2, 2.0);
        var r = m.Run();
        Assert.Equal(8, r.Pairs);
        foreach (int t in first) AssertUntouched(m, r, t);
        foreach (int t in copy) Assert.Equal(G, Off(m, r, t), 5);
        Assert.Equal(0, CoincidentTwinGap.Apply(r.Positions, r.Triangles, G).Pairs);
    }

    [Fact]
    public void Copies_within_thirty_degrees_share_their_vertex_and_keep_half_the_gap()
    {
        // a shallow cone of sixteen faces (neighbours 4 degrees apart, the whole fan within 21 degrees of the first face):
        // one sheet - the tip and the ring move where they are, no vertex is added - and every corner is over half the gap off
        var m = new Model(); var (first, copy) = Cone(m, 16, 1.0, 0.19);
        var p0 = m.P.ToArray(); var t0 = m.T.ToArray();
        var g0 = Facing(p0, t0, copy[0]);
        Assert.All(copy, t => { var g = Facing(p0, t0, t); Assert.True(g[0] * g0[0] + g[1] * g0[1] + g[2] * g0[2] > 0.8661, "the fixture's fan is wider than 30 degrees from its first face"); });
        var r = m.Run();
        Assert.Equal((16, 17, 0), (r.Pairs, r.VerticesMoved, r.AddedFrom.Length));
        foreach (int t in first) AssertUntouched(m, r, t);
        foreach (int t in copy) { double off = Off(m, r, t); Assert.True(off > 0.9 * G && off <= G + 1e-7, $"copy {t} ended {off} off its face"); }
        // the tip moves along the MEAN of its sixteen copies - straight down the axis - not along the first one's direction
        int tip = r.Triangles[3 * copy[0] + 2];
        Assert.Equal(0.0, r.Positions[3 * tip], 6); Assert.Equal(0.0, r.Positions[3 * tip + 1], 6); Assert.Equal(0.19 - G, r.Positions[3 * tip + 2], 5);
    }

    [Fact]
    public void A_fan_just_past_thirty_degrees_is_split_where_it_passes()
    {
        // two copies on one shared edge, 40 degrees apart: a vertex each on that edge, each the whole gap along its own direction
        var m = new Model();
        double c40 = Math.Cos(40 * Math.PI / 180), s40 = Math.Sin(40 * Math.PI / 180);
        double[] a = V(0, 0, 0), b = V(0, 0, 1), p = V(1, 0, 0), q = V(-c40, s40, 0);
        int f1 = m.Tri(a, b, p), f2 = m.Tri(b, a, q);
        int ca = m.Vert(a), cb = m.Vert(b); int c1 = m.TriOn(cb, ca, m.Vert(p)), c2 = m.TriOn(ca, cb, m.Vert(q));
        var p0 = m.P.ToArray(); var t0 = m.T.ToArray(); var g1 = Facing(p0, t0, c1); var g2 = Facing(p0, t0, c2);
        Assert.InRange(g1[0] * g2[0] + g1[1] * g2[1] + g1[2] * g2[2], 0.76, 0.77);   // 40 degrees
        var r = m.Run();
        Assert.Equal((2, 2), (r.Pairs, r.AddedFrom.Length));
        Assert.Equal(G, Off(m, r, c1), 5); Assert.Equal(G, Off(m, r, c2), 5);
        AssertUntouched(m, r, f1); AssertUntouched(m, r, f2);
    }

    [Fact]
    public void Every_later_reverse_on_a_place_moves_and_a_later_duplicate_stays()
    {
        // one place, five triangles in this order: the face, a reverse, a second reverse, a same-way duplicate of the face,
        // a third reverse - all on the same three vertices. (The first cut paired one reverse and left the others glued.)
        var m = new Model();
        int a = m.Vert(V(0, 0, 0)), b = m.Vert(V(1, 0, 0)), c = m.Vert(V(0, 1, 0));
        int f = m.TriOn(a, b, c), r1 = m.TriOn(b, a, c), r2 = m.TriOn(a, c, b), dup = m.TriOn(b, c, a), r3 = m.TriOn(c, b, a);
        var r = m.Run();
        Assert.Equal((3, 3), (r.Pairs, r.Moved));
        AssertUntouched(m, r, f); AssertUntouched(m, r, dup);
        foreach (int t in new[] { r1, r2, r3 }) Assert.Equal(G, Off(m, r, t), 5);
        Assert.Equal(3, r.AddedFrom.Length);                                // the three reverses look one way: one new vertex per corner between them
        Assert.Equal(0, CoincidentTwinGap.Apply(r.Positions, r.Triangles, G).Pairs);
    }

    [Fact]
    public void A_copy_without_area_is_counted_and_left_and_does_not_hold_its_neighbours_back()
    {
        // three places on one line, and the same reversed: no direction to move in. On its first vertex stand a real face
        // and its copy. (In the first cut the flat pair, listed first on that vertex, switched the split off there.)
        var m = new Model();
        int a = m.Vert(V(0, 0, 0)), x1 = m.Vert(V(-1, 0, 0)), x2 = m.Vert(V(-2, 0, 0)), b = m.Vert(V(1, 0, 0)), c = m.Vert(V(0, 1, 0));
        int flat = m.TriOn(a, x1, x2), flatCopy = m.TriOn(x1, a, x2), f = m.TriOn(a, b, c), copy = m.TriOn(b, a, c);
        var r = m.Run();
        Assert.Equal((2, 1, 1), (r.Pairs, r.Moved, r.Flat));
        foreach (int t in new[] { flat, flatCopy, f }) AssertUntouched(m, r, t);
        Assert.Equal(G, Off(m, r, copy), 5);
        // a triangle with two corners on ONE place is a line: it and its reverse are not even counted
        var m2 = new Model(); m2.Tri(V(0, 0, 0), V(0, 0, 0), V(1, 0, 0)); m2.Tri(V(0, 0, 0), V(1, 0, 0), V(0, 0, 0));
        Assert.Equal(0, m2.Run().Pairs);
    }

    [Fact]
    public void A_flat_pair_reports_the_pair_without_rebuilding_its_arrays()
    {
        var positions = new float[] { 0, 0, 0, 1, 0, 0, 2, 0, 0 };
        var triangles = new[] { 0, 1, 2, 1, 0, 2 };
        var result = CoincidentTwinGap.Apply(positions, triangles);
        Assert.Equal((1, 0, 1), (result.Pairs, result.Moved, result.Flat));
        Assert.False(result.Changed);
        Assert.Same(positions, result.Positions);
        Assert.Same(triangles, result.Triangles);
    }

    [Fact]
    public void It_is_the_LATER_triangle_that_moves_whichever_way_it_looks()
    {
        // the copy listed FIRST: the place is its own, and the face meant as the front, listed second, is what moves -
        // off its neighbour too. The Lab's Two-sided pass appends its copies, so there the copy is the later one.
        var m = new Model();
        int a = m.Vert(V(0, 0, 0)), b = m.Vert(V(0, 1, 0)), c = m.Vert(V(0, 0, 1));
        int back = m.TriOn(b, a, c), front = m.TriOn(a, b, c), neighbour = m.TriOn(b, m.Vert(V(0, 2, 0)), c);
        var r = m.Run();
        AssertUntouched(m, r, back); AssertUntouched(m, r, neighbour);
        Assert.Equal(G, Off(m, r, front), 5);
    }

    [Fact]
    public void Nothing_changes_without_a_copy_and_the_input_is_never_written()
    {
        var m = new Model();
        for (int i = 0; i < 4; i++) m.Tri(Foot[i], Foot[(i + 1) % 4], Apex);
        m.Tri(Foot[0], Foot[1], Apex);                                      // a second triangle wound the SAME way is a duplicate, no copy
        var p = m.P.ToArray(); var t = m.T.ToArray();
        var r = CoincidentTwinGap.Apply(p, t, G);
        Assert.Equal(0, r.Pairs); Assert.False(r.Changed);
        Assert.Same(p, r.Positions); Assert.Same(t, r.Triangles);
        var m2 = new Model(); Tent(m2); var p2 = m2.P.ToArray(); var keep = (float[])p2.Clone(); var t2 = m2.T.ToArray(); var keepT = (int[])t2.Clone();
        var r2 = CoincidentTwinGap.Apply(p2, t2, G);
        Assert.True(r2.Changed); Assert.Equal(keep, p2); Assert.Equal(keepT, t2); Assert.NotSame(p2, r2.Positions);
        // ... nor its triangles, where a corner is renumbered (a copy on its face's own vertices)
        var p3 = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }; var t3 = new[] { 0, 1, 2, 1, 0, 2 }; var keep3 = (int[])t3.Clone();
        var r3 = CoincidentTwinGap.Apply(p3, t3, G);
        Assert.Equal(3, r3.AddedFrom.Length); Assert.Equal(keep3, t3); Assert.NotSame(t3, r3.Triangles); Assert.Equal(new[] { 0, 1, 2, 4, 3, 5 }, r3.Triangles);
    }

    [Fact]
    public void A_place_stored_as_minus_zero_is_the_place_stored_as_zero()
    {
        // (the rule adds 0f to each coordinate for this. On this runtime a tuple of floats already holds -0 and 0 as one
        // key, so the test passes without that line too - planted 2026-12-04; the line stays for a runtime that hashes bits)
        var m = new Model(); var (first, copy) = Tent(m);
        for (int k = 0; k < 3; k++) { int v = m.T[3 * copy[2] + k]; if (m.P[3 * v + 2] == 0f) m.P[3 * v + 2] = -0f; }
        Assert.Equal(4, m.Run().Pairs);
    }

    [Fact]
    public void The_gap_is_twice_the_shift_that_looked_clean_in_game_and_the_summary_names_every_count()
    {
        Assert.Equal(0.004f, CoincidentTwinGap.Gap);
        var m = new Model(); Tent(m);
        var r = CoincidentTwinGap.Apply(m.P.ToArray(), m.T.ToArray());
        Assert.Equal(0.004f, r.GapUsed);
        Assert.Equal("4 reversed copies lay exactly on a face; 4 moved 0.004 off their faces along their own facing direction; the faces they lay on are untouched: 12 vertices moved, 0 added", CoincidentTwinGap.Summary(r));
        var one = new Model(); int a = one.Vert(V(0, 0, 0)), x1 = one.Vert(V(-1, 0, 0)), x2 = one.Vert(V(-2, 0, 0)), b = one.Vert(V(1, 0, 0)), c = one.Vert(V(0, 1, 0));
        one.TriOn(a, x1, x2); one.TriOn(x1, a, x2); one.TriOn(a, b, c); one.TriOn(b, a, c);
        Assert.Equal("2 reversed copies lay exactly on a face; 1 moved 0.004 off its face along its own facing direction, 1 without area left; the faces they lay on are untouched: 0 vertices moved, 3 added",
            CoincidentTwinGap.Summary(CoincidentTwinGap.Apply(one.P.ToArray(), one.T.ToArray())));
        var single = new Model(); single.Tri(V(0, 0, 0), V(1, 0, 0), V(0, 1, 0)); single.Tri(V(1, 0, 0), V(0, 0, 0), V(0, 1, 0));
        Assert.StartsWith("1 reversed copy lay exactly on a face; 1 moved 0.004 off its face along its own facing direction;", CoincidentTwinGap.Summary(CoincidentTwinGap.Apply(single.P.ToArray(), single.T.ToArray())));
    }
}
