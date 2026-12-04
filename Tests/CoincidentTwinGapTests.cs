using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>CoincidentTwinGap (2026-12-04): a reversed copy lying exactly on a face is pulled a hair off it - each of the two
/// moves `step` along its own facing direction - because the game misdraws two faces in one place. The shapes are built
/// here: a tent of four faces and their copies, a flat wall, and their variations. What every test asks of a pair: seen
/// from a face's front, that face is now the NEARER of the two, by 2 x step where its vertices are its own.</summary>
public class CoincidentTwinGapTests
{
    const float S = 0.01f;

    sealed class Model
    {
        public List<float> P = new List<float>(); public List<int> T = new List<int>();
        public int Vert(double[] p) { P.Add((float)p[0]); P.Add((float)p[1]); P.Add((float)p[2]); return P.Count / 3 - 1; }
        /// <summary>A triangle on vertices of its own; returns its number.</summary>
        public int Tri(double[] a, double[] b, double[] c) { T.Add(Vert(a)); T.Add(Vert(b)); T.Add(Vert(c)); return T.Count / 3 - 1; }
        /// <summary>A triangle on given vertices.</summary>
        public int TriOn(int a, int b, int c) { T.Add(a); T.Add(b); T.Add(c); return T.Count / 3 - 1; }
        public CoincidentTwinGap.Result Run() => CoincidentTwinGap.Apply(P.ToArray(), T.ToArray(), S);
    }

    static double[] V(double x, double y, double z) => new[] { x, y, z };
    static readonly double[] Apex = V(0, 0, 2);
    static readonly double[][] Foot = { V(1, 1, 0), V(-1, 1, 0), V(-1, -1, 0), V(1, -1, 0) };

    static double[] Corner(float[] p, int[] t, int tri, int k) { int v = t[3 * tri + k]; return new double[] { p[3 * v], p[3 * v + 1], p[3 * v + 2] }; }

    static double[] Facing(float[] p, int[] t, int tri)
    {
        var a = Corner(p, t, tri, 0); var b = Corner(p, t, tri, 1); var c = Corner(p, t, tri, 2);
        double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
        double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx, l = Math.Sqrt(x * x + y * y + z * z);
        return new[] { x / l, y / l, z / l };
    }

    /// <summary>How far face `tri` now lies in front of face `twin`, along tri's own facing direction as it was BEFORE the move
    /// (the least over its three corners, each against the twin's corner that was on the same place).</summary>
    static double Gap(Model m, CoincidentTwinGap.Result r, int tri, int twin)
    {
        var p0 = m.P.ToArray(); var t0 = m.T.ToArray(); var g = Facing(p0, t0, tri); double least = double.MaxValue;
        for (int k = 0; k < 3; k++)
        {
            var was = Corner(p0, t0, tri, k); int j = Enumerable.Range(0, 3).First(i => Corner(p0, t0, twin, i).SequenceEqual(was));
            var a = Corner(r.Positions, r.Triangles, tri, k); var b = Corner(r.Positions, r.Triangles, twin, j);
            least = Math.Min(least, (a[0] - b[0]) * g[0] + (a[1] - b[1]) * g[1] + (a[2] - b[2]) * g[2]);
        }
        return least;
    }

    /// <summary>The tent's four faces wound to look out, then a copy of each the other way; every face on vertices of its own.</summary>
    static (int[] first, int[] copy) Tent(Model m)
    {
        var first = new int[4]; var copy = new int[4];
        for (int i = 0; i < 4; i++) first[i] = m.Tri(Foot[i], Foot[(i + 1) % 4], Apex);
        for (int i = 0; i < 4; i++) copy[i] = m.Tri(Foot[(i + 1) % 4], Foot[i], Apex);
        return (first, copy);
    }

