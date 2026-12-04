using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>CoincidentTwinShading (2026-12-04): a reversed copy lying exactly on a face ends with that pair's one normal per
/// corner - the side the game's camera sees. The shapes are built here with z up: a tent of four faces on a ground plate
/// (its outside is seen from above, its inside is not), a free-standing upright sheet (both sides seen alike), and their
/// variations. Each face has vertices of its own unless a test says otherwise, with its own flat normal; a copy is the same
/// three positions wound the other way with the opposite normal, as the Two-sided pass exports it.</summary>
public class CoincidentTwinShadingTests
{
    sealed class Model
    {
        public List<float> P = new List<float>(), N = new List<float>(); public List<int> T = new List<int>();
        public int Vert(double x, double y, double z, double[] n) { P.Add((float)x); P.Add((float)y); P.Add((float)z); N.Add((float)n[0]); N.Add((float)n[1]); N.Add((float)n[2]); return P.Count / 3 - 1; }
        public static double[] Normal(double[] a, double[] b, double[] c)
        {
            double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
            double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx, l = Math.Sqrt(x * x + y * y + z * z);
            return new[] { x / l, y / l, z / l };
        }
        /// <summary>A triangle on vertices of its own with its flat normal; returns its number.</summary>
        public int Tri(double[] a, double[] b, double[] c)
        {
            var n = Normal(a, b, c);
            T.Add(Vert(a[0], a[1], a[2], n)); T.Add(Vert(b[0], b[1], b[2], n)); T.Add(Vert(c[0], c[1], c[2], n));
            return T.Count / 3 - 1;
        }
        public CoincidentTwinShading.Result Run() => CoincidentTwinShading.Apply(P.ToArray(), N.ToArray(), T.ToArray(), 2);
    }

    static double[] V(double x, double y, double z) => new[] { x, y, z };
    static readonly double[] Apex = V(0, 0, 2);
    static readonly double[][] Foot = { V(1, 1, 0), V(-1, 1, 0), V(-1, -1, 0), V(1, -1, 0) };

    /// <summary>A ground plate (two triangles looking up) under everything.</summary>
    static void Ground(Model m) { m.Tri(V(-9, -9, -0.01), V(9, -9, -0.01), V(9, 9, -0.01)); m.Tri(V(-9, -9, -0.01), V(9, 9, -0.01), V(-9, 9, -0.01)); }

    /// <summary>The tent's four faces wound to look OUT (inwardFirst: face 0 is authored looking in), then a copy of each the other way.</summary>
    static (int[] first, int[] copy) Tent(Model m, bool inwardFirst = false)
    {
        var first = new int[4]; var copy = new int[4];
        for (int i = 0; i < 4; i++)
        {
            var a = Foot[i]; var b = Foot[(i + 1) % 4];
            first[i] = inwardFirst && i == 0 ? m.Tri(b, a, Apex) : m.Tri(a, b, Apex);
        }
        for (int i = 0; i < 4; i++)
        {
            var a = Foot[i]; var b = Foot[(i + 1) % 4];
            copy[i] = inwardFirst && i == 0 ? m.Tri(a, b, Apex) : m.Tri(b, a, Apex);
        }
        return (first, copy);
    }

    static float[] CornerNormal(CoincidentTwinShading.Result r, int tri, int corner) { int v = r.Triangles[3 * tri + corner]; return new[] { r.Normals[3 * v], r.Normals[3 * v + 1], r.Normals[3 * v + 2] }; }

    /// <summary>Every corner of the triangle carries this normal (to float).</summary>
    static void AssertNormal(CoincidentTwinShading.Result r, int tri, double[] n, string what)
    {
        for (int k = 0; k < 3; k++)
        {
            var c = CornerNormal(r, tri, k);
            Assert.True(Math.Abs(c[0] - n[0]) < 1e-6 && Math.Abs(c[1] - n[1]) < 1e-6 && Math.Abs(c[2] - n[2]) < 1e-6, $"{what}: corner {k} of triangle {tri} carries ({c[0]:0.###}, {c[1]:0.###}, {c[2]:0.###}), expected ({n[0]:0.###}, {n[1]:0.###}, {n[2]:0.###})");
        }
    }

    static double[] OutwardOf(int i) { var a = Foot[i]; var b = Foot[(i + 1) % 4]; return Model.Normal(a, b, Apex); }