    [Fact]
    public void Each_face_of_a_pair_moves_the_step_along_its_own_facing_direction()
    {
        var m = new Model(); var (first, copy) = Tent(m);
        var r = m.Run();
        Assert.Equal((4, 24, 0), (r.Pairs, r.VerticesMoved, r.AddedFrom.Length));
        Assert.Equal(m.T, r.Triangles);
        Assert.Equal(S, r.StepUsed);
        var p0 = m.P.ToArray(); var t0 = m.T.ToArray();
        foreach (int t in first.Concat(copy))
        {
            var g = Facing(p0, t0, t);
            for (int k = 0; k < 3; k++)
            {
                var was = Corner(p0, t0, t, k); var now = Corner(r.Positions, r.Triangles, t, k);
                for (int ax = 0; ax < 3; ax++) Assert.Equal(was[ax] + S * g[ax], now[ax], 5);   // a face on its own vertices: exactly its own direction
            }
        }
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(2 * S, Gap(m, r, first[i], copy[i]), 5);   // seen from the outer face's front it is the nearer, by twice the step
            Assert.Equal(2 * S, Gap(m, r, copy[i], first[i]), 5);   // and seen from the copy's front, the copy is
        }
        // a second run finds nothing left to part
        var again = CoincidentTwinGap.Apply(r.Positions, r.Triangles, S);
        Assert.Equal(0, again.Pairs); Assert.False(again.Changed);
    }

    [Fact]
    public void A_smooth_wall_on_shared_vertices_moves_as_one_and_takes_its_neighbour_along()
    {
        // a flat wall of two triangles on FOUR shared vertices looking +x, its copies on four vertices of their own, and a
        // third face outside any pair hanging on the wall's upper edge: the wall moves +x by the step, the copies -x, and
        // the neighbour's two shared corners go with the wall (its third stays)
        var m = new Model();
        int a = m.Vert(V(0, -1, 0)), b = m.Vert(V(0, 1, 0)), c = m.Vert(V(0, 1, 2)), d = m.Vert(V(0, -1, 2));
        int w1 = m.TriOn(a, b, c), w2 = m.TriOn(a, c, d);
        int ca = m.Vert(V(0, -1, 0)), cb = m.Vert(V(0, 1, 0)), cc = m.Vert(V(0, 1, 2)), cd = m.Vert(V(0, -1, 2));
        int c1 = m.TriOn(cb, ca, cc), c2 = m.TriOn(cc, ca, cd);
        int far = m.Vert(V(-3, 0, 3)); int roof = m.TriOn(d, c, far);
        Assert.True(Facing(m.P.ToArray(), m.T.ToArray(), w1)[0] > 0.99);
        var r = m.Run();
        Assert.Equal((2, 8, 0), (r.Pairs, r.VerticesMoved, r.AddedFrom.Length));
        foreach (int v in new[] { a, b, c, d }) Assert.Equal(S, r.Positions[3 * v], 6);
        foreach (int v in new[] { ca, cb, cc, cd }) Assert.Equal(-S, r.Positions[3 * v], 6);
        Assert.Equal(-3f, r.Positions[3 * far]);
        Assert.Equal(2 * S, Gap(m, r, w1, c1), 5); Assert.Equal(2 * S, Gap(m, r, w2, c2), 5);
        Assert.Equal(new[] { d, c, far }, r.Triangles.Skip(3 * roof).Take(3));
    }

    [Fact]
    public void Two_faces_of_a_pair_on_the_SAME_vertices_get_a_vertex_each()
    {
        // one triangle and its reverse on the same three vertices (a welded export), and a face outside any pair on one of them
        var m = new Model();
        int a = m.Vert(V(0, -1, 0)), b = m.Vert(V(0, 1, 0)), c = m.Vert(V(0, 0, 2));
        int f = m.TriOn(a, b, c), twin = m.TriOn(b, a, c);
        int other = m.TriOn(a, m.Vert(V(-2, -1, 0)), m.Vert(V(-2, -1, 2)));
        var r = m.Run();
        Assert.Equal(1, r.Pairs);
        Assert.Equal(new[] { a, b, c }, r.AddedFrom.OrderBy(x => x));            // one new vertex per shared corner
        Assert.Equal(new[] { a, b, c }, r.Triangles.Take(3));                     // the first face keeps the old vertices
        Assert.All(r.Triangles.Skip(3).Take(3), v => Assert.True(v >= m.P.Count / 3));   // its twin moved to the new ones
        Assert.Equal(a, r.Triangles[3 * other]);                                  // the neighbour stays on the first face's
        Assert.Equal(3 * (m.P.Count / 3 + 3), r.Positions.Length);
        Assert.Equal(2 * S, Gap(m, r, f, twin), 5); Assert.Equal(2 * S, Gap(m, r, twin, f), 5);
    }

    [Fact]
    public void A_face_wound_against_its_neighbours_still_moves_its_own_way()
    {
        // a flat wall of two triangles on shared vertices, the SECOND authored the wrong way round (it looks -x where its
        // neighbour looks +x), and a copy of each on shared vertices of their own. On the two vertices both use, the faces
        // look opposite ways: each must still end in front of its own twin.
        var m = new Model();
        int a = m.Vert(V(0, -1, 0)), b = m.Vert(V(0, 1, 0)), c = m.Vert(V(0, 1, 2)), d = m.Vert(V(0, -1, 2));
        int w1 = m.TriOn(a, b, c), w2 = m.TriOn(a, d, c);
        int ca = m.Vert(V(0, -1, 0)), cb = m.Vert(V(0, 1, 0)), cc = m.Vert(V(0, 1, 2)), cd = m.Vert(V(0, -1, 2));
        int c1 = m.TriOn(cb, ca, cc), c2 = m.TriOn(cd, ca, cc);
        var p0 = m.P.ToArray(); var t0 = m.T.ToArray();
        Assert.True(Facing(p0, t0, w1)[0] > 0.99 && Facing(p0, t0, w2)[0] < -0.99, "the fixture's second face is not wound against the first");
        var r = m.Run();
        Assert.Equal(2, r.Pairs);
        Assert.Equal(4, r.AddedFrom.Length);                                      // a and c, in the wall and in the copies
        foreach (var (f, twin) in new[] { (w1, c1), (w2, c2), (c1, w1), (c2, w2) })
            Assert.True(Gap(m, r, f, twin) > 1.9 * S, $"face {f} is not in front of its twin {twin}: {Gap(m, r, f, twin)}");
    }

    [Fact]
    public void Nothing_changes_without_a_pair()
    {
        var m = new Model();
        for (int i = 0; i < 4; i++) m.Tri(Foot[i], Foot[(i + 1) % 4], Apex);
        m.Tri(Foot[0], Foot[1], Apex);                                            // a second triangle wound the SAME way is a duplicate, no copy
        var p = m.P.ToArray(); var t = m.T.ToArray();
        var r = CoincidentTwinGap.Apply(p, t, S);
        Assert.Equal(0, r.Pairs); Assert.False(r.Changed);
        Assert.Same(p, r.Positions); Assert.Same(t, r.Triangles);
        // and the input is never written, pair or not
        var m2 = new Model(); Tent(m2); var p2 = m2.P.ToArray(); var keep = (float[])p2.Clone();
        var r2 = CoincidentTwinGap.Apply(p2, m2.T.ToArray(), S);
        Assert.True(r2.Changed); Assert.Equal(keep, p2); Assert.NotSame(p2, r2.Positions);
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
    public void The_step_is_the_shift_that_looked_clean_in_game_and_the_summary_names_it()
    {
        Assert.Equal(0.002f, CoincidentTwinGap.Step);
        var m = new Model(); Tent(m);
        var r = CoincidentTwinGap.Apply(m.P.ToArray(), m.T.ToArray());
        Assert.Equal(0.002f, r.StepUsed);
        Assert.Equal("4 reversed copies lay exactly on a face; each face of a pair moved 0.002 along its own facing direction (a gap of 0.004): 24 vertices moved, 0 added", CoincidentTwinGap.Summary(r));
    }
}