    [Fact]
    public void A_tents_copies_take_the_normals_of_the_faces_seen_from_outside()
    {
        var m = new Model(); Ground(m); var (first, copy) = Tent(m);
        var r = m.Run();
        Assert.Equal((4, 1, 0), (r.Pairs, r.Sheets, r.SheetsUndecided));
        Assert.Equal((4, 0, 0), (r.EarlierWon, r.LaterWon, r.AlreadyAlike));
        for (int i = 0; i < 4; i++)
        {
            Assert.True(OutwardOf(i)[2] > 0, "the fixture's outward normal looks down");
            AssertNormal(r, first[i], OutwardOf(i), "an outer face");
            AssertNormal(r, copy[i], OutwardOf(i), "its copy");
        }
        // a copy's vertices are its own: changed in place, none added, the triangles untouched
        Assert.Equal((12, 0), (r.VerticesChanged, r.AddedFrom.Length));
        Assert.Equal(m.T, r.Triangles);
        Assert.True(r.Rays > 0);
    }

    [Fact]
    public void A_face_authored_looking_in_takes_its_copys_normals_with_the_rest_of_its_sheet()
    {
        // face 0 is wound inward and its COPY looks out: the sheet's outside is still the side seen, so here the first face gives way
        var m = new Model(); Ground(m); var (first, copy) = Tent(m, inwardFirst: true);
        var r = m.Run();
        Assert.Equal((4, 1), (r.Pairs, r.Sheets));
        Assert.Equal((3, 1), (r.EarlierWon, r.LaterWon));
        for (int i = 0; i < 4; i++) { AssertNormal(r, first[i], OutwardOf(i), "a first face"); AssertNormal(r, copy[i], OutwardOf(i), "a copy"); }
    }

    [Fact]
    public void A_sheet_seen_alike_from_both_sides_keeps_the_later_faces_normals_on_every_face()
    {
        // an upright wall of two triangles in the plane x = 0, far from anything, and its copies: the camera's directions
        // are the same on both sides, so the count is even - and what the game drew before this rule stays: the copy's side
        var m = new Model();
        int a = m.Tri(V(0, -1, 0), V(0, 1, 0), V(0, 1, 2)), b = m.Tri(V(0, -1, 0), V(0, 1, 2), V(0, -1, 2));
        int ca = m.Tri(V(0, 1, 0), V(0, -1, 0), V(0, 1, 2)), cb = m.Tri(V(0, 1, 2), V(0, -1, 0), V(0, -1, 2));
        var r = m.Run();
        Assert.Equal((2, 1, 1), (r.Pairs, r.Sheets, r.SheetsUndecided));
        Assert.Equal((0, 2), (r.EarlierWon, r.LaterWon));
        var copySide = Model.Normal(V(0, 1, 0), V(0, -1, 0), V(0, 1, 2));
        foreach (int t in new[] { a, b, ca, cb }) AssertNormal(r, t, copySide, "the wall");
    }

    [Fact]
    public void A_wall_decides_as_one_sheet_even_where_one_face_alone_would_decide_otherwise()
    {
        // the same upright wall of two faces; a roof close to its -x side hides ONE face (the lower right triangle) from
        // that side's directions. Counted alone, that face is seen more from +x - its first face's side - while its
        // neighbour, seen alike from both, would keep its copy's side (-x): one wall lit two ways. With the sheet's counts
        // added, both end on +x.
        var m = new Model();
        int a = m.Tri(V(0, -1, 0), V(0, 1, 0), V(0, 1, 2)), b = m.Tri(V(0, -1, 0), V(0, 1, 2), V(0, -1, 2));
        int ca = m.Tri(V(0, 1, 0), V(0, -1, 0), V(0, 1, 2)), cb = m.Tri(V(0, 1, 2), V(0, -1, 0), V(0, -1, 2));
        var plusX = Model.Normal(V(0, -1, 0), V(0, 1, 0), V(0, 1, 2));
        Assert.True(plusX[0] > 0.99, "the fixture's first faces do not look to +x");
        m.Tri(V(-0.05, 0.2, 0.9), V(-3, 3, 0.9), V(-3, 0.2, 0.9)); m.Tri(V(-0.05, 0.2, 0.9), V(-0.05, 3, 0.9), V(-3, 3, 0.9));   // the roof, over -x
        var r = m.Run();
        Assert.Equal((2, 1, 0), (r.Pairs, r.Sheets, r.SheetsUndecided));
        Assert.Equal((2, 0), (r.EarlierWon, r.LaterWon));
        foreach (int t in new[] { a, b, ca, cb }) AssertNormal(r, t, plusX, "the wall, all on the side seen more");
    }

    [Fact]
    public void A_vertex_shared_with_a_face_that_keeps_its_normal_is_split()
    {
        // the tent, but copy 0 uses a vertex of the GROUND plate's first triangle... made so: the ground's first corner sits
        // on the tent's foot corner and copy 0 is rebuilt on it
        var m = new Model(); Ground(m); var (first, copy) = Tent(m);
        var down = new[] { 0.0, 0.0, -1.0 };
        int extra = m.Vert(Foot[1][0], Foot[1][1], Foot[1][2], down);                   // a vertex on the foot corner of faces 0 and 1
        int keeper = m.T.Count / 3; m.T.Add(extra); m.T.Add(m.Vert(-3, 1, 0, down)); m.T.Add(m.Vert(-3, 3, 0, down));   // a face of its own that keeps `down`
        // copy 0 = (Foot[1], Foot[0], Apex): its first corner moves onto the shared vertex
        Assert.Equal(Foot[1][0], m.P[3 * m.T[3 * copy[0]]]); m.T[3 * copy[0]] = extra;
        int before = m.P.Count / 3;
        var r = m.Run();
        Assert.Equal(4, r.Pairs);
        Assert.Single(r.AddedFrom); Assert.Equal(extra, r.AddedFrom[0]);
        Assert.Equal(3 * (before + 1), r.Normals.Length);
        Assert.Equal(before, r.Triangles[3 * copy[0]]);                                  // the copy's corner moved to the new vertex
        Assert.Equal(extra, r.Triangles[3 * keeper]);                                    // the keeper stays on the old one
        AssertNormal(r, keeper, down, "the face that shares the vertex");
        AssertNormal(r, copy[0], OutwardOf(0), "the copy on the split vertex");
        Assert.Equal(11, r.VerticesChanged);                                             // the copies' other eleven corners, in place
    }

    [Fact]
    public void Nothing_changes_without_a_pair_or_when_the_pair_is_alike_already()
    {
        var m = new Model(); Ground(m);
        for (int i = 0; i < 4; i++) m.Tri(Foot[i], Foot[(i + 1) % 4], Apex);
        var r = m.Run();
        Assert.Equal(0, r.Pairs); Assert.False(r.Changed); Assert.Equal(0, r.Rays);
        Assert.Same(r.Triangles, r.Triangles); Assert.Equal(m.N, r.Normals); Assert.Equal(m.T, r.Triangles);
        // a second triangle on the same places wound the SAME way is a duplicate, not a copy
        m.Tri(Foot[0], Foot[1], Apex);
        Assert.Equal(0, m.Run().Pairs);
        // pairs whose copies already carry the outer normals: found, counted, left
        var m2 = new Model(); Ground(m2); var (first, copy) = Tent(m2);
        var once = m2.Run();
        var again = CoincidentTwinShading.Apply(m2.P.ToArray(), once.Normals, once.Triangles, 2);
        Assert.Equal((4, 4, 0, 0), (again.Pairs, again.AlreadyAlike, again.EarlierWon, again.LaterWon));
        Assert.False(again.Changed); Assert.Equal(once.Normals, again.Normals);
    }

    [Fact]
    public void A_place_stored_as_minus_zero_is_the_place_stored_as_zero()
    {
        // (the rule adds 0f to each coordinate for this. On this runtime a tuple of floats already holds -0 and 0 as one
        // key, so the test passes without that line too - planted 2026-12-04; the line stays for a runtime that hashes bits)
        var m = new Model(); Ground(m); var (first, copy) = Tent(m);
        for (int k = 0; k < 3; k++) { int v = m.T[3 * copy[2] + k]; if (m.P[3 * v + 2] == 0f) m.P[3 * v + 2] = -0f; }
        Assert.Equal(4, m.Run().Pairs);
    }

    [Fact]
    public void The_camera_directions_are_64_unit_vectors_above_the_horizon_about_the_up_axis()
    {
        foreach (int up in new[] { 0, 1, 2 })
        {
            var d = CoincidentTwinShading.CameraDirections(up);
            Assert.Equal(3 * 64, d.Length);
            for (int k = 0; k < 64; k++)
            {
                double l = Math.Sqrt(d[3 * k] * (double)d[3 * k] + d[3 * k + 1] * (double)d[3 * k + 1] + d[3 * k + 2] * (double)d[3 * k + 2]);
                Assert.InRange(l, 0.999999, 1.000001);
                Assert.InRange(d[3 * k + up], Math.Sin(28 * Math.PI / 180), Math.Sin(80 * Math.PI / 180));   // inside the camera's 28 to 80 degrees
            }
            Assert.Equal(64, Enumerable.Range(0, 64).Select(k => (d[3 * k], d[3 * k + 1], d[3 * k + 2])).Distinct().Count());
        }
    }

    [Fact]
    public void The_summary_names_every_count()
    {
        var m = new Model(); Ground(m); Tent(m, inwardFirst: true);
        string s = CoincidentTwinShading.Summary(m.Run());
        Assert.Contains("4 reversed copies lie exactly on a face, in 1 sheet(s)", s);
        Assert.Contains("3 copies took the first face's, 1 first face(s) took the copy's, 0 were alike already", s);
        Assert.Contains("12 vertices changed, 0 added", s);
    }
}
